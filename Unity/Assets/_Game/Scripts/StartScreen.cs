using UnityEngine;
using UnityEngine.UIElements;

/// <summary>The screen after the app was opened: PLAY, and whether the run will be ranked. After it, the end screen starts the runs.</summary>
[RequireComponent(typeof(UIDocument), typeof(NamePrompt))]
public sealed class StartScreen : MonoBehaviour
{
    [SerializeField] private GameRunner runner;

    private VisualElement screen;
    private Label notice;
    private Button play;

    private void OnEnable()
    {
        VisualElement root = GetComponent<UIDocument>().rootVisualElement;
        screen = root.Q("start");
        notice = root.Q<Label>("first-run");
        play = root.Q<Button>("play");
        play.clicked += Play;
    }

    private void OnDisable() => play.clicked -= Play;

    private void LateUpdate()
    {
        screen.EnableInClassList("show", runner.Waiting);
        if (runner.Waiting) notice.text = Leaderboard.Current.NextRunNotice;
    }

    private void Play() => GetComponent<NamePrompt>().Before(() => runner.StartRun());
}
