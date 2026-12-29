#if UNITY_EDITOR // dresses the riders through the editor
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Game.Core;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using UnityEngine.UIElements;

/// <summary>
/// Pictures of every skin in art/skins.json in the real game, for looking at: tools/unity.sh test SkinShots writes them to art/out/shots, four per skin.
/// A row is a moment of the ride. The first four pictures in it are from four sides; the last is what the game's camera shows on a phone, at its real size.
/// "close" has the same moments: the head, the front foot and the back foot, each from two sides.
/// </summary>
[Explicit("Makes pictures and checks nothing. Run it when clothes, boards or the riders' poses change.")]
public sealed class SkinShots
{
    private const int Width = 380, Height = 420, PhoneWidth = 1080, PhoneHeight = 2400;
    private static readonly string[] Ground = { "ride", "ramp", "rail", "fall" }, Air = { "jump", "grab", "flip", "spin" };
    private static readonly string[] Parts = { "Head", "LeftFoot", "RightFoot" };
    // Where the camera beside the rider is, in metres from the middle of the rider.
    private static readonly Vector3[] Sides = { new(3.2f, 1.2f, 3f), new(-1.5f, 1.8f, -4f), new(4.2f, -0.55f, 0.1f), new(-4.2f, -0.3f, 0.6f) };

    private Playground playground;
    private GameRunner runner;

    [TearDown]
    public void Restore() => Time.captureDeltaTime = 0f;

    [UnityTest]
    public IEnumerator Take([Values("ground", "air")] string part)
    {
        yield return SceneManager.LoadSceneAsync("Game", LoadSceneMode.Single);
        Object.FindAnyObjectByType<RiderView>().faceSeconds = Object.FindAnyObjectByType<FeelView>().menuSeconds = 0f; // or the rider and the camera are still on their way from the menu
        Time.captureDeltaTime = 1f / 60f;
        yield return null;
        Press(Object.FindAnyObjectByType<SpeedMenu>().GetComponent<UIDocument>().rootVisualElement.Q<Button>("art-test"));
        yield return null;
        yield return null;
        playground = Object.FindAnyObjectByType<Playground>();
        runner = Object.FindAnyObjectByType<GameRunner>();
        Transform rider = GameObject.Find("Rider").transform, looks = rider.Find("Body/Figure/Rider look");
        Camera game = Camera.main, close = new GameObject("Close").AddComponent<Camera>();
        close.enabled = false;
        close.fieldOfView = 29f;
        close.farClipPlane = 200f;
        var small = new RenderTexture(Width, Height, 24) { antiAliasing = 4 };
        var phone = new RenderTexture(PhoneWidth, PhoneHeight, 24) { antiAliasing = 4 };
        close.targetTexture = small;

        foreach (Transform own in looks) own.gameObject.SetActive(false);
        Skins.List list = Skins.Read();
        GameObject[] figures = list.artTest.Concat(list.onlyPictures).Select(skin => Skins.Figure(skin, looks)).ToArray();
        string[] moments = part == "ground" ? Ground : Air;
        Texture2D[] Sheets(int columns) => figures.Select(_ => new Texture2D(Width * columns, Height * moments.Length, TextureFormat.RGB24, false)).ToArray();
        Texture2D[] sheets = Sheets(Sides.Length + 1), details = Sheets(2 * Parts.Length);
        for (int row = 0; row < moments.Length; row++)
        {
            yield return RideTo(moments[row]);
            Vector3 at = game.transform.position;
            Quaternion turn = game.transform.rotation;
            playground.Ride(false); // from here on the art test moves the game's camera
            yield return null;
            int bottom = (moments.Length - 1 - row) * Height;
            for (int i = 0; i < figures.Length; i++)
            {
                figures[i].SetActive(true);
                yield return new WaitForEndOfFrame();
                yield return new WaitForEndOfFrame(); // the first one puts the clothes on
                Transform[] bones = figures[i].GetComponentsInChildren<Transform>();
                Vector3 At(string bone) => bones.First(one => one.name == bone).position;
                void Shoot(Vector3 what, Vector3 from, Texture2D sheet, int column)
                {
                    from += what;
                    close.transform.position = new Vector3(from.x, Mathf.Max(from.y, 0.6f), from.z); // over the snow, also beside a rider who lies in it
                    close.transform.LookAt(what);
                    close.Render();
                    Copy(small, 0, 0, sheet, column * Width, bottom);
                }
                Vector3 middle = At("Spine");
                for (int side = 0; side < Sides.Length; side++) Shoot(middle, Sides[side], sheets[i], side);
                for (int column = 0; column < 2 * Parts.Length; column++) Shoot(At(Parts[column / 2]), Sides[column % 2] * 0.36f, details[i], column);
                game.transform.SetPositionAndRotation(at, turn);
                game.targetTexture = phone;
                game.Render();
                Vector3 seen = game.WorldToScreenPoint(middle);
                Copy(phone, Mathf.Clamp((int)seen.x - Width / 2, 0, PhoneWidth - Width), Mathf.Clamp((int)seen.y - Height / 2, 0, PhoneHeight - Height), sheets[i], Sides.Length * Width, bottom);
                game.targetTexture = null;
                figures[i].SetActive(false);
            }
            playground.Ride(true);
        }

        string folder = Path.Combine(Application.dataPath, "../../art/out/shots");
        Directory.CreateDirectory(folder);
        for (int i = 0; i < figures.Length; i++)
        {
            File.WriteAllBytes(Path.Combine(folder, $"{figures[i].name} {part}.png"), sheets[i].EncodeToPNG());
            File.WriteAllBytes(Path.Combine(folder, $"{figures[i].name} {part} close.png"), details[i].EncodeToPNG());
        }
    }

    private IEnumerator RideTo(string moment)
    {
        playground.Go(moment switch { "ride" => 40f, "ramp" => 8f, "rail" => 84f, "fall" => 66f, _ => 14f }, 25f);
        yield return null;
        switch (moment)
        {
            case "ramp":
                while (playground.Place < 16.5f) yield return null;
                break;
            case "ride": yield return Frames(20); break;
            case "rail":
                while (runner.Sim.State != RiderState.Grind) yield return null;
                yield return Frames(8);
                break;
            case "fall":
                Button crashes = playground.GetComponent<UIDocument>().rootVisualElement.Query<Button>().Where(b => b.text.StartsWith("Crashes: ")).First();
                Press(crashes);
                while (runner.Sim.Stumble == 0) yield return null; // the rock at 73 m
                float down = Time.time + 0.4f; // the game stops for a moment at a hit, so frames do not count
                while (Time.time < down) yield return null;
                Press(crashes);
                break;
            default:
                while (runner.Sim.State != RiderState.Air) yield return null;
                yield return Frames(6);
                if (moment == "jump") break;
                Assert.That(runner.Sim.QueueTrick(moment == "grab" ? Trick.Grab : moment == "flip" ? Trick.Flip : Trick.SpinLeft));
                while (runner.Sim.TrickProgress < (moment == "grab" ? 0.5 : 0.35)) yield return null;
                break;
        }
    }

    private static IEnumerator Frames(int count)
    {
        for (int i = 0; i < count; i++) yield return null;
    }

    private static void Copy(RenderTexture from, int x, int y, Texture2D to, int left, int bottom)
    {
        RenderTexture.active = from;
        to.ReadPixels(new Rect(x, y, Width, Height), left, bottom);
        RenderTexture.active = null;
    }

    private static void Press(Button button)
    {
        using var e = new NavigationSubmitEvent { target = button };
        button.SendEvent(e);
    }
}
#endif
