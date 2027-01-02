using System.Threading.RateLimiting;

namespace Server;

/// <summary>What one player or one request may ask of the server. Starting values; the section "Runs" of the configuration overrides them.</summary>
public sealed class RunLimits
{
    /// <summary>The largest request body. A replay is 3 to 6 KB per minute of play and grows by a third in JSON.</summary>
    public int RequestBytes { get; init; } = 256 * 1024;
    public int RunMinutes { get; init; } = 30;
    /// <summary>Replays played at the same time.</summary>
    public int ParallelReplays { get; init; } = 2;
    public int TicketHours { get; init; } = 24;
    /// <summary>Tickets for each player within 24 hours. Without it, a changed app could take many and play only the best track.</summary>
    public int TicketsPerDay { get; init; } = 300;
    /// <summary>Of each player, for each endpoint.</summary>
    public int RequestsPerHour { get; init; } = 300;
    /// <summary>Replays kept of each player within 24 hours: more than 20 hours of play. Without it, one account could fill the database.</summary>
    public int ReplayBytesPerDay { get; init; } = 8 * 1024 * 1024;
    /// <summary>Of each player. A refused replay is not stored, so it does not count above, but it took a slot. The app's own runs are hardly ever refused.</summary>
    public int RefusedReplaysPerHour { get; init; } = 30;
}

/// <summary>Lets <see cref="RunLimits.ParallelReplays"/> replays through at a time.</summary>
public sealed class ReplaySlots(RunLimits limits) : SemaphoreSlim(limits.ParallelReplays);

/// <summary>Counts each player's refused uploads, up to <see cref="RunLimits.RefusedReplaysPerHour"/>.</summary>
// ponytail: in memory like PerPlayer, so it starts over when the server restarts or has slept.
public sealed class RefusedReplays(RunLimits limits) : IDisposable
{
    private readonly PartitionedRateLimiter<int> _limiter = PartitionedRateLimiter.Create<int, int>(player => RateLimitPartition.GetFixedWindowLimiter(player,
        _ => new FixedWindowRateLimiterOptions { PermitLimit = limits.RefusedReplaysPerHour, Window = TimeSpan.FromHours(1) }));

    public void Count(int player) => _limiter.AttemptAcquire(player).Dispose();

    public bool TooMany(int player)
    {
        using var lease = _limiter.AttemptAcquire(player, permitCount: 0); // takes none, only asks
        return !lease.IsAcquired;
    }

    public void Dispose() => _limiter.Dispose();
}
