using System.Net;
using System.Text.Json;
using Microsoft.Extensions.Options;
using OpsPortal.Api.Clients;
using OpsPortal.Api.Middleware;
using OpsPortal.Api.Models;
using OpsPortal.Api.Repositories;
using Platforms;

namespace OpsPortal.Api.Services;

public sealed class AssistantService(
    IGeminiClient gemini,
    IOptions<GeminiSettings> options,
    SignedInUser signedIn,
    AssistantAllowance allowance,
    AssistantSources sources,
    Lazy<IAssistantHistoryRepository> historyRepository,
    TimeProvider time,
    Lazy<IOrderPanelService> orders) : IAssistantService
{
    private const string NoAnswer = "I couldn't answer that from the available sources. Ask engineering to check the question and any relevant order details.";
    private const string GeneralReplyUsageNote = "Questions outside POS Order Relay still count toward your daily message allowance and use the shared Gemini quota.";
    private const int MaxToolCalls = 6;
    private const int MaxGeneralReplyLength = 600;
    private const int ContextTurns = 4;
    private const int MaxTitleLength = 200;

    public AssistantStatusDto GetStatus()
    {
        GeminiSettings settings = options.Value;
        bool available = settings.DemoEnabled && !string.IsNullOrWhiteSpace(settings.Model) &&
            !string.IsNullOrWhiteSpace(settings.ApiKey) && !settings.ApiKey.StartsWith("@Microsoft.KeyVault(", StringComparison.OrdinalIgnoreCase) &&
            settings.AdminDailyLimit > 0 && settings.ReviewerDailyLimit > 0;
        if (!available)
        {
            return new AssistantStatusDto(false, 0, 0);
        }

        PortalUser user = signedIn.User;
        int limit = settings.ReviewerDailyLimit;
        if (user.Role == PortalRoles.Admin)
        {
            limit = settings.AdminDailyLimit;
        }

        return new AssistantStatusDto(true, allowance.Remaining(user.UserId, limit), limit);
    }

    public AssistantSources.Source? GetSource(string kind, string id)
    {
        return sources.Find(kind, id);
    }

    public async Task<IReadOnlyList<AssistantConversationDto>> ListConversationsAsync(CancellationToken cancellationToken)
    {
        IReadOnlyList<AssistantConversation> chats = await historyRepository.Value.ListAsync(signedIn.User.UserId, cancellationToken);
        return chats.Select(Summary).ToArray();
    }

    public async Task<AssistantTranscriptDto?> GetConversationAsync(Guid id, CancellationToken cancellationToken)
    {
        string owner = signedIn.User.UserId;
        IAssistantHistoryRepository repository = historyRepository.Value;
        AssistantConversation? chat = await repository.FindAsync(owner, id, cancellationToken);
        if (chat is null)
        {
            return null;
        }

        IReadOnlyList<AssistantTurn> turns = await repository.ReadTurnsAsync(owner, id, last: null, cancellationToken);
        AssistantTurnDto[] transcript = turns.Select(TranscriptTurn).ToArray();
        return new AssistantTranscriptDto(Summary(chat), transcript);
    }

    public async Task<AssistantAnswerDto> AskAsync(AssistantQuestionDto request, CancellationToken cancellationToken)
    {
        AssistantStatusDto status = GetStatus();
        if (!status.Available)
        {
            throw new AssistantRequestException(StatusCodes.Status503ServiceUnavailable, "Gemini isn't enabled for this demo.");
        }

        if (request.ConversationId == Guid.Empty || request.TurnId == Guid.Empty)
        {
            throw new AssistantRequestException(StatusCodes.Status400BadRequest, "Send a valid chat and turn ID.");
        }

        string owner = signedIn.User.UserId;
        IAssistantHistoryRepository repository = historyRepository.Value;
        Guid turnId = request.TurnId ?? Guid.NewGuid();
        AssistantTurn? saved = await repository.FindTurnAsync(owner, turnId, cancellationToken);
        if (saved is not null)
        {
            return Replay(saved, request);
        }

        AssistantConversation? chat = null;
        IReadOnlyList<AssistantTurn> history = [];
        if (request.ConversationId is Guid conversationId)
        {
            chat = await repository.FindAsync(owner, conversationId, cancellationToken);
            if (chat is null)
            {
                throw new AssistantRequestException(StatusCodes.Status404NotFound, "Chat not found.");
            }

            history = await repository.ReadTurnsAsync(owner, chat.Id, ContextTurns, cancellationToken);
        }

        if (!allowance.TrySpend(owner, status.Limit))
        {
            throw new AssistantRequestException(StatusCodes.Status429TooManyRequests, "You've reached your daily assistant limit. It resets at midnight Pacific time.");
        }

        Reply answer;
        try
        {
            answer = await AnswerAsync(request, history, cancellationToken);
        }
        catch (HttpRequestException exception) when (exception.StatusCode == HttpStatusCode.TooManyRequests)
        {
            throw new AssistantRequestException(StatusCodes.Status429TooManyRequests, "Gemini's shared quota is busy or exhausted. Try again later.");
        }
        catch (Exception exception) when (exception is HttpRequestException or JsonException ||
            exception is OperationCanceledException && !cancellationToken.IsCancellationRequested)
        {
            throw new AssistantRequestException(StatusCodes.Status502BadGateway, "The Assistant couldn't get a reply from Gemini. Try again later.");
        }

        DateTimeOffset now = time.GetUtcNow();
        bool newChat = chat is null;
        if (chat is null)
        {
            chat = NewChat(owner, request.Question, now);
        }

        int previousNumber = history.LastOrDefault()?.Number ?? 0;
        AssistantTurn turn = new()
        {
            Id = turnId,
            ConversationId = chat.Id,
            Number = previousNumber + 1,
            Question = request.Question,
            Answer = answer.Text,
            SourcesJson = JsonSerializer.Serialize(answer.Sources),
            UsageNote = answer.UsageNote,
            CreatedAt = now,
        };
        if (!await repository.TrySaveAsync(chat, turn, newChat, cancellationToken))
        {
            saved = await repository.FindTurnAsync(owner, turnId, cancellationToken);
            if (saved is not null)
            {
                return Replay(saved, request);
            }

            throw new AssistantRequestException(StatusCodes.Status409Conflict, "This chat changed while the Assistant was replying. Reopen it and try again.");
        }

        return new AssistantAnswerDto(answer.Text, answer.Sources, GetStatus(), answer.UsageNote, chat.Id, turn.Id);
    }

    private AssistantAnswerDto Replay(AssistantTurn saved, AssistantQuestionDto request)
    {
        if (saved.Question != request.Question || (request.ConversationId.HasValue && saved.ConversationId != request.ConversationId.Value))
        {
            throw new AssistantRequestException(StatusCodes.Status409Conflict, "This turn ID has already been used.");
        }

        return new AssistantAnswerDto(saved.Answer, ReadSources(saved), GetStatus(), saved.UsageNote, saved.ConversationId, saved.Id);
    }

    private static AssistantConversation NewChat(string owner, string question, DateTimeOffset now)
    {
        string title = question.Trim();
        if (title.Length > MaxTitleLength)
        {
            title = title[..MaxTitleLength];
        }

        return new AssistantConversation { Id = Guid.NewGuid(), OwnerUserId = owner, Title = title, UpdatedAt = now };
    }

    private static AssistantConversationDto Summary(AssistantConversation chat)
    {
        return new AssistantConversationDto(chat.Id, chat.Title, chat.UpdatedAt);
    }

    private static AssistantTurnDto TranscriptTurn(AssistantTurn turn)
    {
        return new AssistantTurnDto(turn.Id, turn.Question, turn.Answer, ReadSources(turn), turn.UsageNote);
    }

    private static IReadOnlyList<AssistantSourceDto> ReadSources(AssistantTurn turn)
    {
        return JsonSerializer.Deserialize<AssistantSourceDto[]>(turn.SourcesJson) ?? [];
    }

    private sealed record Reply(string Text, IReadOnlyList<AssistantSourceDto> Sources, string? UsageNote = null);

    private async Task<Reply> AnswerAsync(AssistantQuestionDto request, IReadOnlyList<AssistantTurn> history, CancellationToken cancellationToken)
    {
        List<object> conversation = AssistantPrompt.Conversation(request.Question, history);
        bool hasOrder = ReadOrderKey(request.Order) is not null;
        string model = options.Value.Model;
        JsonElement start = AssistantPrompt.Request(conversation, model, hasOrder, allowTools: true);
        JsonElement first = await gemini.GenerateAsync(start, cancellationToken);
        JsonElement content = ModelContent(first);
        JsonElement[] calls = ReadParts(content)
            .Select(part => Property(part, "functionCall"))
            .Where(call => call.ValueKind == JsonValueKind.Object)
            .ToArray();
        if (calls.Length == 0 || calls.Length > MaxToolCalls)
        {
            return new Reply(NoAnswer, []);
        }

        if (calls.Length == 1 && ReadString(calls[0], "name") == AssistantPrompt.GeneralReply)
        {
            JsonElement args = Property(calls[0], "args");
            string? reply = ReadString(args, "text");
            if (!string.IsNullOrWhiteSpace(reply))
            {
                string generalText = reply.Trim();
                if (generalText.Length > MaxGeneralReplyLength)
                {
                    generalText = generalText[..MaxGeneralReplyLength];
                }

                return new Reply(generalText, [], GeneralReplyUsageNote);
            }

            return new Reply(NoAnswer, []);
        }

        Dictionary<string, AssistantSourceDto> usedSources = new(StringComparer.Ordinal);
        Dictionary<(string Name, string? Argument), object> answers = [];
        List<object> parts = [];
        foreach (JsonElement call in calls)
        {
            string name = ReadString(call, "name") ?? "";
            JsonElement args = Property(call, "args");
            string argumentName = "code";
            if (name == AssistantPrompt.ReadGuide)
            {
                argumentName = "topic";
            }

            string? argument = ReadString(args, argumentName);
            (string Name, string? Argument) key = (name, argument);
            if (!answers.TryGetValue(key, out object? answer))
            {
                answer = await ToolResultAsync(name, argument, request.Order, usedSources, cancellationToken);
                answers.Add(key, answer);
            }

            Dictionary<string, object> functionResponse = new() { ["name"] = name, ["response"] = answer };
            string? id = ReadString(call, "id");
            if (id is not null)
            {
                functionResponse["id"] = id;
            }

            parts.Add(new { functionResponse });
        }

        if (usedSources.Count == 0)
        {
            return new Reply(NoAnswer, []);
        }

        conversation.Add(content);
        conversation.Add(new { role = "user", parts });
        JsonElement finish = AssistantPrompt.Request(conversation, model, hasOrder, allowTools: false);
        JsonElement second = await gemini.GenerateAsync(finish, cancellationToken);
        string text = AnswerText(second);
        if (string.IsNullOrWhiteSpace(text))
        {
            return new Reply(NoAnswer, []);
        }

        if (text.Length > 4000)
        {
            text = text[..4000];
        }

        return new Reply(text, [.. usedSources.Values]);
    }

    private async Task<object> ToolResultAsync(
        string name,
        string? argument,
        string? order,
        Dictionary<string, AssistantSourceDto> usedSources,
        CancellationToken cancellationToken)
    {
        if (name == AssistantPrompt.ReadOrder)
        {
            return await ReadOrderAsync(order, usedSources, cancellationToken);
        }

        string? kind = null;
        if (name == AssistantPrompt.ReadGuide)
        {
            kind = AssistantSources.Guide;
        }
        else if (name == AssistantPrompt.ReadReason)
        {
            kind = AssistantSources.Reason;
        }

        if (kind is not null && argument is not null)
        {
            AssistantSources.Source? source = sources.Find(kind, argument);
            if (source is not null)
            {
                usedSources.TryAdd(source.Link.Url, source.Link);
                return new { title = source.Link.Title, text = source.Text };
            }
        }

        return new { found = false };
    }

    private async Task<object> ReadOrderAsync(string? order, Dictionary<string, AssistantSourceDto> usedSources, CancellationToken cancellationToken)
    {
        OrderKeyDto? key = ReadOrderKey(order);
        if (key is null)
        {
            return new { found = false };
        }

        IOrderPanelService orderPanel = orders.Value;
        OrderPanelDto? panel = await orderPanel.GetAsync(key.Platform, key.PlatformOrderId, cancellationToken);
        if (panel is null)
        {
            return new { found = false };
        }

        string orderKey = $"{panel.Platform}/{panel.PlatformOrderId}";
        string url = $"/?order={Uri.EscapeDataString(orderKey)}";
        usedSources.TryAdd(url, new AssistantSourceDto("Open the order in the portal", url));
        if (panel.Reason is not null)
        {
            AssistantSources.Source? reason = sources.Find(AssistantSources.Reason, panel.Reason.Code);
            if (reason is not null)
            {
                usedSources.TryAdd(reason.Link.Url, reason.Link);
            }
        }

        var journey = panel.Timeline.TakeLast(20).Select(item => new
        {
            at = item.At,
            type = item.Type,
            resultStatus = item.ResultStatus,
            reasonCode = item.ReasonCode,
        });
        return new
        {
            status = panel.Status,
            receivedAt = panel.ReceivedAt,
            syncedVersion = panel.SyncedVersion,
            reason = panel.Reason,
            journey,
        };
    }

    private static OrderKeyDto? ReadOrderKey(string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return null;
        }

        string[] parts = value.Split('/', 2);
        if (parts.Length != 2 || !PlatformCodes.TryParse(parts[0], out _) || string.IsNullOrWhiteSpace(parts[1]))
        {
            return null;
        }

        return new OrderKeyDto(parts[0], parts[1]);
    }

    private static string AnswerText(JsonElement response)
    {
        return string.Join("\n", ReadParts(ModelContent(response))
            .Where(part => Property(part, "thought").ValueKind != JsonValueKind.True)
            .Select(part => ReadString(part, "text"))
            .Where(text => !string.IsNullOrWhiteSpace(text)));
    }

    private static JsonElement ModelContent(JsonElement response)
    {
        JsonElement candidates = Property(response, "candidates");
        if (candidates.ValueKind != JsonValueKind.Array || candidates.GetArrayLength() == 0)
        {
            return default;
        }

        return Property(candidates[0], "content");
    }

    private static IEnumerable<JsonElement> ReadParts(JsonElement content)
    {
        JsonElement parts = Property(content, "parts");
        if (parts.ValueKind != JsonValueKind.Array)
        {
            return [];
        }

        return parts.EnumerateArray();
    }

    private static string? ReadString(JsonElement element, string name)
    {
        JsonElement value = Property(element, name);
        if (value.ValueKind != JsonValueKind.String)
        {
            return null;
        }

        return value.GetString();
    }

    private static JsonElement Property(JsonElement element, string name)
    {
        if (element.ValueKind == JsonValueKind.Object && element.TryGetProperty(name, out JsonElement value))
        {
            return value;
        }

        return default;
    }
}
