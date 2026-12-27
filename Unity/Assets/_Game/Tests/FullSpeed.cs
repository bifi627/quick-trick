using NUnit.Framework.Interfaces;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestRunner;

[assembly: TestRunCallback(typeof(FullSpeed))]

/// <summary>
/// Lets the tests run as fast as the computer can. The game limits its frame rate to that of the display, and most tests wait for a number of
/// frames, so on a 60 Hz monitor they took more than twice as long as on one with 180 Hz.
/// </summary>
public sealed class FullSpeed : ITestRunCallback
{
    public void RunStarted(ITest tests)
    {
        SceneManager.sceneLoaded += Lift; // comes after the Awake in which GameRunner sets the limit
        Application.quitting += Stop;     // Play Mode ends, also when the run is cancelled: RunFinished does not come then
    }

    public void RunFinished(ITestResult result) => Stop();
    public void TestStarted(ITest test) { }
    public void TestFinished(ITestResult result) { }

    private static void Stop()
    {
        SceneManager.sceneLoaded -= Lift;
        Application.quitting -= Stop;
    }

    private static void Lift(Scene scene, LoadSceneMode mode) => Application.targetFrameRate = -1;
}
