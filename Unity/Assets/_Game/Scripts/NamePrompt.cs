using System;
using Game.Core;
using UnityEngine;
using UnityEngine.UIElements;

/// <summary>
/// Signs the player in when the game starts, and asks once for a name, before a run. A run waits for the prompt only if there is
/// something to ask; without a connection it starts at once.
/// </summary>
[RequireComponent(typeof(UIDocument))]
public sealed class NamePrompt : MonoBehaviour
{
    private VisualElement prompt;
    private Label problem;
    private TextField field;
    private Button save, keep;
    private Action then;

    private void OnEnable()
    {
        VisualElement root = GetComponent<UIDocument>().rootVisualElement;
        prompt = root.Q("name-prompt");
        problem = root.Q<Label>("name-problem");
        field = root.Q<TextField>("name-field");
        save = root.Q<Button>("name-save");
        keep = root.Q<Button>("name-keep");
        save.clicked += Save;
        keep.clicked += Done;
        _ = Account.Current.Connect(); // not awaited: the game does not wait for it
    }

    private void OnDisable()
    {
        save.clicked -= Save;
        keep.clicked -= Done;
    }

    public bool Shown => prompt.ClassListContains("show");

    /// <summary>Starts a run. Before a ranked one it asks for the name if that is still open.</summary>
    public void Before(bool ranked, Action start)
    {
        Account account = Account.Current;
        if (account.Player == null) _ = account.Connect(); // for next time
        if (!ranked || account.Player == null || account.NameAsked)
        {
            start();
            return;
        }
        Ask(start);
    }

    /// <summary>Asks for a name, also if that was done before, and goes on after the answer. The server must have named the player.</summary>
    public void Ask(Action after)
    {
        then = after;
        field.value = "";
        problem.Say((string)null);
        keep.Say("keep-name", Account.Current.Player.name.ToUpperInvariant());
        prompt.BringToFront(); // over the test menu's button, which is added later
        prompt.AddToClassList("show");
    }

    /// <summary>Closes the prompt without an answer: nothing starts, and it will be asked again.</summary>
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
        if (answer == null) Done();
        else problem.Say(answer);
    }

    private void Done()
    {
        Account.Current.SetNameAsked();
        prompt.RemoveFromClassList("show");
        then();
    }

    private void SetEnabled(bool on)
    {
        save.SetEnabled(on);
        keep.SetEnabled(on);
    }
}
