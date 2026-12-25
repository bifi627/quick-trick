using AwesomeAssertions;
using Game.Core;

namespace Game.Core.Tests;

/// <summary>What is done, skipped, open and locked (docs/design/rules-spec.md, "Quest progress").</summary>
public class QuestProgressTests
{
    private static Challenge Make(string id) => new(id, id, new GameConfig(), new RunRules(goals: [new Goal(GoalKind.Coins, 1)]), seed: 1);

    private static readonly Quest First = new("first", "First", [Make("a"), Make("b")], gates: Feature.Endless);
    private static readonly Quest Second = new("second", "Second", [Make("c"), Make("d")]);
    private static readonly Quest[] Both = [First, Second];

    /// <summary>The states of a, b, c and d by their first letters, and of the two quests.</summary>
    private static string States(QuestProgress progress) =>
        string.Concat(new[] { "a", "b", "c", "d" }.Select(id => progress.State(id).ToString()[0])) + " " + progress.State(First) + " " + progress.State(Second);

    [Test]
    public void A_done_challenge_opens_the_next_one_and_the_last_one_finishes_its_quest_and_opens_the_next()
    {
        var progress = new QuestProgress(Both);
        States(progress).Should().Be("OLLL Open Locked");

        progress.Complete("a").Should().BeNull("the quest is not finished yet");
        States(progress).Should().Be("DOLL Open Locked");
        (progress.CountDone(First), progress.Next(First)!.Id, progress.Current).Should().Be((1, "b", First));

        progress.Complete("b").Should().BeSameAs(First);
        States(progress).Should().Be("DDOL Done Open");
        progress.Current.Should().BeSameAs(Second);
        progress.Complete("b").Should().BeNull("it was finished before");

        progress.Complete("c");
        progress.Complete("d").Should().BeSameAs(Second);
        States(progress).Should().Be("DDDD Done Done");
        progress.Current.Should().BeSameAs(Second, "there is no other one left");
    }

    [Test]
    public void A_locked_or_unknown_challenge_and_the_skip_of_a_locked_quest_are_refused()
    {
        var progress = new QuestProgress(Both);
        progress.State("nope").Should().Be(ProgressState.Locked);
        foreach (string id in new[] { "b", "c", "d", "nope" }) progress.Complete(id).Should().BeNull();
        progress.Skip(Second);
        progress.ToString().Should().BeEmpty();
    }

    [Test]
    public void A_skipped_tutorial_is_finished_but_not_done_and_leaves_its_challenges_open()
    {
        var progress = new QuestProgress(Both);
        progress.Complete("a");
        progress.Skip(First);
        progress.IsFinished(First).Should().BeTrue();
        States(progress).Should().Be("DOOL Skipped Open");
        progress.CountDone(First).Should().Be(1);

        progress.Complete("b").Should().BeNull("the quest was finished before");
        States(progress).Should().Be("DDOL Done Open");
        progress.Skip(First);
        States(progress).Should().Be("DDOL Done Open", "a done quest is not skipped");

        var all = new QuestProgress(Both);
        all.Skip(First);
        States(all).Should().Be("OOOL Skipped Open", "all of them can be played, in any order");
        all.Complete("b").Should().BeNull();
        States(all).Should().Be("ODOL Skipped Open");
    }

    [Test]
    public void A_finished_tutorial_that_gets_new_challenges_keeps_its_feature_open_and_is_not_done()
    {
        var before = new QuestProgress(Both);
        before.Complete("a");
        before.Complete("b");
        before.ToString().Should().Be("a,b,-first");

        Quest longer = new("first", "First", [Make("a"), Make("b"), Make("e"), Make("f")], gates: Feature.Endless);
        var progress = new QuestProgress([longer, Second], before.ToString());
        progress.IsOpen(Feature.Endless).Should().BeTrue();
        progress.State(longer).Should().Be(ProgressState.Skipped);
        progress.CountDone(longer).Should().Be(2);
        (progress.State("e"), progress.State("f")).Should().Be((ProgressState.Open, ProgressState.Open));
        progress.Current.Should().BeSameAs(Second);
        progress.CanSkip(longer).Should().BeFalse();

        progress.Complete("f").Should().BeNull("it was finished before");
        progress.State(longer).Should().Be(ProgressState.Skipped);
        progress.Complete("e").Should().BeNull();
        progress.State(longer).Should().Be(ProgressState.Done);
    }

    [Test]
    public void An_ordinary_quest_cannot_be_skipped()
    {
        var progress = new QuestProgress(Both);
        progress.CanSkip(First).Should().BeTrue();
        progress.Skip(First);
        progress.CanSkip(First).Should().BeFalse("it is finished");
        progress.CanSkip(Second).Should().BeFalse();
        progress.Skip(Second);
        progress.State(Second).Should().Be(ProgressState.Open);
    }

    [Test]
    public void A_feature_opens_when_its_tutorial_is_done_or_skipped()
    {
        new QuestProgress([Second]).IsOpen(Feature.Endless).Should().BeTrue("nothing gates it");
        var done = new QuestProgress(Both);
        done.Complete("a");
        done.IsOpen(Feature.Endless).Should().BeFalse();
        done.Complete("b");
        done.IsOpen(Feature.Endless).Should().BeTrue();

        var skipped = new QuestProgress(Quests.All);
        skipped.IsOpen(Feature.Endless).Should().BeFalse();
        skipped.Skip(Quests.Tutorial);
        skipped.IsOpen(Feature.Endless).Should().BeTrue();
        (skipped.Current, skipped.CanSkip(Quests.Combos)).Should().Be((Quests.Combos, false));
    }

    [Test]
    public void Progress_written_and_read_back_is_the_same()
    {
        var progress = new QuestProgress(Both, "gone"); // from a version that had another challenge
        progress.Complete("a");
        progress.Skip(First);
        progress.Complete("c");
        var read = new QuestProgress(Both, progress.ToString());

        read.ToString().Should().Be(progress.ToString()).And.Be("gone,a,-first,c");
        States(read).Should().Be(States(progress)).And.Be("DODO Skipped Open");
    }

    /// <summary>The ids are what is saved.</summary>
    [Test]
    public void No_id_has_a_character_of_the_saved_text() =>
        Quests.All.SelectMany(q => q.Challenges.Select(c => c.Id).Append(q.Id)).Should().NotContain(id => id.Contains(',') || id.StartsWith('-'));
}
