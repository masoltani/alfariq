using AlFariq.Domain;
using AlFariq.Infrastructure;

namespace AlFariq.Api.Tests;

/// <summary>Un <see cref="INotificationStore"/> en mémoire pour les tests, avec les mêmes règles que PostgreSQL.</summary>
public sealed class InMemoryNotificationStore : INotificationStore
{
    private readonly object _gate = new();
    private readonly List<NotificationRecord> _items = [];

    public IReadOnlyList<NotificationRecord> All
    {
        get
        {
            lock (_gate)
            {
                return _items.ToList();
            }
        }
    }

    public Task AddAsync(IReadOnlyCollection<NotificationRecord> notifications, CancellationToken cancellationToken)
    {
        lock (_gate)
        {
            _items.AddRange(notifications);
            foreach (var user in notifications.Select(notification => notification.UserId).Distinct())
            {
                var surplus = _items.Where(item => item.UserId == user)
                    .OrderByDescending(item => item.CreatedAt)
                    .ThenByDescending(item => item.Id)
                    .Skip(NotificationRules.MaxKept)
                    .ToList();
                _items.RemoveAll(surplus.Contains);
            }
        }

        return Task.CompletedTask;
    }

    public Task<IReadOnlyList<NotificationRecord>> ListAsync(Guid userId, int limit, CancellationToken cancellationToken)
    {
        lock (_gate)
        {
            return Task.FromResult<IReadOnlyList<NotificationRecord>>(_items
                .Where(item => item.UserId == userId)
                .OrderByDescending(item => item.CreatedAt)
                .ThenByDescending(item => item.Id)
                .Take(limit)
                .ToList());
        }
    }

    public Task<int> CountUnreadAsync(Guid userId, CancellationToken cancellationToken)
    {
        lock (_gate)
        {
            return Task.FromResult(_items.Count(item => item.UserId == userId && item.ReadAt is null));
        }
    }

    public Task<int> MarkReadAsync(
        Guid userId, IReadOnlyCollection<Guid>? ids, DateTimeOffset now, CancellationToken cancellationToken)
    {
        lock (_gate)
        {
            var count = 0;
            for (var i = 0; i < _items.Count; i++)
            {
                if (_items[i].UserId == userId && _items[i].ReadAt is null && (ids is null || ids.Contains(_items[i].Id)))
                {
                    _items[i] = _items[i] with { ReadAt = now };
                    count++;
                }
            }

            return Task.FromResult(count);
        }
    }

    public Task<int> PurgeAsync(Guid userId, DateTimeOffset before, CancellationToken cancellationToken)
    {
        lock (_gate)
        {
            return Task.FromResult(_items.RemoveAll(item => item.UserId == userId && item.CreatedAt < before));
        }
    }
}
