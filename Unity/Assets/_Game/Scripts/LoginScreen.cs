using System.Threading.Tasks;
using Game.Core;
using UnityEngine;
using UnityEngine.UIElements;

/// <summary>
/// The offer to keep the progress safe, which comes once on the end screen, and the form for the login, with Google or an email address, which the
/// offer and the settings open. It does not ask whether the login is new: <see cref="Account.LogIn"/> finds that out. The same form deletes the
/// account, which needs a new login too, if there is one.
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
    private Button offerName, offerLogin, offerClose, google, submit, reset, close;
    private float due; // seconds the offer has been due
    private bool deleting; // what the form is open for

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
        google = root.Q<Button>("login-google");
        submit = root.Q<Button>("login-submit");
        reset = root.Q<Button>("login-reset");
        close = root.Q<Button>("login-close");
        offerName.clicked += GetComponent<NamePrompt>().Ask;
        offerLogin.clicked += OpenForm;
        offerClose.clicked += CloseOffer;
        google.clicked += AskGoogle;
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
        google.clicked -= AskGoogle;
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
            if (account.Offered || account.Player == null || !account.NeedsLogin || !runner.CanRestart || runner.Asking) return false;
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

    public void OpenForm() => Open(delete: false);

    public void OpenDelete() => Open(delete: true);

    private void Open(bool delete)
    {
        deleting = delete;
        form.EnableInClassList("confirm", delete && Account.Current.Email == ""); // no login to ask for
        email.textEdition.placeholder = Texts.Get("email");
        password.textEdition.placeholder = Texts.Get("password");
        email.value = Account.Current.Email;
        password.value = "";
        google.EnableInClassList("hide", GoogleLogin.Ask == null);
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

    private void Submit()
    {
        Account account = Account.Current;
        if (deleting) Finish(account.Email == "" ? account.Delete() : account.Delete(email.value, password.value));
        else if (account.SaveWaiting) Finish(account.TakeSave(), taking: true);
        else Finish(account.LogIn(email.value, password.value));
    }

    private async void AskGoogle()
    {
        Account.Current.DropSave();
        Say("login-note", null);
        SetEnabled(false);
        string token = null;
        try { token = await GoogleLogin.Ask(); }
        catch (System.Exception e) { Debug.LogException(e); } // from Java. The form must not stay locked
        if (this == null) return;
        if (token == "") SetEnabled(true); // closed by the player
        else if (token == null) Finish(Task.FromResult(new Message("login-other")));
        else Finish(deleting ? Account.Current.DeleteWithGoogle(token) : Account.Current.LogInWithGoogle(token), google: true);
    }

    private async void Finish(Task<Message> login, bool taking = false, bool google = false)
    {
        Account account = Account.Current;
        SetEnabled(false);
        Message answer = await login;
        if (this == null) return; // the scene is gone
        SetEnabled(true);
        if (answer != null)
        {
            Say("login-note", answer);
            return;
        }
        password.value = "";
        if (taking || deleting) GetComponent<MenuPages>().StartOver();
        if (OfferShown) CloseOffer();
        form.AddToClassList("done");
        problem.Say((string)null);
        if (deleting) note.Say("login-delete-done");
        else if (account.Linked) note.Say(google ? "login-google-linked" : "login-linked", account.Email);
        else note.Say("login-welcome", account.Player?.name ?? account.Email);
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
        note.Say(!deleting ? key : Account.Current.Email == "" ? "login-delete-note" : "login-delete-again");
        problem.Say(message);
        submit.Say(deleting ? "login-delete-sure" : Account.Current.SaveWaiting ? "login-sure" : "continue");
    }

    private void SetEnabled(bool on)
    {
        foreach (VisualElement element in new VisualElement[] { google, email, password, submit, reset, close }) element.SetEnabled(on);
    }
}
