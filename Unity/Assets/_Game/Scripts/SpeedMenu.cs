using System;
using UnityEngine;
using UnityEngine.UIElements;

/// <summary>
/// A test menu to try the speed effects on the phone: one button per effect that steps through its strengths, and the speed a run starts at.
/// The run stands still while it is open. Missing in copies installed from a store. Nothing is remembered after the app closes.
/// </summary>
[RequireComponent(typeof(UIDocument))]
public sealed class SpeedMenu : MonoBehaviour
{
    [SerializeField] private GameRunner runner;
    [SerializeField] private SpeedFeel speed;

    private VisualElement panel;
    private Button open;
    private float startBefore; // the start setting when the menu was opened

    private void OnEnable()
    {
        if (Application.installMode == ApplicationInstallMode.Store) return;
        VisualElement root = GetComponent<UIDocument>().rootVisualElement;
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
        panel.Add(new Button(() => Show(false)) { name = "speed-close", text = "PLAY" });
        Show(false);
    }

    private void OnDisable()
    {
        open?.RemoveFromHierarchy();
        panel?.RemoveFromHierarchy();
        runner.Paused = false;
    }

    private void Show(bool shown)
    {
        panel.style.display = shown ? DisplayStyle.Flex : DisplayStyle.None;
        open.style.display = shown ? DisplayStyle.None : DisplayStyle.Flex;
        runner.Paused = shown;
        if (shown) startBefore = runner.StartMetres;
        else if (runner.StartMetres != startBefore) runner.StartRun();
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
