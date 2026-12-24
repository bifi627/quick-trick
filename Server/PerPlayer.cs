using System.Security.Claims;
using System.Threading.RateLimiting;

namespace Server;

/// <summary>The limit on requests per player and endpoint.</summary>
public static class PerPlayer
{
    public const string Policy = "per player";

    // ponytail: counted in memory, so it starts over with every deploy and counts per server. Fine for one server.
    public static void AddPerPlayerLimit(this IServiceCollection services, RunLimits limits) => services.AddRateLimiter(options =>
    {
        options.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
        options.AddPolicy(Policy, context => RateLimitPartition.GetFixedWindowLimiter(
            (context.User.FindFirstValue("sub"), context.GetEndpoint()?.DisplayName),
            _ => new FixedWindowRateLimiterOptions { PermitLimit = limits.RequestsPerHour, Window = TimeSpan.FromHours(1) }));
    });
}
