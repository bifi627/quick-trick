using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Game.Core;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using UnityEngine.UIElements;
using Object = UnityEngine.Object;

/// <summary>Quest progress goes to the server and comes back from the player's other devices, against a stand-in for both.</summary>
public sealed class QuestSyncTests
{
    private string file;
    private List<string> server;  // the entries it has stored
    private List<string> sent;    // the body of each request
    private bool online;
    private string uid;           // another one for each test
    private Task wait;            // holds the server's answers back

    [SetUp]
    public void SetUp()
    {
        file = Path.Combine(Application.temporaryCachePath, "test-quest-account.json");
        NoNetwork.NewPlayer();
        server = new List<string>();
        sent = new List<string>();
        online = true;
        uid = System.Guid.NewGuid().ToString();
        wait = Task.CompletedTask;
        File.WriteAllText(file, "{\"refreshToken\":\"refresh\",\"uid\":\"" + uid + "\"}"); // has an account: without progress none would be created
        Account.Current = new Account(file, Answer);
    }

    [TearDown]
    public void TearDown()
    {
        Account.Current = NoNetwork.Offline();
        NoNetwork.TutorialDone();
        File.Delete(file);
    }

    private async Task<(long, string)> Answer(string method, string url, string contentType, string body, string token, string replaced)
    {
        if (url.Contains("securetoken")) return (200, "{\"id_token\":\"id\",\"refresh_token\":\"refresh\",\"expires_in\":\"3600\",\"user_id\":\"" + uid + "\"}");
        if (!url.EndsWith("/v1/player/quests")) return (0, null);
        if (!online) return (0, null);
        Assert.That(method, Is.EqualTo("PUT"));
        sent.Add(body);
        foreach (string id in Quests.All.SelectMany(q => q.Challenges.Select(c => c.Id).Append("-" + q.Id)))
            if (body.Contains($"\"{id}\"") && !server.Contains(id)) server.Add(id);
        string answer = "{\"quests\":[" + string.Join(",", server.Select(id => $"\"{id}\"")) + "]}";
        await wait;
        return (200, answer);
    }

    private static string Saved => PlayerPrefs.GetString(QuestSave.Key, "");

    [Test]
    public async Task What_either_side_has_done_ends_up_on_both()
    {
        server.AddRange(new[] { "steer", "-tutorial" });
        PlayerPrefs.SetString(QuestSave.Key, "steer,obstacles,volcano"); // the server does not know the last one yet
        int received = QuestSave.Received;

        await QuestSave.Sync();

        Assert.That(sent, Is.EqualTo(new[] { "{\"quests\":[\"steer\",\"obstacles\",\"volcano\"]}" }));
        Assert.That(server, Is.EqualTo(new[] { "steer", "-tutorial", "obstacles" }));
        Assert.That(Saved, Is.EqualTo("steer,obstacles,volcano,-tutorial"));
        Assert.That(QuestSave.Received, Is.EqualTo(received + 1));

        await QuestSave.Sync();
        Assert.That(sent, Has.Count.EqualTo(1), "nothing new, nothing sent");
    }

    [Test]
    public async Task A_finished_challenge_is_sent_at_once_or_when_the_connection_is_back()
    {
        await QuestSave.Sync();
        QuestSave.Complete("steer");
        await QuestSave.Sync();
        Assert.That(server, Is.EqualTo(new[] { "steer" }));

        online = false;
        QuestSave.Complete("obstacles");
        await QuestSave.Sync();
        Assert.That(server, Is.EqualTo(new[] { "steer" }));
        online = true;
        await QuestSave.Sync();
        Assert.That(server, Is.EqualTo(new[] { "steer", "obstacles" }));
    }

    [Test]
    public async Task A_challenge_finished_while_the_server_answers_is_not_lost()
    {
        server.Add("steer");
        var gate = new TaskCompletionSource<bool>();
        wait = gate.Task;
        PlayerPrefs.SetString(QuestSave.Key, "steer");
        Task first = QuestSave.Sync();
        QuestSave.Complete("obstacles");
        gate.SetResult(true);
        await first;

        Assert.That(Saved, Is.EqualTo("steer,obstacles"));
        await QuestSave.Sync();
        Assert.That(server, Is.EqualTo(new[] { "steer", "obstacles" }));
    }

    [UnityTest]
    public IEnumerator A_page_shows_the_progress_of_another_device_when_it_arrives()
    {
        QuestSave.FirstStart();
        server.Add("-tutorial");
        var gate = new TaskCompletionSource<bool>();
        wait = gate.Task;
        yield return SceneManager.LoadSceneAsync("Game", LoadSceneMode.Single);
        yield return null;
        VisualElement ui = Object.FindAnyObjectByType<UIDocument>().rootVisualElement;
        using (NavigationSubmitEvent submit = NavigationSubmitEvent.GetPooled())
        {
            submit.target = ui.Q("endless");
            ui.Q("endless").SendEvent(submit);
        }
        yield return null;
        yield return null;
        Task sync = QuestSave.Sync(); // the one the scene has started, or a new one
        Assert.That(ui.Q("warning").ClassListContains("show"), "the tutorial is still open here");

        gate.SetResult(true);
        while (!sync.IsCompleted) yield return null;
        yield return null;
        yield return null;
        Assert.That(ui.Q("warning").ClassListContains("show"), Is.False);
        Assert.That(ui.Q("mode").ClassListContains("show"), "endless is open now");
    }
}
