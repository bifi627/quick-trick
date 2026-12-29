using System.Collections.Generic;
using Game.Core;
using UnityEngine;
using UnityEngine.UIElements;

/// <summary>The settings: sound, vibration, the language, the player's name and login, and the version. Covers whatever is on the screen and needs not know what that is.</summary>
[RequireComponent(typeof(UIDocument), typeof(NamePrompt), typeof(LoginScreen))]
public sealed class SettingsPanel : MonoBehaviour
{
    private const string SoundKey = "sound", VibrationKey = "vibration";

    private VisualElement screen;
    private List<Button> languages; // each named after its code, such as "lang-de"
    private Button open, sound, vibration, rename, logIn, signOut, delete, close, version;
    private Label address, problem;
    private bool sure; // SIGN OUT was tapped once

    private void OnEnable()
    {
        VisualElement root = GetComponent<UIDocument>().rootVisualElement;
        screen = root.Q("settings");
        open = root.Q<Button>("settings-open");
        sound = root.Q<Button>("sound");
        vibration = root.Q<Button>("vibration");
        rename = root.Q<Button>("change-name");
        logIn = root.Q<Button>("settings-login");
        signOut = root.Q<Button>("sign-out");
        delete = root.Q<Button>("delete-account");
        address = root.Q<Label>("settings-address");
        problem = root.Q<Label>("settings-problem");
        close = root.Q<Button>("settings-close");
        version = root.Q<Button>("version"); // SpeedMenu counts the taps on it
        languages = root.Q("languages").Query<Button>().ToList();
        foreach (Button language in languages) language.clicked += () => Speak(language.name.Substring("lang-".Length)); // the buttons go with the scene
        open.clicked += Open;
        sound.clicked += ToggleSound;
        vibration.clicked += ToggleVibration;
        rename.clicked += Rename;
        logIn.clicked += LogIn;
        signOut.clicked += SignOut;
        delete.clicked += Delete;
        close.clicked += Close;
        if (Application.platform == RuntimePlatform.WebGLPlayer) vibration.style.display = DisplayStyle.None; // the game does not vibrate there
        Apply();
    }

    private void OnDisable()
    {
        open.clicked -= Open;
        sound.clicked -= ToggleSound;
        vibration.clicked -= ToggleVibration;
        rename.clicked -= Rename;
        logIn.clicked -= LogIn;
        signOut.clicked -= SignOut;
        delete.clicked -= Delete;
        close.clicked -= Close;
    }

    private void LateUpdate()
    {
        if (!Shown) return;
        // The player only once the server has named them in this session, so a tester can see that it did.
        Player player = Account.Current.Player;
        rename.SetEnabled(player != null);
        address.text = Account.Current.Email;
        address.EnableInClassList("hide", address.text == "");
        problem.EnableInClassList("hide", problem.text == "");
        logIn.EnableInClassList("hide", !Account.Current.NeedsLogin);
        signOut.EnableInClassList("hide", address.text == "");
        delete.EnableInClassList("hide", Account.Current.Uid == null); // the server knows nobody yet
        version.Say("version", Application.version + (player == null ? "" : " - " + player));
    }

    public bool Shown => screen.ClassListContains("show");

    public void Open()
    {
        if (Account.Current.Player == null) _ = Account.Current.Connect(); // for the name
        sure = false;
        signOut.Say("sign-out");
        problem.Say((string)null);
        screen.BringToFront(); // over the test menu's button, which is added later
        screen.AddToClassList("show");
    }

    /// <summary>Closes the settings, unless signing out is under way: it would end a run that was started meanwhile.</summary>
    public void Close()
    {
        if (signOut.enabledSelf) screen.RemoveFromClassList("show");
    }

    // The settings stay open under all three.
    private void Rename() => GetComponent<NamePrompt>().Ask();

    private void LogIn() => GetComponent<LoginScreen>().OpenForm();

    private void Delete() => GetComponent<LoginScreen>().OpenDelete();

    private async void SignOut()
    {
        if (!sure)
        {
            sure = true;
            signOut.Say("sign-out-sure");
            return;
        }
        signOut.SetEnabled(false);
        delete.SetEnabled(false);
        close.SetEnabled(false);
        Message answer = await Account.Current.SignOut();
        if (this == null) return; // the scene is gone
        signOut.SetEnabled(true);
        delete.SetEnabled(true);
        close.SetEnabled(true);
        sure = false;
        signOut.Say("sign-out");
        problem.Say(answer);
        if (answer == null) GetComponent<MenuPages>().StartOver();
    }

    private void ToggleSound() => Toggle(SoundKey);

    private void ToggleVibration()
    {
        Toggle(VibrationKey);
        Vibration.Play(25); // to feel what was switched on
    }

    private void Speak(string language)
    {
        Texts.Language = language;
        Texts.SayAgain(screen.panel.visualTree); // also what lies under the settings
        Apply();
    }

    private void Toggle(string key)
    {
        PlayerPrefs.SetInt(key, IsOn(key) ? 0 : 1);
        PlayerPrefs.Save();
        Apply();
    }

    private void Apply()
    {
        AudioListener.volume = IsOn(SoundKey) ? 1f : 0f;
        Vibration.On = IsOn(VibrationKey);
        sound.EnableInClassList("i-sound-off", !IsOn(SoundKey));
        vibration.EnableInClassList("i-vibration-off", !IsOn(VibrationKey));
        foreach (Button language in languages) language.EnableInClassList("chosen", language.name == "lang-" + Texts.Language);
    }

    private static bool IsOn(string key) => PlayerPrefs.GetInt(key, 1) == 1;
}
