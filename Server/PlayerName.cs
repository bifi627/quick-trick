using System.Globalization;
using System.Text;

namespace Server;

/// <summary>The rules for a name on the board. The server decides; the app only shows the answer.</summary>
public static class PlayerName
{
    public const int MinLength = 2;
    public const int MaxLength = 16;

    // ponytail: a short list that stops the obvious. Names that slip through can be changed in the database.
    // Anywhere in a word: they hardly occur inside harmless names.
    private static readonly string[] Anywhere =
    [
        "fuck", "shit", "cunt", "bitch", "whore", "asshole", "nigger", "nigga", "faggot", "hitler", "siegheil", "porn",
        "ficken", "ficker", "fotze", "wichser", "arschloch", "hurensohn", "schlampe", "missgeburt", "schwuchtel",
    ];

    // Only as a whole word: they are part of harmless names (Ignazio, Dickens, Draper).
    private static readonly string[] WholeWord =
        ["nazi", "nazis", "dick", "cock", "rape", "rapist", "fag", "penis", "pussy", "slut", "pedo", "kkk", "fick", "hure", "nutte", "neger", "kanake"];

    public static string Generate() => $"Rider-{Random.Shared.Next(1000, 10000)}";

    /// <summary>The name without spare spaces, or what is wrong with it in words for the player.</summary>
    public static bool TryClean(string? input, out string name, out string problem)
    {
        name = "";
        problem = "";
        input ??= "";

        // Before Normalize, which throws on some of these.
        var unusable = input.Any(IsUnusable);
        if (!unusable)
            name = string.Join(' ', input.Normalize(NormalizationForm.FormC).Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));

        // No '#': it would look like a tag.
        if (unusable || !name.All(c => char.IsLetterOrDigit(c) || c is ' ' or '-' or '_' or '.'))
            problem = "Only letters, digits, spaces and - _ . please.";
        else if (name.Length is < MinLength or > MaxLength)
            problem = $"Use {MinLength} to {MaxLength} characters.";
        else if (!name.Any(char.IsLetterOrDigit))
            problem = "Use at least one letter or digit.";
        else if (IsRude(name))
            problem = "Please choose another name.";
        return problem == "";
    }

    /// <summary>Emoji and other halves of surrogate pairs, unassigned characters, and the Hangul fillers: letters that show nothing.</summary>
    private static bool IsUnusable(char c) =>
        char.IsSurrogate(c) || char.GetUnicodeCategory(c) == UnicodeCategory.OtherNotAssigned || c is '\u115F' or '\u1160' or '\u3164' or '\uFFA0';

    private static bool IsRude(string name)
    {
        // Only a digit before a letter stands for one: "sh1t", but not "Josh17".
        var letters = name.ToLowerInvariant().Select((c, i) => i + 1 < name.Length && char.IsLetter(name[i + 1]) ? Unmask(c) : c);
        var words = new string([.. letters]).Split([' ', '-', '_', '.'], StringSplitOptions.RemoveEmptyEntries);
        var joined = string.Concat(words); // "f u c k"
        return words.Any(word => Anywhere.Any(word.Contains)) || Anywhere.Concat(WholeWord).Any(word => joined == word || words.Contains(word));
    }

    /// <summary>The letter a digit stands for in "sh1t".</summary>
    private static char Unmask(char c) => c switch { '0' => 'o', '1' => 'i', '3' => 'e', '4' => 'a', '5' => 's', '7' => 't', _ => c };
}
