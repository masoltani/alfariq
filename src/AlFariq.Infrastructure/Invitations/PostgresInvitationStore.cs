using System.Data;
using System.Data.Common;
using AlFariq.Domain;
using Microsoft.EntityFrameworkCore;

namespace AlFariq.Infrastructure;

/// <summary><see cref="IInvitationStore"/> sur PostgreSQL, en SQL direct comme <see cref="PostgresSyncStore"/>.</summary>
public sealed class PostgresInvitationStore : IInvitationStore
{
    private const string Columns =
        "id, owner_id, token_hash, target, target_id, title, starts_at, location, max_uses, uses, expires_at, " +
        "created_at, revoked_at, role, starts_offset_minutes";

    private readonly AlFariqDbContext _db;

    public PostgresInvitationStore(AlFariqDbContext db) => _db = db;

    public Task AddAsync(InvitationRecord invitation, CancellationToken cancellationToken) =>
        WithConnectionAsync(
            async connection =>
            {
                await using var command = PostgresSyncStore.Command(
                    connection,
                    null,
                    "INSERT INTO alfariq.invitations " +
                    "(id, owner_id, token_hash, target, target_id, title, starts_at, location, max_uses, uses, " +
                    "expires_at, created_at, revoked_at, role, starts_offset_minutes) " +
                    "VALUES (@id, @owner, @hash, @target, @targetId, @title, @starts, @location, @max, @uses, " +
                    "@expires, @created, @revoked, @role, @offset)",
                    ("id", invitation.Id),
                    ("owner", invitation.OwnerId),
                    ("hash", invitation.TokenHash),
                    ("target", invitation.Target.ToString()),
                    ("targetId", invitation.TargetId),
                    ("title", invitation.Title),
                    ("starts", invitation.StartsAt),
                    ("location", invitation.Location),
                    ("max", invitation.MaxUses),
                    ("uses", invitation.Uses),
                    ("expires", invitation.ExpiresAt),
                    ("created", invitation.CreatedAt),
                    ("revoked", invitation.RevokedAt),
                    ("role", invitation.Role.ToString()),
                    ("offset", invitation.StartsOffsetMinutes));
                await command.ExecuteNonQueryAsync(cancellationToken);
                return 0;
            });

    public Task<InvitationRecord?> FindByHashAsync(string tokenHash, CancellationToken cancellationToken) =>
        WithConnectionAsync(async connection =>
        {
            await using var command = PostgresSyncStore.Command(
                connection,
                null,
                $"SELECT {Columns} FROM alfariq.invitations WHERE token_hash = @hash",
                ("hash", tokenHash));
            await using var reader = await command.ExecuteReaderAsync(cancellationToken);
            return await reader.ReadAsync(cancellationToken) ? Read(reader) : null;
        });

    public Task<IReadOnlyList<InvitationRecord>> ListAsync(
        Guid ownerId, InvitationTarget target, Guid targetId, CancellationToken cancellationToken) =>
        WithConnectionAsync<IReadOnlyList<InvitationRecord>>(async connection =>
        {
            await using var command = PostgresSyncStore.Command(
                connection,
                null,
                $"SELECT {Columns} FROM alfariq.invitations " +
                "WHERE owner_id = @owner AND target = @target AND target_id = @targetId " +
                "ORDER BY created_at DESC, id LIMIT 50",
                ("owner", ownerId),
                ("target", target.ToString()),
                ("targetId", targetId));
            var list = new List<InvitationRecord>();
            await using var reader = await command.ExecuteReaderAsync(cancellationToken);
            while (await reader.ReadAsync(cancellationToken))
            {
                list.Add(Read(reader));
            }

            return list;
        });

    public Task<IReadOnlyDictionary<Guid, TeamRole>> ListRolesAsync(
        Guid ownerId, Guid teamId, CancellationToken cancellationToken) =>
        WithConnectionAsync<IReadOnlyDictionary<Guid, TeamRole>>(async connection =>
        {
            await using var command = PostgresSyncStore.Command(
                connection,
                null,
                "SELECT user_id, role FROM alfariq.team_roles WHERE owner_id = @owner AND team_id = @team",
                ("owner", ownerId),
                ("team", teamId));
            var roles = new Dictionary<Guid, TeamRole>();
            await using var reader = await command.ExecuteReaderAsync(cancellationToken);
            while (await reader.ReadAsync(cancellationToken))
            {
                roles[reader.GetGuid(0)] = Enum.Parse<TeamRole>(reader.GetString(1));
            }

            return roles;
        });

    public Task<IReadOnlyDictionary<(Guid OwnerId, Guid TeamId), TeamRole>> RolesOfAsync(
        Guid userId, CancellationToken cancellationToken) =>
        WithConnectionAsync<IReadOnlyDictionary<(Guid OwnerId, Guid TeamId), TeamRole>>(async connection =>
        {
            await using var command = PostgresSyncStore.Command(
                connection,
                null,
                "SELECT owner_id, team_id, role FROM alfariq.team_roles WHERE user_id = @user",
                ("user", userId));
            var roles = new Dictionary<(Guid, Guid), TeamRole>();
            await using var reader = await command.ExecuteReaderAsync(cancellationToken);
            while (await reader.ReadAsync(cancellationToken))
            {
                roles[(reader.GetGuid(0), reader.GetGuid(1))] = Enum.Parse<TeamRole>(reader.GetString(2));
            }

            return roles;
        });

    private const string RosterColumns =
        "id, owner_id, team_id, name, role, position_code, version, updated_by, updated_by_name, updated_at";

    private static RosterRow ReadRoster(DbDataReader reader) => new(
        reader.GetGuid(0),
        reader.GetGuid(1),
        reader.GetGuid(2),
        reader.GetString(3),
        Enum.Parse<TeamRole>(reader.GetString(4)),
        reader.IsDBNull(5) ? null : reader.GetString(5),
        reader.GetInt32(6),
        reader.GetGuid(7),
        reader.IsDBNull(8) ? null : reader.GetString(8),
        reader.GetFieldValue<DateTimeOffset>(9));

    private static async Task<List<RosterRow>> ReadRosterRowsAsync(
        DbConnection connection, DbTransaction? transaction, Guid ownerId, Guid teamId, CancellationToken cancellationToken)
    {
        await using var command = PostgresSyncStore.Command(
            connection,
            transaction,
            $"SELECT {RosterColumns} FROM alfariq.team_roster WHERE owner_id = @owner AND team_id = @team ORDER BY updated_at, id",
            ("owner", ownerId),
            ("team", teamId));
        var rows = new List<RosterRow>();
        await using var reader = await command.ExecuteReaderAsync(cancellationToken);
        while (await reader.ReadAsync(cancellationToken))
        {
            rows.Add(ReadRoster(reader));
        }

        return rows;
    }

    public Task<IReadOnlyList<RosterRow>?> ListRosterAsync(Guid ownerId, Guid teamId, CancellationToken cancellationToken) =>
        WithConnectionAsync<IReadOnlyList<RosterRow>?>(async connection =>
        {
            await using (var state = PostgresSyncStore.Command(
                connection,
                null,
                "SELECT 1 FROM alfariq.team_roster_state WHERE owner_id = @owner AND team_id = @team",
                ("owner", ownerId),
                ("team", teamId)))
            {
                if (await state.ExecuteScalarAsync(cancellationToken) is null)
                {
                    return null;
                }
            }

            return await ReadRosterRowsAsync(connection, null, ownerId, teamId, cancellationToken);
        });

    public Task<IReadOnlyList<RosterRow>> SeedRosterAsync(
        Guid ownerId, Guid teamId, IReadOnlyList<RosterRow> rows, CancellationToken cancellationToken) =>
        WithConnectionAsync<IReadOnlyList<RosterRow>>(async connection =>
        {
            await using var transaction = await connection.BeginTransactionAsync(IsolationLevel.ReadCommitted, cancellationToken);
            await using (var gate = PostgresSyncStore.Command(
                connection,
                transaction,
                "SELECT pg_advisory_xact_lock(hashtextextended(@key, 0))",
                ("key", $"roster:{ownerId}:{teamId}")))
            {
                await gate.ExecuteNonQueryAsync(cancellationToken);
            }

            int started;
            await using (var state = PostgresSyncStore.Command(
                connection,
                transaction,
                "INSERT INTO alfariq.team_roster_state (owner_id, team_id, started_at) VALUES (@owner, @team, @now) " +
                "ON CONFLICT DO NOTHING",
                ("owner", ownerId),
                ("team", teamId),
                ("now", rows.Count > 0 ? rows[0].UpdatedAt : DateTimeOffset.UtcNow)))
            {
                started = await state.ExecuteNonQueryAsync(cancellationToken);
            }

            if (started > 0)
            {
                foreach (var row in rows)
                {
                    await InsertRosterAsync(connection, transaction, row, cancellationToken);
                }
            }

            var current = await ReadRosterRowsAsync(connection, transaction, ownerId, teamId, cancellationToken);
            await transaction.CommitAsync(cancellationToken);
            return current;
        });

    private static async Task InsertRosterAsync(
        DbConnection connection, DbTransaction? transaction, RosterRow row, CancellationToken cancellationToken)
    {
        await using var insert = PostgresSyncStore.Command(
            connection,
            transaction,
            $"INSERT INTO alfariq.team_roster ({RosterColumns}) VALUES (@id, @owner, @team, @name, @role, @position, @version, @by, @byName, @at)",
            ("id", row.Id),
            ("owner", row.OwnerId),
            ("team", row.TeamId),
            ("name", row.Name),
            ("role", row.Role.ToString()),
            ("position", row.PositionCode),
            ("version", row.Version),
            ("by", row.UpdatedBy),
            ("byName", row.UpdatedByName),
            ("at", row.UpdatedAt));
        await insert.ExecuteNonQueryAsync(cancellationToken);
    }

    public Task AddRosterAsync(RosterRow row, CancellationToken cancellationToken) =>
        WithConnectionAsync(async connection =>
        {
            await InsertRosterAsync(connection, null, row, cancellationToken);
            return 0;
        });

    public Task<RosterWrite> UpdateRosterAsync(
        Guid ownerId, Guid teamId, Guid id, int expectedVersion, string name, string? positionCode,
        Guid actorId, string? actorName, DateTimeOffset now, CancellationToken cancellationToken) =>
        WithConnectionAsync(async connection =>
        {
            // La version se vérifie dans la requête même : deux écritures simultanées ne passent pas toutes les deux.
            await using (var update = PostgresSyncStore.Command(
                connection,
                null,
                "UPDATE alfariq.team_roster SET name = @name, position_code = @position, version = version + 1, " +
                "updated_by = @by, updated_by_name = @byName, updated_at = @now " +
                $"WHERE id = @id AND owner_id = @owner AND team_id = @team AND version = @expected RETURNING {RosterColumns}",
                ("name", name),
                ("position", positionCode),
                ("by", actorId),
                ("byName", actorName),
                ("now", now),
                ("id", id),
                ("owner", ownerId),
                ("team", teamId),
                ("expected", expectedVersion)))
            await using (var reader = await update.ExecuteReaderAsync(cancellationToken))
            {
                if (await reader.ReadAsync(cancellationToken))
                {
                    return new RosterWrite(RosterWriteOutcome.Done, ReadRoster(reader));
                }
            }

            return await CurrentRosterAsync(connection, ownerId, teamId, id, cancellationToken);
        });

    public Task<RosterWrite> DeleteRosterAsync(
        Guid ownerId, Guid teamId, Guid id, int expectedVersion, CancellationToken cancellationToken) =>
        WithConnectionAsync(async connection =>
        {
            await using (var delete = PostgresSyncStore.Command(
                connection,
                null,
                "DELETE FROM alfariq.team_roster WHERE id = @id AND owner_id = @owner AND team_id = @team AND version = @expected",
                ("id", id),
                ("owner", ownerId),
                ("team", teamId),
                ("expected", expectedVersion)))
            {
                if (await delete.ExecuteNonQueryAsync(cancellationToken) > 0)
                {
                    return new RosterWrite(RosterWriteOutcome.Done, null);
                }
            }

            return await CurrentRosterAsync(connection, ownerId, teamId, id, cancellationToken);
        });

    private static async Task<RosterWrite> CurrentRosterAsync(
        DbConnection connection, Guid ownerId, Guid teamId, Guid id, CancellationToken cancellationToken)
    {
        await using var command = PostgresSyncStore.Command(
            connection,
            null,
            $"SELECT {RosterColumns} FROM alfariq.team_roster WHERE id = @id AND owner_id = @owner AND team_id = @team",
            ("id", id),
            ("owner", ownerId),
            ("team", teamId));
        await using var reader = await command.ExecuteReaderAsync(cancellationToken);
        return await reader.ReadAsync(cancellationToken)
            ? new RosterWrite(RosterWriteOutcome.Conflict, ReadRoster(reader))
            : new RosterWrite(RosterWriteOutcome.NotFound, null);
    }

    public Task<bool> ReleaseRosterAsync(Guid ownerId, Guid teamId, CancellationToken cancellationToken) =>
        WithConnectionAsync(async connection =>
        {
            await using var transaction = await connection.BeginTransactionAsync(IsolationLevel.ReadCommitted, cancellationToken);
            await using (var rows = PostgresSyncStore.Command(
                connection,
                transaction,
                "DELETE FROM alfariq.team_roster WHERE owner_id = @owner AND team_id = @team",
                ("owner", ownerId),
                ("team", teamId)))
            {
                await rows.ExecuteNonQueryAsync(cancellationToken);
            }

            int released;
            await using (var state = PostgresSyncStore.Command(
                connection,
                transaction,
                "DELETE FROM alfariq.team_roster_state WHERE owner_id = @owner AND team_id = @team",
                ("owner", ownerId),
                ("team", teamId)))
            {
                released = await state.ExecuteNonQueryAsync(cancellationToken);
            }

            await transaction.CommitAsync(cancellationToken);
            return released > 0;
        });

    private const string FixtureColumns =
        "id, owner_id, team_id, starts_at, location, players_per_side, version, updated_by, updated_by_name, updated_at";

    private static FixtureRow ReadFixture(DbDataReader reader) => new(
        reader.GetGuid(0),
        reader.GetGuid(1),
        reader.GetGuid(2),
        reader.GetFieldValue<DateTimeOffset>(3),
        reader.IsDBNull(4) ? null : reader.GetString(4),
        reader.GetInt32(5),
        reader.GetInt32(6),
        reader.GetGuid(7),
        reader.IsDBNull(8) ? null : reader.GetString(8),
        reader.GetFieldValue<DateTimeOffset>(9));

    private static async Task<List<FixtureRow>> ReadFixtureRowsAsync(
        DbConnection connection, DbTransaction? transaction, Guid ownerId, Guid teamId, CancellationToken cancellationToken)
    {
        await using var command = PostgresSyncStore.Command(
            connection,
            transaction,
            $"SELECT {FixtureColumns} FROM alfariq.team_fixtures WHERE owner_id = @owner AND team_id = @team ORDER BY starts_at, id",
            ("owner", ownerId),
            ("team", teamId));
        var rows = new List<FixtureRow>();
        await using var reader = await command.ExecuteReaderAsync(cancellationToken);
        while (await reader.ReadAsync(cancellationToken))
        {
            rows.Add(ReadFixture(reader));
        }

        return rows;
    }

    public Task<IReadOnlyList<FixtureRow>?> ListFixturesAsync(Guid ownerId, Guid teamId, CancellationToken cancellationToken) =>
        WithConnectionAsync<IReadOnlyList<FixtureRow>?>(async connection =>
        {
            await using (var state = PostgresSyncStore.Command(
                connection,
                null,
                "SELECT 1 FROM alfariq.team_fixtures_state WHERE owner_id = @owner AND team_id = @team",
                ("owner", ownerId),
                ("team", teamId)))
            {
                if (await state.ExecuteScalarAsync(cancellationToken) is null)
                {
                    return null;
                }
            }

            return await ReadFixtureRowsAsync(connection, null, ownerId, teamId, cancellationToken);
        });

    public Task<IReadOnlyList<FixtureRow>> SeedFixturesAsync(
        Guid ownerId, Guid teamId, IReadOnlyList<FixtureRow> rows, CancellationToken cancellationToken) =>
        WithConnectionAsync<IReadOnlyList<FixtureRow>>(async connection =>
        {
            await using var transaction = await connection.BeginTransactionAsync(IsolationLevel.ReadCommitted, cancellationToken);
            await using (var gate = PostgresSyncStore.Command(
                connection,
                transaction,
                "SELECT pg_advisory_xact_lock(hashtextextended(@key, 0))",
                ("key", $"fixtures:{ownerId}:{teamId}")))
            {
                await gate.ExecuteNonQueryAsync(cancellationToken);
            }

            int started;
            await using (var state = PostgresSyncStore.Command(
                connection,
                transaction,
                "INSERT INTO alfariq.team_fixtures_state (owner_id, team_id, started_at) VALUES (@owner, @team, @now) " +
                "ON CONFLICT DO NOTHING",
                ("owner", ownerId),
                ("team", teamId),
                ("now", rows.Count > 0 ? rows[0].UpdatedAt : DateTimeOffset.UtcNow)))
            {
                started = await state.ExecuteNonQueryAsync(cancellationToken);
            }

            if (started > 0)
            {
                foreach (var row in rows)
                {
                    await InsertFixtureAsync(connection, transaction, row, cancellationToken);
                }
            }

            var current = await ReadFixtureRowsAsync(connection, transaction, ownerId, teamId, cancellationToken);
            await transaction.CommitAsync(cancellationToken);
            return current;
        });

    private static async Task InsertFixtureAsync(
        DbConnection connection, DbTransaction? transaction, FixtureRow row, CancellationToken cancellationToken)
    {
        await using var insert = PostgresSyncStore.Command(
            connection,
            transaction,
            $"INSERT INTO alfariq.team_fixtures ({FixtureColumns}) VALUES (@id, @owner, @team, @starts, @location, @players, @version, @by, @byName, @at)",
            ("id", row.Id),
            ("owner", row.OwnerId),
            ("team", row.TeamId),
            ("starts", row.StartsAt),
            ("location", row.Location),
            ("players", row.PlayersPerSide),
            ("version", row.Version),
            ("by", row.UpdatedBy),
            ("byName", row.UpdatedByName),
            ("at", row.UpdatedAt));
        await insert.ExecuteNonQueryAsync(cancellationToken);
    }

    public Task AddFixtureAsync(FixtureRow row, CancellationToken cancellationToken) =>
        WithConnectionAsync(async connection =>
        {
            await InsertFixtureAsync(connection, null, row, cancellationToken);
            return 0;
        });

    public Task<FixtureWrite> UpdateFixtureAsync(
        Guid ownerId, Guid teamId, Guid id, int expectedVersion, DateTimeOffset startsAt, string? location,
        int playersPerSide, string? actorName, Guid actorId, DateTimeOffset now, CancellationToken cancellationToken) =>
        WithConnectionAsync(async connection =>
        {
            await using (var update = PostgresSyncStore.Command(
                connection,
                null,
                "UPDATE alfariq.team_fixtures SET starts_at = @starts, location = @location, players_per_side = @players, " +
                "version = version + 1, updated_by = @by, updated_by_name = @byName, updated_at = @now " +
                $"WHERE id = @id AND owner_id = @owner AND team_id = @team AND version = @expected RETURNING {FixtureColumns}",
                ("starts", startsAt),
                ("location", location),
                ("players", playersPerSide),
                ("by", actorId),
                ("byName", actorName),
                ("now", now),
                ("id", id),
                ("owner", ownerId),
                ("team", teamId),
                ("expected", expectedVersion)))
            await using (var reader = await update.ExecuteReaderAsync(cancellationToken))
            {
                if (await reader.ReadAsync(cancellationToken))
                {
                    return new FixtureWrite(RosterWriteOutcome.Done, ReadFixture(reader));
                }
            }

            return await CurrentFixtureAsync(connection, ownerId, teamId, id, cancellationToken);
        });

    public Task<FixtureWrite> DeleteFixtureAsync(
        Guid ownerId, Guid teamId, Guid id, int expectedVersion, CancellationToken cancellationToken) =>
        WithConnectionAsync(async connection =>
        {
            await using (var delete = PostgresSyncStore.Command(
                connection,
                null,
                "DELETE FROM alfariq.team_fixtures WHERE id = @id AND owner_id = @owner AND team_id = @team AND version = @expected",
                ("id", id),
                ("owner", ownerId),
                ("team", teamId),
                ("expected", expectedVersion)))
            {
                if (await delete.ExecuteNonQueryAsync(cancellationToken) > 0)
                {
                    return new FixtureWrite(RosterWriteOutcome.Done, null);
                }
            }

            return await CurrentFixtureAsync(connection, ownerId, teamId, id, cancellationToken);
        });

    private static async Task<FixtureWrite> CurrentFixtureAsync(
        DbConnection connection, Guid ownerId, Guid teamId, Guid id, CancellationToken cancellationToken)
    {
        await using var command = PostgresSyncStore.Command(
            connection,
            null,
            $"SELECT {FixtureColumns} FROM alfariq.team_fixtures WHERE id = @id AND owner_id = @owner AND team_id = @team",
            ("id", id),
            ("owner", ownerId),
            ("team", teamId));
        await using var reader = await command.ExecuteReaderAsync(cancellationToken);
        return await reader.ReadAsync(cancellationToken)
            ? new FixtureWrite(RosterWriteOutcome.Conflict, ReadFixture(reader))
            : new FixtureWrite(RosterWriteOutcome.NotFound, null);
    }

    public Task<bool> ReleaseFixturesAsync(Guid ownerId, Guid teamId, CancellationToken cancellationToken) =>
        WithConnectionAsync(async connection =>
        {
            await using var transaction = await connection.BeginTransactionAsync(IsolationLevel.ReadCommitted, cancellationToken);
            await using (var rows = PostgresSyncStore.Command(
                connection,
                transaction,
                "DELETE FROM alfariq.team_fixtures WHERE owner_id = @owner AND team_id = @team",
                ("owner", ownerId),
                ("team", teamId)))
            {
                await rows.ExecuteNonQueryAsync(cancellationToken);
            }

            int released;
            await using (var state = PostgresSyncStore.Command(
                connection,
                transaction,
                "DELETE FROM alfariq.team_fixtures_state WHERE owner_id = @owner AND team_id = @team",
                ("owner", ownerId),
                ("team", teamId)))
            {
                released = await state.ExecuteNonQueryAsync(cancellationToken);
            }

            await transaction.CommitAsync(cancellationToken);
            return released > 0;
        });

    public Task<InvitationRecord?> GetAsync(Guid ownerId, Guid id, CancellationToken cancellationToken) =>
        WithConnectionAsync(async connection =>
        {
            await using var command = PostgresSyncStore.Command(
                connection,
                null,
                $"SELECT {Columns} FROM alfariq.invitations WHERE id = @id AND owner_id = @owner",
                ("id", id),
                ("owner", ownerId));
            await using var reader = await command.ExecuteReaderAsync(cancellationToken);
            return await reader.ReadAsync(cancellationToken) ? Read(reader) : null;
        });

    public Task AddJournalAsync(JournalRecord entry, CancellationToken cancellationToken) =>
        WithConnectionAsync(async connection =>
        {
            var line = entry.Entry;
            await using (var insert = PostgresSyncStore.Command(
                connection,
                null,
                "INSERT INTO alfariq.team_journal (id, owner_id, target, target_id, kind, actor_id, actor_name, subject_name, value, at) " +
                "VALUES (@id, @owner, @target, @targetId, @kind, @actor, @actorName, @subject, @value, @at)",
                ("id", line.Id),
                ("owner", entry.OwnerId),
                ("target", entry.Target.ToString()),
                ("targetId", entry.TargetId),
                ("kind", line.Kind.ToString()),
                ("actor", line.ActorId),
                ("actorName", line.ActorName),
                ("subject", line.SubjectName),
                ("value", line.Value),
                ("at", line.At)))
            {
                await insert.ExecuteNonQueryAsync(cancellationToken);
            }

            // Le journal a une taille bornée : trop vieux ou au-delà des dernières lignes, on retire.
            await using var trim = PostgresSyncStore.Command(
                connection,
                null,
                "DELETE FROM alfariq.team_journal WHERE owner_id = @owner AND target = @target AND target_id = @targetId " +
                "AND (at < @before OR id NOT IN (SELECT id FROM alfariq.team_journal " +
                "WHERE owner_id = @owner AND target = @target AND target_id = @targetId ORDER BY at DESC, id DESC LIMIT @max))",
                ("owner", entry.OwnerId),
                ("target", entry.Target.ToString()),
                ("targetId", entry.TargetId),
                ("before", line.At.AddDays(-JournalRules.RetentionDays)),
                ("max", JournalRules.MaxEntries));
            await trim.ExecuteNonQueryAsync(cancellationToken);
            return 0;
        });

    public Task<IReadOnlyList<JournalEntry>> ListJournalAsync(
        Guid ownerId, InvitationTarget target, Guid targetId, CancellationToken cancellationToken) =>
        WithConnectionAsync<IReadOnlyList<JournalEntry>>(async connection =>
        {
            await using var command = PostgresSyncStore.Command(
                connection,
                null,
                "SELECT id, kind, actor_id, actor_name, subject_name, value, at FROM alfariq.team_journal " +
                "WHERE owner_id = @owner AND target = @target AND target_id = @targetId ORDER BY at DESC, id DESC LIMIT @max",
                ("owner", ownerId),
                ("target", target.ToString()),
                ("targetId", targetId),
                ("max", JournalRules.MaxEntries));
            var list = new List<JournalEntry>();
            await using var reader = await command.ExecuteReaderAsync(cancellationToken);
            while (await reader.ReadAsync(cancellationToken))
            {
                list.Add(new JournalEntry(
                    reader.GetGuid(0),
                    Enum.Parse<JournalKind>(reader.GetString(1)),
                    reader.GetGuid(2),
                    reader.IsDBNull(3) ? null : reader.GetString(3),
                    reader.IsDBNull(4) ? null : reader.GetString(4),
                    reader.IsDBNull(5) ? null : reader.GetString(5),
                    reader.GetFieldValue<DateTimeOffset>(6)));
            }

            return list;
        });

    public Task SetRoleAsync(
        Guid ownerId, Guid teamId, Guid userId, TeamRole role, DateTimeOffset now, CancellationToken cancellationToken) =>
        WithConnectionAsync(async connection =>
        {
            await using var command = PostgresSyncStore.Command(
                connection,
                null,
                "INSERT INTO alfariq.team_roles (owner_id, team_id, user_id, role, updated_at) " +
                "VALUES (@owner, @team, @user, @role, @now) " +
                "ON CONFLICT (owner_id, team_id, user_id) DO UPDATE SET role = EXCLUDED.role, updated_at = EXCLUDED.updated_at",
                ("owner", ownerId),
                ("team", teamId),
                ("user", userId),
                ("role", role.ToString()),
                ("now", now));
            await command.ExecuteNonQueryAsync(cancellationToken);
            return 0;
        });

    public Task<IReadOnlyList<InvitationMemberRecord>> MembersAsync(
        Guid ownerId, InvitationTarget target, Guid targetId, CancellationToken cancellationToken) =>
        WithConnectionAsync<IReadOnlyList<InvitationMemberRecord>>(async connection =>
        {
            await using var command = PostgresSyncStore.Command(
                connection,
                null,
                "SELECT m.invitation_id, m.user_id, m.display_name, m.joined_at " +
                "FROM alfariq.invitation_members m JOIN alfariq.invitations i ON i.id = m.invitation_id " +
                "WHERE i.owner_id = @owner AND i.target = @target AND i.target_id = @targetId " +
                "ORDER BY m.joined_at DESC, m.user_id LIMIT 500",
                ("owner", ownerId),
                ("target", target.ToString()),
                ("targetId", targetId));
            var list = new List<InvitationMemberRecord>();
            await using var reader = await command.ExecuteReaderAsync(cancellationToken);
            while (await reader.ReadAsync(cancellationToken))
            {
                list.Add(new InvitationMemberRecord(
                    reader.GetGuid(0), reader.GetGuid(1), reader.GetString(2), reader.GetFieldValue<DateTimeOffset>(3)));
            }

            return list;
        });

    public Task<int> PurgeAsync(
        Guid ownerId, InvitationTarget target, Guid targetId, DateTimeOffset before, CancellationToken cancellationToken) =>
        WithConnectionAsync(async connection =>
        {
            // « uses = 0 » : un lien utilisé garde ses adhésions (clé étrangère en cascade), on ne le supprime pas.
            await using var command = PostgresSyncStore.Command(
                connection,
                null,
                "DELETE FROM alfariq.invitations WHERE owner_id = @owner AND target = @target AND target_id = @targetId " +
                "AND uses = 0 AND ((revoked_at IS NOT NULL AND revoked_at < @before) OR expires_at < @before)",
                ("owner", ownerId),
                ("target", target.ToString()),
                ("targetId", targetId),
                ("before", before));
            return await command.ExecuteNonQueryAsync(cancellationToken);
        });

    public Task<bool> RevokeAsync(Guid ownerId, Guid id, DateTimeOffset now, CancellationToken cancellationToken) =>
        WithConnectionAsync(async connection =>
        {
            await using var command = PostgresSyncStore.Command(
                connection,
                null,
                "UPDATE alfariq.invitations SET revoked_at = COALESCE(revoked_at, @now) " +
                "WHERE id = @id AND owner_id = @owner",
                ("now", now),
                ("id", id),
                ("owner", ownerId));
            return await command.ExecuteNonQueryAsync(cancellationToken) > 0;
        });

    public Task<AcceptResult> AcceptAsync(
        string tokenHash, Guid userId, string displayName, DateTimeOffset now, CancellationToken cancellationToken) =>
        WithConnectionAsync(async connection =>
        {
            await using var transaction = await connection.BeginTransactionAsync(
                IsolationLevel.ReadCommitted, cancellationToken);

            // Le verrou de la ligne tient jusqu'à la fin de la transaction : une autre personne qui arrive en même
            // temps attend ici, puis voit le compteur à jour.
            InvitationRecord? invitation;
            await using (var find = PostgresSyncStore.Command(
                connection,
                transaction,
                $"SELECT {Columns} FROM alfariq.invitations WHERE token_hash = @hash FOR UPDATE",
                ("hash", tokenHash)))
            await using (var reader = await find.ExecuteReaderAsync(cancellationToken))
            {
                invitation = await reader.ReadAsync(cancellationToken) ? Read(reader) : null;
            }

            if (invitation is null)
            {
                return new AcceptResult(AcceptOutcome.NotFound, null, null);
            }

            if (invitation.OwnerId == userId)
            {
                return new AcceptResult(AcceptOutcome.Own, invitation, null);
            }

            await using (var existing = PostgresSyncStore.Command(
                connection,
                transaction,
                "SELECT joined_at FROM alfariq.invitation_members WHERE invitation_id = @id AND user_id = @user",
                ("id", invitation.Id),
                ("user", userId)))
            await using (var joined = await existing.ExecuteReaderAsync(cancellationToken))
            {
                if (await joined.ReadAsync(cancellationToken))
                {
                    return new AcceptResult(
                        AcceptOutcome.AlreadyMember, invitation, joined.GetFieldValue<DateTimeOffset>(0));
                }
            }

            var refusal = InvitationRules.StatusOf(
                now, invitation.ExpiresAt, invitation.RevokedAt, invitation.Uses, invitation.MaxUses) switch
            {
                InvitationStatus.Revoked => AcceptOutcome.Revoked,
                InvitationStatus.Expired => AcceptOutcome.Expired,
                InvitationStatus.Full => AcceptOutcome.Full,
                _ => AcceptOutcome.Joined,
            };
            if (refusal != AcceptOutcome.Joined)
            {
                return new AcceptResult(refusal, invitation, null);
            }

            await using (var insert = PostgresSyncStore.Command(
                connection,
                transaction,
                "INSERT INTO alfariq.invitation_members (invitation_id, user_id, display_name, joined_at) " +
                "VALUES (@id, @user, @name, @now)",
                ("id", invitation.Id),
                ("user", userId),
                ("name", displayName),
                ("now", now)))
            {
                await insert.ExecuteNonQueryAsync(cancellationToken);
            }

            await using (var count = PostgresSyncStore.Command(
                connection,
                transaction,
                "UPDATE alfariq.invitations SET uses = uses + 1 WHERE id = @id",
                ("id", invitation.Id)))
            {
                await count.ExecuteNonQueryAsync(cancellationToken);
            }

            // Entrer par une nouvelle invitation efface une réponse définitive : c'est la « autre invitation » qui permet
            // de répondre de nouveau (US-027).
            await using (var reset = PostgresSyncStore.Command(
                connection,
                transaction,
                "DELETE FROM alfariq.rsvp_responses WHERE owner_id = @owner AND target_id = @targetId " +
                "AND user_id = @user AND response IN ('No', 'Withdrawn', 'Removed')",
                ("owner", invitation.OwnerId),
                ("targetId", invitation.TargetId),
                ("user", userId)))
            {
                await reset.ExecuteNonQueryAsync(cancellationToken);
            }

            await transaction.CommitAsync(cancellationToken);
            return new AcceptResult(AcceptOutcome.Joined, invitation with { Uses = invitation.Uses + 1 }, now);
        });

    public Task<IReadOnlyList<(InvitationRecord Invitation, DateTimeOffset JoinedAt)>> JoinedAsync(
        Guid userId, CancellationToken cancellationToken) =>
        WithConnectionAsync<IReadOnlyList<(InvitationRecord, DateTimeOffset)>>(async connection =>
        {
            await using var command = PostgresSyncStore.Command(
                connection,
                null,
                "SELECT i.id, i.owner_id, i.token_hash, i.target, i.target_id, i.title, i.starts_at, i.location, " +
                "i.max_uses, i.uses, i.expires_at, i.created_at, i.revoked_at, i.role, i.starts_offset_minutes, m.joined_at " +
                "FROM alfariq.invitation_members m JOIN alfariq.invitations i ON i.id = m.invitation_id " +
                "WHERE m.user_id = @user ORDER BY m.joined_at DESC, i.id LIMIT 200",
                ("user", userId));
            var list = new List<(InvitationRecord, DateTimeOffset)>();
            await using var reader = await command.ExecuteReaderAsync(cancellationToken);
            while (await reader.ReadAsync(cancellationToken))
            {
                list.Add((Read(reader), reader.GetFieldValue<DateTimeOffset>(15)));
            }

            return list;
        });

    public Task SaveSnapshotAsync(SnapshotRecord snapshot, CancellationToken cancellationToken) =>
        WithConnectionAsync(async connection =>
        {
            await using var command = PostgresSyncStore.Command(
                connection,
                null,
                "INSERT INTO alfariq.shared_snapshots (owner_id, target, target_id, content, published_at) " +
                "VALUES (@owner, @target, @targetId, @content, @published) " +
                "ON CONFLICT (owner_id, target, target_id) " +
                "DO UPDATE SET content = EXCLUDED.content, published_at = EXCLUDED.published_at",
                ("owner", snapshot.OwnerId),
                ("target", snapshot.Target.ToString()),
                ("targetId", snapshot.TargetId),
                ("content", snapshot.Content),
                ("published", snapshot.PublishedAt));
            await command.ExecuteNonQueryAsync(cancellationToken);
            return 0;
        });

    public Task<bool> DeleteSnapshotAsync(
        Guid ownerId, InvitationTarget target, Guid targetId, CancellationToken cancellationToken) =>
        WithConnectionAsync(async connection =>
        {
            await using var command = PostgresSyncStore.Command(
                connection,
                null,
                "DELETE FROM alfariq.shared_snapshots " +
                "WHERE owner_id = @owner AND target = @target AND target_id = @targetId",
                ("owner", ownerId),
                ("target", target.ToString()),
                ("targetId", targetId));
            return await command.ExecuteNonQueryAsync(cancellationToken) > 0;
        });

    public Task<SnapshotRecord?> GetSnapshotAsync(
        Guid ownerId, InvitationTarget target, Guid targetId, CancellationToken cancellationToken) =>
        WithConnectionAsync(async connection =>
        {
            await using var command = PostgresSyncStore.Command(
                connection,
                null,
                "SELECT content, published_at FROM alfariq.shared_snapshots " +
                "WHERE owner_id = @owner AND target = @target AND target_id = @targetId",
                ("owner", ownerId),
                ("target", target.ToString()),
                ("targetId", targetId));
            await using var reader = await command.ExecuteReaderAsync(cancellationToken);
            return await reader.ReadAsync(cancellationToken)
                ? new SnapshotRecord(
                    ownerId, target, targetId, reader.GetString(0), reader.GetFieldValue<DateTimeOffset>(1))
                : null;
        });

    public Task<PublicMatchRecord?> GetPublicMatchAsync(Guid ownerId, Guid matchId, CancellationToken cancellationToken) =>
        WithConnectionAsync(async connection =>
        {
            await using var command = PostgresSyncStore.Command(
                connection,
                null,
                "SELECT token_hash, content, published_at FROM alfariq.public_matches " +
                "WHERE owner_id = @owner AND match_id = @match",
                ("owner", ownerId),
                ("match", matchId));
            await using var reader = await command.ExecuteReaderAsync(cancellationToken);
            return await reader.ReadAsync(cancellationToken)
                ? new PublicMatchRecord(
                    ownerId, matchId, reader.GetString(0), reader.GetString(1), reader.GetFieldValue<DateTimeOffset>(2))
                : null;
        });

    public Task<PublicMatchRecord?> FindPublicMatchByHashAsync(string tokenHash, CancellationToken cancellationToken) =>
        WithConnectionAsync(async connection =>
        {
            await using var command = PostgresSyncStore.Command(
                connection,
                null,
                "SELECT owner_id, match_id, content, published_at FROM alfariq.public_matches WHERE token_hash = @hash",
                ("hash", tokenHash));
            await using var reader = await command.ExecuteReaderAsync(cancellationToken);
            return await reader.ReadAsync(cancellationToken)
                ? new PublicMatchRecord(
                    reader.GetGuid(0), reader.GetGuid(1), tokenHash, reader.GetString(2), reader.GetFieldValue<DateTimeOffset>(3))
                : null;
        });

    public Task SavePublicMatchAsync(PublicMatchRecord page, CancellationToken cancellationToken) =>
        WithConnectionAsync(async connection =>
        {
            await using var command = PostgresSyncStore.Command(
                connection,
                null,
                "INSERT INTO alfariq.public_matches (owner_id, match_id, token_hash, content, published_at) " +
                "VALUES (@owner, @match, @hash, @content, @published) " +
                "ON CONFLICT (owner_id, match_id) DO UPDATE SET token_hash = EXCLUDED.token_hash, " +
                "content = EXCLUDED.content, published_at = EXCLUDED.published_at",
                ("owner", page.OwnerId),
                ("match", page.MatchId),
                ("hash", page.TokenHash),
                ("content", page.Content),
                ("published", page.PublishedAt));
            await command.ExecuteNonQueryAsync(cancellationToken);
            return 0;
        });

    public Task<bool> DeletePublicMatchAsync(Guid ownerId, Guid matchId, CancellationToken cancellationToken) =>
        WithConnectionAsync(async connection =>
        {
            await using var command = PostgresSyncStore.Command(
                connection,
                null,
                "DELETE FROM alfariq.public_matches WHERE owner_id = @owner AND match_id = @match",
                ("owner", ownerId),
                ("match", matchId));
            return await command.ExecuteNonQueryAsync(cancellationToken) > 0;
        });

    public Task<IReadOnlyList<RsvpRecord>> ListRsvpAsync(
        Guid ownerId, Guid targetId, CancellationToken cancellationToken) =>
        WithConnectionAsync<IReadOnlyList<RsvpRecord>>(async connection =>
        {
            await using var command = PostgresSyncStore.Command(
                connection,
                null,
                "SELECT user_id, response, answered_at FROM alfariq.rsvp_responses " +
                "WHERE owner_id = @owner AND target_id = @targetId ORDER BY answered_at, user_id LIMIT 1000",
                ("owner", ownerId),
                ("targetId", targetId));
            var list = new List<RsvpRecord>();
            await using var reader = await command.ExecuteReaderAsync(cancellationToken);
            while (await reader.ReadAsync(cancellationToken))
            {
                list.Add(new RsvpRecord(
                    ownerId,
                    targetId,
                    reader.GetGuid(0),
                    Enum.Parse<RsvpResponse>(reader.GetString(1)),
                    reader.GetFieldValue<DateTimeOffset>(2)));
            }

            return list;
        });

    public Task<RsvpRecord?> GetRsvpAsync(
        Guid ownerId, Guid targetId, Guid userId, CancellationToken cancellationToken) =>
        WithConnectionAsync(async connection =>
        {
            await using var command = PostgresSyncStore.Command(
                connection,
                null,
                "SELECT response, answered_at FROM alfariq.rsvp_responses " +
                "WHERE owner_id = @owner AND target_id = @targetId AND user_id = @user",
                ("owner", ownerId),
                ("targetId", targetId),
                ("user", userId));
            await using var reader = await command.ExecuteReaderAsync(cancellationToken);
            return await reader.ReadAsync(cancellationToken)
                ? new RsvpRecord(
                    ownerId,
                    targetId,
                    userId,
                    Enum.Parse<RsvpResponse>(reader.GetString(0)),
                    reader.GetFieldValue<DateTimeOffset>(1))
                : null;
        });

    public Task<RsvpResponse?> SaveRsvpAsync(
        RsvpRecord record,
        IReadOnlyCollection<RsvpResponse> allowedPrevious,
        int? capacity,
        IReadOnlyCollection<Guid> excluded,
        CancellationToken cancellationToken) =>
        WithConnectionAsync(async connection =>
        {
            await using var transaction = await connection.BeginTransactionAsync(
                IsolationLevel.ReadCommitted, cancellationToken);
            await LockMatchAsync(connection, transaction, record.OwnerId, record.TargetId, cancellationToken);

            // Sous le verrou, la place se compte puis s'écrit : la dernière place ne va qu'à une personne. Les autres
            // « Je viens » vont en liste d'attente, dans l'ordre d'arrivée.
            var response = record.Response;
            if (response == RsvpResponse.Yes && capacity is { } limit)
            {
                await using var count = PostgresSyncStore.Command(
                    connection,
                    transaction,
                    "SELECT count(*) FROM alfariq.rsvp_responses WHERE owner_id = @owner AND target_id = @targetId " +
                    "AND response = 'Yes' AND user_id <> @user AND user_id <> ALL(@excluded)",
                    ("owner", record.OwnerId),
                    ("targetId", record.TargetId),
                    ("user", record.UserId),
                    ("excluded", excluded.ToArray()));
                var taken = Convert.ToInt32(await count.ExecuteScalarAsync(cancellationToken));
                if (taken >= limit)
                {
                    response = RsvpResponse.Waiting;
                }
            }

            // Une seule instruction : la réponse n'est écrite que si l'actuelle est l'une des permises. Deux appuis
            // en même temps ne peuvent donc pas se croiser.
            await using var command = PostgresSyncStore.Command(
                connection,
                transaction,
                "INSERT INTO alfariq.rsvp_responses (owner_id, target_id, user_id, response, answered_at) " +
                "VALUES (@owner, @targetId, @user, @response, @answered) " +
                "ON CONFLICT (owner_id, target_id, user_id) DO UPDATE " +
                "SET response = EXCLUDED.response, answered_at = EXCLUDED.answered_at " +
                "WHERE alfariq.rsvp_responses.response = ANY(@allowed)",
                ("owner", record.OwnerId),
                ("targetId", record.TargetId),
                ("user", record.UserId),
                ("response", response.ToString()),
                ("answered", record.AnsweredAt),
                ("allowed", allowedPrevious.Select(item => item.ToString()).ToArray()));
            var written = await command.ExecuteNonQueryAsync(cancellationToken) > 0;
            await transaction.CommitAsync(cancellationToken);
            return written ? response : (RsvpResponse?)null;
        });

    public Task<IReadOnlyList<Guid>> PromoteWaitingAsync(
        Guid ownerId, Guid targetId, int capacity, int? max, IReadOnlyCollection<Guid> excluded, CancellationToken cancellationToken) =>
        WithConnectionAsync<IReadOnlyList<Guid>>(async connection =>
        {
            await using var transaction = await connection.BeginTransactionAsync(
                IsolationLevel.ReadCommitted, cancellationToken);
            await LockMatchAsync(connection, transaction, ownerId, targetId, cancellationToken);

            // Les premiers arrivés d'abord ; à égalité, l'identifiant départage pour que l'ordre soit stable.
            await using var command = PostgresSyncStore.Command(
                connection,
                transaction,
                "UPDATE alfariq.rsvp_responses SET response = 'Yes' WHERE owner_id = @owner AND target_id = @targetId " +
                "AND response = 'Waiting' AND (user_id = ANY(@excluded) OR user_id IN (" +
                "SELECT user_id FROM alfariq.rsvp_responses " +
                "WHERE owner_id = @owner AND target_id = @targetId AND response = 'Waiting' AND user_id <> ALL(@excluded) " +
                "ORDER BY answered_at, user_id " +
                "LIMIT LEAST(@max, GREATEST(0, @capacity - (SELECT count(*) FROM alfariq.rsvp_responses " +
                "WHERE owner_id = @owner AND target_id = @targetId AND response = 'Yes' AND user_id <> ALL(@excluded)))))) " +
                "RETURNING user_id",
                ("owner", ownerId),
                ("targetId", targetId),
                ("capacity", capacity),
                ("max", max ?? int.MaxValue),
                ("excluded", excluded.ToArray()));
            var promoted = new List<Guid>();
            await using (var reader = await command.ExecuteReaderAsync(cancellationToken))
            {
                while (await reader.ReadAsync(cancellationToken))
                {
                    promoted.Add(reader.GetGuid(0));
                }
            }

            await transaction.CommitAsync(cancellationToken);
            return promoted;
        });

    // Un verrou par match, tenu jusqu'à la fin de la transaction : compter les places et les écrire ne se croise pas.
    private static async Task LockMatchAsync(
        System.Data.Common.DbConnection connection,
        System.Data.Common.DbTransaction transaction,
        Guid ownerId,
        Guid targetId,
        CancellationToken cancellationToken)
    {
        await using var lockCommand = PostgresSyncStore.Command(
            connection,
            transaction,
            "SELECT pg_advisory_xact_lock(hashtextextended(@key, 0))",
            ("key", $"rsvp:{ownerId}:{targetId}"));
        await lockCommand.ExecuteNonQueryAsync(cancellationToken);
    }

    public Task<IReadOnlyList<Guid>> RemoveMaybesAsync(
        Guid ownerId, Guid targetId, DateTimeOffset now, CancellationToken cancellationToken) =>
        WithConnectionAsync<IReadOnlyList<Guid>>(async connection =>
        {
            await using var command = PostgresSyncStore.Command(
                connection,
                null,
                "UPDATE alfariq.rsvp_responses SET response = 'Removed', answered_at = @now " +
                "WHERE owner_id = @owner AND target_id = @targetId AND response = 'Maybe' RETURNING user_id",
                ("now", now),
                ("owner", ownerId),
                ("targetId", targetId));
            var removed = new List<Guid>();
            await using var reader = await command.ExecuteReaderAsync(cancellationToken);
            while (await reader.ReadAsync(cancellationToken))
            {
                removed.Add(reader.GetGuid(0));
            }

            return removed;
        });

    public Task<MemberView?> MemberViewAsync(Guid userId, Guid invitationId, CancellationToken cancellationToken) =>
        WithConnectionAsync(async connection =>
        {
            // Le lien n'est rendu que si cette personne y est entrée : elle ne lit rien d'autre.
            InvitationRecord? invitation;
            await using (var find = PostgresSyncStore.Command(
                connection,
                null,
                "SELECT i.id, i.owner_id, i.token_hash, i.target, i.target_id, i.title, i.starts_at, i.location, " +
                "i.max_uses, i.uses, i.expires_at, i.created_at, i.revoked_at, i.role, i.starts_offset_minutes " +
                "FROM alfariq.invitations i JOIN alfariq.invitation_members m ON m.invitation_id = i.id " +
                "WHERE i.id = @id AND m.user_id = @user",
                ("id", invitationId),
                ("user", userId)))
            await using (var reader = await find.ExecuteReaderAsync(cancellationToken))
            {
                invitation = await reader.ReadAsync(cancellationToken) ? Read(reader) : null;
            }

            if (invitation is null)
            {
                return null;
            }

            await using var snapshot = PostgresSyncStore.Command(
                connection,
                null,
                "SELECT content, published_at FROM alfariq.shared_snapshots " +
                "WHERE owner_id = @owner AND target = @target AND target_id = @targetId",
                ("owner", invitation.OwnerId),
                ("target", invitation.Target.ToString()),
                ("targetId", invitation.TargetId));
            await using var snapshotReader = await snapshot.ExecuteReaderAsync(cancellationToken);
            var record = await snapshotReader.ReadAsync(cancellationToken)
                ? new SnapshotRecord(
                    invitation.OwnerId,
                    invitation.Target,
                    invitation.TargetId,
                    snapshotReader.GetString(0),
                    snapshotReader.GetFieldValue<DateTimeOffset>(1))
                : null;
            return (MemberView?)new MemberView(invitation, record);
        });

    public Task<bool> LeaveAsync(Guid userId, Guid invitationId, CancellationToken cancellationToken) =>
        WithConnectionAsync(async connection =>
        {
            await using var transaction = await connection.BeginTransactionAsync(
                IsolationLevel.ReadCommitted, cancellationToken);

            // Le même verrou que l'acceptation : le compteur de places reste juste si l'on part et l'on arrive en
            // même temps.
            await using (var lockRow = PostgresSyncStore.Command(
                connection,
                transaction,
                "SELECT id FROM alfariq.invitations WHERE id = @id FOR UPDATE",
                ("id", invitationId)))
            await using (var locked = await lockRow.ExecuteReaderAsync(cancellationToken))
            {
                if (!await locked.ReadAsync(cancellationToken))
                {
                    return false;
                }
            }

            int removed;
            await using (var delete = PostgresSyncStore.Command(
                connection,
                transaction,
                "DELETE FROM alfariq.invitation_members WHERE invitation_id = @id AND user_id = @user",
                ("id", invitationId),
                ("user", userId)))
            {
                removed = await delete.ExecuteNonQueryAsync(cancellationToken);
            }

            if (removed == 0)
            {
                return false;
            }

            await using (var count = PostgresSyncStore.Command(
                connection,
                transaction,
                "UPDATE alfariq.invitations SET uses = uses - 1 WHERE id = @id AND uses > 0",
                ("id", invitationId)))
            {
                await count.ExecuteNonQueryAsync(cancellationToken);
            }

            await transaction.CommitAsync(cancellationToken);
            return true;
        });

    private static InvitationRecord Read(DbDataReader reader) => new(
        reader.GetGuid(0),
        reader.GetGuid(1),
        reader.GetString(2),
        Enum.Parse<InvitationTarget>(reader.GetString(3)),
        reader.GetGuid(4),
        reader.GetString(5),
        reader.IsDBNull(6) ? null : reader.GetFieldValue<DateTimeOffset>(6),
        reader.IsDBNull(7) ? null : reader.GetString(7),
        reader.GetInt32(8),
        reader.GetInt32(9),
        reader.GetFieldValue<DateTimeOffset>(10),
        reader.GetFieldValue<DateTimeOffset>(11),
        reader.IsDBNull(12) ? null : reader.GetFieldValue<DateTimeOffset>(12),
        Enum.Parse<TeamRole>(reader.GetString(13)),
        reader.IsDBNull(14) ? null : reader.GetInt32(14));

    private async Task<T> WithConnectionAsync<T>(Func<DbConnection, Task<T>> action)
    {
        await _db.Database.OpenConnectionAsync();
        try
        {
            return await action(_db.Database.GetDbConnection());
        }
        finally
        {
            await _db.Database.CloseConnectionAsync();
        }
    }
}
