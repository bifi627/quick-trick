using Game.Core;
using UnityEngine;
using UnityEngine.UIElements;

/// <summary>
/// Asks for a name for the leaderboard. <see cref="LoginScreen"/> and the settings open it. Also signs the player in when the game starts.
/// </summary>
[RequireComponent(typeof(UIDocument))]
public sealed class NamePrompt : MonoBehaviour
{
    private VisualElement prompt;
    private Label problem;
    private TextField field;
    private Button save, keep;

    private void OnEnable()
    {
        VisualElement root = GetComponent<UIDocument>().rootVisualElement;
        prompt = root.Q("name-prompt");
        problem = root.Q<Label>("name-problem");
        field = root.Q<TextField>("name-field");
        save = root.Q<Button>("name-save");
        keep = root.Q<Button>("name-keep");
        save.clicked += Save;
        keep.clicked += Cancel;
        _ = Account.Current.Connect(); // not awaited: the game does not wait for it
    }

    private void OnDisable()
    {
        save.clicked -= Save;
        keep.clicked -= Cancel;
    }

    public bool Shown => prompt.ClassListContains("show");

    /// <summary>Asks for a name, over whatever is open. The server must have named the player.</summary>
    public void Ask()
    {
        field.value = "";
        problem.Say((string)null);
        keep.Say("keep-name", Account.Current.Player.name.ToUpperInvariant());
        prompt.BringToFront(); // over the test menu's button, which is added later
        prompt.AddToClassList("show");
    }

    /// <summary>Closes the prompt and keeps the name.</summary>
    public void Cancel()
    {
        if (save.enabledSelf) prompt.RemoveFromClassList("show"); // not while a name is on its way to the server
    }

    private async void Save()
    {
        SetEnabled(false);
        problem.Say((string)null);
        Message answer = await Account.Current.Rename(field.value);
        if (this == null) return; // the scene is gone
        SetEnabled(true);
        if (answer == null) Cancel();
        else problem.Say(answer);
    }

    private void SetEnabled(bool on)
    {
        save.SetEnabled(on);
        keep.SetEnabled(on);
    }
}
