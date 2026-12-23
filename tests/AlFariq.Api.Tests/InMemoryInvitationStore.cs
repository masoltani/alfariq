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
    private readonly Dictionary<(Guid Owner, InvitationTarget Target, Guid TargetId), SnapshotRecord> _snapshots = [];
    private readonly Dictionary<(Guid Owner, Guid Match), PublicMatchRecord> _publicMatches = [];
    private readonly List<RsvpRecord> _rsvps = [];
    private readonly Dictionary<(Guid Owner, Guid Team, Guid User), TeamRole> _roles = [];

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

            _rsvps.RemoveAll(rsvp => rsvp.OwnerId == link.OwnerId && rsvp.TargetId == link.TargetId
                && rsvp.UserId == userId && RsvpRules.IsFinal(rsvp.Response));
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

    public Task<PublicMatchRecord?> GetPublicMatchAsync(Guid ownerId, Guid matchId, CancellationToken cancellationToken)
    {
        lock (_gate)
        {
            return Task.FromResult(_publicMatches.GetValueOrDefault((ownerId, matchId)));
        }
    }

    public Task<PublicMatchRecord?> FindPublicMatchByHashAsync(string tokenHash, CancellationToken cancellationToken)
    {
        lock (_gate)
        {
            return Task.FromResult(_publicMatches.Values.FirstOrDefault(page => page.TokenHash == tokenHash));
        }
    }

    public Task SavePublicMatchAsync(PublicMatchRecord page, CancellationToken cancellationToken)
    {
        lock (_gate)
        {
            _publicMatches[(page.OwnerId, page.MatchId)] = page;
        }

        return Task.CompletedTask;
    }

    public Task<bool> DeletePublicMatchAsync(Guid ownerId, Guid matchId, CancellationToken cancellationToken)
    {
        lock (_gate)
        {
            return Task.FromResult(_publicMatches.Remove((ownerId, matchId)));
        }
    }

    public Task SaveSnapshotAsync(SnapshotRecord snapshot, CancellationToken cancellationToken)
    {
        lock (_gate)
        {
            _snapshots[(snapshot.OwnerId, snapshot.Target, snapshot.TargetId)] = snapshot;
        }

        return Task.CompletedTask;
    }

    public Task<bool> DeleteSnapshotAsync(
        Guid ownerId, InvitationTarget target, Guid targetId, CancellationToken cancellationToken)
    {
        lock (_gate)
        {
            return Task.FromResult(_snapshots.Remove((ownerId, target, targetId)));
        }
    }

    public Task<MemberView?> MemberViewAsync(Guid userId, Guid invitationId, CancellationToken cancellationToken)
    {
        lock (_gate)
        {
            if (!_members.Any(member => member.InvitationId == invitationId && member.UserId == userId))
            {
                return Task.FromResult<MemberView?>(null);
            }

            var link = _links.First(candidate => candidate.Id == invitationId);
            _snapshots.TryGetValue((link.OwnerId, link.Target, link.TargetId), out var snapshot);
            return Task.FromResult<MemberView?>(new MemberView(link, snapshot));
        }
    }

    public Task<bool> LeaveAsync(Guid userId, Guid invitationId, CancellationToken cancellationToken)
    {
        lock (_gate)
        {
            var removed = _members.RemoveAll(member => member.InvitationId == invitationId && member.UserId == userId);
            if (removed == 0)
            {
                return Task.FromResult(false);
            }

            var index = _links.FindIndex(link => link.Id == invitationId);
            _links[index] = _links[index] with { Uses = Math.Max(0, _links[index].Uses - 1) };
            return Task.FromResult(true);
        }
    }

    public Task<SnapshotRecord?> GetSnapshotAsync(
        Guid ownerId, InvitationTarget target, Guid targetId, CancellationToken cancellationToken)
    {
        lock (_gate)
        {
            _snapshots.TryGetValue((ownerId, target, targetId), out var found);
            return Task.FromResult(found);
        }
    }

    public Task<IReadOnlyList<RsvpRecord>> ListRsvpAsync(Guid ownerId, Guid targetId, CancellationToken cancellationToken)
    {
        lock (_gate)
        {
            return Task.FromResult<IReadOnlyList<RsvpRecord>>(
                _rsvps.Where(rsvp => rsvp.OwnerId == ownerId && rsvp.TargetId == targetId).ToList());
        }
    }

    public Task<RsvpRecord?> GetRsvpAsync(Guid ownerId, Guid targetId, Guid userId, CancellationToken cancellationToken)
    {
        lock (_gate)
        {
            return Task.FromResult(_rsvps.FirstOrDefault(
                rsvp => rsvp.OwnerId == ownerId && rsvp.TargetId == targetId && rsvp.UserId == userId));
        }
    }

    public Task<RsvpResponse?> SaveRsvpAsync(
        RsvpRecord record,
        IReadOnlyCollection<RsvpResponse> allowedPrevious,
        int? capacity,
        IReadOnlyCollection<Guid> excluded,
        CancellationToken cancellationToken)
    {
        lock (_gate)
        {
            var index = _rsvps.FindIndex(rsvp => rsvp.OwnerId == record.OwnerId
                && rsvp.TargetId == record.TargetId && rsvp.UserId == record.UserId);
            if (index >= 0 && !allowedPrevious.Contains(_rsvps[index].Response))
            {
                return Task.FromResult<RsvpResponse?>(null);
            }

            var response = record.Response;
            if (response == RsvpResponse.Yes && capacity is { } limit
                && _rsvps.Count(rsvp => rsvp.OwnerId == record.OwnerId && rsvp.TargetId == record.TargetId
                    && rsvp.UserId != record.UserId && !excluded.Contains(rsvp.UserId) && rsvp.Response == RsvpResponse.Yes) >= limit)
            {
                response = RsvpResponse.Waiting;
            }

            var saved = record with { Response = response };
            if (index < 0)
            {
                _rsvps.Add(saved);
            }
            else
            {
                _rsvps[index] = saved;
            }

            return Task.FromResult<RsvpResponse?>(response);
        }
    }

    public Task<IReadOnlyList<Guid>> PromoteWaitingAsync(
        Guid ownerId, Guid targetId, int capacity, int? max, IReadOnlyCollection<Guid> excluded, CancellationToken cancellationToken)
    {
        lock (_gate)
        {
            var free = Math.Max(0, capacity - _rsvps.Count(rsvp => rsvp.OwnerId == ownerId
                && rsvp.TargetId == targetId && rsvp.Response == RsvpResponse.Yes && !excluded.Contains(rsvp.UserId)));
            var waiting = _rsvps
                .Where(rsvp => rsvp.OwnerId == ownerId && rsvp.TargetId == targetId && rsvp.Response == RsvpResponse.Waiting)
                .ToList();
            var first = waiting.Where(rsvp => excluded.Contains(rsvp.UserId))
                .Concat(waiting.Where(rsvp => !excluded.Contains(rsvp.UserId))
                    .OrderBy(rsvp => rsvp.AnsweredAt)
                    .ThenBy(rsvp => rsvp.UserId)
                    .Take(Math.Min(free, max ?? int.MaxValue)))
                .Select(rsvp => rsvp.UserId)
                .ToList();
            foreach (var userId in first)
            {
                var index = _rsvps.FindIndex(rsvp => rsvp.OwnerId == ownerId && rsvp.TargetId == targetId && rsvp.UserId == userId);
                _rsvps[index] = _rsvps[index] with { Response = RsvpResponse.Yes };
            }

            return Task.FromResult<IReadOnlyList<Guid>>(first);
        }
    }

    public Task<IReadOnlyList<Guid>> RemoveMaybesAsync(Guid ownerId, Guid targetId, DateTimeOffset now, CancellationToken cancellationToken)
    {
        lock (_gate)
        {
            var removed = new List<Guid>();
            for (var i = 0; i < _rsvps.Count; i++)
            {
                if (_rsvps[i].OwnerId == ownerId && _rsvps[i].TargetId == targetId
                    && _rsvps[i].Response == RsvpResponse.Maybe)
                {
                    _rsvps[i] = _rsvps[i] with { Response = RsvpResponse.Removed, AnsweredAt = now };
                    removed.Add(_rsvps[i].UserId);
                }
            }

            return Task.FromResult<IReadOnlyList<Guid>>(removed);
        }
    }

    public Task<IReadOnlyDictionary<Guid, TeamRole>> ListRolesAsync(Guid ownerId, Guid teamId, CancellationToken cancellationToken)
    {
        lock (_gate)
        {
            return Task.FromResult<IReadOnlyDictionary<Guid, TeamRole>>(_roles
                .Where(item => item.Key.Owner == ownerId && item.Key.Team == teamId)
                .ToDictionary(item => item.Key.User, item => item.Value));
        }
    }

    public Task<IReadOnlyDictionary<(Guid OwnerId, Guid TeamId), TeamRole>> RolesOfAsync(Guid userId, CancellationToken cancellationToken)
    {
        lock (_gate)
        {
            return Task.FromResult<IReadOnlyDictionary<(Guid OwnerId, Guid TeamId), TeamRole>>(_roles
                .Where(item => item.Key.User == userId)
                .ToDictionary(item => (item.Key.Owner, item.Key.Team), item => item.Value));
        }
    }

    public Task SetRoleAsync(
        Guid ownerId, Guid teamId, Guid userId, TeamRole role, DateTimeOffset now, CancellationToken cancellationToken)
    {
        lock (_gate)
        {
            _roles[(ownerId, teamId, userId)] = role;
        }

        return Task.CompletedTask;
    }

    public Task<int> PurgeAsync(
        Guid ownerId, InvitationTarget target, Guid targetId, DateTimeOffset before, CancellationToken cancellationToken)
    {
        lock (_gate)
        {
            var doomed = _links.Where(link => link.OwnerId == ownerId && link.Target == target
                    && link.TargetId == targetId && link.Uses == 0
                    && (link.RevokedAt is { } revoked && revoked < before || link.ExpiresAt < before))
                .ToList();
            foreach (var link in doomed)
            {
                _links.Remove(link);
            }

            return Task.FromResult(doomed.Count);
        }
    }

    private readonly List<JournalRecord> _journal = [];

    public Task<InvitationRecord?> GetAsync(Guid ownerId, Guid id, CancellationToken cancellationToken)
    {
        lock (_gate)
        {
            return Task.FromResult(_links.FirstOrDefault(link => link.OwnerId == ownerId && link.Id == id));
        }
    }

    /// <summary>Pour simuler un journal qui ne s'écrit pas.</summary>
    public bool FailJournal { get; set; }

    public Task AddJournalAsync(JournalRecord entry, CancellationToken cancellationToken)
    {
        if (FailJournal)
        {
            throw new InvalidOperationException("Journal indisponible.");
        }

        lock (_gate)
        {
            _journal.Add(entry);
            var scope = _journal
                .Where(line => line.OwnerId == entry.OwnerId && line.Target == entry.Target && line.TargetId == entry.TargetId)
                .OrderByDescending(line => line.Entry.At)
                .ThenByDescending(line => line.Entry.Id)
                .ToList();
            foreach (var line in scope.Skip(JournalRules.MaxEntries)
                .Concat(scope.Where(line => line.Entry.At < entry.Entry.At.AddDays(-JournalRules.RetentionDays))))
            {
                _journal.Remove(line);
            }
        }

        return Task.CompletedTask;
    }

    public Task<IReadOnlyList<JournalEntry>> ListJournalAsync(
        Guid ownerId, InvitationTarget target, Guid targetId, CancellationToken cancellationToken)
    {
        lock (_gate)
        {
            return Task.FromResult<IReadOnlyList<JournalEntry>>(_journal
                .Where(line => line.OwnerId == ownerId && line.Target == target && line.TargetId == targetId)
                .Select(line => line.Entry)
                .OrderByDescending(line => line.At)
                .ThenByDescending(line => line.Id)
                .ToList());
        }
    }

    private readonly Dictionary<(Guid Owner, Guid Team), List<RosterRow>> _rosters = [];

    public Task<IReadOnlyList<RosterRow>?> ListRosterAsync(Guid ownerId, Guid teamId, CancellationToken cancellationToken)
    {
        lock (_gate)
        {
            return Task.FromResult<IReadOnlyList<RosterRow>?>(
                _rosters.TryGetValue((ownerId, teamId), out var rows) ? rows.ToList() : null);
        }
    }

    public Task<IReadOnlyList<RosterRow>> SeedRosterAsync(
        Guid ownerId, Guid teamId, IReadOnlyList<RosterRow> rows, CancellationToken cancellationToken)
    {
        lock (_gate)
        {
            if (!_rosters.TryGetValue((ownerId, teamId), out var current))
            {
                current = [.. rows];
                _rosters[(ownerId, teamId)] = current;
            }

            return Task.FromResult<IReadOnlyList<RosterRow>>(current.ToList());
        }
    }

    public Task AddRosterAsync(RosterRow row, CancellationToken cancellationToken)
    {
        lock (_gate)
        {
            _rosters[(row.OwnerId, row.TeamId)].Add(row);
        }

        return Task.CompletedTask;
    }

    public Task<RosterWrite> UpdateRosterAsync(
        Guid ownerId, Guid teamId, Guid id, int expectedVersion, string name, string? positionCode,
        Guid actorId, string? actorName, DateTimeOffset now, CancellationToken cancellationToken)
    {
        lock (_gate)
        {
            var rows = _rosters[(ownerId, teamId)];
            var index = rows.FindIndex(row => row.Id == id);
            if (index < 0)
            {
                return Task.FromResult(new RosterWrite(RosterWriteOutcome.NotFound, null));
            }

            if (rows[index].Version != expectedVersion)
            {
                return Task.FromResult(new RosterWrite(RosterWriteOutcome.Conflict, rows[index]));
            }

            rows[index] = rows[index] with
            {
                Name = name,
                PositionCode = positionCode,
                Version = rows[index].Version + 1,
                UpdatedBy = actorId,
                UpdatedByName = actorName,
                UpdatedAt = now,
            };
            return Task.FromResult(new RosterWrite(RosterWriteOutcome.Done, rows[index]));
        }
    }

    public Task<RosterWrite> DeleteRosterAsync(
        Guid ownerId, Guid teamId, Guid id, int expectedVersion, CancellationToken cancellationToken)
    {
        lock (_gate)
        {
            var rows = _rosters[(ownerId, teamId)];
            var index = rows.FindIndex(row => row.Id == id);
            if (index < 0)
            {
                return Task.FromResult(new RosterWrite(RosterWriteOutcome.NotFound, null));
            }

            if (rows[index].Version != expectedVersion)
            {
                return Task.FromResult(new RosterWrite(RosterWriteOutcome.Conflict, rows[index]));
            }

            rows.RemoveAt(index);
            return Task.FromResult(new RosterWrite(RosterWriteOutcome.Done, null));
        }
    }

    public Task<bool> ReleaseRosterAsync(Guid ownerId, Guid teamId, CancellationToken cancellationToken)
    {
        lock (_gate)
        {
            return Task.FromResult(_rosters.Remove((ownerId, teamId)));
        }
    }

    private readonly Dictionary<(Guid Owner, Guid Team), List<FixtureRow>> _fixtures = [];

    public Task<IReadOnlyList<FixtureRow>?> ListFixturesAsync(Guid ownerId, Guid teamId, CancellationToken cancellationToken)
    {
        lock (_gate)
        {
            return Task.FromResult<IReadOnlyList<FixtureRow>?>(
                _fixtures.TryGetValue((ownerId, teamId), out var rows) ? rows.OrderBy(row => row.StartsAt).ToList() : null);
        }
    }

    public Task<IReadOnlyList<FixtureRow>> SeedFixturesAsync(
        Guid ownerId, Guid teamId, IReadOnlyList<FixtureRow> rows, CancellationToken cancellationToken)
    {
        lock (_gate)
        {
            if (!_fixtures.TryGetValue((ownerId, teamId), out var current))
            {
                current = [.. rows];
                _fixtures[(ownerId, teamId)] = current;
            }

            return Task.FromResult<IReadOnlyList<FixtureRow>>(current.OrderBy(row => row.StartsAt).ToList());
        }
    }

    public Task AddFixtureAsync(FixtureRow row, CancellationToken cancellationToken)
    {
        lock (_gate)
        {
            _fixtures[(row.OwnerId, row.TeamId)].Add(row);
        }

        return Task.CompletedTask;
    }

    public Task<FixtureWrite> UpdateFixtureAsync(
        Guid ownerId, Guid teamId, Guid id, int expectedVersion, DateTimeOffset startsAt, string? location,
        int playersPerSide, string? actorName, Guid actorId, DateTimeOffset now, CancellationToken cancellationToken)
    {
        lock (_gate)
        {
            var rows = _fixtures[(ownerId, teamId)];
            var index = rows.FindIndex(row => row.Id == id);
            if (index < 0)
            {
                return Task.FromResult(new FixtureWrite(RosterWriteOutcome.NotFound, null));
            }

            if (rows[index].Version != expectedVersion)
            {
                return Task.FromResult(new FixtureWrite(RosterWriteOutcome.Conflict, rows[index]));
            }

            rows[index] = rows[index] with
            {
                StartsAt = startsAt,
                Location = location,
                PlayersPerSide = playersPerSide,
                Version = rows[index].Version + 1,
                UpdatedBy = actorId,
                UpdatedByName = actorName,
                UpdatedAt = now,
            };
            return Task.FromResult(new FixtureWrite(RosterWriteOutcome.Done, rows[index]));
        }
    }

    public Task<FixtureWrite> DeleteFixtureAsync(
        Guid ownerId, Guid teamId, Guid id, int expectedVersion, CancellationToken cancellationToken)
    {
        lock (_gate)
        {
            var rows = _fixtures[(ownerId, teamId)];
            var index = rows.FindIndex(row => row.Id == id);
            if (index < 0)
            {
                return Task.FromResult(new FixtureWrite(RosterWriteOutcome.NotFound, null));
            }

            if (rows[index].Version != expectedVersion)
            {
                return Task.FromResult(new FixtureWrite(RosterWriteOutcome.Conflict, rows[index]));
            }

            rows.RemoveAt(index);
            return Task.FromResult(new FixtureWrite(RosterWriteOutcome.Done, null));
        }
    }

    public Task<bool> ReleaseFixturesAsync(Guid ownerId, Guid teamId, CancellationToken cancellationToken)
    {
        lock (_gate)
        {
            return Task.FromResult(_fixtures.Remove((ownerId, teamId)));
        }
    }
}
