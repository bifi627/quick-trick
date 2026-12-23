using Game.Core;
using Microsoft.EntityFrameworkCore;
using Server;

var builder = WebApplication.CreateBuilder(args);
builder.Services.AddDbContext<ServerDb>(options => options.UseNpgsql(builder.Configuration.GetConnectionString("Db")));

var app = builder.Build();

// Before the server listens: if a migration fails, the health check never answers and Railway keeps the old version running.
await using (var scope = app.Services.CreateAsyncScope())
    await scope.ServiceProvider.GetRequiredService<ServerDb>().Database.MigrateAsync();

// Does not ask the database: Railway restarts the server when this fails, which would not repair a database.
app.MapGet("/health", () => new { GameConfig.RulesVersion });

app.Run();
