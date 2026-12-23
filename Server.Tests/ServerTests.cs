using System.Net.Http.Json;
using System.Text.Json;
using AwesomeAssertions;
using DotNet.Testcontainers.Builders;
using Game.Core;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Testcontainers.PostgreSql;

namespace Server.Tests;

/// <summary>The real server against a real, empty Postgres in a container. Needs Docker: skipped without it, except in CI.</summary>
public class ServerTests
{
    private PostgreSqlContainer? _postgres;
    private WebApplicationFactory<Program>? _server;

    [OneTimeSetUp]
    public async Task Start()
    {
        try
        {
            _postgres = new PostgreSqlBuilder("postgres:18-alpine").Build();
        }
        catch (DockerUnavailableException) when (Environment.GetEnvironmentVariable("CI") is null)
        {
            Assert.Ignore("Docker is not running, so the server was not tested. Start Docker Desktop and run again.");
        }

        await _postgres!.StartAsync();
        _server = new WebApplicationFactory<Program>().WithWebHostBuilder(host => host.UseSetting("ConnectionStrings:Db", _postgres.GetConnectionString()));
    }

    [OneTimeTearDown]
    public async Task Stop()
    {
        if (_server is not null) await _server.DisposeAsync();
        if (_postgres is not null) await _postgres.DisposeAsync();
    }

    [Test]
    public async Task Health_reports_the_rules_version()
    {
        var health = await _server!.CreateClient().GetFromJsonAsync<JsonElement>("/health");

        health.GetProperty("rulesVersion").GetInt32().Should().Be(GameConfig.RulesVersion);
    }

    [Test]
    public async Task Starting_the_server_applies_the_migrations()
    {
        await using var scope = _server!.Services.CreateAsyncScope();
        var database = scope.ServiceProvider.GetRequiredService<ServerDb>().Database;

        (await database.GetAppliedMigrationsAsync()).Should().NotBeEmpty();
        (await database.GetPendingMigrationsAsync()).Should().BeEmpty();
    }
}
