using System.Data;
using System.Data.Common;
using System.Text.Json;
using AlFariq.Domain;
using Microsoft.EntityFrameworkCore;

namespace AlFariq.Infrastructure;

/// <summary>
/// <see cref="ISyncStore"/> sur PostgreSQL, en SQL direct : les tables <c>sync_*</c> n'ont pas d'entités EF Core
/// (elles contiennent des documents JSON génériques) et sont créées par une migration.
/// </summary>
public sealed class PostgresSyncStore : ISyncStore
{
    private const string Columns = "store, id, updated_at, deleted_at, payload::text, version";

    private readonly AlFariqDbContext _db;

    public PostgresSyncStore(AlFariqDbContext db) => _db = db;

    public async Task<ISyncWork> BeginWriteAsync(Guid userId, CancellationToken cancellationToken)
    {
        await _db.Database.OpenConnectionAsync(cancellationToken);
        var connection = _db.Database.GetDbConnection();
        var transaction = await connection.BeginTransactionAsync(IsolationLevel.ReadCommitted, cancellationToken);
        try
        {
            await using (var create = Command(
                connection,
                transaction,
                "INSERT INTO alfariq.sync_cursors (user_id, last_version) VALUES (@user, 0) " +
                "ON CONFLICT (user_id) DO NOTHING",
                ("user", userId)))
            {
                await create.ExecuteNonQueryAsync(cancellationToken);
            }

            // Le verrou de la ligne tient jusqu'à la fin de la transaction : un autre envoi du même compte attend ici.
            long last;
            await using (var read = Command(
                connection,
                transaction,
                "SELECT last_version FROM alfariq.sync_cursors WHERE user_id = @user FOR UPDATE",
                ("user", userId)))
            {
                last = Convert.ToInt64(await read.ExecuteScalarAsync(cancellationToken));
            }

            return new Work(_db, connection, transaction, userId, last);
        }
        catch
        {
            await transaction.DisposeAsync();
            await _db.Database.CloseConnectionAsync();
            throw;
        }
    }

    public async Task<SyncPage> ReadSinceAsync(
        Guid userId, long cursor, int limit, CancellationToken cancellationToken)
    {
        await _db.Database.OpenConnectionAsync(cancellationToken);
        try
        {
            var connection = _db.Database.GetDbConnection();

            await using var last = Command(
                connection,
                null,
                "SELECT last_version FROM alfariq.sync_cursors WHERE user_id = @user",
                ("user", userId));
            var lastVersion = await last.ExecuteScalarAsync(cancellationToken) is { } value && value is not DBNull
                ? Convert.ToInt64(value)
                : 0;

            await using var query = Command(
                connection,
                null,
                $"SELECT {Columns} FROM alfariq.sync_records WHERE user_id = @user AND version > @cursor " +
                "ORDER BY version LIMIT @limit",
                ("user", userId),
                ("cursor", cursor),
                ("limit", limit + 1));

            var records = new List<SyncRecord>();
            await using (var reader = await query.ExecuteReaderAsync(cancellationToken))
            {
                while (await reader.ReadAsync(cancellationToken))
                {
                    records.Add(ReadRecord(reader));
                }
            }

            var hasMore = records.Count > limit;
            return new SyncPage(hasMore ? records.GetRange(0, limit) : records, hasMore, lastVersion);
        }
        finally
        {
            await _db.Database.CloseConnectionAsync();
        }
    }

    internal static DbCommand Command(
        DbConnection connection,
        DbTransaction? transaction,
        string sql,
        params (string Name, object? Value)[] parameters)
    {
        var command = connection.CreateCommand();
        command.CommandText = sql;
        command.Transaction = transaction;
        foreach (var (name, value) in parameters)
        {
            var parameter = command.CreateParameter();
            parameter.ParameterName = name;
            parameter.Value = value switch
            {
                null => DBNull.Value,
                DateTimeOffset date => date.ToUniversalTime(),
                _ => value,
            };
            command.Parameters.Add(parameter);
        }

        return command;
    }

    internal static SyncRecord ReadRecord(DbDataReader reader)
    {
        using var document = JsonDocument.Parse(reader.GetString(4));
        return new SyncRecord(
            reader.GetString(0),
            reader.GetGuid(1),
            reader.GetFieldValue<DateTimeOffset>(2),
            reader.IsDBNull(3) ? null : reader.GetFieldValue<DateTimeOffset>(3),
            document.RootElement.Clone(),
            reader.GetInt64(5));
    }

    private sealed class Work : ISyncWork
    {
        private readonly AlFariqDbContext _db;
        private readonly DbConnection _connection;
        private readonly DbTransaction _transaction;
        private readonly Guid _userId;

        public Work(AlFariqDbContext db, DbConnection connection, DbTransaction transaction, Guid userId, long last)
        {
            _db = db;
            _connection = connection;
            _transaction = transaction;
            _userId = userId;
            LastVersion = last;
        }

        public long LastVersion { get; }

        public async Task<SyncRecord?> FindAsync(string store, Guid id, CancellationToken cancellationToken)
        {
            await using var command = Command(
                _connection,
                _transaction,
                $"SELECT {Columns} FROM alfariq.sync_records WHERE user_id = @user AND store = @store AND id = @id",
                ("user", _userId),
                ("store", store),
                ("id", id));
            await using var reader = await command.ExecuteReaderAsync(cancellationToken);
            return await reader.ReadAsync(cancellationToken) ? ReadRecord(reader) : null;
        }

        public async Task SaveAsync(SyncRecord record, string deviceId, CancellationToken cancellationToken)
        {
            await using var command = Command(
                _connection,
                _transaction,
                "INSERT INTO alfariq.sync_records " +
                "(user_id, store, id, payload, updated_at, deleted_at, version, device_id) " +
                "VALUES (@user, @store, @id, @payload::jsonb, @updated, @deleted, @version, @device) " +
                "ON CONFLICT (user_id, store, id) DO UPDATE SET payload = EXCLUDED.payload, " +
                "updated_at = EXCLUDED.updated_at, deleted_at = EXCLUDED.deleted_at, " +
                "version = EXCLUDED.version, device_id = EXCLUDED.device_id",
                ("user", _userId),
                ("store", record.Store),
                ("id", record.Id),
                ("payload", record.Payload.GetRawText()),
                ("updated", record.UpdatedAt),
                ("deleted", record.DeletedAt),
                ("version", record.Version),
                ("device", deviceId));
            await command.ExecuteNonQueryAsync(cancellationToken);
        }

        public async Task AddConflictAsync(SyncConflict conflict, CancellationToken cancellationToken)
        {
            await using var command = Command(
                _connection,
                _transaction,
                "INSERT INTO alfariq.sync_conflicts (id, user_id, store, record_id, device_id, detected_at, kept, " +
                "kept_updated_at, discarded_updated_at, discarded_payload) " +
                "VALUES (@id, @user, @store, @record, @device, @detected, @kept, @keptAt, @discardedAt, " +
                "@payload::jsonb)",
                ("id", Guid.CreateVersion7()),
                ("user", conflict.UserId),
                ("store", conflict.Store),
                ("record", conflict.RecordId),
                ("device", conflict.DeviceId),
                ("detected", conflict.DetectedAt),
                ("kept", conflict.Kept),
                ("keptAt", conflict.KeptUpdatedAt),
                ("discardedAt", conflict.DiscardedUpdatedAt),
                ("payload", conflict.DiscardedPayload.GetRawText()));
            await command.ExecuteNonQueryAsync(cancellationToken);
        }

        public async Task CommitAsync(long lastVersion, CancellationToken cancellationToken)
        {
            await using (var command = Command(
                _connection,
                _transaction,
                "UPDATE alfariq.sync_cursors SET last_version = @version WHERE user_id = @user",
                ("version", lastVersion),
                ("user", _userId)))
            {
                await command.ExecuteNonQueryAsync(cancellationToken);
            }

            await _transaction.CommitAsync(cancellationToken);
        }

        public async ValueTask DisposeAsync()
        {
            // Sans validation préalable, la libération de la transaction l'annule.
            await _transaction.DisposeAsync();
            await _db.Database.CloseConnectionAsync();
        }
    }
}
