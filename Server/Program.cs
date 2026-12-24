using Game.Core;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.EntityFrameworkCore;
using Server;

var builder = WebApplication.CreateBuilder(args);
builder.Services.AddDbContext<ServerDb>(options => options.UseNpgsql(builder.Configuration.GetConnectionString("Db")));

// Every token is signed for one Firebase project. Signature and expiry are checked by default, with the keys Google publishes under the authority.
var firebaseProject = builder.Configuration["Firebase:ProjectId"];
if (string.IsNullOrWhiteSpace(firebaseProject)) throw new InvalidOperationException("Firebase:ProjectId is not set, see docs/server.md.");
builder.Services.AddAuthentication(JwtBearerDefaults.AuthenticationScheme).AddJwtBearer(options =>
{
    options.Authority = $"https://securetoken.google.com/{firebaseProject}";
    options.TokenValidationParameters.ValidIssuer = options.Authority;
    options.Audience = firebaseProject;
    options.MapInboundClaims = false; // keeps the claim name "sub"
});
builder.Services.AddAuthorization();

var limits = builder.Configuration.GetSection("Runs").Get<RunLimits>() ?? new RunLimits();
builder.WebHost.ConfigureKestrel(kestrel => kestrel.Limits.MaxRequestBodySize = limits.RequestBytes);
builder.Services.AddSingleton(limits);
builder.Services.AddSingleton<ReplaySlots>();
builder.Services.AddPerPlayerLimit(limits);

var app = builder.Build();

// Before the server listens: if a migration fails, the health check never answers and Railway keeps the old version running.
await using (var scope = app.Services.CreateAsyncScope())
    await scope.ServiceProvider.GetRequiredService<ServerDb>().Database.MigrateAsync();

// Does not ask the database: Railway restarts the server when this fails, which would not repair a database.
app.MapGet("/health", () => new { GameConfig.RulesVersion });

app.UseRateLimiter();
var v1 = app.MapGroup("/v1").RequireAuthorization();
v1.MapPlayer();
v1.MapTickets();
v1.MapRuns();
v1.MapBoards();

app.Run();
