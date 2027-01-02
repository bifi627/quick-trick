using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text.Json;
using AwesomeAssertions;
using DotNet.Testcontainers.Builders;
using Game.Core;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Protocols.OpenIdConnect;
using Microsoft.IdentityModel.Tokens;
using Testcontainers.PostgreSql;

namespace Server.Tests;

/// <summary>The real server against a real, empty Postgres in a container. Needs Docker: skipped without it, except in CI.</summary>
public partial class ServerTests
{
    private const string Project = "test-project";
    private const string Issuer = "https://securetoken.google.com/test-project"; // from Firebase's documentation

    private readonly SecurityKey _googleKey = new RsaSecurityKey(RSA.Create(2048));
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
        _server = Factory();
    }

    private WebApplicationFactory<Program> Factory() => new WebApplicationFactory<Program>().WithWebHostBuilder(host => host
        .UseSetting("ConnectionStrings:Db", _postgres!.GetConnectionString())
        .UseSetting("Firebase:ProjectId", Project)
        .UseSetting("Runs:RequestsPerHour", RequestsPerHour.ToString())
        .UseSetting("Runs:RefusedReplaysPerHour", RefusedPerHour.ToString()) // below the one above, or nobody would get there
        .ConfigureLogging(logging => logging.AddProvider(_log))
        // Instead of downloading Google's keys. Everything else about the token check is the server's own.
        .ConfigureTestServices(services => services.Configure<JwtBearerOptions>(JwtBearerDefaults.AuthenticationScheme,
            options => options.Configuration = new OpenIdConnectConfiguration { SigningKeys = { _googleKey } })
            .Configure<JwtBearerOptions>(PlayerEndpoints.Replaced,
            options => options.Configuration = new OpenIdConnectConfiguration { SigningKeys = { _googleKey } })));

    [OneTimeTearDown]
    public async Task Stop()
    {
        if (_server is not null) await _server.DisposeAsync();
        if (_postgres is not null) await _postgres.DisposeAsync();
        _log.Dispose();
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

    [TestCase("no token")]
    [TestCase("not a token")]
    [TestCase("signed by somebody else")]
    [TestCase("not signed")]
    [TestCase("expired")]
    [TestCase("for another project")]
    [TestCase("from another issuer")]
    public async Task A_request_without_a_valid_token_is_rejected(string flaw)
    {
        var token = flaw switch
        {
            "no token" => null,
            "not a token" => "abc",
            "signed by somebody else" => Token(key: new RsaSecurityKey(RSA.Create(2048))),
            "not signed" => Token(signed: false),
            "expired" => Token(expires: DateTime.UtcNow.AddMinutes(-10)),
            "for another project" => Token(audience: "other-project"),
            "from another issuer" => Token(issuer: "https://securetoken.google.com/other-project"),
            _ => throw new ArgumentOutOfRangeException(nameof(flaw)),
        };

        (await Client(token).PutAsync("/v1/player", null)).StatusCode.Should().Be(HttpStatusCode.Unauthorized);
        (await Client(token).PutAsJsonAsync("/v1/player/name", new { name = "Rider" })).StatusCode.Should().Be(HttpStatusCode.Unauthorized);
        (await Client(token).PutAsJsonAsync("/v1/player/quests", new { quests = new[] { "steer" } })).StatusCode.Should().Be(HttpStatusCode.Unauthorized);
        (await Replace(Client(token), Token("replaced by nobody", anonymous: true))).StatusCode.Should().Be(HttpStatusCode.Unauthorized);
        (await Replace(Client(Token("main save")), token)).StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await Client(token).DeleteAsync("/v1/player")).StatusCode.Should().Be(HttpStatusCode.Unauthorized);
        (await Client(token).PostAsJsonAsync("/v1/tickets", new { board = "test" })).StatusCode.Should().Be(HttpStatusCode.Unauthorized);
        (await Client(token).PutAsJsonAsync($"/v1/runs/{Guid.NewGuid()}", new { board = "test" })).StatusCode.Should().Be(HttpStatusCode.Unauthorized);
        (await Client(token).GetAsync("/v1/boards/test")).StatusCode.Should().Be(HttpStatusCode.Unauthorized);
        (await Client(token).GetAsync("/v1/daily")).StatusCode.Should().Be(HttpStatusCode.Unauthorized);
    }

    [TestCase("https://play.quicktrick.bifigames.dev", true)]
    [TestCase("https://account.quicktrick.bifigames.dev", true)]
    [TestCase("https://somewhere.else", false)]
    public async Task A_browser_may_read_the_answers_only_on_our_own_pages(string origin, bool allowed)
    {
        var client = Client(token: null);
        client.DefaultRequestHeaders.Add("Origin", origin);
        var ask = new HttpRequestMessage(HttpMethod.Options, "/v1/player");
        ask.Headers.Add("Access-Control-Request-Method", "PUT");
        ask.Headers.Add("Access-Control-Request-Headers", "authorization,content-type,replaced-player");
        var preflight = await client.SendAsync(ask);
        var refused = await client.PutAsync("/v1/player", null); // the game must see a 401 to fetch a new token

        refused.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
        foreach (var answer in new[] { preflight, refused })
            (answer.Headers.TryGetValues("Access-Control-Allow-Origin", out var origins) ? origins : []).Should().Equal(allowed ? [origin] : []);
        if (!allowed) return;
        preflight.Headers.GetValues("Access-Control-Allow-Methods").Single().Should().ContainAll("PUT", "DELETE");
        preflight.Headers.GetValues("Access-Control-Allow-Headers").Single().Should().ContainAll("Authorization", "Content-Type", "Replaced-Player");
    }

    [Test]
    public async Task A_new_player_gets_a_generated_name_and_keeps_name_and_tag()
    {
        var first = await Put(Client(Token("new")), "/v1/player");
        var again = await Put(Client(Token("new")), "/v1/player"); // another token, the same player

        first.Name.Should().StartWith("Rider-");
        first.Tag.Should().BeGreaterThanOrEqualTo(1000);
        again.Should().Be(first);
    }

    [Test]
    public async Task Requests_of_a_new_player_that_arrive_together_make_one_player()
    {
        var answers = await Task.WhenAll(Enumerable.Range(0, 8).Select(_ => Put(Client(Token("hasty")), "/v1/player")));

        answers.Distinct().Should().ContainSingle();
    }

    [Test]
    public async Task Players_with_the_same_name_have_different_tags()
    {
        var one = await Put(Client(Token("one")), "/v1/player/name", new { name = " Rider " });
        var two = await Put(Client(Token("two")), "/v1/player/name", new { name = "Rider" });

        one.Name.Should().Be("Rider");
        two.Name.Should().Be("Rider");
        two.Tag.Should().NotBe(one.Tag);
    }

    [Test]
    public async Task A_name_can_be_changed_and_a_refused_one_changes_nothing()
    {
        var client = Client(Token("changer"));
        var before = await Put(client, "/v1/player/name", new { name = "Before" });
        var after = await Put(client, "/v1/player/name", new { name = "After" });
        var refused = await client.PutAsJsonAsync("/v1/player/name", new { name = "x" });

        after.Should().Be(before with { Name = "After" });
        refused.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await refused.Content.ReadAsStringAsync()).Should().Be("""{"code":"name-length","numbers":[2,16]}""");
        (await Put(client, "/v1/player")).Should().Be(after);
    }

    private HttpClient Client(string? token)
    {
        var client = _server!.CreateClient();
        if (token is not null) client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
        return client;
    }

    private static async Task<PlayerView> Put(HttpClient client, string path, object? body = null)
    {
        var answer = await client.PutAsJsonAsync(path, body);
        answer.StatusCode.Should().Be(HttpStatusCode.OK);
        return (await answer.Content.ReadFromJsonAsync<PlayerView>())!;
    }

    /// <summary>A token as Firebase makes them, unless told otherwise.</summary>
    private string Token(string uid = "somebody", string issuer = Issuer, string audience = Project, DateTime? expires = null, SecurityKey? key = null, bool signed = true, bool anonymous = false, DateTime? login = null)
    {
        var end = expires ?? DateTime.UtcNow.AddHours(1);
        var claims = new Dictionary<string, object> { ["sub"] = uid, ["auth_time"] = new DateTimeOffset(login ?? DateTime.UtcNow.AddMinutes(-1)).ToUnixTimeSeconds() };
        if (anonymous) claims["provider_id"] = "anonymous"; // seen in a real token on 29 December 2026; one with a login has no such claim
        return new JsonWebTokenHandler().CreateToken(new SecurityTokenDescriptor
        {
            Issuer = issuer,
            Audience = audience,
            IssuedAt = end.AddHours(-1),
            NotBefore = end.AddHours(-1),
            Expires = end,
            Claims = claims,
            SigningCredentials = signed ? new SigningCredentials(key ?? _googleKey, SecurityAlgorithms.RsaSha256) : null,
        });
    }
}
