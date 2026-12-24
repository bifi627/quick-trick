using UnityEngine;
using UnityEngine.UIElements;

/// <summary>The settings: sound, vibration, the player's name and the version. Covers whatever is on the screen and needs not know what that is.</summary>
[RequireComponent(typeof(UIDocument), typeof(NamePrompt))]
public sealed class SettingsPanel : MonoBehaviour
{
    private const string SoundKey = "sound", VibrationKey = "vibration";

    private VisualElement screen;
    private Button open, sound, vibration, rename, close, version;

    private void OnEnable()
    {
        VisualElement root = GetComponent<UIDocument>().rootVisualElement;
        screen = root.Q("settings");
        open = root.Q<Button>("settings-open");
        sound = root.Q<Button>("sound");
        vibration = root.Q<Button>("vibration");
        rename = root.Q<Button>("change-name");
        close = root.Q<Button>("settings-close");
        version = root.Q<Button>("version"); // SpeedMenu counts the taps on it
        open.clicked += Open;
        sound.clicked += ToggleSound;
        vibration.clicked += ToggleVibration;
        rename.clicked += Rename;
        close.clicked += Close;
        Apply();
    }

    private void OnDisable()
    {
        open.clicked -= Open;
        sound.clicked -= ToggleSound;
        vibration.clicked -= ToggleVibration;
        rename.clicked -= Rename;
        close.clicked -= Close;
    }

    private void LateUpdate()
    {
        if (!Shown) return;
        // The player only once the server has named them in this session, so a tester can see that it did.
        Player player = Account.Current.Player;
        rename.SetEnabled(player != null);
        version.text = "Version " + Application.version + (player == null ? "" : " - " + player);
    }

    public bool Shown => screen.ClassListContains("show");

    public void Open()
    {
        if (Account.Current.Player == null) _ = Account.Current.Connect(); // for the name
        screen.BringToFront(); // over the test menu's button, which is added later
        screen.AddToClassList("show");
    }

    public void Close() => screen.RemoveFromClassList("show");

    private void Rename() => GetComponent<NamePrompt>().Ask(() => { }); // the settings are still open under it

    private void ToggleSound() => Toggle(SoundKey);

    private void ToggleVibration()
    {
        Toggle(VibrationKey);
        Vibration.Play(25); // to feel what was switched on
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
        sound.text = IsOn(SoundKey) ? "SOUND ON" : "SOUND OFF";
        vibration.text = IsOn(VibrationKey) ? "VIBRATION ON" : "VIBRATION OFF";
    }

    private static bool IsOn(string key) => PlayerPrefs.GetInt(key, 1) == 1;
}
