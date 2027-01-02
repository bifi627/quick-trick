using Game.Core;
using UnityEngine;
using UnityEngine.UIElements;

/// <summary>
/// The pause button and what it opens: resume, which counts down before the run goes on, ABORT RUN and the settings.
/// Also opens by itself when the app goes to the background during a run.
/// </summary>
[RequireComponent(typeof(UIDocument), typeof(SettingsPanel))]
public sealed class PauseScreen : MonoBehaviour
{
    [SerializeField] private GameRunner runner;

    /// <summary>One per number shown. Only a test changes it.</summary>
    public float CountdownSeconds { get; set; } = 3f;

    private VisualElement screen;
    private Label count;
    private Button pause, resume, abort, settings;
    private float runsAt; // when the countdown ends, in unscaled time; 0 while there is none
    private bool sure;    // ABORT RUN was tapped once

    private void OnEnable()
    {
        VisualElement root = GetComponent<UIDocument>().rootVisualElement;
        screen = root.Q("pause-screen");
        count = root.Q<Label>("countdown");
        pause = root.Q<Button>("pause");
        resume = root.Q<Button>("resume");
        abort = root.Q<Button>("abort");
        settings = root.Q<Button>("pause-settings");
        pause.clicked += Pause;
        resume.clicked += Resume;
        abort.clicked += Abort;
        settings.clicked += GetComponent<SettingsPanel>().Open;
        runner.OnPauseButton = at => pause.worldBound.Contains(
            RuntimePanelUtils.ScreenToPanel(pause.panel, new Vector2(at.x, Screen.height - at.y))); // the panel counts from the top
    }

    private void OnDisable()
    {
        pause.clicked -= Pause;
        resume.clicked -= Resume;
        abort.clicked -= Abort;
        settings.clicked -= GetComponent<SettingsPanel>().Open;
        runner.OnPauseButton = null;
        AudioListener.pause = false; // global: must not outlive this scene
    }

    // Called on Android when the app goes to the background and when it comes back. Not OnApplicationFocus: the phone's keyboard
    // sends that one too (checked: script reference of both, Unity 6000.7).
    private void OnApplicationPause(bool away)
    {
        if (away) Pause();
    }

    // A browser sends only this one, when the player goes to another tab or window. Its keyboard does no harm: no text is typed during a run.
    private void OnApplicationFocus(bool here)
    {
        if (!here && Application.platform == RuntimePlatform.WebGLPlayer) Pause();
    }

    private void Update()
    {
        if (runsAt == 0f) return;
        float left = runsAt - Time.unscaledTime; // the game's own time stands still
        if (left <= 0f) Close();
        else count.text = Mathf.CeilToInt(left).ToString();
    }

    /// <summary>The back gesture during a run: pauses, or goes on like the resume button.</summary>
    public void Back()
    {
        if (screen.ClassListContains("show") && runsAt == 0f) Resume();
        else Pause();
    }

    /// <summary>Stops the run, or the countdown. Does nothing without a run, and while the test menu holds it. A run that waits for its ticket does not start.</summary>
    private void Pause()
    {
        runner.StopAsking(); // a run must not start while nobody looks
        if (runner.Sim.State == RiderState.Over || (runner.InMenu && runsAt == 0f)) return;
        runner.Paused = true;
        AudioListener.pause = true; // or a rail's scrape would go on
        runsAt = 0f;
        sure = false;
        abort.Say("abort");
        screen.RemoveFromClassList("counting");
        screen.BringToFront(); // over the test menu's button, which is added later
        screen.AddToClassList("show");
    }

    private void Resume()
    {
        if (runner.Prompt != null) { Close(); return; } // back to the prompt, which still holds the run: nothing to count down to
        runsAt = Time.unscaledTime + CountdownSeconds;
        count.text = CountdownSeconds.ToString("0");
        screen.AddToClassList("counting");
    }

    private void Abort()
    {
        if (!sure)
        {
            sure = true;
            if (runner.EarnsCoins && runner.Record.Coins > 0) abort.Say("abort-coins", runner.Record.Coins);
            else abort.Say("abort-sure");
            return;
        }
        Close();
        GetComponent<MenuPages>().Home();
    }

    /// <summary>Lets go of the run, without a countdown.</summary>
    public void Close()
    {
        runsAt = 0f;
        screen.RemoveFromClassList("show");
        AudioListener.pause = false;
        runner.Paused = false;
    }
}
