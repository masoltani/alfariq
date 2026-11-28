using System.Globalization;
using AlFariq.Domain;

namespace AlFariq.Application;

/// <summary>Un fichier de sauvegarde prêt à être enregistré.</summary>
/// <param name="FileName">Nom du fichier à télécharger (.json).</param>
/// <param name="ShareFileName">
/// Nom pour le partage (.txt, même contenu) : des navigateurs refusent de partager un fichier .json.
/// </param>
/// <param name="Content">Le JSON.</param>
/// <param name="ExportedAt">Sa date.</param>
/// <param name="Matches">Matchs non supprimés qu'il contient.</param>
/// <param name="Players">Joueurs non supprimés qu'il contient.</param>
public sealed record BackupFile(
    string FileName, string ShareFileName, string Content, DateTimeOffset ExportedAt, int Matches, int Players);

/// <summary>Ce que ferait l'import d'un fichier, avant de choisir.</summary>
/// <param name="Owner">Deux profils différents ; null sinon.</param>
/// <param name="Merge">Ce que changerait « Fusionner ».</param>
/// <param name="Replace">Ce que ferait perdre « Remplacer ».</param>
public sealed record ImportPreview(OwnerConflict? Owner, ImportReport Merge, ReplaceLosses Replace);

/// <summary>Export, import et rappel de sauvegarde (US-015).</summary>
public sealed class BackupService
{
    private readonly IBackupStore _store;
    private readonly TimeProvider _clock;

    public BackupService(IBackupStore store, TimeProvider clock)
    {
        _store = store;
        _clock = clock;
    }

    /// <summary>Le fichier de sauvegarde de l'état actuel. Rien n'est noté tant qu'il n'est pas enregistré.</summary>
    public async Task<BackupFile> ExportAsync(CancellationToken cancellationToken = default)
    {
        var data = await _store.ReadDataAsync(cancellationToken);
        var now = _clock.GetUtcNow();
        var day = MatchSchedule.ToLocal(now, _clock.LocalTimeZone)
            .ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);

        return new BackupFile(
            $"alfariq-sauvegarde-{day}.json",
            $"alfariq-sauvegarde-{day}.txt",
            BackupCodec.Write(data, now, AppInfo.Version),
            now,
            data.Matches.Count(match => !match.IsDeleted),
            data.Players.Count(player => !player.IsDeleted));
    }

    /// <summary>Note qu'une sauvegarde a été enregistrée par l'utilisateur.</summary>
    /// <param name="exportedAt">La date du fichier : ce qui a changé depuis n'y figure pas.</param>
    /// <param name="cancellationToken">Annulation.</param>
    public async Task MarkSavedAsync(DateTimeOffset exportedAt, CancellationToken cancellationToken = default)
    {
        var now = _clock.GetUtcNow();
        // Une horloge en avance sur l'autre appareil ne doit pas faire taire les rappels.
        var saved = exportedAt < now ? exportedAt : now;
        var journal = await _store.ReadJournalAsync(cancellationToken);
        if (journal.LastBackupAt > saved)
        {
            saved = journal.LastBackupAt.Value;
        }

        await _store.WriteJournalAsync(new BackupJournal(saved), cancellationToken);
    }

    public async Task<ImportPreview> PreviewAsync(
        BackupContent content, bool sameOwner = false, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(content);

        var device = await _store.ReadDataAsync(cancellationToken);
        return new ImportPreview(
            DataMerge.FindOwnerConflict(device, content.Data),
            DataMerge.Merge(device, content.Data, sameOwner).Report,
            DataMerge.Losses(device, content.Data));
    }

    /// <summary>Importe un fichier vérifié. En cas d'échec, les données de l'appareil ne changent pas.</summary>
    public async Task ImportAsync(
        BackupContent content,
        ImportMode mode,
        bool sameOwner = false,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(content);

        // La fusion part des données du moment, pas de celles de l'aperçu.
        var data = mode switch
        {
            ImportMode.Replace => content.Data,
            ImportMode.Merge => DataMerge.Merge(
                await _store.ReadDataAsync(cancellationToken), content.Data, sameOwner).Data,
            _ => throw new ArgumentOutOfRangeException(nameof(mode), mode, "Mode d'import inconnu."),
        };

        await _store.ReplaceDataAsync(data, cancellationToken);

        // L'appareil contient exactement le fichier : il est déjà sauvegardé.
        if (DataMerge.SameData(data, content.Data))
        {
            try
            {
                await MarkSavedAsync(content.ExportedAt, cancellationToken);
            }
            catch (Exception)
            {
                // L'import a réussi : au pire, un rappel de sauvegarde arrivera plus tôt.
            }
        }
    }

    public Task<BackupJournal> GetJournalAsync(CancellationToken cancellationToken = default) =>
        _store.ReadJournalAsync(cancellationToken);

    public async Task<BackupReminder?> GetReminderAsync(CancellationToken cancellationToken = default) =>
        BackupReminderPolicy.Evaluate(
            await _store.ReadDataAsync(cancellationToken),
            await _store.ReadJournalAsync(cancellationToken),
            _clock.GetUtcNow());

    /// <summary>« Plus tard » : le rappel revient après <see cref="BackupReminderPolicy.Snooze"/>.</summary>
    public async Task SnoozeReminderAsync(CancellationToken cancellationToken = default)
    {
        var journal = await _store.ReadJournalAsync(cancellationToken);
        await _store.WriteJournalAsync(
            journal with { SnoozedUntil = _clock.GetUtcNow() + BackupReminderPolicy.Snooze }, cancellationToken);
    }
}
