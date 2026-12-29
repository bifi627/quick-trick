using Game.Core;
using UnityEngine;
using UnityEngine.UIElements;

/// <summary>
/// The offer to keep the progress safe, which comes once on the end screen, and the form for the email login, which the offer and the settings open.
/// The form has one button for both cases: <see cref="Account.LogIn"/> finds out whether the address is new.
/// </summary>
[RequireComponent(typeof(UIDocument), typeof(NamePrompt))]
public sealed class LoginScreen : MonoBehaviour
{
    [SerializeField] private GameRunner runner;
    [Tooltip("Seconds the end screen stands before the offer covers it.")]
    [SerializeField] private float offerDelay = 2f;
    [Tooltip("Seconds before the buttons of the offer work, so a tap meant for the end screen does not answer it.")]
    [SerializeField] private float offerHold = 0.6f;

    private VisualElement offer, form;
    private Label player, note, problem;
    private TextField email, password;
    private Button offerName, offerLogin, offerClose, submit, reset, close;
    private float due; // seconds the offer has been due

    private void OnEnable()
    {
        VisualElement root = GetComponent<UIDocument>().rootVisualElement;
        offer = root.Q("offer");
        player = root.Q<Label>("offer-player");
        offerName = root.Q<Button>("offer-name");
        offerLogin = root.Q<Button>("offer-login");
        offerClose = root.Q<Button>("offer-close");
        form = root.Q("login");
        note = root.Q<Label>("login-note");
        email = root.Q<TextField>("login-email");
        password = root.Q<TextField>("login-password");
        problem = root.Q<Label>("login-problem");
        submit = root.Q<Button>("login-submit");
        reset = root.Q<Button>("login-reset");
        close = root.Q<Button>("login-close");
        offerName.clicked += GetComponent<NamePrompt>().Ask;
        offerLogin.clicked += OpenForm;
        offerClose.clicked += CloseOffer;
        submit.clicked += Submit;
        reset.clicked += ResetPassword;
        close.clicked += CloseForm;
        email.RegisterValueChangedCallback(Edited);
        password.RegisterValueChangedCallback(Edited);
    }

    private void OnDisable()
    {
        offerName.clicked -= GetComponent<NamePrompt>().Ask;
        offerLogin.clicked -= OpenForm;
        offerClose.clicked -= CloseOffer;
        submit.clicked -= Submit;
        reset.clicked -= ResetPassword;
        close.clicked -= CloseForm;
        email.UnregisterValueChangedCallback(Edited);
        password.UnregisterValueChangedCallback(Edited);
    }

    public bool OfferShown => offer.ClassListContains("show");

    public bool FormShown => form.ClassListContains("show");

    private void LateUpdate()
    {
        if (OfferShown)
        {
            due += Time.deltaTime;
            offer.SetEnabled(due >= offerHold);
            player.text = Account.Current.Player?.ToString() ?? "";
            return;
        }
        due = IsDue ? due + Time.deltaTime : 0f;
        if (due < offerDelay) return;
        due = 0f;
        offer.SetEnabled(false);
        offer.BringToFront();
        offer.AddToClassList("show");
    }

    /// <summary>
    /// After the tutorial, or if that was skipped or there was no connection, after a run that has a place on the board. Never offline: there is no
    /// name to change and nothing to link then.
    /// </summary>
    private bool IsDue
    {
        get
        {
            Account account = Account.Current;
            if (account.Offered || account.Player == null || !account.NeedsLogin || !runner.CanRestart) return false;
            if (FormShown || GetComponent<NamePrompt>().Shown || GetComponent<SettingsPanel>().Shown || GetComponent<BoardScreen>().Shown) return false;
            return runner.FinishedQuest?.Gates == Feature.Endless || (runner.Counts && Leaderboard.Current.LastRunPlace != null);
        }
    }

    /// <summary>However it was answered: it does not come back by itself.</summary>
    public void CloseOffer()
    {
        Account.Current.SetOffered();
        offer.RemoveFromClassList("show");
        due = 0f;
    }

    public void OpenForm()
    {
        email.textEdition.placeholder = Texts.Get("email");
        password.textEdition.placeholder = Texts.Get("password");
        email.value = Account.Current.Email;
        password.value = "";
        Say("login-note", null);
        form.RemoveFromClassList("done");
        form.BringToFront();
        form.AddToClassList("show");
    }

    /// <summary>Closes the form, unless an answer is on its way.</summary>
    public void CloseForm()
    {
        if (!submit.enabledSelf) return;
        Account.Current.DropSave();
        password.value = "";
        form.RemoveFromClassList("show");
    }

    /// <summary>Another address or password: a save that was found belongs to the old ones.</summary>
    private void Edited(ChangeEvent<string> change)
    {
        if (!Account.Current.SaveWaiting) return;
        Account.Current.DropSave();
        Say("login-note", null);
    }

    private async void Submit()
    {
        Account account = Account.Current;
        bool taking = account.SaveWaiting, again = account.Email != "";
        SetEnabled(false);
        Message answer = taking ? await account.TakeSave() : await account.LogIn(email.value, password.value);
        if (this == null) return; // the scene is gone
        SetEnabled(true);
        if (answer != null)
        {
            Say("login-note", answer);
            return;
        }
        password.value = "";
        if (taking) GetComponent<MenuPages>().StartOver();
        if (OfferShown) CloseOffer();
        form.AddToClassList("done");
        problem.Say((string)null);
        if (taking || again) note.Say("login-welcome", account.Player?.name ?? "");
        else note.Say("login-linked", account.Email);
    }

    private async void ResetPassword()
    {
        SetEnabled(false);
        Message answer = await Account.Current.ResetPassword(email.value);
        if (this == null) return;
        SetEnabled(true);
        Say("login-note", answer);
    }

    /// <summary>The line above the fields, and the one below them. The button asks a second time before it replaces this device's progress.</summary>
    private void Say(string key, Message message)
    {
        note.Say(key);
        problem.Say(message);
        submit.Say(Account.Current.SaveWaiting ? "login-sure" : "continue");
    }

    private void SetEnabled(bool on)
    {
        foreach (VisualElement element in new VisualElement[] { email, password, submit, reset, close }) element.SetEnabled(on);
    }
}
