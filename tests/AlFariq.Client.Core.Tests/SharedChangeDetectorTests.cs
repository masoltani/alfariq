using AlFariq.Application.Sharing;
using AlFariq.Domain;
using AutoFixture;
using AwesomeAssertions;

namespace AlFariq.Client.Core.Tests;

/// <summary>US-070 (lot 4) : ce que le serveur a changé dans l'équipe partagée, vu de l'appareil du propriétaire.</summary>
public sealed class SharedChangeDetectorTests
{
    private static readonly DateTimeOffset Evening = new(2026, 12, 30, 20, 0, 0, TimeSpan.Zero);
    private static readonly Dictionary<Guid, TeamRole> NoRoles = [];

    private readonly Fixture _fixture = new();

    private static Player Local(string name) => new() { Name = name };

    private RosterMember Row(string name, int version = 1, string? by = "Sami") =>
        new(_fixture.Create<Guid>(), name, TeamRole.Player, null, version, by, Evening);

    private TeamFixture Slot(DateTimeOffset? startsAt = null, string? location = "Stade", int size = 5, int version = 1) =>
        new(_fixture.Create<Guid>(), startsAt ?? Evening, location, size, version, "Sami", Evening);

    private static RosterView Roster(params RosterMember[] rows) => new("football", true, rows);

    private static FixtureView Calendar(params TeamFixture[] rows) => new(true, rows);

    private static Match Planned(DateTimeOffset startsAt, string? location = "Stade", int size = 5) =>
        new() { StartsAt = startsAt, Location = location, PlayersPerSide = size };

    [Fact]
    public void A_server_player_with_the_name_of_a_local_one_is_linked_and_not_proposed()
    {
        // Arrange
        var karim = Local("Karim");
        var row = Row("  karim ");

        // Act
        var set = SharedChangeDetector.Detect([karim], NoRoles, [], Roster(row), null, new SharedLinks());

        // Assert
        set.Changes.Should().BeEmpty();
        set.Links.Players[row.Id].Should().Be(karim.Id);
        set.LinksChanged.Should().BeTrue();
    }

    [Fact]
    public void A_server_player_unknown_to_the_device_is_proposed_as_an_addition()
    {
        // Arrange
        var row = Row("Nabil", by: "Sami") with { PositionCode = "GK" };

        // Act
        var set = SharedChangeDetector.Detect([Local("Karim")], NoRoles, [], Roster(row), null, new SharedLinks());

        // Assert
        var change = set.Changes.Should().ContainSingle().Subject;
        change.Kind.Should().Be(SharedChangeKind.PlayerAdded);
        change.Name.Should().Be("Nabil");
        change.PositionCode.Should().Be("GK");
        change.ByName.Should().Be("Sami");
    }

    [Fact]
    public void A_linked_player_with_another_name_on_the_server_is_proposed_as_a_rename()
    {
        // Arrange
        var karim = Local("Karim");
        var row = Row("Karim B.", version: 2);
        var links = new SharedLinks { Players = { [row.Id] = karim.Id } };

        // Act
        var set = SharedChangeDetector.Detect([karim], NoRoles, [], Roster(row), null, links);

        // Assert
        var change = set.Changes.Should().ContainSingle().Subject;
        change.Kind.Should().Be(SharedChangeKind.PlayerRenamed);
        change.OldName.Should().Be("Karim");
        change.Name.Should().Be("Karim B.");
        change.LocalId.Should().Be(karim.Id);
    }

    [Fact]
    public void A_linked_player_missing_from_the_server_is_proposed_as_a_removal()
    {
        // Arrange
        var karim = Local("Karim");
        var links = new SharedLinks { Players = { [_fixture.Create<Guid>()] = karim.Id } };

        // Act
        var set = SharedChangeDetector.Detect([karim], NoRoles, [], Roster(), null, links);

        // Assert
        set.Changes.Should().ContainSingle().Subject.Kind.Should().Be(SharedChangeKind.PlayerRemoved);
    }

    [Fact]
    public void The_removal_of_the_president_is_never_proposed()
    {
        // Arrange
        var president = Local("Mehdi");
        var roles = new Dictionary<Guid, TeamRole> { [president.Id] = TeamRole.President };
        var links = new SharedLinks { Players = { [_fixture.Create<Guid>()] = president.Id } };

        // Act
        var set = SharedChangeDetector.Detect([president], roles, [], Roster(), null, links);

        // Assert
        set.Changes.Should().BeEmpty();
    }

    [Fact]
    public void An_ignored_change_stays_hidden_until_the_server_row_changes_again()
    {
        // Arrange
        var row = Row("Nabil", version: 1);
        var links = new SharedLinks();
        var first = SharedChangeDetector.Detect([], NoRoles, [], Roster(row), null, links);
        links.Ignored.Add(first.Changes[0].Key);

        // Act
        var same = SharedChangeDetector.Detect([], NoRoles, [], Roster(row), null, links);
        var edited = SharedChangeDetector.Detect([], NoRoles, [], Roster(row with { Version = 2 }), null, links);

        // Assert
        same.Changes.Should().BeEmpty();
        edited.Changes.Should().ContainSingle().Subject.Kind.Should().Be(SharedChangeKind.PlayerAdded);
        links.Ignored.Should().BeEmpty();
    }

    [Fact]
    public void A_roster_that_is_not_managed_proposes_nothing()
    {
        // Arrange
        var row = Row("Nabil");

        // Act
        var set = SharedChangeDetector.Detect(
            [], NoRoles, [], new RosterView("football", false, [row]), new FixtureView(false, [Slot()]), new SharedLinks());

        // Assert
        set.Changes.Should().BeEmpty();
    }

    [Fact]
    public void A_match_at_the_same_time_is_linked_and_one_at_another_time_is_proposed()
    {
        // Arrange
        var known = Planned(Evening);
        var same = Slot(Evening);
        var other = Slot(Evening.AddDays(7), "Parc", 7);

        // Act
        var set = SharedChangeDetector.Detect([], NoRoles, [known], null, Calendar(same, other), new SharedLinks());

        // Assert
        set.Links.Fixtures[same.Id].Should().Be(known.Id);
        var change = set.Changes.Should().ContainSingle().Subject;
        change.Kind.Should().Be(SharedChangeKind.FixtureAdded);
        change.Fixture.Should().Be(new FixtureValues(Evening.AddDays(7), "Parc", 7));
    }

    [Fact]
    public void A_linked_match_with_other_values_is_proposed_with_old_and_new_values()
    {
        // Arrange
        var known = Planned(Evening, "Stade", 5);
        var row = Slot(Evening.AddHours(1), "Parc", 7, version: 3);
        var links = new SharedLinks { Fixtures = { [row.Id] = known.Id } };

        // Act
        var set = SharedChangeDetector.Detect([], NoRoles, [known], null, Calendar(row), links);

        // Assert
        var change = set.Changes.Should().ContainSingle().Subject;
        change.Kind.Should().Be(SharedChangeKind.FixtureChanged);
        change.OldFixture.Should().Be(new FixtureValues(Evening, "Stade", 5));
        change.Fixture.Should().Be(new FixtureValues(Evening.AddHours(1), "Parc", 7));
    }

    [Fact]
    public void A_linked_match_missing_from_the_server_is_proposed_as_a_removal()
    {
        // Arrange
        var known = Planned(Evening);
        var links = new SharedLinks { Fixtures = { [_fixture.Create<Guid>()] = known.Id } };

        // Act
        var set = SharedChangeDetector.Detect([], NoRoles, [known], null, Calendar(), links);

        // Assert
        set.Changes.Should().ContainSingle().Subject.Kind.Should().Be(SharedChangeKind.FixtureRemoved);
    }

    [Fact]
    public void A_link_to_a_match_that_is_no_longer_planned_is_dropped()
    {
        // Arrange
        var played = Planned(Evening);
        played.Status = MatchStatus.Finished;
        var links = new SharedLinks { Fixtures = { [_fixture.Create<Guid>()] = played.Id } };

        // Act
        var set = SharedChangeDetector.Detect([], NoRoles, [played], null, Calendar(), links);

        // Assert
        set.Changes.Should().BeEmpty();
        set.Links.Fixtures.Should().BeEmpty();
        set.LinksChanged.Should().BeTrue();
    }
}
