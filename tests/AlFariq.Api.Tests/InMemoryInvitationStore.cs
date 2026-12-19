using AlFariq.Domain;
using AlFariq.Infrastructure;

namespace AlFariq.Api.Tests;

/// <summary>
/// <see cref="IInvitationStore"/> en mémoire, avec la même règle que PostgreSQL : l'acceptation se fait sous un
/// verrou, donc deux personnes qui arrivent ensemble ne prennent pas la dernière place toutes les deux.
/// </summary>
public sealed class InMemoryInvitationStore : IInvitationStore
{
    private readonly object _gate = new();
    private readonly List<InvitationRecord> _links = [];
    private readonly List<InvitationMemberRecord> _members = [];

    public IReadOnlyList<InvitationRecord> Links
    {
        get
        {
            lock (_gate)
            {
                return _links.ToList();
            }
        }
    }

    public Task AddAsync(InvitationRecord invitation, CancellationToken cancellationToken)
    {
        lock (_gate)
        {
            _links.Add(invitation);
        }

        return Task.CompletedTask;
    }

    public Task<InvitationRecord?> FindByHashAsync(string tokenHash, CancellationToken cancellationToken)
    {
        lock (_gate)
        {
            return Task.FromResult(_links.FirstOrDefault(link => link.TokenHash == tokenHash));
        }
    }

    public Task<IReadOnlyList<InvitationRecord>> ListAsync(
        Guid ownerId, InvitationTarget target, Guid targetId, CancellationToken cancellationToken)
    {
        lock (_gate)
        {
            return Task.FromResult<IReadOnlyList<InvitationRecord>>(_links
                .Where(link => link.OwnerId == ownerId && link.Target == target && link.TargetId == targetId)
                .OrderByDescending(link => link.CreatedAt)
                .ToList());
        }
    }

    public Task<IReadOnlyList<InvitationMemberRecord>> MembersAsync(
        Guid ownerId, InvitationTarget target, Guid targetId, CancellationToken cancellationToken)
    {
        lock (_gate)
        {
            var ids = _links
                .Where(link => link.OwnerId == ownerId && link.Target == target && link.TargetId == targetId)
                .Select(link => link.Id)
                .ToHashSet();
            return Task.FromResult<IReadOnlyList<InvitationMemberRecord>>(
                _members.Where(member => ids.Contains(member.InvitationId)).ToList());
        }
    }

    public Task<bool> RevokeAsync(Guid ownerId, Guid id, DateTimeOffset now, CancellationToken cancellationToken)
    {
        lock (_gate)
        {
            var index = _links.FindIndex(link => link.Id == id && link.OwnerId == ownerId);
            if (index < 0)
            {
                return Task.FromResult(false);
            }

            _links[index] = _links[index] with { RevokedAt = _links[index].RevokedAt ?? now };
            return Task.FromResult(true);
        }
    }

    public Task<AcceptResult> AcceptAsync(
        string tokenHash, Guid userId, string displayName, DateTimeOffset now, CancellationToken cancellationToken)
    {
        lock (_gate)
        {
            var index = _links.FindIndex(link => link.TokenHash == tokenHash);
            if (index < 0)
            {
                return Task.FromResult(new AcceptResult(AcceptOutcome.NotFound, null, null));
            }

            var link = _links[index];
            if (link.OwnerId == userId)
            {
                return Task.FromResult(new AcceptResult(AcceptOutcome.Own, link, null));
            }

            if (_members.FirstOrDefault(m => m.InvitationId == link.Id && m.UserId == userId) is { } before)
            {
                return Task.FromResult(new AcceptResult(AcceptOutcome.AlreadyMember, link, before.JoinedAt));
            }

            var refusal = InvitationRules.StatusOf(now, link.ExpiresAt, link.RevokedAt, link.Uses, link.MaxUses) switch
            {
                InvitationStatus.Revoked => AcceptOutcome.Revoked,
                InvitationStatus.Expired => AcceptOutcome.Expired,
                InvitationStatus.Full => AcceptOutcome.Full,
                _ => AcceptOutcome.Joined,
            };
            if (refusal != AcceptOutcome.Joined)
            {
                return Task.FromResult(new AcceptResult(refusal, link, null));
            }

            _members.Add(new InvitationMemberRecord(link.Id, userId, displayName, now));
            _links[index] = link with { Uses = link.Uses + 1 };
            return Task.FromResult(new AcceptResult(AcceptOutcome.Joined, _links[index], now));
        }
    }

    public Task<IReadOnlyList<(InvitationRecord Invitation, DateTimeOffset JoinedAt)>> JoinedAsync(
        Guid userId, CancellationToken cancellationToken)
    {
        lock (_gate)
        {
            return Task.FromResult<IReadOnlyList<(InvitationRecord, DateTimeOffset)>>(_members
                .Where(member => member.UserId == userId)
                .OrderByDescending(member => member.JoinedAt)
                .Select(member => (_links.First(link => link.Id == member.InvitationId), member.JoinedAt))
                .ToList());
        }
    }
}
