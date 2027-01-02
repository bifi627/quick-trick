# Leaderboard server

An ASP.NET API with Postgres in `Server/`, hosted on Railway at `https://api.quicktrick.bifigames.dev`. It compiles the same `Game.Core` as the game.

| Endpoint | Token | Answer |
| --- | --- | --- |
| `GET /health` | no | `{"rulesVersion":2}`, the `GameConfig.RulesVersion` it was built with |
| `PUT /v1/player` | yes | `{"name":"Rider-4821","tag":1000,"balance":1234}`; creates the player on their first request. `balance`: "Coins" below |
| `PUT /v1/player/name` with `{"name":"..."}` | yes | the same with the new name, or 400 with what is wrong as a code and its numbers: `{"code":"name-length","numbers":[2,16]}`, `name-characters` or `name-no-letter` with no numbers. The app has the sentence for each code in its languages, and a general one for a code it does not know |
| `PUT /v1/player/quests` with `{"quests":["steer","-tutorial"]}` | yes | the same shape with everything stored for this player, the sent entries included |
| `PUT /v1/player/replaced` with the old player's token in the header `Replaced-Player` | yes, of the login | the login's player as above, or 400 if it is not a login that replaces an anonymous player, or if the old token is expired or bad |
| `DELETE /v1/player` | yes | 204, also if there is no such player (any more) |
| `POST /v1/tickets` with `{"board":"endless"}` or `"test"` | yes | `{"ticketId":"...","board":"endless","mode":"endless","challengeId":"","seed":123,"rulesVersion":2}` |
| `PUT /v1/runs/<run id>` with `{"board":"...","version":"...","platform":"...","replay":"<base64>"}` | yes | `{"score":4711,"ranked":true,"balance":1234}`: the server's score, and the player's coins after this run. A daily run also sends `"day":"2026-12-30"`, and `"playedOn":"2026-12-31"` (a UTC date too) if that is not the same day, and gets `"medals":2`, what this run has won |
| `GET /v1/boards/endless` or `/test` | yes | `{"me":{"place":62,"run":"<run id>"},"rows":[{"place":1,"name":"Rider","tag":1000,"score":4711}, ...]}`; `me` is null without a ranked run |
| `GET /v1/daily` | yes | `{"day":"2026-12-30","challengeId":"coin-hunt","seed":123,"marks":[50,80,100],"rulesVersion":2,"best":57,"medals":1,"total":37,"streak":4,"earlier":[{"day":"2026-12-28","challengeId":"coin-hunt","seed":456,"marks":[60,100,130],"best":null,"medals":0}, ...]}`: today's challenge, the player's best result and medals of today, their medals of all days, the streak, and the days of this week before today. `best` is null until a run has counted: a game over does not, except in a One Heart |

**Players.** The app signs in with Firebase Authentication, anonymously and only once there is progress to keep, and sends the ID token as `Authorization: Bearer`. The server checks signature, issuer, audience and expiry with ASP.NET's JWT bearer handling, which fetches Google's keys itself, and answers 401 otherwise. It keeps one row per Firebase uid. A new player has a generated name, so declining the name prompt needs no request. The tag shown after a name ("Rider #1000") is the row's id: unique, never changes, starts at 1000. Names are not unique; their rules (2 to 16 letters, digits, spaces and `- _ .`) are in `PlayerName`. There is no word filter for now (decided on 23 December 2026: a simple word list refuses harmless names and is easy to get around). Endpoints for the app go into the `/v1` group in `Program.cs`, which demands a token, and get the player with `db.PlayerFor(user)`.

**Accounts** (#120). A player can link a Google or email login to their anonymous Firebase account. The uid stays the same, so the server notices nothing and needs no link endpoint.

- **Quest progress** is a set of entries as `QuestProgress` saves them. The server only ever adds to it, so devices can send in any order and at the same time. It leaves out entries it does not know, so an app that is ahead of the server must keep its own and send them again. It believes what it is sent: quest runs are not uploaded.
- **Replaced players.** A device with progress of its own that signs in to an existing save changes to that save's player. Its old player stays on the board with their runs (decided on 29 December 2026), and `ReplacedById` notes which player took over, so that deleting that one deletes both. If the old player asks for anything after that, their device never got the answer and still plays as them, so the note is removed again. The app has to send both tokens, before it forgets the old one, and fetches a fresh old token for it: one from before a login was linked still says anonymous for up to an hour. Only an anonymous player can be replaced (the token's claim `provider_id`), because nobody can sign in as them afterwards.
- **Deletion** removes the player, the players they replaced, and the runs and tickets of all of them; the database does that through its foreign keys. The Firebase account is not the server's: whoever asks for the deletion deletes it afterwards. If they did so first, a failed request here could not be repeated. A token from before the deletion is good for up to an hour more, so for two hours the server answers 401 to tokens whose login is older than the deletion; another device that is still running would create the player again. This is kept in memory only, so the server forgets it when it restarts or falls asleep.
- **The page to delete an account**, `https://account.quicktrick.bifigames.dev`, is `Web/account/index.html`: log in with Google or the email address, see whose account it is, delete. Google Play asks for such a page, for players who no longer have the game. It works without Unity and has its own copy of the Firebase key and the client id. Players without a login can only delete in the game, because nobody else can prove to be them.

**Tickets.** A run is ranked only if the server gave out its seed first. A ticket belongs to one player and one board, is good for one run and for 24 hours. A player gets 300 within 24 hours, then 429 (#176). The app must not use one whose `rulesVersion` is not its own. Board `test` is for the editor and the test build, `endless` for the version from Play; the server treats both alike, except that only `endless` runs add coins.

**Runs.** The app makes up the run id, so sending a run again stores nothing twice. The ticket's id is inside the replay (`RunSetup.TicketId`); without one the run is stored unranked, under the board named in the upload. The server plays the replay on the seed it stored with the ticket (another seed in the file is refused) and stores its own numbers (`RunRecord`, one column per field) and the file, without steps and inputs after the end of the run: nothing plays them, so they could be anything. Answers:

- **200**: stored, now or by an earlier upload with this id.
- **401, 408, 429 or 5xx**: try again later. 429 also when the player's replays of the last 24 hours add up to about 8 MB, more than 20 hours of play, or when 30 uploads of the player were refused within an hour; neither takes a replay slot. 503 when all replay slots stayed busy for two seconds, or when the run has newer rules than the server, which is then still being deployed.
- **400, 413 or 422**: refused for good, nothing stored, the reason in `detail`. Installed apps drop a run only for these three and send it again after any other answer. A damaged, too large or too long replay; no game over at the end; another start distance; old rules; another seed than the ticket's; a ticket that is another player's, used, expired, or younger than the run is long; runs that overlap (next point). A run that uploads more than 24 hours after its ticket was given out is therefore lost for the server (decided on 24 December 2026).
- **Ranked runs cannot overlap** (#176). A run starts after its ticket was given out, so since any ticket, the runs on it and on later ones cannot have taken longer than the time that has passed. The server checks this for the run's ticket and every earlier one the player has used; otherwise many tickets taken together would give many long runs at once. **Two devices** that play ranked runs with the same login at the same time break the rule honestly: when there was not enough time for both runs, the one that arrives later is refused. Accepted, because it is rare.

If the end hash in the file differs from the server's, the run counts all the same with the server's score, and the log has a line `Replay mismatch: run ... ended ... there and ... here`. To look into it, save the run's `Replay` column as a file and run `tools/check-replay.cs`. If the phone saw a later end, what it played after the server's is only in the phone's own file. If the server's replay does not even reach game over, the line is logged too, but the run is refused (decided on 24 December 2026), and only the phone still has the file.

**When the app asks for a ticket** (#177). Only when a ranked run starts, never in advance: a ticket is then about as old as its run is long, apart from pauses and a late upload. Versions before January 2027 fetched the next ticket during a run and kept it for up to 23 hours. The app waits 10 seconds for it, because a sleeping server needs 7 to 9 for its first answer, and asks again after a 404, 408 or 5xx meanwhile; otherwise the run starts unranked. So that it seldom has to wait, the app wakes the server when it is opened, comes back from the background or shows the page of endless (`Account.WarmUp`).

**Boards.** A board is not a table: it is the best ranked run of each player among the `Runs` with its `board` key, computed for each request (`Board.cs`). Of equal scores the one the server received first is ahead, so every player has their own place. `rows` holds the first 50 places and five players on each side of the asking one; with a gap between them, `place` jumps. The player ahead of me is the row with `me.place` - 1. `me.run` is the run that counts for me: the app compares it with the run it just sent to know whether that one was a new best. The index `IX_Runs_Board` holds all the query reads, so the replays stay untouched; measured on 24 December 2026 with 50,000 runs of 4,500 players: 15 ms.

**Coins** (#167). A player's balance is the sum of `Coins` over their ranked runs on the board `endless`, computed for each answer (`BalanceOf` in `Player.cs`), not stored.

- **Other runs add nothing.** Without a ticket the app picks the track, and a daily challenge can be repeated, so a track with many coins could be farmed there. Board `test` adds nothing either, so the editor and the test build always have 0.
- **The rows in `Runs` are the account book.** Whoever deletes old runs takes coins away from players; to save space, empty only the column `Replay` (it cannot be null).
- **Known limit:** the app gets the seed with the ticket. A changed app could take up to 300 tickets a day, look for the track with the most coins, practise it and then send a ranked run on it. What it cannot do is send more play than there was time for: runs cannot overlap.
- **A run that is refused earns nothing**, for example one that arrives more than 24 hours after its ticket, or one with old rules. So after a change of the rules a player earns nothing until the app is updated.
- **A replaced player's coins stay with them**, like their runs: the login's player does not get them.

**Daily challenge** (#114, `Daily.cs`). One challenge a day, the same for every player, from 00:00 to 24:00 UTC. The rules of such a run are in `docs/design/rules-spec.md`, "Daily runs".

- **The table `Days`** has one row per date: kind of challenge, seed, marks. The first request of a day writes it, while others that arrive meanwhile wait for it (making one takes about a second of computing), from a random seed that `CoinHunt.cs`, `TrickJam.cs` or `OneHeart.cs` accepts, and also the earlier days of the week that nobody asked for. The kinds take turns by date (`Kinds` in `Daily.cs`), so none comes two days in a row, unless the Owner writes such a day. An app that does not know a kind can only tell the player to update, so a new kind joins that list once the published app can play it. Nothing changes a row afterwards, and the Owner can write one in advance ("Replacing a daily challenge" below).
- **Runs** go through the same upload as others, with the day whose challenge they played. There is no ticket: everybody knows the track. Such a run is refused (422) if its seed or kind is not that day's, if it was not played in the same week (Monday to Sunday) on that day or later, or if it arrives before its challenge's day begins or more than 24 hours after the end of the day it was played on. It is stored like any other, never ranked, with its day, its result (`Goal`, null after a game over, except in a One Heart), its medals, and `Late` if it was played on a later day. `Board` says only which kind of build sent it.
- **Both days are what the app says**, the challenge's and the one the run was played on. A wrong claim can only help the streak, which is only shown, and win medals on last week's challenges until Monday 24:00 UTC. A `playedOn` in the future counts as today, because a phone's clock can be ahead. An app that sends no `playedOn` offers only today's challenge, so there it is the same day.
- **The streak** is the number of days in a row with a medal won on the day itself, up to today, or up to yesterday while today has none. Late medals count only for the total. An offline run that arrives after midnight can close a gap afterwards.
- **Medals** are counted when asked for: the best run of each day, added up. So only runs the server has checked count, and they belong to the player who sent them.
- **New rules in the middle of a day** leave the row as it is, but the same seed can then make another track, for which the marks were not tested. That lasts until the end of the week, because the earlier days can still be played.

How a Coin Hunt is made from a seed (`CoinHunt.cs`; the bot is in `DailyBot.cs`):

- **A bot has reached every mark.** It plans the way with the most coins over the whole track, ramps and rails included, rides it in the real rules, and its replay is checked like a player's. The marks are 45, 75 and 100 % of what it collected, to the nearest ten and never more than it had.
- **The bot is no superhuman and no expert.** It steers at most 1.5 slope half-widths a second (2.5 to get back to its plan), which is a guess until #116 measures people; in the first replay of a daily run the player was below that 95 % of the time on the snow. It does no tricks and plans ramps only in the middle, for full air. On the first day's track it gets 111 coins (81 before it learned ramps and rails). The Owner got 93, 101 and 112 there in his first four tries, one of them without reaching the finish.
- **`Make` returns null for a bad track**: fewer than 80 coins for the bot, or a heart lost. Then the next seed is tried.
- **Measured** on 30 December 2026 on seeds 1 to 300: 4 refused, two of the 300 with a lost heart. The bot collected 75 to 176 coins (median 126) and 69 to 95 % of those on the track (median 81 %). The most common marks are 60 / 100 / 130 and 50 / 80 / 100. The test `On_many_tracks_the_bot_reaches_the_third_mark_with_all_hearts_left` prints these numbers for the current rules.
- **The third mark is all the bot got** with its three hearts left. A player may spend hearts, on mistakes or on a coin that costs one: that made the 112 fun (30 December 2026). "All coins on the track" is no mark, because on almost no track can they all be collected.
- **Played on the phone** (30 December 2026): two medals after a few tries each day, the third would take a few more. So the shares stay.

How a Trick Jam is made (`TrickJam.cs`, decided on 30 December 2026):

- **The same bot, but it plans for points**: ramps and rails count, coins do not. In every jump it does the tricks that pay most in that air, with 0.08 seconds to spare. It never bails, so nobody comes near it.
- **The marks are 10, 25 and 50 %** of its points, to the nearest thousand (chosen by the Owner on 30 December 2026).
  - *The first* comes from the players: of 148 endless runs of 26 players, 45 lasted 60 seconds. Cut off there, they had 13 % of what the bot gets on the same track in the middle, 21 % in the best quarter and 33 % at most.
  - *The upper two* come from playing it: with 10, 20 and 35 % the Owner, the most experienced player, got 2, 2 and 3 medals on his first tries. With 10, 30 and 60 % he got 1, 2 and 2: 27 % of the bot with a bail and a crash, 50 and 47 % without. The same tricks in the best order would have been 58 and 53 %. His way: safe tricks to raise the multiplier quickly, then the valuable ones.
  - *What a share takes*, from the same bot riding less well: one trick in every jump but none in every fourth gives 30 %, one trick in every jump 41 %, at most two tricks in every jump 60 %.
- **Measured** on seeds 1 to 200: 13 refused, because the bot lost a heart. It got 88,000 to 170,000 points (median 130,000), so usual marks are 13,000 / 33,000 / 65,000. The test `On_many_tracks_the_bot_passes_the_third_mark_with_all_hearts_left` prints these numbers for the current rules.
- **The third mark ends the run.** It is not in the replay, so the server plays the run again with the rules of its day (`DailyChallenge.CreateRules`), and `tools/check-replay.cs` needs it as `--third`.

How a One Heart is made (`OneHeart.cs`, decided on 30 December 2026):

- **The marks are always 500, 1,500 and 3,000 m** (chosen by the Owner). How far somebody comes hardly depends on the track, and the bot reaches 3,000 m on most, so shares of its distance would say nothing.
- **The bot has reached the third mark on every track.** A crowded track can have a place with no way through. There it only has to come through, so coins do not count. Otherwise `Make` returns null and the next seed is tried.
- **Measured** on seeds 1 to 200: 11 refused. 3,000 m take 91 seconds. The test `On_most_tracks_the_bot_reaches_the_third_mark_and_the_others_are_refused` prints these numbers for half as many tracks.
- **How the difficulty was found**, on five test builds with the Owner, the most experienced player:
  - *Speed alone* is not hard: from 28 and 36 m/s on he reached 3,000 m on the first try, at up to 83 m/s, because the rows get further apart with the speed.
  - *A start at 60 m/s* was frustrating: half of 13 tries were over within 13 seconds.
  - *Rows that keep getting closer* made the step from the second to the third mark too big: seven tries ended between 400 and 1,775 m.
  - *Levelling off at 750 m* felt best: 2,219 and 2,785 m on his first two tries. Levelling off later, at 1,000 or 1,250 m, was harder than he liked.
- **For other players** the first two marks may be high: of 148 endless runs, 32 % kept their first heart for 500 m and 10 % for 1,500 m, at a slower start, but on tracks they did not know and with tricks that can fail.

**Limits** (`RunLimits`): 256 KB per request, 30 minutes of run length, 2 replays at the same time, 24 hours per ticket, 300 tickets per player within 24 hours, 30 refused uploads per player and hour, 300 requests per player and hour for each endpoint under `/v1`, about 8 MB of replays per player within 24 hours. A variable of the service overrides one, for example `Runs__ParallelReplays=4`. The two that count per hour are kept in memory, so they start over when the server restarts or wakes up; the two per 24 hours are counted in the database.

**Browsers.** The web version runs on another address than the API, so the server allows that address and the one of the page to delete an account (CORS): `https://play.quicktrick.bifigames.dev` and `https://account.quicktrick.bifigames.dev`. The variable `WebOrigin` replaces both, for example with `http://localhost:8123` for a build on your machine that talks to a server on your machine. CORS comes before the sign-in check in `Program.cs`; otherwise the browser hides a 401 and the game would not fetch a new token.

**Versioned paths.** Endpoints for the app start with `/v1` (`app.MapGroup("/v1")`, no package), because old versions of the app stay installed: a change they cannot handle becomes `/v2` beside `/v1`. Until the public release only the last published build has to keep working (decided on 25 December 2026, #72): a merge reaches the server within minutes, the app hours later, after someone has published it and Play has delivered it. So first add the new beside the old, and remove the old in a later pull request, once a build that no longer uses it is published. Which build that is stands in Play Console, not in `main`. With new rules the old app plays on unranked. `/health` is for Railway and for us and has no version. `RulesVersion` is something else: it says whether a run can be ranked.

## On your machine

- Tests: `dotnet test Server.Tests`. Most of them start the real server against an empty Postgres in a container, so Docker Desktop has to run. Without Docker those are skipped, so that `dotnet test` still works for the rules; in CI they fail instead.
- Run it: start a Postgres, then the server, from the repository root in Git Bash:

  ```
  docker run -d --name quicktrick-db -e POSTGRES_PASSWORD=local -p 5432:5432 postgres:18-alpine
  ConnectionStrings__Db="Host=localhost;Database=postgres;Username=postgres;Password=local" Firebase__ProjectId=quick-trick-75327 dotnet run --project Server
  ```

- Change the database: edit the model in `ServerDb`, then create the migration and commit it:

  ```
  Firebase__ProjectId=x dotnet tool exec dotnet-ef@10.0.15 -- migrations add <Name> --project Server
  ```

  The server applies pending migrations when it starts, before it listens. `Initial` is empty; the first table came with `Players`. A new field in `RunRecord` is a new column and needs a migration too: without it the server does not start and its tests fail.
- The container Railway builds: `docker build -f Server/Dockerfile .` from the repository root. A project the server newly references needs its own `COPY` line there; CI builds the image to catch a missing one.

## Replacing a daily challenge

Only a day that has not begun: players may have won medals on today's. Pick a kind and a seed and let the tool make the marks; it refuses a seed that makes no good challenge:

```
dotnet run tools/daily.cs -- 2027-01-06 coin-hunt 7
```

It prints an `INSERT` statement. Run it in the database (how to connect: "Removing a name, a score or a player"). `INSERT 0 1` means that it is done, `INSERT 0 0` that the day has begun and nothing was changed. Other marks can be typed into the statement, but then no bot has reached them; the database accepts only three, each higher than the one before. Leave the rest as it is: a wrong `ChallengeId` is not noticed until every run of that day fails. A `trick-jam` or `one-heart` can only be played with an app that knows it. A challenge written long in advance has to be made again when `RulesVersion` rises.

## How a deploy works

A commit on `main` that touches `Server/`, `Game.Core/` or `Directory.Build.props` makes Railway build `Server/Dockerfile` and start the result. Traffic moves to the new version once `/health` answers; if a migration fails, it never does, and the old version keeps running. For a moment both versions run on the migrated database, so a migration must not remove what the old version still uses.

The game's release workflow has no part in this, and Railway's "Wait for CI" stays off: it waits for every workflow on the commit, so a failed Android release would block the server.

On its very first start the log shows an error about the missing table `__EFMigrationsHistory`, and on every start `Cannot load library libgssapi_krb5.so.2` (Kerberos sign-in, which we do not use). Both are harmless.

## Removing a name, a score or a player

Open a connection: in Railway, service `Postgres`, Variables, copy `DATABASE_PUBLIC_URL` (it contains the password), then

```
docker run --rm -it postgres:18-alpine psql "<DATABASE_PUBLIC_URL>"
```

The number after a name on the board is the player's id. All changes show the next time somebody opens the board.

- **A name**, here of player #1000. They can choose a new one in the app.

  ```sql
  UPDATE "Players" SET "Name" = 'Rider-' || "Id" WHERE "Id" = 1000;
  ```

- **A score.** Find the run, then take it off the board. The run stays stored, and the player's next best run takes its place. Its coins are taken from the player's balance too. For all runs of a player, use `WHERE "PlayerId" = 1000` in the second statement. To undo either, write `SET "Ranked" = ("TicketId" IS NOT NULL)`: a run without a ticket must never be ranked.

  ```sql
  SELECT "Id", "Score", "ReceivedAt" FROM "Runs" WHERE "PlayerId" = 1000 AND "Board" = 'endless' AND "Ranked" ORDER BY "Score" DESC LIMIT 10;
  UPDATE "Runs" SET "Ranked" = false WHERE "Id" = '<Id from the first statement>';
  ```

- **A player**, with their runs and the players they replaced, for somebody who asks for it and cannot do it in the app. Look at who that is first; there is no way back. Then delete the accounts of all listed uids in the Firebase console (Authentication, Users).

  ```sql
  SELECT "Id", "Name", "FirebaseUid", "ReplacedById" FROM "Players" WHERE 1000 IN ("Id", "ReplacedById");
  DELETE FROM "Players" WHERE "Id" = 1000;
  ```

## Looking for runs a bot has played

Playing a replay again proves that the rules were followed, not that a person played. This report lists the best run of each of the top 50 players of `endless`, and the run with the most coins of the ten players who have earned the most, with the signs that a program made the inputs. It only reads. Start it now and then, and whenever a score looks too good. In Git Bash, with the `DATABASE_PUBLIC_URL` of the section above:

```
DATABASE_PUBLIC_URL="<DATABASE_PUBLIC_URL>" dotnet run tools/bot-signs.cs
```

A run with a sign has a line `LOOK:` below it, one with old rules or an emptied replay `NOT PLAYED:`. The signs are in `Server/BotSigns.cs`:

| Sign | Why | Real runs, 2 January 2027 |
| --- | --- | --- |
| Steers without a finger in the steering zone, more than 0.1 s after the last one went up | The app cannot do that: 0.1 s is its longest frame | never |
| A trick that no swipe can have made, as each makes one | The app cannot do that either | never |
| Steers at one speed for 0.25 s or longer, slow steering aside | A finger speeds up and slows down | 0.16 s at most |
| At least 60% of ten or more reactions take exactly as long (take-off to the first swipe) | A program answers after the same number of steps | 27% at most |

Measured on all 274 stored runs of 27 players, on the phone and in the browser; none has a sign. The tested runs of `DailyBot` all have one, those of a Trick Jam also with simple made-up finger events. Two signs did not work and are not in the report: a strong player starts up to 80% of their swipes under 0.1 s after the take-off, and good runs land every trick.

`then waited` is the time between ticket and upload that the run does not explain. It is a hint at most, for somebody who practised the track or played it in slow motion: a pause and a lost connection look the same. Before app version 0.1.72 it says nothing, because tickets were fetched in advance.

What to do with a run that has a sign:

1. Look at all ranked runs of that player: the same command with ` -- 1000` at the end, for player #1000. A bot shows the same signs in most of its runs. One odd run among many normal ones is more likely a fault in the app or in the report: open an issue, with numbers but without the name.
2. If you are sure, take the runs off the board ("A score" in the section above). That can be undone, and takes their coins too.
3. If you are not sure, leave them. With few players, one wrong ban hurts more than one cheater. Nothing is taken off automatically.

No sign is no proof either: a bot with believable finger events gets through, and the limits are public. Device tests without a person, such as those of Google Play, tap a real screen and are not flagged. The output has player numbers and run ids: keep it out of the repository and out of issues (#43).

## Railway setup

The settings live in Railway's dashboard, because `railway.json` is not available for new services and stops working on 2027-01-01. The replacement, Infrastructure as Code, needs an npm package and the Railway CLI; not worth it for one service.

1. **Project.** railway.com, New Project, Empty Project. Name it `quicktrick`.
2. **Database.** `+ New` (or Ctrl+K), Database, PostgreSQL, then Deploy. You should see a service named `Postgres` with a volume. In its Settings, choose the region EU West before there is data in it.
3. **Service.** `+ New`, Empty Service, name it `api`. Do not connect the repository yet, or it builds without the settings below.
4. **Variables** of `api`:

   | Name | Value |
   | --- | --- |
   | `RAILWAY_DOCKERFILE_PATH` | `Server/Dockerfile` |
   | `ConnectionStrings__Db` | `Host=${{Postgres.PGHOST}};Port=${{Postgres.PGPORT}};Database=${{Postgres.PGDATABASE}};Username=${{Postgres.PGUSER}};Password=${{Postgres.PGPASSWORD}}` |
   | `Firebase__ProjectId` | `quick-trick-75327` (two underscores; without it the server refuses to start) |

   Paste the second one as it is: Railway fills in the values. (`DATABASE_URL` does not work, Npgsql does not read that format.) Do not set `PORT`; Railway provides it.
5. **Settings** of `api`:

   | Setting | Value |
   | --- | --- |
   | Root Directory | leave empty (the build needs `Game.Core`) |
   | Watch Paths, one per line | `/Server/**`, `/Game.Core/**`, `/Directory.Build.props` |
   | Region | EU West, the same as the database |
   | Healthcheck | HTTP, path `/health` |
   | Restart Policy | Always (the server exits when it cannot reach the database at start; the default gives up after 10 tries) |
   | Serverless | on (decided on 2 January 2027). The server sleeps after 5 to 10 minutes without outgoing traffic. The first request then took 7 to 9 seconds (measured on that day) and can fail with a 502. If that gets too slow for players, switch it off; it needs a new deployment |
   | Wait for CI | off |

6. **Repository.** Settings of `api`, Source, Connect Repo, `bifi627/quick-trick`, branch `main`. If the repository is missing in the list, give Railway's GitHub app access to it (GitHub, Settings, Applications, Railway, Configure). Then press Deploy for the staged changes. The build log should say `Using detected Dockerfile!`, and the deployment turns active after a few minutes.
7. **Domain.** Settings of `api`, Networking, Public Networking, Custom Domain, `api.quicktrick.bifigames.dev`, and the port the log names in `Now listening on`. The domain is registered at Railway, so its DNS can be set from there. If Railway shows a `CNAME` and a `TXT` record instead of adding them, enter both under railway.com/workspace/domains, `bifigames.dev`, DNS records; without the `TXT` record the address answers 404. A green check mark appears when it is verified; the certificate can take up to an hour.
8. **Check.** `curl https://api.quicktrick.bifigames.dev/health` answers `{"rulesVersion":2}`.

## Firebase setup

Only for sign-in; the free Spark plan is enough. Checked against Firebase's documentation on 2026-12-23.

1. **Project.** console.firebase.google.com, "Create a project", Google Analytics off. Ours has the id `quick-trick-75327`.
2. **Sign-in methods.** Security, Authentication, "Get started", tab "Sign-in method": enable Anonymous, Google and Email/Password, and save each. Leave "Email link" off: the free plan sends 5 such emails a day.
3. **API key.** Project settings, General, "Your apps", `</>`, register a web app. `apiKey` goes into the app. It is not a secret: it only names the project.
4. **Restrict the key.** console.cloud.google.com/apis/credentials, the same project, "Browser key (auto created by Firebase)". Application restrictions: None, because the app's web requests carry nothing Google could check. API restrictions: "Restrict key", only `Identity Toolkit API` and `Token Service API`.
5. **Android apps, for the Google login** (checked against Google's documentation on 2026-12-29). Google shows its dialog only to apps whose id and signing key it knows. Project settings, General, "Your apps", "Add app", Android; skip the download of `google-services.json` and the steps after it, the game does not use them. Fingerprints are added later in the same place, "Add fingerprint".

   | Package name | SHA-1 fingerprint |
   | --- | --- |
   | `dev.bifigames.quicktrick` | from Play Console: "Protected with Play", "Play Store protection", "Manage Play app signing". Not the upload key's. Add all three SHA-1 fingerprints (German button: "Alle Zertifikat-Fingerabdrücke kopieren"). With quantum-ready signing Google uses three keys: a classic and a post-quantum one for Android 17 and higher, and another classic one, listed under the previous keys, for older versions. If one is missing, the login fails on the phones that use it. After a key change, add the new ones and keep the old. |
   | `dev.bifigames.quicktrick.test` | of the debug key on the PC that makes the test build: `keytool -list -v -keystore ~/.android/debug.keystore -storepass android` (`keytool` is in Unity's `AndroidPlayer/OpenJDK/bin`) |

   The client id in `GoogleLogin.cs` is not one of these: it is the web client Firebase created with the Google login (Sign-in method, Google, "Web SDK configuration"). If a fingerprint is missing, the dialog fails or closes by itself, and Google may report that as closed by the player. The phone's log has the reason: `adb logcat -s GoogleLogin`.
6. **Web addresses, for the Google login** (checked against Google's documentation on 2026-12-29). Google logs in only from addresses it knows. console.cloud.google.com/auth/clients, the same project, "Web client (auto created by Google Service)", "Authorized JavaScript origins": `https://play.quicktrick.bifigames.dev` and `https://account.quicktrick.bifigames.dev`, and for tests on your machine `http://localhost` and `http://localhost:5000`. A change can take from five minutes to a few hours. If an address is missing, the button is there, but Google's window shows the error `origin_mismatch`. So start the local web build (`docs/architecture.md`) with `-p 5000:8080` instead. On `http://localhost`, Google also asks for the header `Referrer-Policy: no-referrer-when-downgrade`, which `Web/nginx.conf.template` does not send. The end of the login needs our server too, and that lets localhost in only with `WebOrigin` ("Browsers" above).

## Backups

None for now (decided on 24 December 2026, while the runs are test data); to be decided again before the public release. Railway's documentation on 2026-12-23: the service's Backups tab offers daily, weekly and monthly backups (volume prices, changed data only; wiping the volume deletes them) and point-in-time recovery over about four weeks (kept in a bucket, 0.015 USD per GB and month plus traffic). It names no plan limit, but a Railway employee wrote in 2025 that the tab needs the Pro plan. The fallback is a cron service that writes `pg_dump` into a bucket.

## Cost

Railway's prices on 2026-12-23: Hobby plan 5 USD a month, which includes 5 USD of usage across all projects of the workspace. Usage: memory 10 USD per GB and month, CPU 20 USD per vCPU and month, volume 0.15 USD per GB and month, outgoing traffic 0.05 USD per GB; builds are free. Idle, server and database used about 42 MiB of memory each in local containers, so expect around 1 USD of usage a month while hardly anyone plays.
