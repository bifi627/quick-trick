using System;
using UnityEngine;
using UnityEngine.UIElements;

/// <summary>
/// A test menu to try the speed effects on the phone: one button per effect that steps through its strengths, and the speed a run starts at.
/// The run stands still while it is open. Seven quick taps on the version in the settings show or hide its button, and the phone
/// remembers that; until then it is hidden in the web version and in copies installed from a store. The settings are not remembered after the app closes.
/// </summary>
[RequireComponent(typeof(UIDocument), typeof(NamePrompt))]
public sealed class SpeedMenu : MonoBehaviour
{
    private const string ShownKey = "test-menu";
    private const int TapsToSwitch = 7;

    [SerializeField] private GameRunner runner;
    [SerializeField] private SpeedFeel speed;

    private VisualElement panel;
    private Button open, version;
    private int taps;
    private float lastTap;
    private float startBefore; // the start setting when the menu was opened

    private void OnEnable()
    {
        VisualElement root = GetComponent<UIDocument>().rootVisualElement;
        version = root.Q<Button>("version");
        version.clicked += CountTap;
        open = new Button(() => Show(true)) { name = "speed-open", text = "TEST" };
        panel = new VisualElement { name = "speed-menu" };
        root.Add(open);
        root.Add(panel);

        SpeedFeel.Strengths s = speed.strength;
        Effect("Poles", () => s.poles, v => s.poles = v);
        Effect("Camera", () => s.view, v => s.view = v);
        Effect("Streaks", () => s.streaks, v => s.streaks = v);
        Effect("Snow plume", () => s.plume, v => s.plume = v);
        Effect("Sound", () => s.sound, v => s.sound = v);
        Effect("Rider pose", () => s.pose, v => s.pose = v);
        Effect("Kick every 500 m", () => s.kick, v => s.kick = v);
        Row("Start speed as at", new[] { 0f, 1000f, 2000f, 3000f }, m => $"{m:0} m", () => runner.StartMetres,
            v => runner.StartMetres = v);
        // The art test is a second scene on top of this one. It is only in the build profile "Android Test", so the editor needs its path.
#if UNITY_EDITOR
        panel.Add(new Button(() => UnityEditor.SceneManagement.EditorSceneManager.LoadSceneInPlayMode("Assets/_Game/Playground/Playground.unity",
            new UnityEngine.SceneManagement.LoadSceneParameters(UnityEngine.SceneManagement.LoadSceneMode.Additive))) { name = "art-test", text = "Art test" });
#elif QT_TEST
        panel.Add(new Button(() => UnityEngine.SceneManagement.SceneManager.LoadScene("Playground", UnityEngine.SceneManagement.LoadSceneMode.Additive)) { name = "art-test", text = "Art test" });
#endif
        panel.Add(new Button(() => Show(false)) { name = "speed-close", text = "PLAY" });
        startBefore = runner.StartMetres;
        Show(false);
    }

    private void OnDisable()
    {
        version.clicked -= CountTap;
        open.RemoveFromHierarchy();
        panel.RemoveFromHierarchy();
        runner.Paused = false;
    }

    public bool Shown => panel.style.display == DisplayStyle.Flex;

    public void Close() => Show(false);

    private static bool Available
    {
        get => PlayerPrefs.GetInt(ShownKey, Application.installMode == ApplicationInstallMode.Store || Application.platform == RuntimePlatform.WebGLPlayer ? 0 : 1) == 1;
        set { PlayerPrefs.SetInt(ShownKey, value ? 1 : 0); PlayerPrefs.Save(); }
    }

    private void CountTap()
    {
        taps = Time.unscaledTime - lastTap > 1f ? 1 : taps + 1;
        lastTap = Time.unscaledTime;
        if (taps < TapsToSwitch) return;
        taps = 0;
        Available = !Available;
        open.style.display = Available ? DisplayStyle.Flex : DisplayStyle.None; // not Show: closing the menu can start a run
    }

    private void Show(bool shown)
    {
        if (!shown && runner.StartMetres != startBefore && runner.Challenge == null) // a challenge has its own speed and goes on
        {
            // The menu stays open under the name prompt, which can be left without an answer.
            GetComponent<NamePrompt>().Before(runner.NextIsRanked, StartRun);
            return;
        }
        panel.style.display = shown ? DisplayStyle.Flex : DisplayStyle.None;
        open.style.display = shown || !Available ? DisplayStyle.None : DisplayStyle.Flex;
        if (shown) startBefore = runner.StartMetres;
        runner.Paused = shown;
    }

    private void StartRun()
    {
        runner.StartRun();
        startBefore = runner.StartMetres;
        Show(false);
    }

    private void Effect(string label, Func<float> get, Action<float> set) =>
        Row(label, new[] { 0f, 0.5f, 1f, 1.5f, 2f }, v => v == 0f ? "off" : $"{v * 100f:0} %", get, set);

    /// <summary>A button that steps to the next value on each tap and starts over after the last.</summary>
    private void Row(string label, float[] values, Func<float, string> show, Func<float> get, Action<float> set)
    {
        var button = new Button { text = $"{label}: {show(get())}" };
        button.clicked += () =>
        {
            set(values[(Array.IndexOf(values, get()) + 1) % values.Length]); // a value from the Inspector is not in the list: starts at the first
            button.text = $"{label}: {show(get())}";
        };
        panel.Add(button);
    }
}
