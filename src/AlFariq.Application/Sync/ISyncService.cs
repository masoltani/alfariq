namespace AlFariq.Application.Sync;

/// <summary>Où en est la synchronisation.</summary>
public enum SyncState
{
    /// <summary>Pas de synchronisation : personne n'est connecté, ou cette installation n'a pas d'API.</summary>
    Disabled,

    /// <summary>Tout est à jour.</summary>
    Synced,

    /// <summary>Des modifications attendent d'être envoyées.</summary>
    Pending,

    /// <summary>Un échange avec le serveur est en cours.</summary>
    Syncing,

    /// <summary>Le serveur est injoignable : tout est gardé sur l'appareil et partira au retour du réseau.</summary>
    Offline,

    /// <summary>Un problème demande l'attention de l'utilisateur ; voir <see cref="SyncStatus.Problem"/>.</summary>
    Error,
}

/// <summary>La cause d'une erreur de synchronisation.</summary>
public enum SyncProblem
{
    None,

    /// <summary>Le serveur refuse la connexion de l'utilisateur : il faut se reconnecter.</summary>
    Unauthorized,

    /// <summary>Les données de cet appareil appartiennent à un autre compte.</summary>
    OtherAccount,

    /// <summary>Le serveur refuse les données envoyées.</summary>
    Rejected,

    /// <summary>Le serveur est en panne ou ne répond pas correctement.</summary>
    Server,

    /// <summary>Une erreur inattendue sur l'appareil.</summary>
    Unexpected,
}

/// <summary>L'état de la synchronisation, tel que l'indicateur l'affiche.</summary>
/// <param name="State">Où elle en est.</param>
/// <param name="Pending">Nombre d'éléments modifiés sur l'appareil qui ne sont pas encore envoyés.</param>
/// <param name="LastSyncAt">Dernier échange réussi avec le serveur ; null s'il n'y en a pas eu.</param>
/// <param name="Problem">La cause, quand <paramref name="State"/> est <see cref="SyncState.Error"/>.</param>
/// <param name="Conflicts">Conflits résolus sur cet appareil (la version la plus récente a été gardée).</param>
/// <param name="HasRemoteChanges">Vrai si un autre appareil a modifié des données depuis le dernier affichage.</param>
public sealed record SyncStatus(
    SyncState State,
    int Pending,
    DateTimeOffset? LastSyncAt,
    SyncProblem Problem,
    int Conflicts,
    bool HasRemoteChanges)
{
    public static SyncStatus Disabled { get; } = new(SyncState.Disabled, 0, null, SyncProblem.None, 0, false);
}

/// <summary>
/// La synchronisation (US-022) : les modifications faites sur l'appareil, hors ligne comprises, partent vers le serveur
/// au retour du réseau, et celles des autres appareils arrivent. Sans compte connecté, elle ne fait rien.
/// </summary>
public interface ISyncService
{
    SyncStatus Status { get; }

    /// <summary>Levé à chaque changement d'état.</summary>
    event Action? Changed;

    /// <summary>Branche la synchronisation sur le compte et les modifications ; une fois au démarrage.</summary>
    Task InitializeAsync();

    /// <summary>Synchronise maintenant (bouton « Relancer », retour du réseau). Sans effet si déjà en cours.</summary>
    Task SyncNowAsync();

    /// <summary>Note que l'utilisateur a vu les changements reçus d'un autre appareil.</summary>
    void AcknowledgeRemoteChanges();
}
