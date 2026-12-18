using AlFariq.Domain;

namespace AlFariq.Application;

/// <summary>
/// La fusion des profils (US-024). Un appareil qui avait son profil avant le compte en apporte un second.
/// </summary>
/// <remarks>
/// Le profil et la fiche gardés sont les plus anciens : tous les appareils font donc le même choix. Pour chaque
/// information, la modification la plus récente l'emporte et une valeur vide ne remplace rien ; la visibilité la plus
/// restrictive est gardée. L'ordre des écritures permet de relancer après une interruption : les doublons ne sont
/// supprimés qu'une fois leur contenu reporté.
/// </remarks>
public sealed class ProfileMerger : IProfileMerger
{
    private readonly IRepository<Profile> _profiles;
    private readonly IRepository<Player> _players;
    private readonly IRepository<MatchParticipant> _participants;
    private readonly IRepository<MatchEvent> _events;
    private readonly IRepository<TeamMember>? _teamMembers;

    public ProfileMerger(
        IRepository<Profile> profiles,
        IRepository<Player> players,
        IRepository<MatchParticipant> participants,
        IRepository<MatchEvent> events,
        IRepository<TeamMember>? teamMembers = null)
    {
        _teamMembers = teamMembers;
        _profiles = profiles;
        _players = players;
        _participants = participants;
        _events = events;
    }

    public async Task<bool> MergeAsync(CancellationToken cancellationToken = default)
    {
        // Du plus ancien au plus récent (ordre du dépôt) : le premier est le profil gardé.
        var profiles = await _profiles.ListAsync(cancellationToken: cancellationToken);
        if (profiles.Count < 2)
        {
            return false;
        }

        var kept = profiles[0];
        var newestFirst = profiles.OrderByDescending(p => p.UpdatedAt).ThenBy(p => p.Id).ToList();

        kept.Nickname = newestFirst[0].Nickname;
        kept.SportCode = newestFirst[0].SportCode;
        kept.PreferredPositionCode = newestFirst
            .Where(p => p.SportCode == kept.SportCode)
            .Select(p => p.PreferredPositionCode)
            .FirstOrDefault(code => code is not null);
        kept.Bio = newestFirst.Select(p => p.Bio).FirstOrDefault(bio => !string.IsNullOrEmpty(bio));
        kept.OtherSportCodes = newestFirst
            .SelectMany(p => p.OtherSportCodes.Prepend(p.SportCode))
            .Where(code => code != kept.SportCode)
            .Distinct()
            .ToList();
        kept.Visibility = profiles.Min(p => p.Visibility);

        await MergePlayersAsync(kept, profiles, cancellationToken);

        await _profiles.UpdateAsync(kept, cancellationToken);
        foreach (var duplicate in profiles.Skip(1))
        {
            await _profiles.DeleteAsync(duplicate.Id, cancellationToken);
        }

        return true;
    }

    private async Task MergePlayersAsync(
        Profile kept, IReadOnlyList<Profile> profiles, CancellationToken cancellationToken)
    {
        var profileIds = profiles.Select(p => p.Id).ToHashSet();
        var own = (await _players.ListAsync(cancellationToken: cancellationToken))
            .Where(p => p.ProfileId is { } id && profileIds.Contains(id))
            .ToList();
        if (own.Count == 0)
        {
            return;
        }

        var me = own.FirstOrDefault(p => p.ProfileId == kept.Id) ?? own[0];
        var newestFirst = own.OrderByDescending(p => p.UpdatedAt).ThenBy(p => p.Id).ToList();
        var positions = newestFirst
            .SelectMany(p => p.GetRatedPositions())
            .DistinctBy(position => position.Code)
            .Take(Player.MaxPositions)
            .ToList();

        me.ProfileId = kept.Id;
        me.Name = kept.Nickname;
        me.Level = newestFirst.Select(p => p.Level).FirstOrDefault(level => level is not null);
        me.IsArchived = false;
        me.SetPositions(positions);
        me.MakeMainPosition(kept.PreferredPositionCode);
        await _players.UpdateAsync(me, cancellationToken);

        var duplicates = own.Where(p => p.Id != me.Id).Select(p => p.Id).ToHashSet();
        await MoveParticipantsAsync(me.Id, duplicates, cancellationToken);
        await MoveEventsAsync(me.Id, duplicates, cancellationToken);
        await MoveTeamMembersAsync(me.Id, duplicates, cancellationToken);
        foreach (var id in duplicates)
        {
            await _players.DeleteAsync(id, cancellationToken);
        }
    }

    // Les inscriptions aux matchs passent à la fiche gardée, sans l'inscrire deux fois au même match.
    private async Task MoveParticipantsAsync(Guid me, HashSet<Guid> duplicates, CancellationToken cancellationToken)
    {
        var all = await _participants.ListAsync(cancellationToken: cancellationToken);
        var mine = all.Where(p => p.PlayerId == me).GroupBy(p => p.MatchId).ToDictionary(g => g.Key, g => g.First());

        foreach (var participant in all.Where(p => duplicates.Contains(p.PlayerId)))
        {
            if (!mine.TryGetValue(participant.MatchId, out var existing))
            {
                participant.PlayerId = me;
                await _participants.UpdateAsync(participant, cancellationToken);
                mine[participant.MatchId] = participant;
                continue;
            }

            if (existing.Side is null && participant.Side is not null)
            {
                existing.Side = participant.Side;
                existing.Slot = participant.Slot;
                existing.PositionCode = participant.PositionCode;
                await _participants.UpdateAsync(existing, cancellationToken);
            }

            await _participants.DeleteAsync(participant.Id, cancellationToken);
        }
    }

    // Mes équipes (US-034) : l'effectif suit la fiche gardée, sans m'y inscrire deux fois.
    private async Task MoveTeamMembersAsync(Guid me, HashSet<Guid> duplicates, CancellationToken cancellationToken)
    {
        if (_teamMembers is null)
        {
            return;
        }

        var all = await _teamMembers.ListAsync(cancellationToken: cancellationToken);
        var mine = all.Where(member => member.PlayerId == me)
            .GroupBy(member => member.TeamId)
            .ToDictionary(group => group.Key, group => group.First());
        foreach (var member in all.Where(member => duplicates.Contains(member.PlayerId)))
        {
            if (!mine.TryGetValue(member.TeamId, out var existing))
            {
                member.PlayerId = me;
                await _teamMembers.UpdateAsync(member, cancellationToken);
                mine[member.TeamId] = member;
                continue;
            }

            // Les deux fiches étaient dans l'équipe : la personne garde le rôle le plus élevé (US-025).
            if (member.Role > existing.Role)
            {
                existing.Role = member.Role;
                await _teamMembers.UpdateAsync(existing, cancellationToken);
            }

            await _teamMembers.DeleteAsync(member.Id, cancellationToken);
        }
    }

    private async Task MoveEventsAsync(Guid me, HashSet<Guid> duplicates, CancellationToken cancellationToken)
    {
        foreach (var item in await _events.ListAsync(cancellationToken: cancellationToken))
        {
            var player = duplicates.Contains(item.PlayerId) ? me : item.PlayerId;
            var replacement = item.ReplacementPlayerId is { } id && duplicates.Contains(id)
                ? me
                : item.ReplacementPlayerId;
            if (player == item.PlayerId && replacement == item.ReplacementPlayerId)
            {
                continue;
            }

            if (player == replacement)
            {
                // Un remplacement de soi par soi-même n'a plus de sens.
                await _events.DeleteAsync(item.Id, cancellationToken);
                continue;
            }

            item.PlayerId = player;
            item.ReplacementPlayerId = replacement;
            await _events.UpdateAsync(item, cancellationToken);
        }
    }
}
