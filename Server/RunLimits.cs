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
    /// <summary>Of each player, for each endpoint.</summary>
    public int RequestsPerHour { get; init; } = 300;
    /// <summary>Replays kept of each player within 24 hours: more than 20 hours of play. Without it, one account could fill the database.</summary>
    public int ReplayBytesPerDay { get; init; } = 8 * 1024 * 1024;
}

/// <summary>Lets <see cref="RunLimits.ParallelReplays"/> replays through at a time.</summary>
public sealed class ReplaySlots(RunLimits limits) : SemaphoreSlim(limits.ParallelReplays);
