using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Nodes;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection.Extensions;
using OpsPortal.Api.Clients;
using OpsPortal.Api.Models;
using OpsPortal.Api.Repositories;
using OpsPortal.Api.Services;
using Xunit;

namespace OpsPortal.ApiTests;

public sealed class AssistantTests(PortalFactory portal) : IClassFixture<PortalFactory>
{
    private const string AskPath = "/api/assistant";
    private const string ChatsPath = "/api/assistant/conversations";
    private const string StatusPath = "/api/assistant/status";
    private const string SourcePath = "/api/assistant/sources/guide/store-and-platform-mapping";
    private const string FetchSite = "Sec-Fetch-Site";
    private const string SetupQuestion = "How do I set up a GrabFood store so its orders sync to the POS?";

    private const string GuideCall = """
        {"candidates":[{"content":{"role":"model","parts":[
            {"functionCall":{"name":"read_setup_guide","id":"guide-1","args":{"topic":"store-and-platform-mapping"}},"thoughtSignature":"test-signature"}
        ]}}]}
        """;

    private const string Answer = """
        {"candidates":[{"content":{"role":"model","parts":[{"text":"Check the POS store ID and the platform outlet mapping."}]}}]}
        """;

    private const string Greeting = """
        {"candidates":[{"content":{"role":"model","parts":[
            {"functionCall":{"name":"reply_to_general_question","args":{"text":"I'm doing well! How can I help with POS Order Relay?"}}}
        ]}}]}
        """;

    [Fact]
    public async Task A_signed_in_reviewer_gets_a_grounded_answer_and_can_open_the_source()
    {
        FakeGemini gemini = new(GuideCall, Answer);
        await using WebApplicationFactory<Program> app = Demo(gemini);
        using HttpClient reviewer = Reviewer(app);

        using HttpResponseMessage response = await reviewer.PostAsJsonAsync(AskPath, new { question = SetupQuestion }, Ct);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        AssistantAnswerDto? answer = await response.Content.ReadFromJsonAsync<AssistantAnswerDto>(Ct);
        Assert.NotNull(answer);
        Assert.Contains("POS store ID", answer.Text);
        Assert.Null(answer.UsageNote);
        Assert.Equal(0, answer.Status.Remaining);
        Assert.Equal(SourcePath, Assert.Single(answer.Sources).Url);

        Assert.Equal(2, gemini.Requests.Count);
        JsonElement second = gemini.Requests[1];
        JsonElement messages = second.GetProperty("contents");
        Assert.Equal("test-signature", messages[1].GetProperty("parts")[0].GetProperty("thoughtSignature").GetString());
        JsonElement result = messages[2].GetProperty("parts")[0].GetProperty("functionResponse");
        Assert.Equal("guide-1", result.GetProperty("id").GetString());
        string? evidence = result.GetProperty("response").GetProperty("text").GetString();
        Assert.Contains("merchantID", evidence);
        Assert.DoesNotContain("Synced to the POS", evidence);
        string source = await reviewer.GetStringAsync(SourcePath, Ct);
        Assert.Contains("merchantID", source);

        using HttpResponseMessage refused = await reviewer.PostAsJsonAsync(AskPath, new { question = SetupQuestion }, Ct);
        Assert.Equal(HttpStatusCode.TooManyRequests, refused.StatusCode);
        Assert.Equal(2, gemini.Requests.Count);
    }

    [Fact]
    public async Task A_greeting_gets_a_model_reply_with_a_usage_note_in_one_call()
    {
        FakeGemini gemini = new(Greeting);
        await using WebApplicationFactory<Program> app = Demo(gemini);
        using HttpClient reviewer = Reviewer(app);

        using HttpResponseMessage response = await reviewer.PostAsJsonAsync(AskPath, new { question = "Hi, how are you?" }, Ct);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        AssistantAnswerDto? answer = await response.Content.ReadFromJsonAsync<AssistantAnswerDto>(Ct);
        Assert.NotNull(answer);
        Assert.Equal("I'm doing well! How can I help with POS Order Relay?", answer.Text);
        Assert.Contains("shared Gemini quota", answer.UsageNote);
        Assert.Empty(answer.Sources);
        Assert.Equal(0, answer.Status.Remaining);
        Assert.Single(gemini.Requests);
    }

    [Fact]
    public async Task An_unknown_topic_has_no_fabricated_source_or_second_call()
    {
        const string Unknown = """
            {"candidates":[{"content":{"role":"model","parts":[
                {"functionCall":{"name":"read_setup_guide","args":{"topic":"missing"}}}
            ]}}]}
            """;
        FakeGemini gemini = new(Unknown);
        await using WebApplicationFactory<Program> app = Demo(gemini);
        using HttpClient reviewer = Reviewer(app);

        using HttpResponseMessage response = await reviewer.PostAsJsonAsync(AskPath, new { question = SetupQuestion }, Ct);
        AssistantAnswerDto? answer = await response.Content.ReadFromJsonAsync<AssistantAnswerDto>(Ct);
        Assert.NotNull(answer);
        Assert.Empty(answer.Sources);
        Assert.Contains("Ask engineering", answer.Text);
        Assert.Single(gemini.Requests);
    }

    [Fact]
    public async Task An_attached_order_uses_its_recorded_reason_and_excludes_payloads_and_raw_errors()
    {
        const string OrderCall = """
            {"candidates":[{"content":{"role":"model","parts":[{"functionCall":{"name":"read_attached_order","args":{}}}]}}]}
            """;
        FakeGemini gemini = new(OrderCall, Answer);
        FakePanel panel = new();
        await using WebApplicationFactory<Program> app = Demo(gemini, panel);
        using HttpClient reviewer = Reviewer(app);

        using HttpResponseMessage response = await reviewer.PostAsJsonAsync(AskPath, new { question = "Why did this order stop?", order = "grab/demo-order" }, Ct);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        AssistantAnswerDto? answer = await response.Content.ReadFromJsonAsync<AssistantAnswerDto>(Ct);
        Assert.NotNull(answer);
        Assert.Equal("grab/demo-order", panel.RequestedOrder);
        Assert.Contains(answer.Sources, source => source.Url == "/api/assistant/sources/reason/POS_KEY_MISSING");

        string outbound = gemini.Requests[1].GetRawText();
        Assert.Contains("POS_KEY_MISSING", outbound);
        Assert.Contains("REQUIRE_SETUP", outbound);
        Assert.DoesNotContain("PRIVATE_PAYLOAD", outbound);
        Assert.DoesNotContain("PRIVATE_RAW_ERROR", outbound);

        string source = await reviewer.GetStringAsync("/api/assistant/sources/reason/POS_KEY_MISSING", Ct);
        Assert.Contains("We have no POS key", source);
    }

    [Fact]
    public async Task The_assistant_is_disabled_by_default_and_the_routes_require_sign_in()
    {
        using HttpClient reviewer = Reviewer(portal);
        AssistantStatusDto? status = await reviewer.GetFromJsonAsync<AssistantStatusDto>(StatusPath, Ct);
        Assert.NotNull(status);
        Assert.False(status.Available);
        using HttpResponseMessage refused = await reviewer.PostAsJsonAsync(AskPath, new { question = SetupQuestion }, Ct);
        Assert.Equal(HttpStatusCode.ServiceUnavailable, refused.StatusCode);

        using HttpClient anonymous = portal.CreateClient();
        using HttpResponseMessage source = await anonymous.GetAsync(SourcePath, Ct);
        Assert.Equal(HttpStatusCode.Unauthorized, source.StatusCode);
    }

    [Fact]
    public async Task Saved_chats_are_private_and_followups_use_the_saved_turns()
    {
        FakeGemini gemini = new(GuideCall, Answer, Greeting);
        await using WebApplicationFactory<Program> app = Demo(gemini);
        using HttpClient admin = SignedIn(app, Identity.AdminDirectoryId, Identity.AdminObjectId);
        using HttpResponseMessage first = await admin.PostAsJsonAsync(AskPath, new { question = SetupQuestion }, Ct);
        first.EnsureSuccessStatusCode();
        AssistantAnswerDto? answer = await first.Content.ReadFromJsonAsync<AssistantAnswerDto>(Ct);
        Assert.NotNull(answer);
        string chatPath = $"{ChatsPath}/{answer.ConversationId}";

        using HttpClient reviewer = Reviewer(app);
        AssistantConversationDto[]? reviewerChats = await reviewer.GetFromJsonAsync<AssistantConversationDto[]>(ChatsPath, Ct);
        Assert.Empty(Assert.IsType<AssistantConversationDto[]>(reviewerChats));
        using HttpResponseMessage otherRead = await reviewer.GetAsync(chatPath, Ct);
        Assert.Equal(HttpStatusCode.NotFound, otherRead.StatusCode);
        using HttpResponseMessage otherSend = await reviewer.PostAsJsonAsync(
            AskPath, new { question = "Can you explain?", conversationId = answer.ConversationId }, Ct);
        Assert.Equal(HttpStatusCode.NotFound, otherSend.StatusCode);
        Assert.Equal(2, gemini.Requests.Count);

        using HttpClient reopened = SignedIn(app, Identity.AdminDirectoryId, Identity.AdminObjectId);
        AssistantConversationDto[]? ownChats = await reopened.GetFromJsonAsync<AssistantConversationDto[]>(ChatsPath, Ct);
        Assert.Equal(answer.ConversationId, Assert.Single(Assert.IsType<AssistantConversationDto[]>(ownChats)).Id);
        using HttpResponseMessage followup = await reopened.PostAsJsonAsync(
            AskPath, new { question = "Thank you!", conversationId = answer.ConversationId }, Ct);
        followup.EnsureSuccessStatusCode();
        JsonElement contents = gemini.Requests[2].GetProperty("contents");
        Assert.Equal(SetupQuestion, contents[0].GetProperty("parts")[0].GetProperty("text").GetString());
        Assert.Equal(answer.Text, contents[1].GetProperty("parts")[0].GetProperty("text").GetString());

        AssistantTranscriptDto? transcript = await reopened.GetFromJsonAsync<AssistantTranscriptDto>(chatPath, Ct);
        Assert.NotNull(transcript);
        Assert.Collection(transcript.Turns,
            turn => Assert.Equal(SourcePath, Assert.Single(turn.Sources).Url),
            turn => Assert.Contains("shared Gemini quota", turn.UsageNote));
    }

    [Fact]
    public async Task Retrying_a_saved_turn_returns_its_answer_without_using_gemini_or_daily_allowance()
    {
        FakeGemini gemini = new(Greeting);
        await using WebApplicationFactory<Program> app = Demo(gemini);
        using HttpClient reviewer = Reviewer(app);
        var turnId = Guid.NewGuid();
        var question = new { question = "Hello", turnId };
        using HttpResponseMessage first = await reviewer.PostAsJsonAsync(AskPath, question, Ct);
        first.EnsureSuccessStatusCode();
        AssistantAnswerDto? answer = await first.Content.ReadFromJsonAsync<AssistantAnswerDto>(Ct);
        Assert.NotNull(answer);
        Assert.Equal(0, answer.Status.Remaining);

        using HttpResponseMessage retry = await reviewer.PostAsJsonAsync(AskPath, question, Ct);
        retry.EnsureSuccessStatusCode();
        AssistantAnswerDto? repeated = await retry.Content.ReadFromJsonAsync<AssistantAnswerDto>(Ct);
        Assert.NotNull(repeated);
        Assert.Equal(answer.ConversationId, repeated.ConversationId);
        Assert.Equal(turnId, repeated.TurnId);
        Assert.Equal(answer.Text, repeated.Text);
        Assert.Single(gemini.Requests);
    }

    [Fact]
    public async Task An_unresolved_key_vault_reference_keeps_the_assistant_unavailable()
    {
        FakeGemini gemini = new();
        await using WebApplicationFactory<Program> app = Demo(gemini, apiKey: "@Microsoft.KeyVault(VaultName=demo;SecretName=OpsPortal--GeminiApiKey)");
        using HttpClient reviewer = Reviewer(app);

        AssistantStatusDto? status = await reviewer.GetFromJsonAsync<AssistantStatusDto>(StatusPath, Ct);
        Assert.NotNull(status);
        Assert.False(status.Available);

        using HttpResponseMessage refused = await reviewer.PostAsJsonAsync(AskPath, new { question = SetupQuestion }, Ct);
        Assert.Equal(HttpStatusCode.ServiceUnavailable, refused.StatusCode);
        Assert.Empty(gemini.Requests);
    }

    private WebApplicationFactory<Program> Demo(FakeGemini gemini, FakePanel? panel = null, string apiKey = "fake-key")
    {
        return portal.WithWebHostBuilder(builder =>
        {
            builder.UseSetting("Gemini:DemoEnabled", "true");
            builder.UseSetting("Gemini:ApiKey", apiKey);
            builder.UseSetting("Gemini:Model", "fake-model");
            builder.UseSetting("Gemini:ReviewerDailyLimit", "1");
            builder.UseSetting("Gemini:AdminDailyLimit", "2");
            builder.ConfigureTestServices(services =>
            {
                services.Replace(ServiceDescriptor.Singleton<IGeminiClient>(gemini));
                services.Replace(ServiceDescriptor.Singleton<IAssistantHistoryRepository, FakeAssistantHistory>());
            });
            if (panel is not null)
            {
                builder.ConfigureTestServices(services => services.Replace(ServiceDescriptor.Singleton<IOrderPanelService>(panel)));
            }
        });
    }

    private static HttpClient Reviewer(WebApplicationFactory<Program> app)
    {
        return SignedIn(app, Identity.OtherDirectoryId, Identity.OtherObjectId);
    }

    private static HttpClient SignedIn(WebApplicationFactory<Program> app, string directoryId, string objectId)
    {
        HttpClient client = app.CreateClient();
        client.DefaultRequestHeaders.Add(Identity.HeaderName, Identity.Header(directoryId, objectId));
        client.DefaultRequestHeaders.Add(FetchSite, "same-origin");
        return client;
    }

    private static CancellationToken Ct
    {
        get
        {
            return TestContext.Current.CancellationToken;
        }
    }

    private sealed class FakeAssistantHistory : IAssistantHistoryRepository
    {
        private readonly Dictionary<Guid, AssistantConversation> _chats = [];
        private readonly Dictionary<Guid, AssistantTurn> _turns = [];

        public Task<IReadOnlyList<AssistantConversation>> ListAsync(string owner, CancellationToken cancellationToken)
        {
            IReadOnlyList<AssistantConversation> list = _chats.Values.Where(chat => chat.OwnerUserId == owner)
                .OrderByDescending(chat => chat.UpdatedAt).ToArray();
            return Task.FromResult(list);
        }

        public Task<AssistantConversation?> FindAsync(string owner, Guid conversationId, CancellationToken cancellationToken)
        {
            AssistantConversation? chat = _chats.GetValueOrDefault(conversationId);
            if (chat?.OwnerUserId != owner)
            {
                chat = null;
            }

            return Task.FromResult(chat);
        }

        public async Task<AssistantTurn?> FindTurnAsync(string owner, Guid turnId, CancellationToken cancellationToken)
        {
            AssistantTurn? turn = _turns.GetValueOrDefault(turnId);
            if (turn is not null && await FindAsync(owner, turn.ConversationId, cancellationToken) is not null)
            {
                return turn;
            }

            return null;
        }

        public async Task<IReadOnlyList<AssistantTurn>> ReadTurnsAsync(string owner, Guid conversationId, int? last, CancellationToken cancellationToken)
        {
            if (await FindAsync(owner, conversationId, cancellationToken) is null)
            {
                return [];
            }

            return _turns.Values.Where(turn => turn.ConversationId == conversationId)
                .OrderBy(turn => turn.Number).TakeLast(last ?? int.MaxValue).ToArray();
        }

        public Task<bool> TrySaveAsync(AssistantConversation conversation, AssistantTurn turn, bool newChat, CancellationToken cancellationToken)
        {
            if (newChat)
            {
                _chats.Add(conversation.Id, conversation);
            }

            _turns.Add(turn.Id, turn);
            conversation.UpdatedAt = turn.CreatedAt;
            return Task.FromResult(true);
        }
    }

    private sealed class FakeGemini(params string[] replies) : IGeminiClient
    {
        public List<JsonElement> Requests { get; } = [];

        public Task<JsonElement> GenerateAsync(JsonElement body, CancellationToken cancellationToken)
        {
            string response = replies[Requests.Count];
            Requests.Add(body);
            using var document = JsonDocument.Parse(response);
            return Task.FromResult(document.RootElement.Clone());
        }
    }

    private sealed class FakePanel : IOrderPanelService
    {
        public string? RequestedOrder { get; private set; }

        public Task<OrderPanelDto?> GetAsync(string platform, string platformOrderId, CancellationToken cancellationToken)
        {
            RequestedOrder = $"{platform}/{platformOrderId}";
            DateTimeOffset now = DateTimeOffset.UnixEpoch;
            OrderReasonDto reason = new("POS_KEY_MISSING", "Missing key", "A POS key is missing.", "support", "fixFirst", "Save the key.");
            OrderEventDto stopped = new(now, "stopped", null, null, null, null, null, null, "REQUIRE_SETUP", reason.Code, reason.Title,
                JsonValue.Create("PRIVATE_PAYLOAD"), "PRIVATE_RAW_ERROR");
            OrderPanelDto order = new(platform, platformOrderId, null, now, null, new OrderStoreDto(null, "demo-store"), "REQUIRE_SETUP", false,
                null, null, 0, null, 0, reason, true, [stopped], []);
            return Task.FromResult<OrderPanelDto?>(order);
        }
    }
}
