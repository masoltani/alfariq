using System.Text.Json;
using System.Text.Json.Nodes;

namespace AlFariq.Domain;

/// <summary>Comment importer un fichier.</summary>
public enum ImportMode
{
    /// <summary>Réunir le fichier et l'appareil.</summary>
    Merge,

    /// <summary>Ne garder que le contenu du fichier.</summary>
    Replace,
}

/// <summary>D'où vient une version.</summary>
public enum DataSource
{
    Device,
    File,
}

/// <summary>Ce qui est en conflit.</summary>
public enum ConflictSubject
{
    Profile,
    Player,
    Match,
}

/// <summary>Un même élément qui diffère entre l'appareil et le fichier.</summary>
/// <param name="Subject">Sa nature.</param>
/// <param name="Name">Nom du joueur ou du profil ; null pour un match.</param>
/// <param name="MatchStartsAt">Début du match ; null pour le reste.</param>
/// <param name="Kept">La version gardée par une fusion : la dernière modifiée, celle de l'appareil à égalité.</param>
/// <param name="DeletedOnDevice">Vrai s'il est supprimé sur l'appareil.</param>
/// <param name="DeletedInFile">Vrai s'il est supprimé dans le fichier.</param>
public sealed record ImportConflict(
    ConflictSubject Subject,
    string? Name,
    DateTimeOffset? MatchStartsAt,
    DataSource Kept,
    bool DeletedOnDevice,
    bool DeletedInFile);

/// <summary>L'appareil et le fichier ont chacun leur profil.</summary>
public sealed record OwnerConflict(string DeviceNickname, string FileNickname);

/// <summary>Ce qu'une fusion change.</summary>
/// <param name="NewMatches">Matchs que le fichier ajoute.</param>
/// <param name="NewPlayers">Joueurs que le fichier ajoute.</param>
/// <param name="Conflicts">Les éléments qui diffèrent.</param>
/// <param name="SameNamePlayers">Joueurs ajoutés qui portent le nom d'un joueur de l'appareil.</param>
public sealed record ImportReport(
    int NewMatches, int NewPlayers, IReadOnlyList<ImportConflict> Conflicts, int SameNamePlayers);

/// <summary>Ce que « Remplacer » ferait perdre à l'appareil.</summary>
/// <param name="Matches">Matchs de l'appareil absents du fichier.</param>
/// <param name="Players">Joueurs de l'appareil absents du fichier.</param>
/// <param name="Overwritten">
/// Éléments des deux côtés dont la version de l'appareil, plus ancienne ou plus récente, laisserait la place à une
/// version différente.
/// </param>
/// <param name="Profile">Vrai si le profil de l'appareil disparaîtrait : le fichier n'en a pas, ou en a un autre.</param>
public sealed record ReplaceLosses(int Matches, int Players, int Overwritten, bool Profile)
{
    public bool IsNone => Matches == 0 && Players == 0 && Overwritten == 0 && !Profile;
}

/// <summary>Le résultat d'une fusion.</summary>
public sealed record MergeResult(DataSnapshot Data, ImportReport Report);

/// <summary>
/// Réunit les données d'un appareil et d'un fichier (US-015). Rien n'est modifié sur place.
/// </summary>
/// <remarks>
/// Joueurs et profil : la dernière modification l'emporte, sauf pour le joueur de la personne de l'appareil, qui ne
/// peut pas être délié par le fichier d'une autre personne. Un match forme un bloc avec ses inscriptions, ses équipes
/// et ses buts : le bloc modifié en dernier est gardé en entier. Mélanger deux blocs doublerait les buts saisis de
/// part et d'autre.
/// </remarks>
public static class DataMerge
{
    /// <summary>Signale deux profils différents ; null sinon.</summary>
    public static OwnerConflict? FindOwnerConflict(DataSnapshot device, DataSnapshot file) =>
        device.ActiveProfile() is { } mine && file.ActiveProfile() is { } theirs && mine.Id != theirs.Id
            ? new OwnerConflict(mine.Nickname, theirs.Nickname)
            : null;

    /// <summary>La fusion.</summary>
    /// <param name="device">Les données de l'appareil.</param>
    /// <param name="file">Les données du fichier.</param>
    /// <param name="sameOwner">
    /// Avec deux profils différents (celui de l'appareil est gardé) : vrai si c'est la même personne, son historique
    /// du fichier est alors rattaché au joueur de l'appareil ; faux pour en faire un joueur ordinaire.
    /// </param>
    public static MergeResult Merge(DataSnapshot device, DataSnapshot file, bool sameOwner = false)
    {
        ArgumentNullException.ThrowIfNull(device);
        ArgumentNullException.ThrowIfNull(file);

        var incoming = FindOwnerConflict(device, file) is null ? file : KeepDeviceOwner(device, file, sameOwner);
        var conflicts = new List<ImportConflict>();
        var data = Combine(device, incoming, conflicts);

        var knownPlayers = device.Players.Select(player => player.Id).ToHashSet();
        var newPlayers = incoming.Players
            .Where(player => !player.IsDeleted && !knownPlayers.Contains(player.Id))
            .ToList();
        var mine = device.Players.Where(player => !player.IsDeleted).ToList();
        var knownMatches = device.Matches.Select(match => match.Id).ToHashSet();

        return new MergeResult(data, new ImportReport(
            incoming.Matches.Count(match => !match.IsDeleted && !knownMatches.Contains(match.Id)),
            newPlayers.Count,
            conflicts,
            newPlayers.Count(player => PlayerDirectory.HasSameName(mine, player.Name))));
    }

    /// <summary>Ce que « Remplacer » ferait perdre.</summary>
    public static ReplaceLosses Losses(DataSnapshot device, DataSnapshot file)
    {
        ArgumentNullException.ThrowIfNull(device);
        ArgumentNullException.ThrowIfNull(file);

        var conflicts = new List<ImportConflict>();
        Combine(device, file, conflicts);

        var matches = file.Matches.Where(match => !match.IsDeleted).Select(match => match.Id).ToHashSet();
        var players = file.Players.Where(player => !player.IsDeleted).Select(player => player.Id).ToHashSet();

        return new ReplaceLosses(
            device.Matches.Count(match => !match.IsDeleted && !matches.Contains(match.Id)),
            device.Players.Count(player => !player.IsDeleted && !players.Contains(player.Id)),
            // Supprimé sur l'appareil : rien à perdre. Supprimé dans le fichier : déjà compté ci-dessus.
            conflicts.Count(conflict => !conflict.DeletedOnDevice && !conflict.DeletedInFile),
            device.ActiveProfile() is { } mine && file.ActiveProfile()?.Id != mine.Id);
    }

    /// <summary>Vrai si les deux jeux contiennent les mêmes entités, dates de modification mises à part.</summary>
    public static bool SameData(DataSnapshot left, DataSnapshot right) => SameContent(left.All(), right.All());

    private static DataSnapshot Combine(DataSnapshot device, DataSnapshot file, List<ImportConflict> conflicts)
    {
        var profiles = Latest(
            device.Profiles, file.Profiles, conflicts, ConflictSubject.Profile, profile => profile.Nickname);
        // Le fichier d'une autre personne peut contenir « moi » comme joueur ordinaire : ma fiche reste la mienne.
        var owner = device.ActiveProfile()?.Id;
        var players = Latest(
            device.Players,
            file.Players,
            conflicts,
            ConflictSubject.Player,
            player => player.Name,
            (local, other) => owner is not null && local.ProfileId == owner && other.ProfileId != owner);

        // Équipes et effectifs : la dernière modification l'emporte (US-034), sans rapport de conflit.
        var teams = Latest(device.Teams, file.Teams, [], ConflictSubject.Match, team => team.Name);
        var members = Latest(device.Members, file.Members, [], ConflictSubject.Match, member => "");

        var mine = ByMatch(device);
        var theirs = ByMatch(file);
        var kept = new List<MatchBlock>();
        foreach (var id in mine.Keys.Union(theirs.Keys))
        {
            var local = mine.GetValueOrDefault(id);
            var other = theirs.GetValueOrDefault(id);
            if (local is null || other is null)
            {
                kept.Add(local ?? other!);
                continue;
            }

            // Des éléments sans leur match (fichier abîmé) ne remplacent jamais un match complet.
            var fileWins = other.LastChange > local.LastChange && !(other.Match is null && local.Match is not null);
            var winner = fileWins ? other : local;
            kept.Add(winner);

            var deletedHere = local.Match?.IsDeleted == true;
            var deletedThere = other.Match?.IsDeleted == true;
            if ((winner.Match ?? local.Match ?? other.Match) is { } match
                && !(deletedHere && deletedThere)
                && !SameContent(local.Items, other.Items))
            {
                conflicts.Add(new ImportConflict(
                    ConflictSubject.Match,
                    Name: null,
                    match.StartsAt,
                    fileWins ? DataSource.File : DataSource.Device,
                    deletedHere,
                    deletedThere));
            }
        }

        return new DataSnapshot(
            profiles,
            players,
            kept.Where(block => block.Match is not null).Select(block => block.Match!).ToList(),
            kept.SelectMany(block => block.Participants).ToList(),
            kept.SelectMany(block => block.Sides).ToList(),
            kept.SelectMany(block => block.Events).ToList(),
            teams,
            members);
    }

    /// <summary>
    /// Réunit deux listes ; pour un même identifiant, la dernière modification l'emporte, sauf si
    /// <paramref name="keepDevice"/> réserve la version de l'appareil.
    /// </summary>
    private static List<T> Latest<T>(
        IReadOnlyList<T> device,
        IReadOnlyList<T> file,
        List<ImportConflict> conflicts,
        ConflictSubject subject,
        Func<T, string> name,
        Func<T, T, bool>? keepDevice = null)
        where T : Entity
    {
        var result = device.ToDictionary(entity => entity.Id);
        foreach (var other in file)
        {
            if (!result.TryGetValue(other.Id, out var local))
            {
                result[other.Id] = other;
                continue;
            }

            var fileWins = other.UpdatedAt > local.UpdatedAt && keepDevice?.Invoke(local, other) != true;
            if (!(local.IsDeleted && other.IsDeleted) && Signature(local) != Signature(other))
            {
                conflicts.Add(new ImportConflict(
                    subject,
                    name(fileWins ? other : local),
                    MatchStartsAt: null,
                    fileWins ? DataSource.File : DataSource.Device,
                    local.IsDeleted,
                    other.IsDeleted));
            }

            if (fileWins)
            {
                result[other.Id] = other;
            }
        }

        return result.Values.ToList();
    }

    /// <summary>Le fichier tel qu'il se fusionne quand l'appareil a un autre profil : un seul « moi ».</summary>
    private static DataSnapshot KeepDeviceOwner(DataSnapshot device, DataSnapshot file, bool sameOwner)
    {
        var profile = device.ActiveProfile()!;
        var theirProfile = file.ActiveProfile()!;
        var myPlayer = device.Players.FirstOrDefault(player => player.ProfileId == profile.Id && !player.IsDeleted);
        var theirPlayers = file.Players
            .Where(player => player.ProfileId == theirProfile.Id)
            .Select(player => player.Id)
            .ToHashSet();

        if (sameOwner && myPlayer is not null)
        {
            return file with
            {
                Profiles = [],
                Players = file.Players.Where(player => !theirPlayers.Contains(player.Id)).Select(Unlink).ToList(),
                Participants = file.Participants
                    .Select(item => theirPlayers.Contains(item.PlayerId)
                        ? Changed(item, copy => copy.PlayerId = myPlayer.Id)
                        : item)
                    .ToList(),
                Events = file.Events
                    .Select(item => theirPlayers.Contains(item.PlayerId)
                        ? Changed(item, copy => copy.PlayerId = myPlayer.Id)
                        : item)
                    .ToList(),
            };
        }

        return file with
        {
            Profiles = [],
            Players = file.Players
                .Select(player => sameOwner && theirPlayers.Contains(player.Id)
                    ? Changed(player, copy => copy.ProfileId = profile.Id)
                    : Unlink(player))
                .ToList(),
        };

        Player Unlink(Player player) => player.ProfileId is null || player.ProfileId == profile.Id
            ? player
            : Changed(player, copy => copy.ProfileId = null);
    }

    /// <summary>Une copie modifiée : le contenu du fichier lu reste intact.</summary>
    private static T Changed<T>(T entity, Action<T> change)
        where T : Entity
    {
        var copy = JsonSerializer.Deserialize<T>(JsonSerializer.Serialize(entity))!;
        change(copy);
        return copy;
    }

    private static Dictionary<Guid, MatchBlock> ByMatch(DataSnapshot data)
    {
        var matches = data.Matches.ToDictionary(match => match.Id);
        var participants = data.Participants.ToLookup(item => item.MatchId);
        var sides = data.Sides.ToLookup(item => item.MatchId);
        var events = data.Events.ToLookup(item => item.MatchId);

        return matches.Keys
            .Union(participants.Select(group => group.Key))
            .Union(sides.Select(group => group.Key))
            .Union(events.Select(group => group.Key))
            .ToDictionary(
                id => id,
                id => new MatchBlock(
                    matches.GetValueOrDefault(id),
                    participants[id].ToList(),
                    sides[id].ToList(),
                    events[id].ToList()));
    }

    private static bool SameContent(IEnumerable<Entity> left, IEnumerable<Entity> right) =>
        left.Select(Signature).Order(StringComparer.Ordinal)
            .SequenceEqual(right.Select(Signature).Order(StringComparer.Ordinal));

    /// <summary>Ce qu'une entité contient, sans ses dates techniques ; la suppression compte, pas son heure.</summary>
    private static string Signature(Entity entity)
    {
        var content = (JsonObject)JsonSerializer.SerializeToNode(entity, entity.GetType())!;
        content.Remove(nameof(Entity.CreatedAt));
        content.Remove(nameof(Entity.UpdatedAt));
        content.Remove(nameof(Entity.DeletedAt));
        return $"{entity.GetType().Name}:{entity.IsDeleted}:{content.ToJsonString()}";
    }

    private sealed record MatchBlock(
        Match? Match,
        IReadOnlyList<MatchParticipant> Participants,
        IReadOnlyList<MatchSide> Sides,
        IReadOnlyList<MatchEvent> Events)
    {
        public IEnumerable<Entity> Items => Enumerable.Empty<Entity>()
            .Concat(new Entity?[] { Match }.OfType<Entity>())
            .Concat(Participants)
            .Concat(Sides)
            .Concat(Events);

        public DateTimeOffset LastChange => Items.Max(item => item.UpdatedAt);
    }
}
