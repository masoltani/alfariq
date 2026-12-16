using AlFariq.Domain;
using AlFariq.Infrastructure;

namespace AlFariq.Api.Tests;

/// <summary>
/// Un <see cref="ISyncStore"/> en mémoire, au même contrat que PostgreSQL : l'écriture n'est visible qu'une fois
/// validée, et chaque enregistrement porte un numéro de version propre au compte.
/// </summary>
internal sealed class InMemorySyncStore : ISyncStore
{
    private readonly Dictionary<(Guid User, string Store, Guid Id), SyncRecord> _records = new();
    private readonly Dictionary<Guid, long> _versions = new();

    public List<SyncConflict> Conflicts { get; } = [];

    /// <summary>Écritures ouvertes, validées ou non.</summary>
    public int Writes { get; private set; }

    public int Commits { get; private set; }

    public SyncRecord? Get(Guid user, string store, Guid id) =>
        _records.GetValueOrDefault((user, store, id));

    public int Count(Guid user) => _records.Keys.Count(key => key.User == user);

    public long LastVersion(Guid user) => _versions.GetValueOrDefault(user);

    /// <summary>Ajoute un enregistrement directement, comme si un autre appareil l'avait envoyé.</summary>
    public void Seed(Guid user, SyncRecord record)
    {
        _records[(user, record.Store, record.Id)] = record;
        _versions[user] = Math.Max(LastVersion(user), record.Version);
    }

    public Task<ISyncWork> BeginWriteAsync(Guid userId, CancellationToken cancellationToken)
    {
        Writes++;
        return Task.FromResult<ISyncWork>(new Work(this, userId));
    }

    public Task<SyncPage> ReadSinceAsync(Guid userId, long cursor, int limit, CancellationToken cancellationToken)
    {
        var all = _records
            .Where(pair => pair.Key.User == userId && pair.Value.Version > cursor)
            .Select(pair => pair.Value)
            .OrderBy(record => record.Version)
            .ToList();
        return Task.FromResult(new SyncPage(all.Take(limit).ToList(), all.Count > limit, LastVersion(userId)));
    }

    private sealed class Work : ISyncWork
    {
        private readonly InMemorySyncStore _owner;
        private readonly Guid _user;
        private readonly Dictionary<(string Store, Guid Id), SyncRecord> _saved = new();
        private readonly List<SyncConflict> _conflicts = [];

        public Work(InMemorySyncStore owner, Guid user)
        {
            _owner = owner;
            _user = user;
            LastVersion = owner.LastVersion(user);
        }

        public long LastVersion { get; }

        public Task<SyncRecord?> FindAsync(string store, Guid id, CancellationToken cancellationToken) =>
            Task.FromResult(_saved.TryGetValue((store, id), out var saved) ? saved : _owner.Get(_user, store, id));

        public Task SaveAsync(SyncRecord record, string deviceId, CancellationToken cancellationToken)
        {
            _saved[(record.Store, record.Id)] = record;
            return Task.CompletedTask;
        }

        public Task AddConflictAsync(SyncConflict conflict, CancellationToken cancellationToken)
        {
            _conflicts.Add(conflict);
            return Task.CompletedTask;
        }

        public Task CommitAsync(long lastVersion, CancellationToken cancellationToken)
        {
            foreach (var record in _saved.Values)
            {
                _owner._records[(_user, record.Store, record.Id)] = record;
            }

            _owner._versions[_user] = lastVersion;
            _owner.Conflicts.AddRange(_conflicts);
            _owner.Commits++;
            return Task.CompletedTask;
        }

        public ValueTask DisposeAsync() => ValueTask.CompletedTask;
    }
}
