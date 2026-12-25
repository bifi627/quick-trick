using System.Globalization;
using System.Text;

namespace Server;

/// <summary>What is wrong with a name: a code and its numbers. The app has the sentence for it, in the player's language.</summary>
public sealed record NameProblem(string Code, params int[] Numbers);

/// <summary>The rules for a name on the board. The server decides; the app only shows the answer.</summary>
public static class PlayerName
{
    public const int MinLength = 2;
    public const int MaxLength = 16;

    public static string Generate() => $"Rider-{Random.Shared.Next(1000, 10000)}";

    /// <summary>The name without spare spaces, or what is wrong with it.</summary>
    public static bool TryClean(string? input, out string name, out NameProblem? problem)
    {
        name = "";
        problem = null;
        input ??= "";

        // Before Normalize, which throws on some of these.
        var unusable = input.Any(IsUnusable);
        if (!unusable)
            name = string.Join(' ', input.Normalize(NormalizationForm.FormC).Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));

        // No '#': it would look like a tag.
        if (unusable || !name.All(c => char.IsLetterOrDigit(c) || c is ' ' or '-' or '_' or '.'))
            problem = new("name-characters");
        else if (name.Length is < MinLength or > MaxLength)
            problem = new("name-length", MinLength, MaxLength);
        else if (!name.Any(char.IsLetterOrDigit))
            problem = new("name-no-letter");
        return problem is null;
    }

    /// <summary>Emoji and other halves of surrogate pairs, unassigned characters, and the Hangul fillers: letters that show nothing.</summary>
    private static bool IsUnusable(char c) =>
        char.IsSurrogate(c) || char.GetUnicodeCategory(c) == UnicodeCategory.OtherNotAssigned || c is '\u115F' or '\u1160' or '\u3164' or '\uFFA0';
}
