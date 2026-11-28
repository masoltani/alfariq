using AlFariq.Domain;

namespace AlFariq.Application;

/// <summary>
/// Accès à l'ensemble des données, pour les sauvegarder et les restaurer (US-015). Contrairement à
/// <see cref="IRepository{T}"/>, les entités sont lues et réécrites telles quelles, dates comprises.
/// </summary>
public interface IBackupStore
{
    /// <summary>Toutes les entités, supprimées comprises.</summary>
    Task<DataSnapshot> ReadDataAsync(CancellationToken cancellationToken = default);

    /// <summary>
    /// Remplace toutes les entités, en une seule opération : en cas d'échec, les données restent comme avant.
    /// </summary>
    Task ReplaceDataAsync(DataSnapshot data, CancellationToken cancellationToken = default);

    Task<BackupJournal> ReadJournalAsync(CancellationToken cancellationToken = default);

    Task WriteJournalAsync(BackupJournal journal, CancellationToken cancellationToken = default);
}
