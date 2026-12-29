using System.Net;
using System.Net.Http.Json;
using AwesomeAssertions;
using Game.Core;
using Microsoft.EntityFrameworkCore;

namespace Server.Tests;

/// <summary>What an account adds to a player: quest progress for all their devices, taking the place of another player, and deletion.</summary>
public partial class ServerTests
{
    [Test]
    public async Task Quest_progress_of_two_devices_is_combined()
    {
        var (phone, browser) = (Client(Token("two devices")), Client(Token("two devices")));

        (await SendQuests(phone)).Should().BeEmpty("nothing is stored yet");
        (await SendQuests(phone, "steer", "obstacles")).Should().BeEquivalentTo("steer", "obstacles");
        (await SendQuests(browser, "steer", "-tutorial", "steer")).Should().BeEquivalentTo("steer", "obstacles", "-tutorial");
        (await SendQuests(phone)).Should().BeEquivalentTo(["steer", "obstacles", "-tutorial"], "sending less takes nothing away");
        (await SendQuests(Client(Token("somebody else")))).Should().BeEmpty();
    }

    [Test]
    public async Task Quest_progress_sent_at_the_same_time_is_all_kept()
    {
        var ids = Quests.All.SelectMany(q => q.Challenges).Select(c => c.Id).ToArray();

        await Task.WhenAll(ids.Select(id => SendQuests(Client(Token("busy")), id)));

        (await SendQuests(Client(Token("busy")))).Should().BeEquivalentTo(ids);
    }

    [Test]
    public async Task Everything_the_game_can_save_as_quest_progress_is_kept()
    {
        var skipped = new QuestProgress(Quests.All);
        skipped.Skip(Quests.Tutorial);
        var played = new QuestProgress(Quests.All);
        foreach (var challenge in Quests.All.SelectMany(q => q.Challenges)) played.Complete(challenge.Id);

        foreach (var (uid, progress) in new[] { ("skipper", skipped.ToString()), ("finisher", played.ToString()) })
            (await SendQuests(Client(Token(uid)), progress.Split(','))).Should().BeEquivalentTo(progress.Split(',')).And.NotBeEmpty();
    }

    [Test]
    public async Task Quest_progress_the_server_does_not_know_is_left_out()
    {
        var client = Client(Token("from the future"));

        (await SendQuests(client, "steer", "volcano", "", null)).Should().Equal("steer");
        (await client.PutAsJsonAsync("/v1/player/quests", new { })).StatusCode.Should().Be(HttpStatusCode.OK);
    }

    [Test]
    public async Task Deleting_a_player_deletes_their_runs_and_the_players_they_replaced()
    {
        var (main, bystander) = (Client(Token("leaver")), Client(Token("bystander")));
        var (device, second) = (Token("leaver's browser", anonymous: true), Token("leaver's tablet", anonymous: true));
        var players = new List<int>();
        foreach (var client in new[] { main, Client(device), Client(second), bystander })
        {
            players.Add((await Put(client, "/v1/player")).Tag);
            (await Upload(client, Guid.NewGuid(), Bot(1, await TicketFor(client, "test")))).Status.Should().Be(HttpStatusCode.OK);
            await TicketFor(client, "test"); // one that is not used
        }

        foreach (var replaced in new[] { device, second, second }) // the app may repeat it
        {
            var answer = await Replace(main, replaced);
            answer.StatusCode.Should().Be(HttpStatusCode.OK);
            (await answer.Content.ReadFromJsonAsync<PlayerView>())!.Tag.Should().Be(players[0]);
        }
        (await Left()).Should().Equal([(1, 1, 2), (1, 1, 2), (1, 1, 2), (1, 1, 2)], "a replaced player stays, with their runs");

        (await main.DeleteAsync("/v1/player")).StatusCode.Should().Be(HttpStatusCode.NoContent);

        (await Left()).Should().Equal((0, 0, 0), (0, 0, 0), (0, 0, 0), (1, 1, 2));
        (await main.DeleteAsync("/v1/player")).StatusCode.Should().Be(HttpStatusCode.NoContent, "the app may repeat it");

        // Players, runs and tickets that are left of each.
        async Task<List<(int, int, int)>> Left()
        {
            var left = new List<(int, int, int)>();
            foreach (var id in players)
                left.Add(await WithDb(async db => (await db.Players.CountAsync(p => p.Id == id), await db.Runs.CountAsync(r => r.PlayerId == id),
                    await db.Tickets.CountAsync(t => t.PlayerId == id))));
            return left;
        }
    }

    [Test]
    public async Task A_deleted_player_does_not_come_back_through_a_device_that_was_still_signed_in()
    {
        var (page, phone) = (Client(Token("forgotten")), Client(Token("forgotten")));
        var before = await Put(phone, "/v1/player");
        (await page.DeleteAsync("/v1/player")).StatusCode.Should().Be(HttpStatusCode.NoContent);

        (await phone.PutAsync("/v1/player", null)).StatusCode.Should().Be(HttpStatusCode.Unauthorized);
        (await phone.PutAsJsonAsync("/v1/player/quests", new { quests = new[] { "steer" } })).StatusCode.Should().Be(HttpStatusCode.Unauthorized);
        (await phone.PostAsJsonAsync("/v1/tickets", new { board = "test" })).StatusCode.Should().Be(HttpStatusCode.Unauthorized);
        (await WithDb(db => db.Players.AnyAsync(p => p.FirebaseUid == "forgotten"))).Should().BeFalse();

        var again = await Put(Client(Token("forgotten", login: DateTime.UtcNow.AddSeconds(5))), "/v1/player"); // the login still exists and is used
        again.Tag.Should().NotBe(before.Tag);
    }

    [Test]
    public async Task A_replaced_player_whose_device_still_plays_survives_the_other_ones_deletion()
    {
        var device = Token("never got the answer", anonymous: true);
        var player = await Put(Client(device), "/v1/player");
        (await Replace(Client(Token("the login")), device)).StatusCode.Should().Be(HttpStatusCode.OK);

        await SendQuests(Client(device), "steer");
        (await Client(Token("the login")).DeleteAsync("/v1/player")).StatusCode.Should().Be(HttpStatusCode.NoContent);

        (await Put(Client(device), "/v1/player")).Should().Be(player);
    }

    [TestCase(false, false)] // or deleting one login's player would delete another's
    [TestCase(true, true)]
    [TestCase(true, false)]
    public async Task Only_a_login_replaces_a_player_and_only_an_anonymous_one(bool mainAnonymous, bool replacedAnonymous)
    {
        var name = $"{mainAnonymous} {replacedAnonymous}";
        var (main, replaced) = (Token("main " + name, anonymous: mainAnonymous), Token("replaced " + name, anonymous: replacedAnonymous));
        var tag = (await Put(Client(replaced), "/v1/player")).Tag;

        (await Replace(Client(main), replaced)).StatusCode.Should().Be(HttpStatusCode.BadRequest);

        (await WithDb(db => db.Players.SingleAsync(p => p.Id == tag))).ReplacedById.Should().BeNull();
    }

    [Test]
    public async Task A_device_the_server_has_never_seen_can_be_replaced_and_makes_no_player()
    {
        (await Replace(Client(Token("main of unseen")), Token("unseen", anonymous: true))).StatusCode.Should().Be(HttpStatusCode.OK);

        (await WithDb(db => db.Players.AnyAsync(p => p.FirebaseUid == "unseen"))).Should().BeFalse();
    }

    private static async Task<string?[]> SendQuests(HttpClient client, params string?[] quests)
    {
        var answer = await client.PutAsJsonAsync("/v1/player/quests", new { quests });
        answer.StatusCode.Should().Be(HttpStatusCode.OK);
        return (await answer.Content.ReadFromJsonAsync<QuestsView>())!.Quests!;
    }

    private static Task<HttpResponseMessage> Replace(HttpClient main, string? replaced)
    {
        var request = new HttpRequestMessage(HttpMethod.Put, "/v1/player/replaced");
        if (replaced is not null) request.Headers.Add("Replaced-Player", replaced);
        return main.SendAsync(request);
    }
}
