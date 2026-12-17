namespace AlFariq.Client.Core.Sync;

/// <summary>Un conflit résolu sur cet appareil : la version la plus récente a été gardée.</summary>
/// <param name="At">Quand.</param>
/// <param name="Store">Le magasin de l'entité.</param>
/// <param name="Id">L'identifiant de l'entité.</param>
/// <param name="Kept"><see cref="KeptRemote"/> : la version du serveur a remplacé celle de l'appareil.</param>
/// <param name="LostUpdatedAt">La date de modification de la version écartée.</param>
public sealed record SyncJournalEntry(
    DateTimeOffset At, string Store, Guid Id, string Kept, DateTimeOffset LostUpdatedAt)
{
    public const string KeptRemote = "remote";
}

/// <summary>
/// Ce que l'appareil retient de la synchronisation (magasin technique) : sans file d'attente à part, les éléments à
/// envoyer se déduisent en comparant chaque entité à la version que le serveur a confirmée (<see cref="Acks"/>).
/// </summary>
public sealed class SyncSnapshot
{
    /// <summary>Identifiant de cet appareil, pour le journal du serveur.</summary>
    public string DeviceId { get; set; } = Guid.NewGuid().ToString("N");

    /// <summary>Le compte auquel les données de l'appareil sont rattachées (US-023) ; null avant.</summary>
    public string? UserId { get; set; }

    /// <summary>Le compte pour lequel l'utilisateur a répondu « Plus tard » à la proposition de rattachement.</summary>
    public string? PostponedUserId { get; set; }

    /// <summary>La version du dernier enregistrement du serveur reçu.</summary>
    public long Cursor { get; set; }

    public DateTimeOffset? LastSyncAt { get; set; }

    /// <summary>Par « magasin/identifiant », la date de modification de la version connue du serveur.</summary>
    public Dictionary<string, DateTimeOffset> Acks { get; set; } = new(StringComparer.Ordinal);

    public List<SyncJournalEntry> Journal { get; set; } = [];

    public static string Key(string store, Guid id) => store + "/" + id.ToString("D");
}
