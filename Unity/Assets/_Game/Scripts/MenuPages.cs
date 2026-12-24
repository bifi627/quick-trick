using Game.Core;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UIElements;

/// <summary>
/// The pages before a run: the landing page with the game modes, the page of endless with PLAY and Ranked or Practice, and the Quests page
/// with every challenge.
/// Also shows the icons top right, which the end screen shares, and answers Android's back gesture.
/// </summary>
[RequireComponent(typeof(UIDocument), typeof(NamePrompt), typeof(SettingsPanel))]
[RequireComponent(typeof(BoardScreen), typeof(SpeedMenu), typeof(PauseScreen))]
public sealed class MenuPages : MonoBehaviour
{
    [SerializeField] private GameRunner runner;
    [SerializeField] private RiderView rider;

    private enum Page { Landing, Endless, Quests }

    private VisualElement hud, landing, mode, questPage, corner, board;
    private Button endless, quests, modeBack, questsBack, play, ranked, practice, home;
    private Label note;
    private Page page;

    private void OnEnable()
    {
        VisualElement root = GetComponent<UIDocument>().rootVisualElement;
        hud = root.Q("hud");
        landing = root.Q("landing");
        mode = root.Q("mode");
        questPage = root.Q("quests-page");
        corner = root.Q("corner");
        board = root.Q("board-open"); // BoardScreen opens the list
        note = root.Q<Label>("kind-note");
        endless = root.Q<Button>("endless");
        quests = root.Q<Button>("quests");
        modeBack = root.Q<Button>("mode-back");
        questsBack = root.Q<Button>("quests-back");
        play = root.Q<Button>("play");
        ranked = root.Q<Button>("ranked");
        practice = root.Q<Button>("practice");
        home = root.Q<Button>("home");
        endless.clicked += OpenEndless;
        quests.clicked += OpenQuests;
        modeBack.clicked += OpenLanding;
        questsBack.clicked += OpenLanding;
        play.clicked += Play;
        ranked.clicked += ChooseRanked;
        practice.clicked += ChoosePractice;
        home.clicked += Home;
        ListQuests(root.Q("quest-list"));
    }

    private void OnDisable()
    {
        endless.clicked -= OpenEndless;
        quests.clicked -= OpenQuests;
        modeBack.clicked -= OpenLanding;
        questsBack.clicked -= OpenLanding;
        play.clicked -= Play;
        ranked.clicked -= ChooseRanked;
        practice.clicked -= ChoosePractice;
        home.clicked -= Home;
    }

    private void Update()
    {
        // Android's back gesture arrives as the Escape key (checked: Input System 1.x manual, "Detect the Android back button").
        if (Keyboard.current?.escapeKey.wasPressedThisFrame == true) Back();
    }

    private void LateUpdate()
    {
        bool waiting = runner.Waiting;
        bool over = runner.Sim.State == RiderState.Over;
        hud.EnableInClassList("hide", waiting || over);
        landing.EnableInClassList("show", waiting && page == Page.Landing);
        mode.EnableInClassList("show", waiting && page == Page.Endless);
        questPage.EnableInClassList("show", waiting && page == Page.Quests);
        rider.FacesCamera = waiting && page == Page.Landing;
        corner.EnableInClassList("show", waiting || over);
        corner.SetEnabled(waiting || runner.CanRestart); // a late steering tap must not open anything
        board.EnableInClassList("hide", waiting ? page != Page.Endless : runner.Challenge != null); // only endless has one

        // Locked on Practice while no ranked run is possible. The choice is kept, so it goes back to Ranked by itself.
        bool canRank = runner.CanRank;
        ranked.SetEnabled(canRank);
        ranked.EnableInClassList("chosen", runner.NextIsRanked);
        practice.EnableInClassList("chosen", !runner.NextIsRanked);
        note.text = canRank ? "" : runner.NextRunNotice;
    }

    /// <summary>Leaves the run for its mode's page.</summary>
    public void Home()
    {
        page = runner.Challenge != null ? Page.Quests : Page.Endless;
        runner.ShowWaiting();
    }

    private void OpenLanding() => page = Page.Landing;

    private void OpenEndless() => page = Page.Endless;

    private void OpenQuests() => page = Page.Quests;

    /// <summary>Every quest with a button per challenge.</summary>
    private void ListQuests(VisualElement list)
    {
        list.Clear();
        foreach (Quest quest in Quests.All)
        {
            var name = new Label(quest.Name) { pickingMode = PickingMode.Ignore };
            name.AddToClassList("quest-name");
            list.Add(name);
            foreach (Challenge challenge in quest.Challenges)
                list.Add(new Button(() => runner.StartChallenge(challenge.Id)) { name = "challenge-" + challenge.Id, text = challenge.Name });
        }
    }

    private void ChooseRanked() => runner.Practice = false;

    private void ChoosePractice()
    {
        if (runner.CanRank) runner.Practice = true; // a tap on the locked toggle is no choice
    }

    private void Play() => GetComponent<NamePrompt>().Before(runner.NextIsRanked, () => runner.StartRun());

    /// <summary>One step back from whatever is on top. From the landing page it leaves the app; during a run it pauses.</summary>
    private void Back()
    {
        var prompt = GetComponent<NamePrompt>();
        var settings = GetComponent<SettingsPanel>();
        var list = GetComponent<BoardScreen>();
        var test = GetComponent<SpeedMenu>();
        if (prompt.Shown) prompt.Cancel();
        else if (settings.Shown) settings.Close();
        else if (list.Shown) list.Close();
        else if (test.Shown) test.Close();
        else if (runner.CanRestart) Home();
        else if (!runner.Waiting) GetComponent<PauseScreen>().Back();
        else if (page != Page.Landing) OpenLanding();
        else Application.Quit();
    }
}
