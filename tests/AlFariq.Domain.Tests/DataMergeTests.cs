namespace AlFariq.Domain.Tests;

public class DataMergeTests
{
    private static readonly DateTimeOffset Monday = new(2026, 11, 23, 10, 0, 0, TimeSpan.Zero);
    private static readonly DateTimeOffset Tuesday = Monday.AddDays(1);

    private static T At<T>(T entity, DateTimeOffset updated, bool deleted = false)
        where T : Entity
    {
        entity.CreatedAt = Monday;
        entity.UpdatedAt = updated;
        entity.DeletedAt = deleted ? updated : null;
        return entity;
    }

    private static Player Named(string name, Guid? id = null, Guid? profile = null) =>
        At(new Player { Id = id ?? Guid.NewGuid(), Name = name, ProfileId = profile }, Monday);

    private static Match Game(Guid? id = null, DateTimeOffset? updated = null, bool deleted = false) =>
        At(
            new Match { Id = id ?? Guid.NewGuid(), StartsAt = Monday, PlayersPerSide = 5 },
            updated ?? Monday,
            deleted);

    private static MatchEvent Goal(Match match, Player player, DateTimeOffset? updated = null) =>
        At(new MatchEvent { MatchId = match.Id, PlayerId = player.Id }, updated ?? Monday);

    [Fact]
    public void A_merge_keeps_what_only_one_side_has()
    {
        var device = DataSnapshot.Empty with { Players = [Named("Sami")], Matches = [Game()] };
        var file = DataSnapshot.Empty with { Players = [Named("Alice")], Matches = [Game()] };

        var result = DataMerge.Merge(device, file);

        Assert.Equal(2, result.Data.Players.Count);
        Assert.Equal(2, result.Data.Matches.Count);
        Assert.Equal(1, result.Report.NewMatches);
        Assert.Equal(1, result.Report.NewPlayers);
        Assert.Empty(result.Report.Conflicts);
    }

    [Fact]
    public void Merging_identical_data_changes_nothing()
    {
        var player = Named("Sami");
        var match = Game();
        var data = DataSnapshot.Empty with
        {
            Players = [player], Matches = [match], Events = [Goal(match, player)],
        };

        var result = DataMerge.Merge(data, data);

        Assert.True(DataMerge.SameData(data, result.Data));
        Assert.Empty(result.Report.Conflicts);
        Assert.Equal(0, result.Report.NewMatches);
        Assert.Equal(0, result.Report.NewPlayers);
        Assert.True(DataMerge.Losses(data, data).IsNone);
    }

    [Theory]
    [InlineData(0, 1, "Fichier", DataSource.File)]
    [InlineData(1, 0, "Appareil", DataSource.Device)]
    [InlineData(1, 1, "Appareil", DataSource.Device)]
    public void The_latest_change_wins_and_the_conflict_is_reported(
        int deviceDay, int fileDay, string expected, DataSource kept)
    {
        var id = Guid.NewGuid();
        var mine = At(new Player { Id = id, Name = "Appareil" }, Monday.AddDays(deviceDay));
        var theirs = At(new Player { Id = id, Name = "Fichier" }, Monday.AddDays(fileDay));

        var result = DataMerge.Merge(
            DataSnapshot.Empty with { Players = [mine] }, DataSnapshot.Empty with { Players = [theirs] });

        Assert.Equal(expected, Assert.Single(result.Data.Players).Name);
        var conflict = Assert.Single(result.Report.Conflicts);
        Assert.Equal(ConflictSubject.Player, conflict.Subject);
        Assert.Equal(kept, conflict.Kept);
    }

    [Fact]
    public void A_match_is_kept_whole_so_that_goals_are_never_doubled()
    {
        var sami = Named("Sami");
        var match = Game();
        var device = DataSnapshot.Empty with
        {
            Players = [sami], Matches = [match], Events = [Goal(match, sami), Goal(match, sami)],
        };
        var file = device with
        {
            Events = [Goal(match, sami, Tuesday), Goal(match, sami, Tuesday), Goal(match, sami, Tuesday)],
        };

        var result = DataMerge.Merge(device, file);

        Assert.Equal(file.Events.Select(goal => goal.Id), result.Data.Events.Select(goal => goal.Id));
        var conflict = Assert.Single(result.Report.Conflicts);
        Assert.Equal(ConflictSubject.Match, conflict.Subject);
        Assert.Equal(DataSource.File, conflict.Kept);
        Assert.Equal(match.StartsAt, conflict.MatchStartsAt);
    }

    [Fact]
    public void A_newer_deletion_on_the_device_stays_and_is_reported()
    {
        var id = Guid.NewGuid();

        var result = DataMerge.Merge(
            DataSnapshot.Empty with { Matches = [Game(id, Tuesday, deleted: true)] },
            DataSnapshot.Empty with { Matches = [Game(id)] });

        Assert.True(Assert.Single(result.Data.Matches).IsDeleted);
        var conflict = Assert.Single(result.Report.Conflicts);
        Assert.True(conflict.DeletedOnDevice);
        Assert.False(conflict.DeletedInFile);
    }

    [Fact]
    public void What_is_deleted_on_both_sides_is_not_a_conflict()
    {
        var match = Guid.NewGuid();
        var player = Guid.NewGuid();
        DataSnapshot Side(DateTimeOffset date, string name) => DataSnapshot.Empty with
        {
            Matches = [Game(match, date, deleted: true)],
            Players = [At(new Player { Id = player, Name = name }, date, deleted: true)],
        };

        var result = DataMerge.Merge(Side(Monday, "Sami"), Side(Tuesday, "Samy"));

        Assert.Empty(result.Report.Conflicts);
    }

    [Fact]
    public void With_two_profiles_the_file_history_joins_the_device_player()
    {
        var (device, file, mine, theirs) = TwoOwners();

        var result = DataMerge.Merge(device, file, sameOwner: true);

        Assert.Equal(new OwnerConflict("Sam", "Sami"), DataMerge.FindOwnerConflict(device, file));
        Assert.Equal("Sam", Assert.Single(result.Data.Profiles).Nickname);
        Assert.Equal(mine.Id, Assert.Single(result.Data.Players).Id);
        Assert.Equal(mine.Id, Assert.Single(result.Data.Participants).PlayerId);
        Assert.Equal(mine.Id, Assert.Single(result.Data.Events).PlayerId);
        // Le fichier lu n'est pas modifié : l'autre choix reste possible.
        Assert.Equal(theirs.Id, file.Participants[0].PlayerId);
        Assert.Equal(theirs.Id, file.Events[0].PlayerId);
    }

    [Fact]
    public void With_two_people_the_file_owner_becomes_an_ordinary_player()
    {
        var (device, file, mine, theirs) = TwoOwners();

        var result = DataMerge.Merge(device, file, sameOwner: false);

        Assert.Equal(mine.ProfileId, result.Data.Players.Single(player => player.Id == mine.Id).ProfileId);
        Assert.Null(result.Data.Players.Single(player => player.Id == theirs.Id).ProfileId);
        Assert.Equal(theirs.Id, Assert.Single(result.Data.Participants).PlayerId);
        Assert.NotNull(file.Players[0].ProfileId);
        Assert.Single(result.Data.Profiles);
    }

    [Fact]
    public void Without_a_device_player_the_file_player_takes_the_device_profile()
    {
        var (device, file, _, theirs) = TwoOwners();

        var result = DataMerge.Merge(device with { Players = [] }, file, sameOwner: true);

        var player = Assert.Single(result.Data.Players);
        Assert.Equal(theirs.Id, player.Id);
        Assert.Equal(device.Profiles[0].Id, player.ProfileId);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Another_file_cannot_unlink_or_archive_the_device_player(bool sameOwner)
    {
        var (device, file, mine, _) = TwoOwners();
        // L'autre personne me connaît comme un joueur ordinaire, qu'elle a modifié depuis.
        var known = At(new Player { Id = mine.Id, Name = "Samuel", IsArchived = true }, Tuesday);

        var result = DataMerge.Merge(device, file with { Players = [.. file.Players, known] }, sameOwner);

        var kept = result.Data.Players.Single(player => player.Id == mine.Id);
        Assert.Equal(mine.ProfileId, kept.ProfileId);
        Assert.Equal("Sam", kept.Name);
        Assert.False(kept.IsArchived);
        Assert.Equal(DataSource.Device, Assert.Single(result.Report.Conflicts).Kept);
    }

    [Fact]
    public void The_same_person_on_two_devices_gets_the_latest_version_of_their_player()
    {
        var (device, _, mine, _) = TwoOwners();
        var newer = At(new Player { Id = mine.Id, Name = "Samy", ProfileId = mine.ProfileId }, Tuesday);

        var result = DataMerge.Merge(device, device with { Players = [newer] });

        Assert.Equal("Samy", Assert.Single(result.Data.Players).Name);
    }

    [Fact]
    public void A_device_without_a_profile_takes_the_one_of_the_file()
    {
        var (_, file, _, _) = TwoOwners();

        var result = DataMerge.Merge(DataSnapshot.Empty, file);

        Assert.Null(DataMerge.FindOwnerConflict(DataSnapshot.Empty, file));
        Assert.True(DataMerge.SameData(file, result.Data));
    }

    [Fact]
    public void Added_players_with_a_known_name_are_counted()
    {
        var result = DataMerge.Merge(
            DataSnapshot.Empty with { Players = [Named("Élodie")] },
            DataSnapshot.Empty with { Players = [Named("elodie"), Named("Karim")] });

        Assert.Equal(2, result.Report.NewPlayers);
        Assert.Equal(1, result.Report.SameNamePlayers);
    }

    [Fact]
    public void A_replacement_tells_what_would_be_lost()
    {
        var id = Guid.NewGuid();
        var profile = At(new Profile { Nickname = "Sam" }, Monday);
        var device = DataSnapshot.Empty with
        {
            Profiles = [profile],
            Players = [At(new Player { Id = id, Name = "Nouveau nom" }, Tuesday), Named("Karim")],
            Matches = [Game()],
        };
        var file = DataSnapshot.Empty with { Players = [Named("Ancien nom", id)] };

        Assert.Equal(new ReplaceLosses(1, 1, 1, true), DataMerge.Losses(device, file));
    }

    [Fact]
    public void A_replacement_also_counts_what_a_newer_file_version_would_erase()
    {
        var sami = Named("Sami");
        var match = Game();
        var device = DataSnapshot.Empty with { Matches = [match], Events = [Goal(match, sami)] };
        // Le fichier ne contient pas ce but, mais son match a été modifié après.
        var file = DataSnapshot.Empty with { Matches = [Game(match.Id, Tuesday)] };

        Assert.Equal(new ReplaceLosses(0, 0, 1, false), DataMerge.Losses(device, file));
    }

    [Fact]
    public void A_replacement_by_another_profile_is_reported()
    {
        var (device, file, _, _) = TwoOwners();

        Assert.True(DataMerge.Losses(device, file).Profile);
    }

    [Fact]
    public void Technical_dates_alone_do_not_make_data_different()
    {
        var id = Guid.NewGuid();
        var left = DataSnapshot.Empty with { Players = [Named("Sami", id)] };
        var right = DataSnapshot.Empty with { Players = [At(new Player { Id = id, Name = "Sami" }, Tuesday)] };

        Assert.True(DataMerge.SameData(left, right));
        Assert.False(DataMerge.SameData(left, DataSnapshot.Empty));
    }

    private static (DataSnapshot Device, DataSnapshot File, Player Mine, Player Theirs) TwoOwners()
    {
        var here = At(new Profile { Nickname = "Sam" }, Monday);
        var there = At(new Profile { Nickname = "Sami" }, Monday);
        var mine = Named("Sam", profile: here.Id);
        var theirs = Named("Sami", profile: there.Id);
        var match = Game();

        return (
            DataSnapshot.Empty with { Profiles = [here], Players = [mine] },
            DataSnapshot.Empty with
            {
                Profiles = [there],
                Players = [theirs],
                Matches = [match],
                Participants = [At(new MatchParticipant { MatchId = match.Id, PlayerId = theirs.Id }, Monday)],
                Events = [Goal(match, theirs)],
            },
            mine,
            theirs);
    }
}
