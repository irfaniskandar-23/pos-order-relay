using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;

namespace OpsPortal.Api.Repositories;

public sealed class AssistantHistoryRepository(OpsDbContext context) : IAssistantHistoryRepository
{
    private const int UniqueIndexViolation = 2601;
    private const int UniqueConstraintViolation = 2627;

    public async Task<IReadOnlyList<AssistantConversation>> ListAsync(string owner, CancellationToken cancellationToken)
    {
        return await Owned(owner)
            .OrderByDescending(chat => chat.UpdatedAt)
            .ThenByDescending(chat => chat.Id)
            .ToListAsync(cancellationToken);
    }

    public Task<AssistantConversation?> FindAsync(string owner, Guid conversationId, CancellationToken cancellationToken)
    {
        return Owned(owner).SingleOrDefaultAsync(chat => chat.Id == conversationId, cancellationToken);
    }

    public Task<AssistantTurn?> FindTurnAsync(string owner, Guid turnId, CancellationToken cancellationToken)
    {
        return OwnedTurns(owner).SingleOrDefaultAsync(turn => turn.Id == turnId, cancellationToken);
    }

    public async Task<IReadOnlyList<AssistantTurn>> ReadTurnsAsync(string owner, Guid conversationId, int? last, CancellationToken cancellationToken)
    {
        IQueryable<AssistantTurn> turns = OwnedTurns(owner).Where(turn => turn.ConversationId == conversationId);
        if (last is int count)
        {
            turns = turns.OrderByDescending(turn => turn.Number).Take(count);
        }

        return await turns.OrderBy(turn => turn.Number).ToListAsync(cancellationToken);
    }

    public async Task<bool> TrySaveAsync(AssistantConversation conversation, AssistantTurn turn, bool newChat, CancellationToken cancellationToken)
    {
        if (newChat)
        {
            context.AssistantConversations.Add(conversation);
        }
        else
        {
            context.AssistantConversations.Attach(conversation);
            conversation.UpdatedAt = turn.CreatedAt;
            context.Entry(conversation).Property(row => row.UpdatedAt).IsModified = true;
        }

        context.AssistantTurns.Add(turn);
        try
        {
            await context.SaveChangesAsync(cancellationToken);
            return true;
        }
        catch (DbUpdateException exception) when (exception.InnerException is SqlException sql &&
            sql.Number is UniqueIndexViolation or UniqueConstraintViolation)
        {
            return false;
        }
    }

    private IQueryable<AssistantConversation> Owned(string owner)
    {
        return context.AssistantConversations.AsNoTracking().Where(chat => chat.OwnerUserId == owner);
    }

    private IQueryable<AssistantTurn> OwnedTurns(string owner)
    {
        return from turn in context.AssistantTurns.AsNoTracking()
               join chat in Owned(owner) on turn.ConversationId equals chat.Id
               select turn;
    }
}
