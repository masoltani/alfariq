using System.Text.Json;
using AlFariq.Domain;
using AlFariq.Infrastructure;

namespace AlFariq.Api;

/// <summary>La demande est refusée ; le code dit pourquoi, pour que l'appli affiche le bon message.</summary>
public sealed class InvitationRequestException : Exception
{
    public InvitationRequestException(int status, string code, string message)
        : base(message)
    {
        Status = status;
        Code = code;
    }

    /// <summary>Le code HTTP à répondre.</summary>
    public int Status { get; }

    /// <summary>Un mot stable : <c>invalid</c>, <c>not_found</c>, <c>revoked</c>, <c>expired</c>, <c>full</c>...</summary>
    public string Code { get; }
}

/// <summary>Où mener les personnes qui ouvrent un lien (valeurs publiques, remplies au déploiement).</summary>
/// <param name="PublicUrl">L'adresse publique de l'API : c'est elle que porte le lien partagé ; sinon celle de la requête.</param>
/// <param name="AppUrl">L'adresse de l'appli (PWA), vers laquelle la page d'aperçu envoie la personne.</param>
public sealed record InvitationOptions(string? PublicUrl, string? AppUrl)
{
    public static InvitationOptions From(IConfiguration configuration) => new(
        configuration["Invitations:PublicUrl"]?.Trim().TrimEnd('/'),
        configuration["Invitations:AppUrl"]?.Trim().TrimEnd('/'));
}

/// <summary>
/// Les liens d'invitation (US-026). Le serveur ne connaît ni les équipes ni les matchs de l'appareil : il garde ce que
/// l'organisateur lui donne pour l'aperçu, compte les places et se souvient de qui est entré. Le jeton n'est jamais
/// écrit : seule son empreinte l'est.
/// </summary>
public sealed class InvitationService
{
    /// <summary>Liens actifs d'une même équipe ou d'un même match : au-delà, il faut en révoquer.</summary>
    public const int MaxActiveLinks = 20;

    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    private readonly IInvitationStore _store;
    private readonly TimeProvider _clock;
    private readonly INotificationStore? _notifications;

    /// <param name="notifications">Où écrire les notifications (US-031) ; sans lui, rien n'est notifié.</param>
    public InvitationService(IInvitationStore store, TimeProvider clock, INotificationStore? notifications = null)
    {
        _store = store;
        _clock = clock;
        _notifications = notifications;
    }

    /// <exception cref="InvitationRequestException">Demande invalide, ou trop de liens actifs.</exception>
    public async Task<CreatedInvitation> CreateAsync(
        Guid ownerId, CreateInvitationRequest request, string linkBase, CancellationToken cancellationToken)
    {
        // Le corps JSON peut valoir « null » : l'API le reçoit alors tel quel.
        if (request is null)
        {
            throw new InvitationRequestException(400, "invalid", "Demande vide.");
        }

        if (InvitationRules.Validate(request) is { } problem)
        {
            throw new InvitationRequestException(400, "invalid", problem);
        }

        var now = _clock.GetUtcNow();
        var existing = await _store.ListAsync(ownerId, request.Target, request.TargetId, cancellationToken);
        if (existing.Count(link => StatusOf(link, now) == InvitationStatus.Active) >= MaxActiveLinks)
        {
            throw new InvitationRequestException(
                409, "too_many", "Trop de liens actifs : révoque-en avant d'en créer un autre.");
        }

        var token = InvitationRules.NewToken();
        var record = new InvitationRecord(
            Guid.CreateVersion7(),
            ownerId,
            InvitationRules.HashToken(token),
            request.Target,
            request.TargetId,
            request.Title.Trim(),
            request.StartsAt,
            string.IsNullOrWhiteSpace(request.Location) ? null : request.Location.Trim(),
            request.MaxUses,
            0,
            now.AddDays(request.ValidityDays),
            now,
            null,
            request.Role,
            // Le décalage de l'organisateur : l'aperçu montre l'heure telle qu'il l'a saisie, pas l'UTC (US-071).
            request.StartsAt is { } starts ? (int)starts.Offset.TotalMinutes : null);
        await _store.AddAsync(record, cancellationToken);
        return new CreatedInvitation(ToInfo(record, now), $"{linkBase.TrimEnd('/')}/i/{token}");
    }

    public async Task<InvitationList> ListAsync(
        Guid ownerId, InvitationTarget target, Guid targetId, CancellationToken cancellationToken)
    {
        var now = _clock.GetUtcNow();

        // US-071 : les liens expirés ou révoqués depuis plus d'une semaine, que personne n'a utilisés, disparaissent.
        await _store.PurgeAsync(ownerId, target, targetId, now.AddDays(-InvitationRules.PurgeAfterDays), cancellationToken);
        var links = await _store.ListAsync(ownerId, target, targetId, cancellationToken);
        var members = await _store.MembersAsync(ownerId, target, targetId, cancellationToken);
        var snapshot = await _store.GetSnapshotAsync(ownerId, target, targetId, cancellationToken);

        // US-027 : pour un match, l'organisateur voit qui a répondu quoi (les « peut-être » trop tardifs sont retirés
        // à la lecture, sans tâche planifiée).
        IReadOnlyDictionary<Guid, RsvpResponse> answers = new Dictionary<Guid, RsvpResponse>();
        IReadOnlyDictionary<Guid, int> ranks = new Dictionary<Guid, int>();
        IReadOnlyDictionary<Guid, TeamRole> roles = target == InvitationTarget.Team
            ? await _store.ListRolesAsync(ownerId, targetId, cancellationToken)
            : new Dictionary<Guid, TeamRole>();
        if (target == InvitationTarget.Match)
        {
            if (ParseMatch(snapshot) is { } match)
            {
                await RemoveLateMaybesAsync(ownerId, targetId, match, now, cancellationToken);
                await PromoteIfAutoAsync(ownerId, targetId, match, cancellationToken);
            }

            var records = await _store.ListRsvpAsync(ownerId, targetId, cancellationToken);
            answers = records.ToDictionary(record => record.UserId, record => record.Response);
            ranks = RsvpRules.WaitingRanks(records.Select(record => (record.UserId, record.Response, record.AnsweredAt)));
        }

        return new InvitationList(
            links.Select(link => ToInfo(link, now)).ToList(),
            members.Select(member => new InvitationMember(
                    member.InvitationId,
                    member.DisplayName,
                    member.JoinedAt,
                    answers.TryGetValue(member.UserId, out var response) ? response : null,
                    ranks.TryGetValue(member.UserId, out var rank) ? rank : null,
                    member.UserId,
                    target == InvitationTarget.Team ? roles.GetValueOrDefault(member.UserId, TeamRole.Player) : null))
                .ToList(),
            snapshot?.PublishedAt);
    }

    /// <summary>
    /// Publie l'instantané d'une équipe pour ses membres (US-067), ou le remplace. Le serveur ne connaît pas l'équipe :
    /// il vérifie la forme de ce que l'organisateur envoie et le garde sous son identifiant, rien d'autre.
    /// </summary>
    /// <exception cref="InvitationRequestException">Instantané invalide ou trop gros.</exception>
    public async Task<SnapshotPublished> PublishTeamAsync(
        Guid ownerId, Guid teamId, TeamSnapshot snapshot, CancellationToken cancellationToken)
    {
        if (SharedTeamRules.Validate(snapshot) is { } problem)
        {
            throw new InvitationRequestException(400, "invalid", problem);
        }

        var content = JsonSerializer.Serialize(SharedTeamRules.Clean(snapshot), Json);
        if (content.Length > SharedTeamRules.MaxJsonLength)
        {
            throw new InvitationRequestException(400, "invalid", "Instantané trop gros.");
        }

        var now = _clock.GetUtcNow();
        await _store.SaveSnapshotAsync(
            new SnapshotRecord(ownerId, InvitationTarget.Team, teamId, content, now), cancellationToken);
        return new SnapshotPublished(now);
    }

    /// <summary>Arrête de partager l'équipe : les membres ne la voient plus. Faux si elle n'était pas publiée.</summary>
    public Task<bool> StopSharingTeamAsync(Guid ownerId, Guid teamId, CancellationToken cancellationToken) =>
        _store.DeleteSnapshotAsync(ownerId, InvitationTarget.Team, teamId, cancellationToken);

    /// <summary>L'équipe telle que l'organisateur l'a publiée, pour quelqu'un qui est entré par ce lien.</summary>
    /// <exception cref="InvitationRequestException">
    /// <c>not_found</c> si la personne n'est pas membre ou si le lien n'est pas celui d'une équipe ;
    /// <c>not_published</c> si l'organisateur n'a rien publié.
    /// </exception>
    public async Task<SharedTeam> SharedTeamAsync(
        Guid userId, Guid invitationId, CancellationToken cancellationToken)
    {
        var view = await _store.MemberViewAsync(userId, invitationId, cancellationToken);
        if (view is null || view.Invitation.Target != InvitationTarget.Team)
        {
            throw new InvitationRequestException(404, "not_found", "Cette adhésion n'existe pas.");
        }

        if (view.Snapshot is null)
        {
            throw new InvitationRequestException(
                404, "not_published", "L'organisateur n'a pas encore publié l'équipe.");
        }

        TeamSnapshot? team;
        try
        {
            team = JsonSerializer.Deserialize<TeamSnapshot>(view.Snapshot.Content, Json);
        }
        catch (JsonException)
        {
            team = null;
        }

        if (team is null || SharedTeamRules.Validate(team) is not null)
        {
            throw new InvitationRequestException(
                404, "not_published", "L'organisateur n'a pas encore publié l'équipe.");
        }

        var myRole = (await _store.ListRolesAsync(view.Invitation.OwnerId, view.Invitation.TargetId, cancellationToken))
            .GetValueOrDefault(userId, TeamRole.Player);
        return new SharedTeam(invitationId, team, view.Snapshot.PublishedAt, myRole);
    }

    /// <summary>Publie la copie d'un match pour ses invités (US-068), ou la remplace.</summary>
    /// <exception cref="InvitationRequestException">Copie invalide ou trop grosse.</exception>
    public async Task<SnapshotPublished> PublishMatchAsync(
        Guid ownerId, Guid matchId, MatchSnapshot snapshot, CancellationToken cancellationToken)
    {
        if (SharedMatchRules.Validate(snapshot) is { } problem)
        {
            throw new InvitationRequestException(400, "invalid", problem);
        }

        var content = JsonSerializer.Serialize(SharedMatchRules.Clean(snapshot), Json);
        if (content.Length > SharedTeamRules.MaxJsonLength)
        {
            throw new InvitationRequestException(400, "invalid", "Copie trop grosse.");
        }

        var now = _clock.GetUtcNow();
        var previous = ParseMatch(await _store.GetSnapshotAsync(ownerId, InvitationTarget.Match, matchId, cancellationToken));
        await _store.SaveSnapshotAsync(
            new SnapshotRecord(ownerId, InvitationTarget.Match, matchId, content, now), cancellationToken);

        // US-031 : ceux qui ont rejoint le match sont prévenus quand il est annulé, ou quand sa date ou son lieu change.
        if (previous is not null)
        {
            var type = NotificationOfChange(previous, snapshot);
            if (type is { } change)
            {
                var members = await _store.MembersAsync(ownerId, InvitationTarget.Match, matchId, cancellationToken);
                await NotifyMembersAsync(
                    ownerId, matchId, members.Select(member => member.UserId).Distinct().ToList(), change, cancellationToken);
            }
        }

        return new SnapshotPublished(now);
    }

    /// <summary>Arrête de partager le match. Faux s'il n'était pas publié.</summary>
    public Task<bool> StopSharingMatchAsync(Guid ownerId, Guid matchId, CancellationToken cancellationToken) =>
        _store.DeleteSnapshotAsync(ownerId, InvitationTarget.Match, matchId, cancellationToken);

    /// <summary>Le match tel que l'organisateur l'a publié, pour quelqu'un qui est entré par ce lien.</summary>
    /// <exception cref="InvitationRequestException"><c>not_found</c> ou <c>not_published</c>, comme pour l'équipe.</exception>
    public async Task<SharedMatchView> SharedMatchAsync(
        Guid userId, Guid invitationId, CancellationToken cancellationToken)
    {
        var view = await _store.MemberViewAsync(userId, invitationId, cancellationToken);
        if (view is null || view.Invitation.Target != InvitationTarget.Match)
        {
            throw new InvitationRequestException(404, "not_found", "Cette adhésion n'existe pas.");
        }

        var match = ParseMatch(view.Snapshot);
        if (match is null)
        {
            throw new InvitationRequestException(
                404, "not_published", "L'organisateur n'a pas encore publié le match.");
        }

        var rsvp = await BuildRsvpAsync(
            view.Invitation.OwnerId, view.Invitation.TargetId, userId, match, _clock.GetUtcNow(), cancellationToken);
        return new SharedMatchView(invitationId, match, view.Snapshot!.PublishedAt, rsvp);
    }

    /// <summary>
    /// Enregistre la réponse d'un invité à un match (US-027). On peut répondre une fois, confirmer un « peut-être » ou
    /// se retirer ; un refus ou un retrait est définitif.
    /// </summary>
    /// <exception cref="InvitationRequestException">
    /// <c>not_found</c>, <c>not_published</c>, <c>closed</c> (match terminé, annulé ou commencé) ou <c>locked</c>
    /// (changement non permis).
    /// </exception>
    public async Task<MatchRsvp> RespondAsync(
        Guid userId, Guid invitationId, RespondRequest request, CancellationToken cancellationToken)
    {
        if (request is null || !Enum.IsDefined(request.Answer))
        {
            throw new InvitationRequestException(400, "invalid", "Réponse inconnue.");
        }

        var view = await _store.MemberViewAsync(userId, invitationId, cancellationToken);
        if (view is null || view.Invitation.Target != InvitationTarget.Match)
        {
            throw new InvitationRequestException(404, "not_found", "Cette adhésion n'existe pas.");
        }

        var match = ParseMatch(view.Snapshot)
            ?? throw new InvitationRequestException(
                404, "not_published", "L'organisateur n'a pas encore publié le match.");
        var ownerId = view.Invitation.OwnerId;
        var targetId = view.Invitation.TargetId;
        var now = _clock.GetUtcNow();
        if (match.Status != MatchStatus.Planned || match.StartsAt <= now)
        {
            throw new InvitationRequestException(409, "closed", "Ce match n'accepte plus de réponses.");
        }

        await RemoveLateMaybesAsync(ownerId, targetId, match, now, cancellationToken);
        var deadline = RsvpRules.MaybeDeadline(match);
        if (request.Answer == RsvpAnswer.Maybe && match.MaybeAction == MaybeAction.Remove && deadline <= now)
        {
            throw new InvitationRequestException(
                409, "closed", "Le délai pour un « peut-être » est passé : réponds par oui ou par non.");
        }

        var current = await _store.GetRsvpAsync(ownerId, targetId, userId, cancellationToken);
        if (RsvpRules.Next(current?.Response, request.Answer) is not { } next)
        {
            throw new InvitationRequestException(
                409, "locked", "Ta réponse est définitive : il faut une nouvelle invitation de l'organisateur.");
        }

        // L'écriture vérifie elle-même la réponse d'avant : deux appuis en même temps ne se croisent pas.
        var excluded = match.LinkedAccounts ?? [];
        await PromoteIfAutoAsync(ownerId, targetId, match, cancellationToken);
        var saved = await _store.SaveRsvpAsync(
            new RsvpRecord(ownerId, targetId, userId, next, now),
            RsvpRules.Sources(next),
            excluded.Contains(userId) ? null : RsvpRules.Capacity(match),
            excluded,
            cancellationToken);
        if (saved is null)
        {
            throw new InvitationRequestException(
                409, "locked", "Ta réponse a changé entre-temps : recharge la page.");
        }

        // US-031 : l'organisateur est prévenu de chaque réponse, avec ce qui a été gardé (« en attente » compris).
        var actor = (await _store.MembersAsync(ownerId, InvitationTarget.Match, targetId, cancellationToken))
            .FirstOrDefault(member => member.UserId == userId)?.DisplayName;
        await NotifyOrganizerAsync(
            ownerId, InvitationTarget.Match, targetId, view.Invitation.Title, NotificationType.RsvpAnswered, actor, saved,
            cancellationToken);

        return await BuildRsvpAsync(ownerId, targetId, userId, match, now, cancellationToken);
    }

    /// <summary>
    /// L'organisateur fait passer en « Je viens » le premier de la liste d'attente, s'il reste une place (US-029).
    /// Utile quand il a choisi de décider lui-même. Rend le nombre de personnes promues (0 ou 1).
    /// </summary>
    /// <exception cref="InvitationRequestException"><c>not_published</c> : le match n'a pas été publié.</exception>
    public async Task<int> PromoteNextAsync(Guid ownerId, Guid matchId, CancellationToken cancellationToken)
    {
        var snapshot = await _store.GetSnapshotAsync(ownerId, InvitationTarget.Match, matchId, cancellationToken);
        var match = ParseMatch(snapshot)
            ?? throw new InvitationRequestException(
                404, "not_published", "Le match n'est pas publié : publie-le d'abord pour ses invités.");
        var promoted = await _store.PromoteWaitingAsync(
            ownerId, matchId, RsvpRules.Capacity(match), 1, match.LinkedAccounts ?? [], cancellationToken);
        await NotifyMembersAsync(ownerId, matchId, promoted, NotificationType.Promoted, cancellationToken);
        return promoted.Count;
    }

    // Avec la promotion automatique, une place libre (retrait, ou places agrandies par l'organisateur) va au premier de
    // la liste dès qu'on regarde le match : pas de tâche planifiée, le serveur gratuit s'endort.
    private async Task PromoteIfAutoAsync(
        Guid ownerId, Guid targetId, MatchSnapshot match, CancellationToken cancellationToken)
    {
        if (match.AutoPromote)
        {
            var promoted = await _store.PromoteWaitingAsync(
                ownerId, targetId, RsvpRules.Capacity(match), null, match.LinkedAccounts ?? [], cancellationToken);
            await NotifyMembersAsync(ownerId, targetId, promoted, NotificationType.Promoted, cancellationToken);
        }
    }

    private static MatchSnapshot? ParseMatch(SnapshotRecord? snapshot)
    {
        if (snapshot is null)
        {
            return null;
        }

        try
        {
            var match = JsonSerializer.Deserialize<MatchSnapshot>(snapshot.Content, Json);
            return match is not null && SharedMatchRules.Validate(match) is null ? match : null;
        }
        catch (JsonException)
        {
            return null;
        }
    }

    // Un match annulé l'emporte sur un changement de date ou de lieu : une seule notification, la plus utile.
    private static NotificationType? NotificationOfChange(MatchSnapshot before, MatchSnapshot after)
    {
        if (after.Status == MatchStatus.Cancelled && before.Status != MatchStatus.Cancelled)
        {
            return NotificationType.MatchCancelled;
        }

        var place = (before.Location ?? "").Trim() != (after.Location ?? "").Trim();
        return after.Status != MatchStatus.Cancelled && (before.StartsAt != after.StartsAt || place)
            ? NotificationType.MatchChanged
            : null;
    }

    /// <summary>
    /// Écrit la même notification pour chacune de ces personnes, vers la page du match qu'elles ont rejointe. Le titre
    /// est celui du lien le plus récent : le serveur ne connaît pas le match.
    /// </summary>
    private async Task NotifyMembersAsync(
        Guid ownerId,
        Guid matchId,
        IReadOnlyCollection<Guid> users,
        NotificationType type,
        CancellationToken cancellationToken)
    {
        if (_notifications is null || users.Count == 0)
        {
            return;
        }

        var members = await _store.MembersAsync(ownerId, InvitationTarget.Match, matchId, cancellationToken);
        var title = (await _store.ListAsync(ownerId, InvitationTarget.Match, matchId, cancellationToken))
            .OrderByDescending(link => link.CreatedAt)
            .Select(link => link.Title)
            .FirstOrDefault() ?? "";
        var now = _clock.GetUtcNow();
        var records = users
            .Select(user => (User: user, Member: members.Where(member => member.UserId == user)
                .OrderByDescending(member => member.JoinedAt)
                .FirstOrDefault()))
            .Where(item => item.Member is not null)
            .Select(item => new NotificationRecord(
                Guid.CreateVersion7(),
                item.User,
                type,
                InvitationTarget.Match,
                matchId,
                item.Member!.InvitationId,
                title,
                null,
                null,
                now,
                null))
            .ToList();
        if (records.Count > 0)
        {
            await _notifications.AddAsync(records, cancellationToken);
        }
    }

    // Prévient l'organisateur : quelqu'un est entré, ou a répondu.
    private async Task NotifyOrganizerAsync(
        Guid ownerId,
        InvitationTarget target,
        Guid targetId,
        string title,
        NotificationType type,
        string? actor,
        RsvpResponse? response,
        CancellationToken cancellationToken)
    {
        if (_notifications is null)
        {
            return;
        }

        await _notifications.AddAsync(
            [new NotificationRecord(
                Guid.CreateVersion7(), ownerId, type, target, targetId, null, title, actor, response, _clock.GetUtcNow(), null)],
            cancellationToken);
    }

    // Le retrait des « peut-être » trop tardifs se fait à la lecture : le serveur gratuit s'endort, il n'y a pas de
    // tâche planifiée.
    private async Task RemoveLateMaybesAsync(
        Guid ownerId, Guid targetId, MatchSnapshot match, DateTimeOffset now, CancellationToken cancellationToken)
    {
        if (match.MaybeAction == MaybeAction.Remove && RsvpRules.MaybeDeadline(match) <= now)
        {
            var removed = await _store.RemoveMaybesAsync(ownerId, targetId, now, cancellationToken);
            await NotifyMembersAsync(ownerId, targetId, removed, NotificationType.MaybeRemoved, cancellationToken);
        }
    }

    private async Task<MatchRsvp> BuildRsvpAsync(
        Guid ownerId, Guid targetId, Guid userId, MatchSnapshot match, DateTimeOffset now, CancellationToken cancellationToken)
    {
        await RemoveLateMaybesAsync(ownerId, targetId, match, now, cancellationToken);
        await PromoteIfAutoAsync(ownerId, targetId, match, cancellationToken);
        var records = await _store.ListRsvpAsync(ownerId, targetId, cancellationToken);
        var ranks = RsvpRules.WaitingRanks(records.Select(record => (record.UserId, record.Response, record.AnsweredAt)));
        var linked = match.LinkedAccounts ?? [];

        IReadOnlyList<RsvpEntry>? answers = null;
        if (match.ShowAnswers)
        {
            var names = (await _store.MembersAsync(ownerId, InvitationTarget.Match, targetId, cancellationToken))
                .GroupBy(member => member.UserId)
                .ToDictionary(group => group.Key, group => group.First().DisplayName);
            answers = records
                .Where(record => names.ContainsKey(record.UserId))
                .Select(record => new RsvpEntry(
                    names[record.UserId], record.Response, ranks.TryGetValue(record.UserId, out var entryRank) ? entryRank : null))
                .OrderBy(entry => entry.Name, StringComparer.CurrentCultureIgnoreCase)
                .ToList();
        }

        return new MatchRsvp(
            records.FirstOrDefault(record => record.UserId == userId)?.Response,
            records.Count(record => record.Response == RsvpResponse.Yes && !linked.Contains(record.UserId)),
            records.Count(record => record.Response == RsvpResponse.Maybe),
            records.Count(record => record.Response == RsvpResponse.No),
            RsvpRules.MaybeDeadline(match),
            answers,
            ranks.Count,
            ranks.TryGetValue(userId, out var mine) ? mine : null);
    }

    /// <summary>Le membre se retire ; sa place est rendue au lien. Faux s'il n'était pas membre.</summary>
    public Task<bool> LeaveAsync(Guid userId, Guid invitationId, CancellationToken cancellationToken) =>
        _store.LeaveAsync(userId, invitationId, cancellationToken);

    /// <summary>Révoque le lien ; faux s'il n'existe pas ou n'est pas à cette personne.</summary>
    public Task<bool> RevokeAsync(Guid ownerId, Guid id, CancellationToken cancellationToken) =>
        _store.RevokeAsync(ownerId, id, _clock.GetUtcNow(), cancellationToken);

    /// <summary>Ce que montre le lien ; null si le jeton est inconnu (ou n'a pas la forme d'un jeton).</summary>
    public async Task<InvitationPreview?> PreviewAsync(string? token, CancellationToken cancellationToken)
    {
        if (!InvitationRules.LooksLikeToken(token))
        {
            return null;
        }

        var record = await _store.FindByHashAsync(InvitationRules.HashToken(token!), cancellationToken);
        if (record is null)
        {
            return null;
        }

        var now = _clock.GetUtcNow();
        return new InvitationPreview(
            record.Target,
            record.Title,
            record.LocalStartsAt,
            record.Location,
            Math.Max(0, record.MaxUses - record.Uses),
            record.ExpiresAt,
            StatusOf(record, now));
    }

    /// <exception cref="InvitationRequestException">Lien inconnu, révoqué, expiré, complet, ou le sien.</exception>
    public async Task<AcceptedInvitation> AcceptAsync(
        Guid userId, AcceptInvitationRequest request, CancellationToken cancellationToken)
    {
        if (request is null || !InvitationRules.LooksLikeToken(request.Token))
        {
            throw new InvitationRequestException(404, "not_found", "Ce lien n'existe pas.");
        }

        var result = await _store.AcceptAsync(
            InvitationRules.HashToken(request.Token),
            userId,
            InvitationRules.CleanDisplayName(request.DisplayName),
            _clock.GetUtcNow(),
            cancellationToken);

        switch (result.Outcome)
        {
            case AcceptOutcome.Joined or AcceptOutcome.AlreadyMember:
                var invitation = result.Invitation!;
                if (result.Outcome == AcceptOutcome.Joined)
                {
                    await NotifyOrganizerAsync(
                        invitation.OwnerId,
                        invitation.Target,
                        invitation.TargetId,
                        invitation.Title,
                        NotificationType.MemberJoined,
                        InvitationRules.CleanDisplayName(request.DisplayName),
                        null,
                        cancellationToken);
                }

                var acceptedRole = invitation.Target == InvitationTarget.Team
                    ? (await _store.ListRolesAsync(invitation.OwnerId, invitation.TargetId, cancellationToken))
                        .GetValueOrDefault(userId, TeamRole.Player)
                    : (TeamRole?)null;
                if (result.Outcome == AcceptOutcome.Joined && acceptedRole is { } current && invitation.Role > current)
                {
                    // US-071 : le lien donne un rôle ; il ne fait jamais descendre quelqu'un qui en a déjà un plus haut.
                    await _store.SetRoleAsync(
                        invitation.OwnerId, invitation.TargetId, userId, invitation.Role, _clock.GetUtcNow(), cancellationToken);
                    acceptedRole = invitation.Role;
                }

                var joined = new JoinedInvitation(
                    invitation.Id,
                    invitation.Target,
                    invitation.TargetId,
                    invitation.Title,
                    invitation.LocalStartsAt,
                    invitation.Location,
                    acceptedRole,
                    result.JoinedAt!.Value);
                return new AcceptedInvitation(joined, result.Outcome == AcceptOutcome.AlreadyMember);
            case AcceptOutcome.Revoked:
                throw new InvitationRequestException(410, "revoked", "L'organisateur a révoqué ce lien.");
            case AcceptOutcome.Expired:
                throw new InvitationRequestException(410, "expired", "Ce lien a expiré.");
            case AcceptOutcome.Full:
                throw new InvitationRequestException(409, "full", "Toutes les places sont prises.");
            case AcceptOutcome.Own:
                throw new InvitationRequestException(409, "own", "C'est ton propre lien d'invitation.");
            default:
                throw new InvitationRequestException(404, "not_found", "Ce lien n'existe pas.");
        }
    }

    public async Task<JoinedList> JoinedAsync(Guid userId, CancellationToken cancellationToken)
    {
        var roles = await _store.RolesOfAsync(userId, cancellationToken);
        return new((await _store.JoinedAsync(userId, cancellationToken))
            .GroupBy(item => (item.Invitation.OwnerId, item.Invitation.Target, item.Invitation.TargetId))
            .Select(group => group.MaxBy(item => item.JoinedAt))
            .Select(item => new JoinedInvitation(
                item.Invitation.Id,
                item.Invitation.Target,
                item.Invitation.TargetId,
                item.Invitation.Title,
                item.Invitation.LocalStartsAt,
                item.Invitation.Location,
                item.Invitation.Target == InvitationTarget.Team
                    ? roles.GetValueOrDefault((item.Invitation.OwnerId, item.Invitation.TargetId), TeamRole.Player)
                    : null,
                item.JoinedAt))
            .ToList());
    }

    /// <summary>
    /// Le propriétaire de l'équipe donne un rôle à l'un de ses membres (US-069). Le rôle de président ne s'attribue
    /// pas : il se transmet, depuis l'appareil. Le propriétaire n'est pas un membre : il est toujours le président.
    /// </summary>
    /// <exception cref="InvitationRequestException">
    /// <c>invalid</c> : rôle inconnu ou non attribuable ; <c>not_found</c> : cette personne n'est pas entrée dans l'équipe.
    /// </exception>
    public async Task<TeamRole> SetMemberRoleAsync(
        Guid ownerId, Guid teamId, Guid memberId, SetRoleRequest request, CancellationToken cancellationToken)
    {
        if (request is null || !Enum.IsDefined(request.Role) || !ServerTeamRules.IsAssignable(request.Role))
        {
            throw new InvitationRequestException(
                400, "invalid", "Ce rôle ne s'attribue pas : le président se transmet depuis l'appareil de l'équipe.");
        }

        var members = await _store.MembersAsync(ownerId, InvitationTarget.Team, teamId, cancellationToken);
        if (members.All(member => member.UserId != memberId))
        {
            throw new InvitationRequestException(404, "not_found", "Cette personne n'est pas dans l'équipe.");
        }

        await _store.SetRoleAsync(ownerId, teamId, memberId, request.Role, _clock.GetUtcNow(), cancellationToken);
        return request.Role;
    }

    /// <summary>
    /// Un membre qui a le droit d'inviter (président, entraîneur ou organisateur, comme dans l'US-025) crée un lien
    /// pour l'équipe qu'il a rejointe. Le lien est au nom du propriétaire, qui le voit et peut le révoquer. Le rôle est
    /// celui que le serveur garde, jamais celui que la demande ou l'instantané annonce.
    /// </summary>
    /// <exception cref="InvitationRequestException">
    /// <c>not_found</c> : pas membre, ou pas une équipe ; <c>forbidden</c> : le rôle n'autorise pas d'inviter ;
    /// <c>invalid</c> ou <c>too_many</c> comme pour la création par le propriétaire.
    /// </exception>
    public async Task<CreatedInvitation> CreateMemberLinkAsync(
        Guid userId, Guid invitationId, CreateMemberLinkRequest request, string linkBase, CancellationToken cancellationToken)
    {
        if (request is null)
        {
            throw new InvitationRequestException(400, "invalid", "Demande vide.");
        }

        var view = await _store.MemberViewAsync(userId, invitationId, cancellationToken);
        if (view is null || view.Invitation.Target != InvitationTarget.Team)
        {
            throw new InvitationRequestException(404, "not_found", "Cette adhésion n'existe pas.");
        }

        var owner = view.Invitation.OwnerId;
        var role = (await _store.ListRolesAsync(owner, view.Invitation.TargetId, cancellationToken))
            .GetValueOrDefault(userId, TeamRole.Player);
        if (!ServerTeamRules.AccessOf(role).CanInvite)
        {
            throw new InvitationRequestException(
                403, "forbidden", "Ton rôle dans l'équipe ne permet pas d'inviter.");
        }

        return await CreateAsync(
            owner,
            new CreateInvitationRequest(
                InvitationTarget.Team,
                view.Invitation.TargetId,
                view.Invitation.Title,
                null,
                null,
                request.MaxUses,
                request.ValidityDays),
            linkBase,
            cancellationToken);
    }

    private static InvitationStatus StatusOf(InvitationRecord record, DateTimeOffset now) =>
        InvitationRules.StatusOf(now, record.ExpiresAt, record.RevokedAt, record.Uses, record.MaxUses);

    private static InvitationInfo ToInfo(InvitationRecord record, DateTimeOffset now) => new(
        record.Id,
        record.Target,
        record.TargetId,
        record.Title,
        record.LocalStartsAt,
        record.Location,
        record.MaxUses,
        record.Uses,
        record.ExpiresAt,
        record.CreatedAt,
        StatusOf(record, now),
        record.Role);
}
