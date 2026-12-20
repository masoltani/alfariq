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

    public InvitationService(IInvitationStore store, TimeProvider clock)
    {
        _store = store;
        _clock = clock;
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
            null);
        await _store.AddAsync(record, cancellationToken);
        return new CreatedInvitation(ToInfo(record, now), $"{linkBase.TrimEnd('/')}/i/{token}");
    }

    public async Task<InvitationList> ListAsync(
        Guid ownerId, InvitationTarget target, Guid targetId, CancellationToken cancellationToken)
    {
        var now = _clock.GetUtcNow();
        var links = await _store.ListAsync(ownerId, target, targetId, cancellationToken);
        var members = await _store.MembersAsync(ownerId, target, targetId, cancellationToken);
        return new InvitationList(
            links.Select(link => ToInfo(link, now)).ToList(),
            members.Select(member => new InvitationMember(member.InvitationId, member.DisplayName, member.JoinedAt))
                .ToList(),
            await _store.SnapshotDateAsync(ownerId, target, targetId, cancellationToken));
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

        return new SharedTeam(invitationId, team, view.Snapshot.PublishedAt);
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
        await _store.SaveSnapshotAsync(
            new SnapshotRecord(ownerId, InvitationTarget.Match, matchId, content, now), cancellationToken);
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

        MatchSnapshot? match = null;
        if (view.Snapshot is not null)
        {
            try
            {
                match = JsonSerializer.Deserialize<MatchSnapshot>(view.Snapshot.Content, Json);
            }
            catch (JsonException)
            {
                match = null;
            }
        }

        if (match is null || SharedMatchRules.Validate(match) is not null)
        {
            throw new InvitationRequestException(
                404, "not_published", "L'organisateur n'a pas encore publié le match.");
        }

        return new SharedMatchView(invitationId, match, view.Snapshot!.PublishedAt);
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
            record.StartsAt,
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
                var joined = new JoinedInvitation(
                    invitation.Id,
                    invitation.Target,
                    invitation.TargetId,
                    invitation.Title,
                    invitation.StartsAt,
                    invitation.Location,
                    invitation.Target == InvitationTarget.Team ? TeamRole.Player : null,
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

    public async Task<JoinedList> JoinedAsync(Guid userId, CancellationToken cancellationToken) =>
        new((await _store.JoinedAsync(userId, cancellationToken))
            .Select(item => new JoinedInvitation(
                item.Invitation.Id,
                item.Invitation.Target,
                item.Invitation.TargetId,
                item.Invitation.Title,
                item.Invitation.StartsAt,
                item.Invitation.Location,
                item.Invitation.Target == InvitationTarget.Team ? TeamRole.Player : null,
                item.JoinedAt))
            .ToList());

    private static InvitationStatus StatusOf(InvitationRecord record, DateTimeOffset now) =>
        InvitationRules.StatusOf(now, record.ExpiresAt, record.RevokedAt, record.Uses, record.MaxUses);

    private static InvitationInfo ToInfo(InvitationRecord record, DateTimeOffset now) => new(
        record.Id,
        record.Target,
        record.TargetId,
        record.Title,
        record.StartsAt,
        record.Location,
        record.MaxUses,
        record.Uses,
        record.ExpiresAt,
        record.CreatedAt,
        StatusOf(record, now));
}
