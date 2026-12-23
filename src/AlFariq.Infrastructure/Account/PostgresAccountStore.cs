using System.Data;
using System.Data.Common;
using System.Text.Json;
using AlFariq.Domain;
using Microsoft.EntityFrameworkCore;

namespace AlFariq.Infrastructure;

/// <summary><see cref="IAccountStore"/> sur PostgreSQL, en SQL direct comme les autres magasins.</summary>
public sealed class PostgresAccountStore : IAccountStore
{
    private readonly AlFariqDbContext _db;

    public PostgresAccountStore(AlFariqDbContext db) => _db = db;

    public Task<AccountExport> ExportAsync(Guid userId, DateTimeOffset now, CancellationToken cancellationToken) =>
        WithConnectionAsync(async connection =>
        {
            var invitations = await ReadAsync(
                connection,
                "SELECT id, target, target_id, title, starts_at, location, max_uses, uses, expires_at, created_at, revoked_at, role " +
                "FROM alfariq.invitations WHERE owner_id = @u ORDER BY created_at",
                reader => new ExportedInvitation(
                    reader.GetGuid(0), reader.GetString(1), reader.GetGuid(2), reader.GetString(3),
                    reader.IsDBNull(4) ? null : reader.GetFieldValue<DateTimeOffset>(4),
                    reader.IsDBNull(5) ? null : reader.GetString(5), reader.GetInt32(6), reader.GetInt32(7),
                    reader.GetFieldValue<DateTimeOffset>(8), reader.GetFieldValue<DateTimeOffset>(9),
                    reader.IsDBNull(10) ? null : reader.GetFieldValue<DateTimeOffset>(10), reader.GetString(11)),
                userId,
                cancellationToken);
            var memberships = await ReadAsync(
                connection,
                "SELECT i.id, i.target, i.target_id, i.title, m.display_name, m.joined_at FROM alfariq.invitation_members m " +
                "JOIN alfariq.invitations i ON i.id = m.invitation_id WHERE m.user_id = @u ORDER BY m.joined_at",
                reader => new ExportedMembership(
                    reader.GetGuid(0), reader.GetString(1), reader.GetGuid(2), reader.GetString(3), reader.GetString(4),
                    reader.GetFieldValue<DateTimeOffset>(5)),
                userId,
                cancellationToken);
            var answers = await ReadAsync(
                connection,
                "SELECT target_id, response, answered_at FROM alfariq.rsvp_responses WHERE user_id = @u ORDER BY answered_at",
                reader => new ExportedAnswer(reader.GetGuid(0), reader.GetString(1), reader.GetFieldValue<DateTimeOffset>(2)),
                userId,
                cancellationToken);
            var notifications = await ReadAsync(
                connection,
                "SELECT type, target, target_id, title, actor, response, created_at, read_at FROM alfariq.notifications " +
                "WHERE user_id = @u ORDER BY created_at",
                reader => new ExportedNotification(
                    reader.GetString(0), reader.GetString(1), reader.GetGuid(2), reader.GetString(3),
                    reader.IsDBNull(4) ? null : reader.GetString(4), reader.IsDBNull(5) ? null : reader.GetString(5),
                    reader.GetFieldValue<DateTimeOffset>(6),
                    reader.IsDBNull(7) ? null : reader.GetFieldValue<DateTimeOffset>(7)),
                userId,
                cancellationToken);
            var shares = await ReadAsync(
                connection,
                "SELECT target, target_id, content, published_at FROM alfariq.shared_snapshots WHERE owner_id = @u ORDER BY published_at",
                reader => new ExportedShare(
                    reader.GetString(0), reader.GetGuid(1), Json(reader.GetString(2)), reader.GetFieldValue<DateTimeOffset>(3)),
                userId,
                cancellationToken);
            var pages = await ReadAsync(
                connection,
                "SELECT match_id, content, published_at FROM alfariq.public_matches WHERE owner_id = @u ORDER BY published_at",
                reader => new ExportedPublicPage(
                    reader.GetGuid(0), Json(reader.GetString(1)), reader.GetFieldValue<DateTimeOffset>(2)),
                userId,
                cancellationToken);
            var roles = await ReadAsync(
                connection,
                "SELECT team_id, role, updated_at FROM alfariq.team_roles WHERE user_id = @u ORDER BY updated_at",
                reader => new ExportedRole(reader.GetGuid(0), reader.GetString(1), reader.GetFieldValue<DateTimeOffset>(2)),
                userId,
                cancellationToken);
            var journal = await ReadAsync(
                connection,
                "SELECT target, target_id, kind, value, at FROM alfariq.team_journal WHERE actor_id = @u ORDER BY at",
                reader => new ExportedJournalLine(
                    reader.GetString(0), reader.GetGuid(1), reader.GetString(2),
                    reader.IsDBNull(3) ? null : reader.GetString(3), reader.GetFieldValue<DateTimeOffset>(4)),
                userId,
                cancellationToken);
            var records = await ReadAsync(
                connection,
                "SELECT store, id, payload::text, updated_at, deleted_at IS NOT NULL FROM alfariq.sync_records " +
                "WHERE user_id = @u ORDER BY store, updated_at",
                reader => new ExportedRecord(
                    reader.GetString(0), reader.GetGuid(1), Json(reader.GetString(2)),
                    reader.GetFieldValue<DateTimeOffset>(3), reader.GetBoolean(4)),
                userId,
                cancellationToken);
            return new AccountExport(
                userId, now, invitations, memberships, answers, notifications, shares, pages, roles, journal, records);
        });

    public Task<AccountDeleted> DeleteAsync(Guid userId, CancellationToken cancellationToken) =>
        WithConnectionAsync(async connection =>
        {
            await using var transaction = await connection.BeginTransactionAsync(IsolationLevel.ReadCommitted, cancellationToken);
            async Task<int> RunAsync(string sql, params (string Name, object? Value)[] parameters)
            {
                await using var command = PostgresSyncStore.Command(connection, transaction, sql, parameters);
                return await command.ExecuteNonQueryAsync(cancellationToken);
            }

            async Task<List<Guid>> GuidsAsync(string sql, params (string Name, object? Value)[] parameters)
            {
                await using var command = PostgresSyncStore.Command(connection, transaction, sql, parameters);
                var list = new List<Guid>();
                await using var reader = await command.ExecuteReaderAsync(cancellationToken);
                while (await reader.ReadAsync(cancellationToken))
                {
                    list.Add(reader.GetGuid(0));
                }

                return list;
            }

            // Une suppression à la fois par compte : un second appel attend le premier, puis ne trouve plus rien.
            await RunAsync("SELECT pg_advisory_xact_lock(hashtextextended(@key, 0))", ("key", $"account:{userId}"));
            var user = ("u", (object?)userId);

            var teams = await GuidsAsync(
                "SELECT target_id FROM alfariq.invitations WHERE owner_id = @u AND target = 'Team' " +
                "UNION SELECT target_id FROM alfariq.shared_snapshots WHERE owner_id = @u AND target = 'Team' " +
                "UNION SELECT team_id FROM alfariq.team_roles WHERE owner_id = @u " +
                "UNION SELECT team_id FROM alfariq.team_roster_state WHERE owner_id = @u " +
                "UNION SELECT team_id FROM alfariq.team_fixtures_state WHERE owner_id = @u",
                user);
            var matches = (await GuidsAsync(
                "SELECT target_id FROM alfariq.invitations WHERE owner_id = @u AND target = 'Match' " +
                "UNION SELECT target_id FROM alfariq.shared_snapshots WHERE owner_id = @u AND target = 'Match' " +
                "UNION SELECT match_id FROM alfariq.public_matches WHERE owner_id = @u",
                user)).Count;

            var transferred = 0;
            foreach (var team in teams)
            {
                // Le premier organisateur arrivé, encore membre, reprend l'équipe ; l'entraîneur et les joueurs, non.
                var successors = await GuidsAsync(
                    "SELECT r.user_id FROM alfariq.team_roles r " +
                    "WHERE r.owner_id = @u AND r.team_id = @t AND r.role = 'Organizer' AND r.user_id <> @u " +
                    "AND EXISTS (SELECT 1 FROM alfariq.invitation_members m JOIN alfariq.invitations i ON i.id = m.invitation_id " +
                    "WHERE m.user_id = r.user_id AND i.owner_id = @u AND i.target = 'Team' AND i.target_id = @t) " +
                    "ORDER BY r.updated_at, r.user_id LIMIT 1",
                    user,
                    ("t", team));
                if (successors.Count == 0)
                {
                    continue;
                }

                var next = ("n", (object?)successors[0]);
                var scope = new (string, object?)[] { user, next, ("t", team) };
                string? name = null;
                await using (var lookup = PostgresSyncStore.Command(
                    connection,
                    transaction,
                    "SELECT m.display_name FROM alfariq.invitation_members m JOIN alfariq.invitations i ON i.id = m.invitation_id " +
                    "WHERE m.user_id = @n AND i.owner_id = @u AND i.target = 'Team' AND i.target_id = @t LIMIT 1",
                    scope))
                {
                    name = await lookup.ExecuteScalarAsync(cancellationToken) as string;
                }

                // Le nouveau propriétaire n'est plus « membre » de sa propre équipe : sa place se libère.
                await RunAsync(
                    "WITH gone AS (DELETE FROM alfariq.invitation_members WHERE user_id = @n AND invitation_id IN " +
                    "(SELECT id FROM alfariq.invitations WHERE owner_id = @u AND target = 'Team' AND target_id = @t) " +
                    "RETURNING invitation_id) UPDATE alfariq.invitations SET uses = GREATEST(0, uses - 1) " +
                    "WHERE id IN (SELECT invitation_id FROM gone)",
                    scope);
                await RunAsync("UPDATE alfariq.invitations SET owner_id = @n WHERE owner_id = @u AND target = 'Team' AND target_id = @t", scope);
                await RunAsync("UPDATE alfariq.shared_snapshots SET owner_id = @n WHERE owner_id = @u AND target = 'Team' AND target_id = @t", scope);
                await RunAsync("DELETE FROM alfariq.team_roles WHERE owner_id = @u AND team_id = @t AND user_id = @n", scope);
                await RunAsync("UPDATE alfariq.team_roles SET owner_id = @n WHERE owner_id = @u AND team_id = @t", scope);
                await RunAsync("UPDATE alfariq.team_journal SET owner_id = @n WHERE owner_id = @u AND target = 'Team' AND target_id = @t", scope);
                await RunAsync("UPDATE alfariq.team_roster SET owner_id = @n WHERE owner_id = @u AND team_id = @t", scope);
                await RunAsync("UPDATE alfariq.team_roster_state SET owner_id = @n WHERE owner_id = @u AND team_id = @t", scope);
                await RunAsync("UPDATE alfariq.team_fixtures SET owner_id = @n WHERE owner_id = @u AND team_id = @t", scope);
                await RunAsync("UPDATE alfariq.team_fixtures_state SET owner_id = @n WHERE owner_id = @u AND team_id = @t", scope);
                // L'ancien propriétaire n'est plus le président de l'effectif partagé.
                await RunAsync("UPDATE alfariq.team_roster SET role = 'Player' WHERE owner_id = @n AND team_id = @t AND role = 'President'", scope);
                await RunAsync(
                    "INSERT INTO alfariq.team_journal (id, owner_id, target, target_id, kind, actor_id, actor_name, subject_name, value, at) " +
                    "VALUES (@id, @n, 'Team', @t, 'OwnerChanged', @nil, NULL, @name, NULL, now())",
                    ("id", Guid.CreateVersion7()), next, ("t", team), ("nil", Guid.Empty), ("name", name));
                transferred++;
            }

            // Ce qui reste au nom du compte : matchs partagés, équipes sans organisateur pour les reprendre.
            foreach (var table in new[]
            {
                "invitations", "shared_snapshots", "rsvp_responses", "team_roles", "team_journal", "team_roster",
                "team_roster_state", "team_fixtures", "team_fixtures_state", "public_matches",
            })
            {
                await RunAsync($"DELETE FROM alfariq.{table} WHERE owner_id = @u", user);
            }

            // Le compte quitte les équipes et matchs des autres, et rend ses places.
            await RunAsync(
                "WITH gone AS (DELETE FROM alfariq.invitation_members WHERE user_id = @u RETURNING invitation_id) " +
                "UPDATE alfariq.invitations SET uses = GREATEST(0, uses - 1) WHERE id IN (SELECT invitation_id FROM gone)",
                user);
            await RunAsync("DELETE FROM alfariq.rsvp_responses WHERE user_id = @u", user);
            await RunAsync("DELETE FROM alfariq.team_roles WHERE user_id = @u", user);
            await RunAsync("DELETE FROM alfariq.notifications WHERE user_id = @u", user);

            // Les traces laissées chez les autres perdent leur auteur.
            await RunAsync(
                "UPDATE alfariq.team_journal SET actor_id = @nil, actor_name = NULL WHERE actor_id = @u", user, ("nil", Guid.Empty));
            await RunAsync(
                "UPDATE alfariq.team_roster SET updated_by = @nil, updated_by_name = NULL WHERE updated_by = @u", user, ("nil", Guid.Empty));
            await RunAsync(
                "UPDATE alfariq.team_fixtures SET updated_by = @nil, updated_by_name = NULL WHERE updated_by = @u", user, ("nil", Guid.Empty));

            foreach (var table in new[] { "sync_records", "sync_cursors", "sync_conflicts" })
            {
                await RunAsync($"DELETE FROM alfariq.{table} WHERE user_id = @u", user);
            }

            await transaction.CommitAsync(cancellationToken);
            return new AccountDeleted(transferred, teams.Count - transferred, matches);
        });

    private static JsonElement Json(string text) => JsonDocument.Parse(text).RootElement.Clone();

    private static async Task<IReadOnlyList<T>> ReadAsync<T>(
        DbConnection connection, string sql, Func<DbDataReader, T> map, Guid userId, CancellationToken cancellationToken)
    {
        await using var command = PostgresSyncStore.Command(connection, null, sql, ("u", userId));
        var list = new List<T>();
        await using var reader = await command.ExecuteReaderAsync(cancellationToken);
        while (await reader.ReadAsync(cancellationToken))
        {
            list.Add(map(reader));
        }

        return list;
    }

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
