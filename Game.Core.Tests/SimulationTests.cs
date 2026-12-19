using Game.Core;

namespace Game.Core.Tests;

public class SimulationTests
{
    [Test]
    public void Fixed_step_matches_the_golden_cases()
    {
        Assert.That(Simulation.FixedStepSeconds, Is.EqualTo(1f / 120f));
    }
}
