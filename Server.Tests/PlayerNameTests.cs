using AwesomeAssertions;

namespace Server.Tests;

public class PlayerNameTests
{
    [TestCase("Dennis", "Dennis")]
    [TestCase("  Snow   Fox ", "Snow Fox")]
    [TestCase("Jörg_7", "Jörg_7")]
    [TestCase("Jo\u0308rg", "J\u00F6rg")] // o and a separate umlaut become one letter
    [TestCase("ab", "ab")]
    [TestCase("1234567890123456", "1234567890123456")]
    public void A_good_name_is_kept(string input, string expected)
    {
        PlayerName.TryClean(input, out var name, out _).Should().BeTrue();
        name.Should().Be(expected);
    }

    [TestCase(null)]
    [TestCase("")]
    [TestCase("   ")]
    [TestCase("a")]
    [TestCase("12345678901234567")]
    public void A_name_of_the_wrong_length_is_refused(string? input) =>
        Problem(input).Should().BeEquivalentTo(new NameProblem("name-length", 2, 16));

    [TestCase("Dennis #1000")] // would look like a tag
    [TestCase("two\u0000zero")]
    [TestCase("<b>bold</b>")]
    [TestCase("ab\u202Ecd")] // turns the writing direction around
    [TestCase("rider\U0001F3C2")]
    [TestCase("rider\uD83C")] // half an emoji
    [TestCase("\u3164\u3164")] // letters that show nothing
    [TestCase("ab\uFFFE")]
    public void A_name_with_other_characters_is_refused(string input) =>
        Problem(input).Should().BeEquivalentTo(new NameProblem("name-characters"));

    [Test]
    public void A_name_of_signs_only_is_refused() =>
        Problem("----").Should().BeEquivalentTo(new NameProblem("name-no-letter"));

    [Test]
    public void A_generated_name_follows_the_rules()
    {
        var generated = PlayerName.Generate();

        generated.Should().MatchRegex("^Rider-[1-9][0-9]{3}$");
        Problem(generated).Should().BeNull();
    }

    private static NameProblem? Problem(string? input)
    {
        PlayerName.TryClean(input, out _, out var problem);
        return problem;
    }
}
