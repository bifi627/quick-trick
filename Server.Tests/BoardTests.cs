using System.Net;
using System.Net.Http.Json;
using AwesomeAssertions;
using Game.Core;
using Microsoft.EntityFrameworkCore;

namespace Server.Tests;

/// <summary>Places on the board. Tests that need exact places use a board name of their own, because all tests share one database.</summary>
public partial class ServerTests
{
    private static readonly DateTime Noon = new(2026, 12, 24, 12, 0, 0, DateTimeKind.Utc);

    [Test]
    public async Task The_board_has_each_players_best_ranked_run_and_the_earlier_one_first_when_scores_are_equal()
    {
        const string board = "ties";
        var (anna, ben, cleo, dora) = (await NewPlayer("Anna"), await NewPlayer("Ben"), await NewPlayer("Cleo"), await NewPlayer("Dora"));
        await AddRun(anna, board, 100, minute: 1);
        await AddRun(anna, board, 300, minute: 9); // later than Ben's 300
        var bensFirst = await AddRun(ben, board, 300, minute: 5);
        await AddRun(ben, board, 300, minute: 20); // his own tie: the first one stays his best
        await AddRun(ben, board, 200, minute: 0);
        await AddRun(cleo, board, 400, minute: 30);
        await AddRun(cleo, board, 999, minute: 2, ranked: false);
        await AddRun(cleo, "another", 888, minute: 2);
        await AddRun(dora, board, 500, minute: 2, ranked: false);

        var seenByBen = await WithDb(db => db.BoardFor(ben, board));
        seenByBen.Rows.Should().Equal(new BoardRow(1, "Cleo", cleo, 400), new BoardRow(2, "Ben", ben, 300), new BoardRow(3, "Anna", anna, 300));
        seenByBen.Me.Should().Be(new BoardMe(2, bensFirst));

        var seenByDora = await WithDb(db => db.BoardFor(dora, board));
        seenByDora.Rows.Should().Equal(seenByBen.Rows);
        seenByDora.Me.Should().BeNull("she has no ranked run");
    }

    [Test]
    public async Task The_board_shows_the_top_50_and_five_players_on_each_side_of_me()
    {
        const string board = "window";
        var players = new List<int>(); // by place
        for (var place = 1; place <= 70; place++)
        {
            players.Add(await NewPlayer("Player"));
            await AddRun(players[^1], board, 1000 - place, minute: 0);
        }

        await ShouldSee(3, Enumerable.Range(1, 50));
        await ShouldSee(48, Enumerable.Range(1, 53));
        await ShouldSee(52, Enumerable.Range(1, 57));
        await ShouldSee(62, [.. Enumerable.Range(1, 50), .. Enumerable.Range(57, 11)]);
        await ShouldSee(70, [.. Enumerable.Range(1, 50), .. Enumerable.Range(65, 6)]);
        var outsider = await NewPlayer("Outsider");
        (await WithDb(db => db.BoardFor(outsider, board))).Rows.Select(r => r.Place).Should().Equal(Enumerable.Range(1, 50));

        async Task ShouldSee(int myPlace, IEnumerable<int> places)
        {
            var view = await WithDb(db => db.BoardFor(players[myPlace - 1], board));
            view.Me!.Place.Should().Be(myPlace);
            view.Rows.Select(r => r.Place).Should().Equal(places);
            view.Rows.Should().OnlyContain(r => r.Tag == players[r.Place - 1] && r.Score == 1000 - r.Place);
        }
    }

    [Test]
    public async Task An_uploaded_ranked_run_is_on_the_board_and_an_unranked_one_is_not()
    {
        var client = Client(Token("climber"));
        var me = await Put(client, "/v1/player/name", new { name = "Climber" });
        (await Upload(client, Guid.NewGuid(), Bot(1))).Status.Should().Be(HttpStatusCode.OK);
        (await client.GetFromJsonAsync<BoardView>("/v1/boards/test"))!.Me.Should().BeNull();

        var id = Guid.NewGuid();
        (await Upload(client, id, Bot(1, await TicketFor(client, "test")))).Status.Should().Be(HttpStatusCode.OK);

        var board = (await client.GetFromJsonAsync<BoardView>("/v1/boards/test"))!;
        board.Me!.Run.Should().Be(id);
        board.Rows.Should().ContainSingle(r => r.Tag == me.Tag).Which.Should().Be(new BoardRow(board.Me.Place, "Climber", me.Tag, ExpectedScore(1)));
        (await client.GetFromJsonAsync<BoardView>("/v1/boards/endless"))!.Me.Should().BeNull("each build has its own board");
        (await client.GetAsync("/v1/boards/other")).StatusCode.Should().Be(HttpStatusCode.NotFound);
    }

    private Task<int> NewPlayer(string name) => WithDb(async db =>
    {
        var player = new Player { FirebaseUid = Guid.NewGuid().ToString(), Name = name };
        db.Players.Add(player);
        await db.SaveChangesAsync();
        return player.Id;
    });

    private Task<Guid> AddRun(int player, string board, int score, int minute, bool ranked = true) => WithDb(async db =>
    {
        var run = new Run
        {
            Id = Guid.NewGuid(), PlayerId = player, Board = board, Ranked = ranked, RulesVersion = GameConfig.RulesVersion, Platform = "Android",
            ReceivedAt = Noon.AddMinutes(minute), Record = new RunRecord { Score = score, Version = "1", EndedBy = "Bail", Tricks = "grab" }, Replay = [],
        };
        db.Runs.Add(run);
        await db.SaveChangesAsync();
        return run.Id;
    });
}
