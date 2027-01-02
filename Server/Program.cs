using Game.Core;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.EntityFrameworkCore;
using Server;

var builder = WebApplication.CreateBuilder(args);
builder.Services.AddDbContext<ServerDb>(options => options.UseNpgsql(builder.Configuration.GetConnectionString("Db")));

// Every token is signed for one Firebase project. Signature and expiry are checked by default, with the keys Google publishes under the authority.
var firebaseProject = builder.Configuration["Firebase:ProjectId"];
if (string.IsNullOrWhiteSpace(firebaseProject)) throw new InvalidOperationException("Firebase:ProjectId is not set, see docs/server.md.");
void CheckFirebaseToken(JwtBearerOptions options)
{
    options.Authority = $"https://securetoken.google.com/{firebaseProject}";
    options.TokenValidationParameters.ValidIssuer = options.Authority;
    options.Audience = firebaseProject;
    options.MapInboundClaims = false; // keeps the claim name "sub"
}
builder.Services.AddAuthentication(JwtBearerDefaults.AuthenticationScheme)
    .AddJwtBearer(CheckFirebaseToken)
    // The same check for a second token, which one endpoint asks for by itself.
    .AddJwtBearer(PlayerEndpoints.Replaced, options =>
    {
        CheckFirebaseToken(options);
        options.Events = new JwtBearerEvents
        {
            OnMessageReceived = context =>
            {
                context.Token = context.Request.Headers[PlayerEndpoints.Replaced];
                if (string.IsNullOrEmpty(context.Token)) context.NoResult(); // or it would take the one in Authorization
                return Task.CompletedTask;
            },
        };
    });
builder.Services.AddAuthorization();

// Browsers let the web version and the page to delete an account read our answers only if we allow their addresses. Apps do not ask.
string[] webOrigins = builder.Configuration["WebOrigin"] is { } own ? [own] : ["https://play.quicktrick.bifigames.dev", "https://account.quicktrick.bifigames.dev"];
builder.Services.AddCors(options => options.AddDefaultPolicy(policy => policy.WithOrigins(webOrigins)
    .WithMethods("GET", "POST", "PUT", "DELETE").WithHeaders("Authorization", "Content-Type", PlayerEndpoints.Replaced).SetPreflightMaxAge(TimeSpan.FromHours(2))));

var limits = builder.Configuration.GetSection("Runs").Get<RunLimits>() ?? new RunLimits();
builder.WebHost.ConfigureKestrel(kestrel => kestrel.Limits.MaxRequestBodySize = limits.RequestBytes);
builder.Services.AddSingleton(limits);
builder.Services.AddSingleton<ReplaySlots>();
builder.Services.AddSingleton<RefusedReplays>();
builder.Services.AddPerPlayerLimit(limits);
builder.Services.AddMemoryCache();

var app = builder.Build();

// Before the server listens: if a migration fails, the health check never answers and Railway keeps the old version running.
await using (var scope = app.Services.CreateAsyncScope())
    await scope.ServiceProvider.GetRequiredService<ServerDb>().Database.MigrateAsync();

// Does not ask the database: Railway restarts the server when this fails, which would not repair a database.
app.MapGet("/health", () => new { GameConfig.RulesVersion });

// Before the sign-in check, or the browser hides a 401 from the game, which then would not fetch a new token. ASP.NET adds the other two by itself, but too early.
app.UseCors();
app.UseAuthentication();
app.UseAuthorization();
app.UseRateLimiter();
var v1 = app.MapGroup("/v1").RequireAuthorization().RequireRateLimiting(PerPlayer.Policy).AddEndpointFilter(PlayerEndpoints.RefuseDeleted);
v1.MapPlayer();
v1.MapTickets();
v1.MapRuns();
v1.MapBoards();
v1.MapDaily();

app.Run();
