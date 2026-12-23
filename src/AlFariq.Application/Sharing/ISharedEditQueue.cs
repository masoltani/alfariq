using AlFariq.Application.Invitations;

namespace AlFariq.Application.Sharing;

/// <summary>Ce qu'une modification en attente fait sur l'effectif ou le calendrier partagé (US-070, lot 4).</summary>
public enum QueuedEditKind
{
    RosterAdd,
    RosterUpdate,
    RosterRemove,
    FixtureAdd,
    FixtureUpdate,
    FixtureRemove,
}

/// <summary>
/// Une modification faite sans réseau, gardée sur l'appareil avec la version lue, et envoyée au retour du réseau. Si
/// quelqu'un d'autre a changé la ligne entre-temps, le serveur la refuse comme en ligne et elle reste là, refusée,
/// jusqu'à ce que son auteur l'abandonne.
/// </summary>
public sealed class QueuedEdit
{
    public Guid Id { get; set; } = Guid.NewGuid();

    /// <summary>Vrai pour l'équipe du propriétaire, faux pour une équipe rejointe.</summary>
    public bool IsOwner { get; set; }

    /// <summary>L'équipe (propriétaire) ou l'adhésion (membre).</summary>
    public Guid TargetId { get; set; }

    public QueuedEditKind Kind { get; set; }

    /// <summary>Le joueur ou le match visé ; null pour un ajout.</summary>
    public Guid? ItemId { get; set; }

    public string? Name { get; set; }

    public string? PositionCode { get; set; }

    public DateTimeOffset? StartsAt { get; set; }

    public string? Location { get; set; }

    public int PlayersPerSide { get; set; }

    /// <summary>La version lue quand la modification a été faite.</summary>
    public int ExpectedVersion { get; set; }

    public DateTimeOffset QueuedAt { get; set; }

    /// <summary>Pourquoi le serveur l'a refusée ; null tant qu'elle attend d'être envoyée.</summary>
    public InvitationProblem? Refused { get; set; }

    public RosterTarget Target => new(TargetId, IsOwner);

    public bool IsRoster => Kind is QueuedEditKind.RosterAdd or QueuedEditKind.RosterUpdate or QueuedEditKind.RosterRemove;
}

/// <summary>La file des modifications faites hors ligne sur les équipes partagées (US-070, lot 4).</summary>
public interface ISharedEditQueue
{
    /// <summary>La file ou ses états ont changé.</summary>
    event Action? Changed;

    /// <summary>Les modifications en attente ou refusées pour cette équipe ou cette adhésion, de la plus ancienne à la plus récente.</summary>
    Task<IReadOnlyList<QueuedEdit>> ListAsync(RosterTarget target, CancellationToken cancellationToken = default);

    /// <summary>
    /// Ajoute une modification. Une modification d'un joueur ou d'un match déjà en attente la remplace en gardant la
    /// version lue la plus ancienne ; un retrait remplace une modification en attente.
    /// </summary>
    Task EnqueueAsync(QueuedEdit edit, CancellationToken cancellationToken = default);

    /// <summary>Envoie les modifications en attente, dans l'ordre. S'arrête au premier échec de réseau. Rend le nombre envoyé.</summary>
    Task<int> FlushAsync(CancellationToken cancellationToken = default);

    /// <summary>Abandonne une modification (refusée, ou devenue inutile).</summary>
    Task DiscardAsync(Guid id, CancellationToken cancellationToken = default);
}
