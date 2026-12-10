using System.Collections.Concurrent;

namespace Food.Services.SupportChat;

/// <summary>Active SignalR connections in this application instance.</summary>
public sealed class SupportPresence
{
    private readonly ConcurrentDictionary<long, int> _connections = new();
    private readonly ConcurrentDictionary<string, long> _members = new();
    private readonly ConcurrentDictionary<string, byte> _admins = new();

    public bool Connect(string connectionId, long userId, bool admin)
    {
        _members[connectionId] = userId;
        if (admin) _admins[connectionId] = 1;
        return _connections.AddOrUpdate(userId, 1, (_, old) => old + 1) == 1;
    }

    public (long UserId, bool Admin, bool WentOffline) Disconnect(string connectionId)
    {
        if (!_members.TryRemove(connectionId, out var userId)) return (0, false, false);
        var admin = _admins.TryRemove(connectionId, out _);
        var count = _connections.AddOrUpdate(userId, 0, (_, old) => Math.Max(old - 1, 0));
        if (count == 0) ((ICollection<KeyValuePair<long, int>>)_connections).Remove(new KeyValuePair<long, int>(userId, 0));
        return (userId, admin, count == 0);
    }

    public bool IsOnline(long userId) => _connections.TryGetValue(userId, out var count) && count > 0;
    public bool SupportOnline => !_admins.IsEmpty;
}
