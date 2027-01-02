using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using AwesomeAssertions;
using Microsoft.EntityFrameworkCore;

namespace Server.Tests;

/// <summary>The coins a player has: which runs add to them, and where the app reads them.</summary>
public partial class ServerTests
{
    private const int BotCoins = 107; // in bot-1.replay

    [Test]
    public async Task The_balance_is_the_coins_of_all_ranked_endless_runs()
    {
        var client = Client(Token("collecting"));
        (await Put(client, "/v1/player")).Balance.Should().Be(0);

        var first = Guid.NewGuid();
        (await Earned(client, first, await TicketFor(client, "endless"))).Should().Be(BotCoins, "the answer knows the run that was just sent");
        await WithDb(db => db.Database.ExecuteSqlAsync($"""UPDATE "Runs" SET "Coins" = 1000 WHERE "Id" = {first}"""));
        (await Earned(client, Guid.NewGuid(), await TicketFor(client, "endless"))).Should().Be(1000 + BotCoins);

        (await Put(client, "/v1/player")).Balance.Should().Be(1000 + BotCoins);
        (await Put(client, "/v1/player/name", new { name = "Rich" })).Balance.Should().Be(1000 + BotCoins);
        (await Put(Client(Token("not collecting")), "/v1/player")).Balance.Should().Be(0, "they are another player's");
    }

    [Test]
    public async Task Runs_that_are_not_ranked_endless_ones_add_nothing_to_the_balance()
    {
        await SetHunts();
        var client = Client(Token("farmer"));

        (await Earned(client, Guid.NewGuid(), ticket: null)).Should().Be(0, "without a ticket the app picks the track");
        (await Earned(client, Guid.NewGuid(), await TicketFor(client, "test"))).Should().Be(0, "test runs do not count");
        var (status, body) = await UploadDaily(client, Hunts.Value.TwoMedals, Today, board: "endless");
        status.Should().Be(HttpStatusCode.OK, body);
        BalanceIn(body).Should().Be(0, "a daily run can be repeated on the same track");

        (await Put(client, "/v1/player")).Balance.Should().Be(0);
        (await WithDb(db => db.Runs.CountAsync(r => r.Record.Coins > 0 && db.Players.Any(p => p.Id == r.PlayerId && p.FirebaseUid == "farmer")))).Should().Be(3, "all had coins");
    }

    [Test]
    public async Task A_run_sent_twice_adds_its_coins_once()
    {
        var client = Client(Token("coins twice"));
        var ticket = await TicketFor(client, "endless");
        var id = Guid.NewGuid();

        (await Earned(client, id, ticket)).Should().Be(BotCoins);
        (await Earned(client, id, ticket)).Should().Be(BotCoins);
        (await Put(client, "/v1/player")).Balance.Should().Be(BotCoins);
    }

    [Test]
    public async Task A_run_taken_off_the_board_takes_its_coins_along()
    {
        var client = Client(Token("caught"));
        var id = Guid.NewGuid();
        await Earned(client, id, await TicketFor(client, "endless"));

        await WithDb(db => db.Runs.Where(r => r.Id == id).ExecuteUpdateAsync(set => set.SetProperty(r => r.Ranked, false)));

        (await Put(client, "/v1/player")).Balance.Should().Be(0);
    }

    [Test]
    public async Task A_device_that_changes_to_a_login_gets_the_balance_of_the_login()
    {
        var (main, device) = (Client(Token("saver")), Token("saver's browser", anonymous: true));
        await Earned(main, Guid.NewGuid(), await TicketFor(main, "endless"));
        var browser = Client(device);
        await Earned(browser, Guid.NewGuid(), await TicketFor(browser, "endless"));

        var answer = await Replace(main, device);

        (await answer.Content.ReadFromJsonAsync<PlayerView>())!.Balance.Should().Be(BotCoins, "the coins of the replaced player are given up");
    }

    /// <summary>Uploads bot-1 and returns the balance in the answer.</summary>
    private static async Task<int> Earned(HttpClient client, Guid id, Guid? ticket)
    {
        var (status, body) = await Upload(client, id, Bot(1, ticket), "endless");
        status.Should().Be(HttpStatusCode.OK, body);
        return BalanceIn(body);
    }

    private static int BalanceIn(string answer) => JsonSerializer.Deserialize<JsonElement>(answer).GetProperty("balance").GetInt32();
}
