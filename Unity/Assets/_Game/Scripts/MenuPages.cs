using System.Collections.Generic;
using System.Linq;
using Game.Core;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UIElements;

/// <summary>
/// The pages before a run: the landing page with the game modes, the page of endless with its play button and Ranked or Practice, the one of the daily
/// challenge with the week, its marks and medals, and the Quests page with every quest and its challenges. The very first start of the app goes into the
/// tutorial instead, and until that is finished, a warning stands before the pages of endless and of the daily challenge.
/// Also shows the icons top right, which the end screen shares, and answers Android's back gesture.
/// </summary>
[RequireComponent(typeof(UIDocument), typeof(NamePrompt), typeof(SettingsPanel))]
[RequireComponent(typeof(BoardScreen), typeof(SpeedMenu), typeof(PauseScreen))]
[RequireComponent(typeof(LoginScreen))]
public sealed class MenuPages : MonoBehaviour
{
    [SerializeField] private GameRunner runner;
    [SerializeField] private RiderView rider;

    private enum Page { Landing, Warning, Endless, Daily, Quests }

    private VisualElement root, asking, hud, landing, warning, mode, dailyPage, marks, questPage, questList, corner, board, balance, dailyWeek;
    private Button endless, daily, quests, modeBack, dailyBack, dailyPlay, questsBack, warningBack, warningPlay, warningSkip, play, ranked, practice, home, startUnranked;
    private BalanceSign balanceSign;
    private const float SilentSeconds = 1f; // of the wait for a ticket: nearly always the answer is there by then, and nothing flashes up
    private Label note, questsNote, dailyNote, dailyName, dailyBest, dailyTotal, dailyStreak, dailyNotice;
    private List<VisualElement> cardMedals; // three, lowest first
    private readonly Button[] days = new Button[7]; // Monday first
    private string chosenDay; // the date of an earlier day whose challenge the page shows, null for today
    private Button sure; // the skip button that was tapped once
    private Page page, warned = Page.Endless; // warned: the one that the warning stands before
    private int received; // QuestSave.Received, as the page shows it

    private void OnEnable()
    {
        root = GetComponent<UIDocument>().rootVisualElement;
        hud = root.Q("hud");
        asking = root.Q("asking");
        startUnranked = root.Q<Button>("start-unranked");
        landing = root.Q("landing");
        warning = root.Q("warning");
        mode = root.Q("mode");
        dailyPage = root.Q("daily-page");
        questPage = root.Q("quests-page");
        corner = root.Q("corner");
        board = root.Q("board-open"); // BoardScreen opens the list
        balance = root.Q("balance");
        balanceSign = new BalanceSign(balance, root.Q("earned")[0]);
        note = root.Q<Label>("kind-note");
        endless = root.Q<Button>("endless");
        quests = root.Q<Button>("quests");
        daily = root.Q<Button>("daily");
        dailyBack = root.Q<Button>("daily-back");
        dailyPlay = root.Q<Button>("daily-play");
        dailyNote = root.Q<Label>("daily-note");
        dailyName = root.Q<Label>("daily-name");
        dailyBest = root.Q<Label>("daily-best");
        dailyTotal = root.Q<Label>("daily-total");
        dailyStreak = root.Q<Label>("daily-streak");
        dailyNotice = root.Q<Label>("daily-notice");
        dailyWeek = root.Q("daily-week");
        AddDays();
        cardMedals = daily.Query(className: "medal").ToList();
        marks = root.Q("daily-marks");
        modeBack = root.Q<Button>("mode-back");
        questsBack = root.Q<Button>("quests-back");
        questsNote = root.Q<Label>("quests-note");
        warningBack = root.Q<Button>("warning-back");
        warningPlay = root.Q<Button>("warning-play");
        warningSkip = root.Q<Button>("warning-skip");
        play = root.Q<Button>("play");
        ranked = root.Q<Button>("ranked");
        practice = root.Q<Button>("practice");
        home = root.Q<Button>("home");
        endless.clicked += OpenEndless;
        daily.clicked += OpenDaily;
        dailyBack.clicked += OpenLanding;
        dailyPlay.clicked += PlayDaily;
        quests.clicked += OpenQuests;
        modeBack.clicked += OpenLanding;
        questsBack.clicked += OpenLanding;
        warningBack.clicked += OpenLanding;
        warningPlay.clicked += PlayTutorial;
        warningSkip.clicked += SkipTutorial;
        play.clicked += Play;
        startUnranked.clicked += runner.StartUnranked;
        ranked.clicked += ChooseRanked;
        practice.clicked += ChoosePractice;
        home.clicked += Home;
        questList = root.Q("quest-list");
    }

    private void Start()
    {
        OpenLanding();
        if (QuestSave.FirstStart() && !EndlessOpen) PlayTutorial();
    }

    private void OnDisable()
    {
        endless.clicked -= OpenEndless;
        daily.clicked -= OpenDaily;
        dailyBack.clicked -= OpenLanding;
        dailyPlay.clicked -= PlayDaily;
        quests.clicked -= OpenQuests;
        modeBack.clicked -= OpenLanding;
        questsBack.clicked -= OpenLanding;
        warningBack.clicked -= OpenLanding;
        warningPlay.clicked -= PlayTutorial;
        warningSkip.clicked -= SkipTutorial;
        play.clicked -= Play;
        startUnranked.clicked -= runner.StartUnranked;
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
        if (waiting && received != QuestSave.Received) Open(page == Page.Warning && EndlessOpen ? warned : page);
        hud.EnableInClassList("hide", waiting || over);
        asking.EnableInClassList("show", runner.Asking); // takes all touches
        asking.EnableInClassList("slow", runner.AskingSeconds >= SilentSeconds);
        landing.EnableInClassList("show", waiting && page == Page.Landing);
        warning.EnableInClassList("show", waiting && page == Page.Warning);
        mode.EnableInClassList("show", waiting && page == Page.Endless);
        dailyPage.EnableInClassList("show", waiting && page == Page.Daily);
        questPage.EnableInClassList("show", waiting && page == Page.Quests);
        rider.FacesCamera = waiting && page == Page.Landing;
        var login = GetComponent<LoginScreen>();
        bool asked = GetComponent<NamePrompt>().Shown || login.FormShown;
        root.EnableInClassList("asked", asked);
        bool covered = asked || login.OfferShown || GetComponent<SettingsPanel>().Shown || GetComponent<BoardScreen>().Shown;
        root.EnableInClassList("covered", covered);
        corner.EnableInClassList("show", waiting || over);
        corner.SetEnabled(waiting || runner.CanRestart); // a late steering tap must not open anything
        board.EnableInClassList("hide", waiting ? page != Page.Endless : !runner.IsEndless); // only endless has one

        int? coins = Account.Current.Balance;
        balance.EnableInClassList("hide", coins == null || (waiting ? page is not (Page.Landing or Page.Endless) : !runner.IsEndless)); // endless earns them
        bool paid = over && runner.IsEndless && runner.Counts && Leaderboard.Current.LastRunPaid == true;
        if ((waiting || over) && !covered) balanceSign.Show(coins, paid ? runner.Record : null); // coins that fly wait until they can be seen

        // Locked on Practice while no ranked run is possible, because the app is too old. The choice is kept, so it goes back to Ranked by itself.
        bool canRank = runner.CanRank;
        ranked.SetEnabled(canRank);
        ranked.EnableInClassList("chosen", runner.NextIsRanked);
        practice.EnableInClassList("chosen", !runner.NextIsRanked);
        note.Say(canRank && runner.Practice ? null : runner.NextRunNotice);
        note.EnableInClassList("hide", note.text == "");
        if (waiting) ShowDaily();
    }

    /// <summary>Today's challenge on its card and its page. Asked every frame: the server's answer can come at any time, and so can the next day.</summary>
    private void ShowDaily()
    {
        DailyWeek today = Leaderboard.Current.Daily;
        string kind = KindOf(today), notice = Leaderboard.Current.DailyNotice;
        dailyNote.Say(kind ?? (today == null ? "daily-note" : notice));
        for (int i = 0; i < cardMedals.Count; i++)
        {
            cardMedals[i].EnableInClassList("hide", kind == null);
            if (kind != null) Hud.ShowMedal(cardMedals[i], today.Has(i), today.Waits(i));
        }

        Daily shown = today?.FindOrToday(chosenDay);
        kind = KindOf(shown);
        if (shown != today) notice = kind == null ? "daily-outdated" : today.Challenge == null ? "daily-late" : notice ?? "daily-late";
        ShowWeek(today, shown);
        dailyName.Say(kind);
        dailyName.EnableInClassList("hide", kind == null);
        marks.EnableInClassList("hide", kind == null);
        if (kind != null) Hud.ShowMarks(marks, shown);
        dailyBest.Say(kind == null || shown.Best == 0 ? null : "daily-best", shown?.Best ?? 0);
        dailyBest.EnableInClassList("hide", dailyBest.text == "");
        dailyTotal.text = today?.total.ToString();
        dailyTotal.parent.EnableInClassList("hide", today == null);
        dailyStreak.text = today?.streak.ToString();
        dailyStreak.parent.EnableInClassList("hide", today == null || today.streak == 0);
        dailyNotice.Say(notice);
        dailyNotice.EnableInClassList("hide", notice == null);
        dailyPlay.SetEnabled(kind != null);
    }

    private static string KindOf(Daily day) => day?.Challenge == null ? null : "daily-" + day.challengeId;

    /// <summary>A board for each day of the week: its name, and its medals once it has begun.</summary>
    private void AddDays()
    {
        dailyWeek.Clear();
        for (int i = 0; i < days.Length; i++)
        {
            var day = days[i] = new Button { name = "day-" + (i + 1) };
            day.AddToClassList("day");
            var weekday = new Label { pickingMode = PickingMode.Ignore };
            weekday.Say("weekday-" + (i + 1));
            day.Add(weekday);
            var medals = new VisualElement { pickingMode = PickingMode.Ignore };
            medals.AddToClassList("line");
            for (int m = 0; m < 3; m++) medals.Add(Hud.Medal());
            day.Add(medals);
            int tapped = i;
            day.clicked += () => chosenDay = Leaderboard.Current.Daily?.earlier.FirstOrDefault(earlier => earlier.Weekday == tapped)?.day;
            dailyWeek.Add(day);
        }
    }

    private void ShowWeek(DailyWeek today, Daily shown)
    {
        bool any = today?.Days.Any(day => day.Challenge != null) == true;
        dailyWeek.EnableInClassList("hide", !any);
        if (!any) return;
        for (int i = 0; i < days.Length; i++)
        {
            Daily day = today.Days.FirstOrDefault(d => d.Weekday == i);
            days[i].SetEnabled(day != null);
            days[i].EnableInClassList("chosen", day != null && day == shown);
            if (day == null) continue; // not begun: disabled, which hides the medals
            var medals = days[i][1];
            for (int m = 0; m < 3; m++) Hud.ShowMedal(medals[m], day.Has(m), day.Waits(m));
        }
    }

    /// <summary>Leaves the run for the page it was started on. A first start of the app began in the tutorial: that leads to the landing page.</summary>
    public void Home()
    {
        if (runner.IsEndless) OpenEndless();
        else if (runner.Daily != null) OpenDaily(runner.DailyIsLate ? runner.Daily.day : null);
        else Open(page);
        runner.ShowWaiting();
    }

    /// <summary>Another player has taken over this device: drops the run, which was the old one's, and shows the landing page.</summary>
    public void StartOver()
    {
        GetComponent<PauseScreen>().Close();
        OpenLanding();
        runner.ShowWaiting();
    }

    /// <summary>Leaves the tutorial that has just opened endless for the page of endless.</summary>
    public void ToEndless()
    {
        OpenEndless();
        runner.ShowWaiting();
    }

    private static bool EndlessOpen => QuestSave.Load().IsOpen(Feature.Endless);

    private void OpenLanding() => Open(Page.Landing);

    private void OpenEndless()
    {
        Account.Current.WarmUp();
        OpenMode(Page.Endless);
    }

    private void OpenDaily() => OpenDaily(null);

    /// <param name="day">The date of an earlier day of this week, or null for today.</param>
    private void OpenDaily(string day)
    {
        chosenDay = day;
        _ = Leaderboard.Current.Sync(); // if today's is not loaded yet
        OpenMode(Page.Daily);
    }

    /// <summary>Endless and the daily challenge open together, with the tutorial.</summary>
    private void OpenMode(Page mode)
    {
        warned = mode;
        Open(EndlessOpen ? mode : Page.Warning);
    }

    private void OpenQuests() => Open(Page.Quests);

    /// <summary>Shows a page, with the progress as it is now.</summary>
    private void Open(Page next)
    {
        page = next;
        sure = null;
        received = QuestSave.Received;
        QuestProgress progress = QuestSave.Load();
        ShowCount(questsNote, progress, progress.Current);
        warningPlay.Say(progress.CountDone(Quests.Tutorial) == 0 ? "tutorial-play" : "tutorial-continue");
        warningSkip.Say("skip-tutorial");
        ListQuests(progress);
    }

    /// <summary>Such as "Tutorial 2 / 4".</summary>
    private static void ShowCount(Label label, QuestProgress progress, Quest quest) =>
        label.Say("quest-" + quest.Id, progress.CountDone(quest), quest.Challenges.Count);

    /// <summary>Marks a line of the Quests page as done, skipped or locked.</summary>
    private static void Mark(VisualElement line, ProgressState state)
    {
        if (state == ProgressState.Open) return;
        line.AddToClassList("i-" + state.ToString().ToLowerInvariant());
        if (line is Button) line.Add(Hud.Icon("mark")); // shows the icon of the line, whose background is the board
        else line.AddToClassList("mark");
    }

    private void PlayTutorial()
    {
        page = Page.Landing; // where leaving it leads
        runner.StartChallenge(QuestSave.Load().Next(Quests.Tutorial).Id);
    }

    private void SkipTutorial()
    {
        if (!Sure(warningSkip)) return;
        QuestSave.Skip(Quests.Tutorial);
        OpenMode(warned);
    }

    /// <summary>False for the first tap, which only asks.</summary>
    private bool Sure(Button skip)
    {
        if (sure == skip) return true;
        sure = skip;
        skip.Say("skip-sure");
        return false;
    }

    /// <summary>Every quest with its count, a button per challenge that shows how far the player is, and a way to skip an open tutorial.</summary>
    private void ListQuests(QuestProgress progress)
    {
        questList.Clear();
        foreach (Quest quest in Quests.All)
        {
            var name = new Label { name = "quest-" + quest.Id, pickingMode = PickingMode.Ignore };
            ShowCount(name, progress, quest);
            name.AddToClassList("quest-name");
            Mark(name, progress.State(quest));
            questList.Add(name);
            foreach (Challenge challenge in quest.Challenges)
            {
                ProgressState state = progress.State(challenge.Id);
                var button = new Button(() => runner.StartChallenge(challenge.Id)) { name = "challenge-" + challenge.Id };
                button.Say("challenge-" + challenge.Id);
                Mark(button, state);
                button.EnableInClassList("next", state == ProgressState.Open);
                button.SetEnabled(state != ProgressState.Locked);
                questList.Add(button);
            }
            if (!progress.CanSkip(quest)) continue;
            var skip = new Button { name = "skip-" + quest.Id };
            skip.Say("skip-" + quest.Id);
            skip.AddToClassList("skip-quest");
            skip.clicked += () =>
            {
                if (!Sure(skip)) return;
                QuestSave.Skip(quest);
                OpenQuests();
            };
            questList.Add(skip);
        }
    }

    private void ChooseRanked() => runner.Practice = false;

    private void ChoosePractice()
    {
        if (runner.CanRank) runner.Practice = true; // a tap on the locked toggle is no choice
    }

    private void Play() => runner.StartRun();

    private void PlayDaily() => runner.StartDaily(chosenDay);

    /// <summary>One step back from whatever is on top. From the landing page it leaves the app; during a run it pauses.</summary>
    private void Back()
    {
        var prompt = GetComponent<NamePrompt>();
        var settings = GetComponent<SettingsPanel>();
        var list = GetComponent<BoardScreen>();
        var test = GetComponent<SpeedMenu>();
        var login = GetComponent<LoginScreen>();
        if (prompt.Shown) prompt.Cancel();
        else if (login.FormShown) login.CloseForm();
        else if (login.OfferShown) login.CloseOffer();
        else if (settings.Shown) settings.Close();
        else if (list.Shown) list.Close();
        else if (test.Shown) test.Close();
        else if (runner.Asking) runner.StopAsking();
        else if (runner.CanRestart) Home();
        else if (!runner.Waiting) GetComponent<PauseScreen>().Back();
        else if (page != Page.Landing) OpenLanding();
        else if (Application.platform != RuntimePlatform.WebGLPlayer) Application.Quit(); // there it would only leave a dead page
    }
}
