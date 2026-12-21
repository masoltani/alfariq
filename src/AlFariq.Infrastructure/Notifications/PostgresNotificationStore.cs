using System.Data.Common;
using AlFariq.Domain;
using Microsoft.EntityFrameworkCore;

namespace AlFariq.Infrastructure;

/// <summary><see cref="INotificationStore"/> sur PostgreSQL, en SQL direct comme les autres magasins.</summary>
public sealed class PostgresNotificationStore : INotificationStore
{
    private readonly AlFariqDbContext _db;

    public PostgresNotificationStore(AlFariqDbContext db) => _db = db;

    public Task AddAsync(IReadOnlyCollection<NotificationRecord> notifications, CancellationToken cancellationToken) =>
        WithConnectionAsync(async connection =>
        {
            foreach (var notification in notifications)
            {
                await using var insert = PostgresSyncStore.Command(
                    connection,
                    null,
                    "INSERT INTO alfariq.notifications " +
                    "(id, user_id, type, target, target_id, invitation_id, title, actor, response, created_at, read_at) " +
                    "VALUES (@id, @user, @type, @target, @targetId, @invitation, @title, @actor, @response, @created, @read)",
                    ("id", notification.Id),
                    ("user", notification.UserId),
                    ("type", notification.Type.ToString()),
                    ("target", notification.Target.ToString()),
                    ("targetId", notification.TargetId),
                    ("invitation", notification.InvitationId),
                    ("title", notification.Title),
                    ("actor", notification.Actor),
                    ("response", notification.Response?.ToString()),
                    ("created", notification.CreatedAt),
                    ("read", notification.ReadAt));
                await insert.ExecuteNonQueryAsync(cancellationToken);
            }

            // Chaque personne ne garde que les plus récentes : la table ne grossit pas sans fin.
            foreach (var user in notifications.Select(notification => notification.UserId).Distinct())
            {
                await using var trim = PostgresSyncStore.Command(
                    connection,
                    null,
                    "DELETE FROM alfariq.notifications WHERE user_id = @user AND id IN (" +
                    "SELECT id FROM alfariq.notifications WHERE user_id = @user " +
                    "ORDER BY created_at DESC, id DESC OFFSET @kept)",
                    ("user", user),
                    ("kept", NotificationRules.MaxKept));
                await trim.ExecuteNonQueryAsync(cancellationToken);
            }

            return 0;
        });

    public Task<IReadOnlyList<NotificationRecord>> ListAsync(Guid userId, int limit, CancellationToken cancellationToken) =>
        WithConnectionAsync<IReadOnlyList<NotificationRecord>>(async connection =>
        {
            await using var command = PostgresSyncStore.Command(
                connection,
                null,
                "SELECT id, type, target, target_id, invitation_id, title, actor, response, created_at, read_at " +
                "FROM alfariq.notifications WHERE user_id = @user ORDER BY created_at DESC, id DESC LIMIT @limit",
                ("user", userId),
                ("limit", limit));
            var list = new List<NotificationRecord>();
            await using var reader = await command.ExecuteReaderAsync(cancellationToken);
            while (await reader.ReadAsync(cancellationToken))
            {
                list.Add(new NotificationRecord(
                    reader.GetGuid(0),
                    userId,
                    Enum.Parse<NotificationType>(reader.GetString(1)),
                    Enum.Parse<InvitationTarget>(reader.GetString(2)),
                    reader.GetGuid(3),
                    reader.IsDBNull(4) ? null : reader.GetGuid(4),
                    reader.GetString(5),
                    reader.IsDBNull(6) ? null : reader.GetString(6),
                    reader.IsDBNull(7) ? null : Enum.Parse<RsvpResponse>(reader.GetString(7)),
                    reader.GetFieldValue<DateTimeOffset>(8),
                    reader.IsDBNull(9) ? null : reader.GetFieldValue<DateTimeOffset>(9)));
            }

            return list;
        });

    public Task<int> CountUnreadAsync(Guid userId, CancellationToken cancellationToken) =>
        WithConnectionAsync(async connection =>
        {
            await using var command = PostgresSyncStore.Command(
                connection,
                null,
                "SELECT count(*) FROM alfariq.notifications WHERE user_id = @user AND read_at IS NULL",
                ("user", userId));
            return Convert.ToInt32(await command.ExecuteScalarAsync(cancellationToken));
        });

    public Task<int> MarkReadAsync(
        Guid userId, IReadOnlyCollection<Guid>? ids, DateTimeOffset now, CancellationToken cancellationToken) =>
        WithConnectionAsync(async connection =>
        {
            // Toujours « user_id = moi » : on ne marque jamais la notification d'un autre.
            await using var command = PostgresSyncStore.Command(
                connection,
                null,
                "UPDATE alfariq.notifications SET read_at = @now WHERE user_id = @user AND read_at IS NULL " +
                "AND (@all OR id = ANY(@ids))",
                ("now", now),
                ("user", userId),
                ("all", ids is null),
                ("ids", ids?.ToArray() ?? []));
            return await command.ExecuteNonQueryAsync(cancellationToken);
        });

    public Task<int> PurgeAsync(Guid userId, DateTimeOffset before, CancellationToken cancellationToken) =>
        WithConnectionAsync(async connection =>
        {
            await using var command = PostgresSyncStore.Command(
                connection,
                null,
                "DELETE FROM alfariq.notifications WHERE user_id = @user AND created_at < @before",
                ("user", userId),
                ("before", before));
            return await command.ExecuteNonQueryAsync(cancellationToken);
        });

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
