using System.Text.Json;
using AlFariq.Application;
using AlFariq.Domain;

namespace AlFariq.Client.Core.Storage;

/// <summary>
/// <see cref="IBackupStore"/> au-dessus de l'<see cref="IDocumentStore"/> : les magasins des entités sont remplacés
/// ensemble ; le journal des sauvegardes reste dans le magasin technique.
/// </summary>
public sealed class LocalBackupStore : IBackupStore
{
    private const string JournalKey = "backup";

    private readonly IDocumentStore _store;
    private readonly LocalChanges? _changes;

    public LocalBackupStore(IDocumentStore store, LocalChanges? changes = null)
    {
        _store = store;
        _changes = changes;
    }

    public async Task<DataSnapshot> ReadDataAsync(CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();

        return new DataSnapshot(
            await ReadAsync<Profile>(LocalSchema.ProfilesStore),
            await ReadAsync<Player>(LocalSchema.PlayersStore),
            await ReadAsync<Match>(LocalSchema.MatchesStore),
            await ReadAsync<MatchParticipant>(LocalSchema.MatchParticipantsStore),
            await ReadAsync<MatchSide>(LocalSchema.MatchSidesStore),
            await ReadAsync<MatchEvent>(LocalSchema.MatchEventsStore),
            await ReadAsync<Team>(LocalSchema.TeamsStore),
            await ReadAsync<TeamMember>(LocalSchema.TeamMembersStore));
    }

    public async Task ReplaceDataAsync(DataSnapshot data, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(data);
        cancellationToken.ThrowIfCancellationRequested();

        await _store.ReplaceAllAsync(new Dictionary<string, IReadOnlyDictionary<string, string>>
        {
            [LocalSchema.ProfilesStore] = Documents(data.Profiles),
            [LocalSchema.PlayersStore] = Documents(data.Players),
            [LocalSchema.MatchesStore] = Documents(data.Matches),
            [LocalSchema.MatchParticipantsStore] = Documents(data.Participants),
            [LocalSchema.MatchSidesStore] = Documents(data.Sides),
            [LocalSchema.MatchEventsStore] = Documents(data.Events),
            [LocalSchema.TeamsStore] = Documents(data.Teams),
            [LocalSchema.TeamMembersStore] = Documents(data.Members),
        });

        // US-022 : les données restaurées ou fusionnées doivent partir vers le compte.
        _changes?.Raise();
    }

    public async Task<BackupJournal> ReadJournalAsync(CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();

        var json = await _store.GetAsync(LocalSchema.MetaStore, JournalKey);
        if (json is null)
        {
            return new BackupJournal();
        }

        try
        {
            return LocalJson.Deserialize<BackupJournal>(json);
        }
        catch (JsonException)
        {
            // Illisible : comme jamais sauvegardé, le rappel s'affichera.
            return new BackupJournal();
        }
    }

    public Task WriteJournalAsync(BackupJournal journal, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(journal);
        cancellationToken.ThrowIfCancellationRequested();

        return _store.PutAsync(LocalSchema.MetaStore, JournalKey, LocalJson.Serialize(journal));
    }

    private static Dictionary<string, string> Documents<T>(IReadOnlyList<T> entities)
        where T : Entity
    {
        var documents = new Dictionary<string, string>();
        foreach (var entity in entities)
        {
            documents[LocalJson.Key(entity.Id)] = LocalJson.Serialize(entity);
        }

        return documents;
    }

    private async Task<IReadOnlyList<T>> ReadAsync<T>(string store)
        where T : Entity =>
        (await _store.GetAllAsync(store)).Select(LocalJson.Deserialize<T>).ToList();
}
