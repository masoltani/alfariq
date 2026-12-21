using System.Text.Json;
using AlFariq.Domain;

namespace AlFariq.Application;

/// <summary>Pourquoi un fichier est refusé.</summary>
public enum BackupError
{
    /// <summary>Ce n'est pas une sauvegarde AlFariq.</summary>
    NotABackup,

    /// <summary>La sauvegarde vient d'une version plus récente de l'application.</summary>
    NewerVersion,

    /// <summary>La sauvegarde est abîmée ou incomplète.</summary>
    Corrupted,
}

/// <summary>Une partie d'une sauvegarde, pour situer un problème.</summary>
public enum BackupSection
{
    Profiles,
    Players,
    Matches,
    Participants,
    Sides,
    Events,
    Teams,
    TeamMembers,
}

/// <summary>Le contenu d'une sauvegarde lue et vérifiée.</summary>
public sealed record BackupContent(DataSnapshot Data, DateTimeOffset ExportedAt);

/// <summary>La lecture d'un fichier : un contenu, ou la raison du refus.</summary>
/// <param name="Content">Le contenu ; null si le fichier est refusé.</param>
/// <param name="Error">La raison du refus ; null si le fichier est accepté.</param>
/// <param name="Section">La partie en cause, si elle est connue.</param>
/// <param name="ItemNumber">Le rang (à partir de 1) de l'élément en cause, s'il est connu.</param>
public sealed record BackupReadResult(
    BackupContent? Content, BackupError? Error = null, BackupSection? Section = null, int? ItemNumber = null);

/// <summary>
/// Le fichier de sauvegarde : du JSON qui porte le nom de l'application, la version de son format et toutes les
/// entités.
/// </summary>
/// <remarks>
/// Tout changement des données enregistrées (nouveau type, champ obligatoire ou transformé) augmente
/// <see cref="FormatVersion"/>, et <see cref="Read"/> doit continuer à lire les versions précédentes.
/// </remarks>
public static class BackupCodec
{
    /// <summary>
    /// Version 3 (US-034) : mes équipes et leurs effectifs. Les versions 1 et 2, sans équipes, restent lisibles.
    /// </summary>
    public const int FormatVersion = 3;

    public const int MaxFileBytes = 50 * 1024 * 1024;

    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web)
    {
        WriteIndented = true,
    };

    public static string Write(DataSnapshot data, DateTimeOffset exportedAt, string appVersion) =>
        JsonSerializer.Serialize(
            new Envelope(AppInfo.Name, FormatVersion, appVersion, exportedAt, data), JsonOptions);

    /// <summary>Lit et vérifie un fichier en entier. Ne lève pas d'exception sur un contenu invalide.</summary>
    public static BackupReadResult Read(string? text)
    {
        JsonDocument document;
        try
        {
            document = JsonDocument.Parse((text ?? "").TrimStart('﻿'));
        }
        catch (JsonException)
        {
            return Refused(BackupError.NotABackup);
        }

        using (document)
        {
            var root = document.RootElement;
            if (root.ValueKind != JsonValueKind.Object
                || !root.TryGetProperty("application", out var application)
                || application.ValueKind != JsonValueKind.String
                || application.GetString() != AppInfo.Name)
            {
                return Refused(BackupError.NotABackup);
            }

            if (!root.TryGetProperty("formatVersion", out var version)
                || version.ValueKind != JsonValueKind.Number
                || !version.TryGetInt32(out var format)
                || format < 1)
            {
                return Refused(BackupError.Corrupted);
            }

            if (format > FormatVersion)
            {
                return Refused(BackupError.NewerVersion);
            }

            if (!root.TryGetProperty("exportedAt", out var date)
                || date.ValueKind != JsonValueKind.String
                || !date.TryGetDateTimeOffset(out var exportedAt)
                || !root.TryGetProperty("data", out var data)
                || data.ValueKind != JsonValueKind.Object)
            {
                return Refused(BackupError.Corrupted);
            }

            try
            {
                var snapshot = new DataSnapshot(
                    Items<Profile>(data, BackupSection.Profiles, "profiles", IsValid, "nickname", "sportCode"),
                    Items<Player>(data, BackupSection.Players, "players", IsValid, "name"),
                    Items<Match>(
                        data, BackupSection.Matches, "matches", IsValid,
                        "startsAt", "durationMinutes", "sportCode", "playersPerSide", "status"),
                    Items<MatchParticipant>(
                        data, BackupSection.Participants, "participants", IsValid, "matchId", "playerId"),
                    Items<MatchSide>(data, BackupSection.Sides, "sides", IsValid, "matchId", "side"),
                    Items<MatchEvent>(data, BackupSection.Events, "events", IsValid, "matchId", "playerId", "type"),
                    format < 3
                        ? []
                        : Items<Team>(
                            data, BackupSection.Teams, "teams", IsValid,
                            "name", "sportCode", "colorCode", "playersPerSide"),
                    format < 3
                        ? []
                        : Items<TeamMember>(data, BackupSection.TeamMembers, "members", IsValid, "teamId", "playerId"));

                return new BackupReadResult(new BackupContent(snapshot, exportedAt));
            }
            catch (InvalidItemException invalid)
            {
                return new BackupReadResult(null, BackupError.Corrupted, invalid.Section, invalid.ItemNumber);
            }
        }
    }

    private static BackupReadResult Refused(BackupError error) => new(null, error);

    private static List<T> Items<T>(
        JsonElement data,
        BackupSection section,
        string property,
        Func<T, bool> isValid,
        params string[] mandatory)
        where T : Entity
    {
        if (!data.TryGetProperty(property, out var array) || array.ValueKind != JsonValueKind.Array)
        {
            throw new InvalidItemException(section, null);
        }

        var items = new List<T>();
        var ids = new HashSet<Guid>();
        foreach (var element in array.EnumerateArray())
        {
            var number = items.Count + 1;

            // Une propriété absente prendrait une valeur par défaut (un nouvel identifiant, par exemple) : on l'exige.
            if (element.ValueKind != JsonValueKind.Object
                || !mandatory.Concat(["id", "createdAt", "updatedAt"]).All(name => element.TryGetProperty(name, out _)))
            {
                throw new InvalidItemException(section, number);
            }

            T? item;
            try
            {
                item = element.Deserialize<T>(JsonOptions);
            }
            catch (JsonException)
            {
                throw new InvalidItemException(section, number);
            }

            if (item is null || item.Id == Guid.Empty || !ids.Add(item.Id) || !isValid(item))
            {
                throw new InvalidItemException(section, number);
            }

            items.Add(item);
        }

        return items;
    }

    // Ce que l'application garantit à l'écriture, et dont ses écrans dépendent. Rien de plus : refuser à tort une
    // vraie sauvegarde ferait perdre des données.
    private static bool IsValid(Profile profile) =>
        !string.IsNullOrWhiteSpace(profile.Nickname) && profile.SportCode is not null
        && profile.Bio is null or { Length: <= Profile.MaxBioLength }
        && Enum.IsDefined(profile.Visibility);

    private static bool IsValid(Player player) =>
        !string.IsNullOrWhiteSpace(player.Name)
        && player.Level is null or (>= Player.MinLevel and <= Player.MaxLevel);

    private static bool IsValid(Team team) =>
        !string.IsNullOrWhiteSpace(team.Name)
        && team.SportCode is not null
        && team.ColorCode is not null
        && team.PlayersPerSide is >= Match.MinPlayersPerSide and <= Match.MaxPlayersPerSide;

    private static bool IsValid(TeamMember member) => member.TeamId != Guid.Empty && member.PlayerId != Guid.Empty && Enum.IsDefined(member.Role);

    private static bool IsValid(Match match) =>
        match.SportCode is not null
        && Enum.IsDefined(match.Status)
        && match.StartsAt.Year is >= Match.MinYear and <= Match.MaxYear
        && match.PlayersPerSide is >= Match.MinPlayersPerSide and <= Match.MaxPlayersPerSide
        && match.DurationMinutes is >= Match.MinDurationMinutes and <= Match.MaxDurationMinutes
        && match.MaybeHoursBefore is >= RsvpRules.MinMaybeHours and <= RsvpRules.MaxMaybeHours
        && Enum.IsDefined(match.MaybeAction)
        && match.Clock is { } clock && clock.IsConsistent();

    private static bool IsValid(MatchParticipant participant) =>
        participant.MatchId != Guid.Empty
        && participant.PlayerId != Guid.Empty
        && (participant.Side is not { } side || Enum.IsDefined(side))
        && participant.Slot is null or >= 0;

    private static bool IsValid(MatchSide side) =>
        side.MatchId != Guid.Empty
        && Enum.IsDefined(side.Side)
        && side.ColorCode is not null
        && side.Score is null or (>= 0 and <= MatchSide.MaxScore);

    private static bool IsValid(MatchEvent item) =>
        item.MatchId != Guid.Empty
        && item.PlayerId != Guid.Empty
        && Enum.IsDefined(item.Type)
        && (item.Type != MatchEventType.Substitution
            || (item.ReplacementPlayerId is { } entering && entering != Guid.Empty && entering != item.PlayerId))
        && item.Minute is null or (>= 0 and <= 1000);

    private sealed record Envelope(
        string Application, int FormatVersion, string AppVersion, DateTimeOffset ExportedAt, DataSnapshot Data);

    private sealed class InvalidItemException(BackupSection section, int? itemNumber) : Exception
    {
        public BackupSection Section => section;

        public int? ItemNumber => itemNumber;
    }
}
