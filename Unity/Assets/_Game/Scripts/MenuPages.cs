using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UIElements;

/// <summary>
/// The two pages before a run: the landing page with the game modes, and the page of the one mode there is, with PLAY and Ranked or Practice.
/// Also shows the icons top right, which the end screen shares, and answers Android's back gesture.
/// </summary>
[RequireComponent(typeof(UIDocument), typeof(NamePrompt), typeof(SettingsPanel))]
[RequireComponent(typeof(BoardScreen), typeof(SpeedMenu), typeof(PauseScreen))]
public sealed class MenuPages : MonoBehaviour
{
    [SerializeField] private GameRunner runner;
    [SerializeField] private RiderView rider;

    private VisualElement hud, landing, mode, corner, board;
    private Button endless, modeBack, play, ranked, practice, home;
    private Label note;
    private bool modeChosen; // false: the landing page

    private void OnEnable()
    {
        VisualElement root = GetComponent<UIDocument>().rootVisualElement;
        hud = root.Q("hud");
        landing = root.Q("landing");
        mode = root.Q("mode");
        corner = root.Q("corner");
        board = root.Q("board-open"); // BoardScreen opens the list
        note = root.Q<Label>("kind-note");
        endless = root.Q<Button>("endless");
        modeBack = root.Q<Button>("mode-back");
        play = root.Q<Button>("play");
        ranked = root.Q<Button>("ranked");
        practice = root.Q<Button>("practice");
        home = root.Q<Button>("home");
        endless.clicked += ChooseMode;
        modeBack.clicked += LeaveMode;
        play.clicked += Play;
        ranked.clicked += ChooseRanked;
        practice.clicked += ChoosePractice;
        home.clicked += Home;
    }

    private void OnDisable()
    {
        endless.clicked -= ChooseMode;
        modeBack.clicked -= LeaveMode;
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
        bool over = runner.Sim.State == Game.Core.RiderState.Over;
        hud.EnableInClassList("hide", waiting || over);
        landing.EnableInClassList("show", waiting && !modeChosen);
        mode.EnableInClassList("show", waiting && modeChosen);
        rider.FacesCamera = waiting && !modeChosen;
        corner.EnableInClassList("show", waiting || over);
        corner.SetEnabled(waiting || runner.CanRestart); // a late steering tap must not open anything
        board.EnableInClassList("hide", waiting && !modeChosen);

        // Locked on Practice while no ranked run is possible. The choice is kept, so it goes back to Ranked by itself.
        bool canRank = runner.CanRank;
        ranked.SetEnabled(canRank);
        ranked.EnableInClassList("chosen", runner.NextIsRanked);
        practice.EnableInClassList("chosen", !runner.NextIsRanked);
        note.text = canRank ? "" : runner.NextRunNotice;
    }

    /// <summary>Leaves the run for the mode's page.</summary>
    public void Home()
    {
        modeChosen = true;
        runner.ShowWaiting();
    }

    private void ChooseMode() => modeChosen = true;

    private void LeaveMode() => modeChosen = false;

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
        else if (modeChosen) LeaveMode();
        else Application.Quit();
    }
}
