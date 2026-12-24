using UnityEngine;
using UnityEngine.UIElements;

/// <summary>The leaderboard as a list, opened from the end screen: the top, and the players around me. The name can be changed here.</summary>
[RequireComponent(typeof(UIDocument), typeof(NamePrompt))]
public sealed class BoardScreen : MonoBehaviour
{
    private VisualElement screen;
    private ScrollView rows;
    private Label note;
    private Button open, close, rename;

    private void OnEnable()
    {
        VisualElement root = GetComponent<UIDocument>().rootVisualElement;
        screen = root.Q("board");
        rows = root.Q<ScrollView>("board-rows");
        note = root.Q<Label>("board-note");
        open = root.Q<Button>("board-open");
        close = root.Q<Button>("board-close");
        rename = root.Q<Button>("board-name");
        open.clicked += Open;
        close.clicked += Close;
        rename.clicked += Rename;
    }

    private void OnDisable()
    {
        open.clicked -= Open;
        close.clicked -= Close;
        rename.clicked -= Rename;
    }

    private void Close() => screen.RemoveFromClassList("show");

    private void Rename() => GetComponent<NamePrompt>().Ask(Open); // the list again, with the new name

    private async void Open()
    {
        screen.BringToFront(); // over the test menu's button, which is added later
        screen.AddToClassList("show");
        rows.Clear();
        note.text = "Loading ...";
        rename.SetEnabled(false);
        if (Account.Current.Player == null) await Account.Current.Connect(); // for the name
        bool loaded = await Leaderboard.Current.FetchBoard();
        if (this == null) return; // the scene is gone
        rename.SetEnabled(Account.Current.Player != null);
        if (loaded) Fill(Leaderboard.Current.Board);
        else if (rows.childCount == 0) note.text = "No connection. Please try again.";
    }

    private void Fill(Board board)
    {
        rows.Clear(); // opened twice at the same time, both answers come here
        note.text = board.rows.Length == 0 ? "Nobody is on it yet" : board.Mine == null ? "You have no ranked run yet" : "The best ranked run of each player";
        int mine = -1, before = 0;
        foreach (Leaderboard.Row line in board.rows)
        {
            var row = new VisualElement();
            row.AddToClassList("board-row");
            row.EnableInClassList("after-gap", line.place != before + 1);
            Add(row, line.place.ToString(), "board-place");
            Add(row, $"{line.name} #{line.tag}", "board-player");
            Add(row, line.score.ToString(), "board-score");
            rows.Add(row);
            before = line.place;
            if (line != board.Mine) continue;
            row.AddToClassList("me");
            mine = rows.childCount - 1;
        }
        if (mine < 0) return;
        VisualElement below = rows[Mathf.Min(mine + 5, rows.childCount - 1)]; // so that the players behind me show too
        rows.schedule.Execute(() => { if (below.parent != null) rows.ScrollTo(below); }); // once it has been laid out
    }

    private static void Add(VisualElement row, string text, string style)
    {
        var label = new Label(text) { enableRichText = false }; // a name is shown as it is
        label.AddToClassList(style);
        row.Add(label);
    }
}
