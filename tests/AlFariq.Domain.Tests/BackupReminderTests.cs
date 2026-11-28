namespace AlFariq.Domain.Tests;

public class BackupReminderTests
{
    private static readonly DateTimeOffset Now = new(2026, 11, 28, 12, 0, 0, TimeSpan.Zero);

    private static T Created<T>(T entity, int daysAgo)
        where T : Entity
    {
        entity.CreatedAt = entity.UpdatedAt = Now.AddDays(-daysAgo);
        return entity;
    }

    private static DataSnapshot Matches(int count, int daysAgo = 1) => DataSnapshot.Empty with
    {
        Matches = Enumerable.Range(0, count).Select(_ => Created(new Match(), daysAgo)).ToList(),
    };

    private static BackupReminder? Evaluate(DataSnapshot data, int? savedDaysAgo = null) =>
        BackupReminderPolicy.Evaluate(
            data,
            new BackupJournal(savedDaysAgo is { } days ? Now.AddDays(-days) : null),
            Now);

    [Fact]
    public void Nothing_worth_saving_means_no_reminder()
    {
        var profile = Created(new Profile { Nickname = "Sam" }, 60);
        var self = Created(new Player { Name = "Sam", ProfileId = profile.Id }, 60);

        Assert.Null(Evaluate(DataSnapshot.Empty));
        Assert.Null(Evaluate(DataSnapshot.Empty with { Profiles = [profile], Players = [self] }));
    }

    [Fact]
    public void Five_entered_matches_trigger_a_reminder()
    {
        Assert.Null(Evaluate(Matches(4)));
        Assert.Equal(new BackupReminder(ReminderReason.Matches, 5, true), Evaluate(Matches(5)));
    }

    [Fact]
    public void Only_matches_entered_since_the_last_backup_are_counted()
    {
        Assert.Null(Evaluate(Matches(8, daysAgo: 10), savedDaysAgo: 2));
        Assert.Equal(new BackupReminder(ReminderReason.Matches, 6, false), Evaluate(Matches(6), savedDaysAgo: 2));
    }

    [Theory]
    [InlineData(13, false)]
    [InlineData(14, true)]
    public void Two_weeks_without_any_backup_trigger_a_reminder(int days, bool expected)
    {
        var data = DataSnapshot.Empty with { Players = [Created(new Player { Name = "Karim" }, days)] };

        var reminder = Evaluate(data);

        Assert.Equal(expected ? new BackupReminder(ReminderReason.Days, days, true) : null, reminder);
    }

    [Fact]
    public void An_old_backup_is_only_recalled_when_something_changed_since()
    {
        // Rien de changé depuis la sauvegarde.
        Assert.Null(Evaluate(Matches(2, daysAgo: 40), savedDaysAgo: 30));

        var changed = Matches(2, daysAgo: 40);
        changed.Matches[0].UpdatedAt = Now.AddDays(-1);

        Assert.Equal(new BackupReminder(ReminderReason.Days, 30, false), Evaluate(changed, savedDaysAgo: 30));
    }

    [Fact]
    public void A_postponed_reminder_waits()
    {
        var data = Matches(5);

        Assert.Null(BackupReminderPolicy.Evaluate(data, new BackupJournal(SnoozedUntil: Now.AddDays(1)), Now));
        Assert.NotNull(BackupReminderPolicy.Evaluate(data, new BackupJournal(SnoozedUntil: Now), Now));
    }
}
