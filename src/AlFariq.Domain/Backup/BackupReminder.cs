namespace AlFariq.Domain;

/// <summary>Ce que l'appareil retient de ses sauvegardes ; ne fait pas partie des données sauvegardées.</summary>
/// <param name="LastBackupAt">Date de la dernière sauvegarde enregistrée ; null s'il n'y en a jamais eu.</param>
/// <param name="SnoozedUntil">Rappel reporté jusqu'à cette date.</param>
public sealed record BackupJournal(DateTimeOffset? LastBackupAt = null, DateTimeOffset? SnoozedUntil = null);

/// <summary>Ce qui déclenche le rappel.</summary>
public enum ReminderReason
{
    Matches,
    Days,
}

/// <summary>Une invitation à sauvegarder.</summary>
/// <param name="Reason">Ce qui la déclenche.</param>
/// <param name="Count">Nombre de matchs saisis, ou de jours, sans sauvegarde.</param>
/// <param name="NeverSaved">Vrai s'il n'y a jamais eu de sauvegarde.</param>
public sealed record BackupReminder(ReminderReason Reason, int Count, bool NeverSaved);

/// <summary>Quand rappeler de sauvegarder (US-015).</summary>
public static class BackupReminderPolicy
{
    public const int MatchThreshold = 5;

    public const int DayThreshold = 14;

    /// <summary>Durée d'un « Plus tard ».</summary>
    public static readonly TimeSpan Snooze = TimeSpan.FromDays(7);

    /// <summary>
    /// Le rappel à afficher, ou null : après <see cref="MatchThreshold"/> matchs saisis depuis la dernière sauvegarde,
    /// ou <see cref="DayThreshold"/> jours sans sauvegarde alors que des données ont changé.
    /// </summary>
    public static BackupReminder? Evaluate(DataSnapshot data, BackupJournal journal, DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(data);
        ArgumentNullException.ThrowIfNull(journal);

        if (journal.SnoozedUntil > now)
        {
            return null;
        }

        // Un profil seul ne vaut pas un rappel.
        var matches = data.Matches.Where(match => !match.IsDeleted).ToList();
        if (matches.Count == 0 && !data.Players.Any(player => !player.IsDeleted && player.ProfileId is null))
        {
            return null;
        }

        var last = journal.LastBackupAt;
        var newMatches = matches.Count(match => last is null || match.CreatedAt > last);
        if (newMatches >= MatchThreshold)
        {
            return new BackupReminder(ReminderReason.Matches, newMatches, last is null);
        }

        // Rien de changé depuis la dernière sauvegarde : rien à perdre.
        if (last is not null && !data.All().Any(entity => entity.UpdatedAt > last))
        {
            return null;
        }

        var since = last ?? data.All().Min(entity => entity.CreatedAt);
        var days = (int)(now - since).TotalDays;
        return days >= DayThreshold ? new BackupReminder(ReminderReason.Days, days, last is null) : null;
    }
}
