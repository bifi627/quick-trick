using AwesomeAssertions;
using Game.Core;

namespace Game.Core.Tests;

public class SimulationTests
{
    [Test]
    public void Fixed_step_matches_the_golden_cases()
    {
        Simulation.FixedStepSeconds.Should().Be(1f / 120f);
    }
}
