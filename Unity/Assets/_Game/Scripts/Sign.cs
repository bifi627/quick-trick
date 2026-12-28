using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UIElements;

/// <summary>
/// The wooden sign beside the rider, with a word and points on it. It can break: the boards and splinters fall down, or are drawn together into its middle.
/// Every piece is a window on a copy of the sign, so the digits break with it.
/// </summary>
public sealed class Sign
{
    private const float Tilt = 11f;              // degrees of the cuts
    private const float FallSeconds = 0.75f, GatherSeconds = 0.3f;
    // Shares of the sign: from the left, from above, width, height. The board with the word breaks elsewhere than the face below.
    private static readonly Rect[] Cuts = { new(-0.5f, -0.5f, 0.92f, 0.88f), new(0.42f, -0.5f, 1.1f, 0.88f), new(-0.5f, 0.38f, 0.8f, 1.1f), new(0.3f, 0.38f, 0.38f, 1.1f), new(0.68f, 0.38f, 0.8f, 1.1f) };
    private const int Splinters = 9;

    private readonly VisualElement root, cut;
    private readonly List<VisualElement> signs = new(); // the whole one first, then the copy in each piece
    private readonly List<Bit> bits = new();
    private bool gather;
    private float age = -1f;

    private sealed class Bit { public VisualElement Element; public Vector2 From, Speed; public float Turn, Spin; }

    /// <summary>A piece is on its way.</summary>
    public bool Breaking => age >= 0f;

    public string Points { get; private set; }

    public Sign(VisualElement root)
    {
        this.root = root;
        root.Add(Make());
        cut = new VisualElement { pickingMode = PickingMode.Ignore };
        cut.AddToClassList("cut");
        cut.style.rotate = new Rotate(Tilt);
        root.Add(cut);
        foreach (Rect _ in Cuts) Add("piece").Add(Make());
        for (int i = 0; i < Splinters; i++) Add("splinter");
        Hide();
    }

    private VisualElement Add(string style)
    {
        var element = new VisualElement { pickingMode = PickingMode.Ignore };
        element.AddToClassList(style);
        cut.Add(element);
        bits.Add(new Bit { Element = element });
        return element;
    }

    private VisualElement Make()
    {
        var sign = new VisualElement { pickingMode = PickingMode.Ignore };
        sign.AddToClassList("sign");
        foreach (string part in new[] { "sign-word", "sign-points" })
        {
            var label = new Label { pickingMode = PickingMode.Ignore };
            label.AddToClassList(part);
            sign.Add(label);
        }
        var strike = new VisualElement { pickingMode = PickingMode.Ignore };
        strike.AddToClassList("strike");
        sign.Add(strike);
        signs.Add(sign);
        return sign;
    }

    /// <param name="tone">"good", "bad" or null.</param>
    public void Show(string wordKey, string points, string tone)
    {
        Hide();
        signs[0].style.visibility = StyleKeyword.Null;
        Points = points;
        root.EnableInClassList("good", tone == "good");
        root.EnableInClassList("bad", tone == "bad");
        foreach (VisualElement sign in signs)
        {
            if (wordKey != null) ((Label)sign[0]).Say(wordKey);
            ((Label)sign[1]).text = points;
        }
    }

    /// <param name="gather">Into the middle, else down.</param>
    public void Break(bool gather)
    {
        this.gather = gather;
        age = 0f;
        Vector2 size = signs[0].layout.size, middle = size / 2f;
        signs[0].style.visibility = Visibility.Hidden;
        cut.style.display = DisplayStyle.Flex;
        cut.style.width = size.x;
        cut.style.height = size.y;
        for (int i = 0; i < bits.Count; i++)
        {
            Bit bit = bits[i];
            if (i < Cuts.Length)
            {
                Rect box = Rect.MinMaxRect(Cuts[i].xMin * size.x, Cuts[i].yMin * size.y, Cuts[i].xMax * size.x, Cuts[i].yMax * size.y);
                Place(bit.Element, box);
                VisualElement copy = bit.Element[0];
                Place(copy, new Rect(-box.position, size));
                copy.style.rotate = new Rotate(-Tilt); // upright again, about the middle of the sign, which is also the middle of the cuts
                // The middle of what is seen of it: the windows reach far over the edges.
                Rect seen = Rect.MinMaxRect(Mathf.Max(box.xMin, 0), Mathf.Max(box.yMin, 0), Mathf.Min(box.xMax, size.x), Mathf.Min(box.yMax, size.y));
                bit.From = seen.center - middle;
                Vector2 pivot = seen.center - box.position;
                bit.Element.style.transformOrigin = new TransformOrigin(pivot.x, pivot.y);
            }
            else
            {
                bit.From = new Vector2(Random.Range(-0.45f, 0.45f) * size.x, Random.Range(-0.4f, 0.4f) * size.y);
                bit.Element.style.left = middle.x + bit.From.x - 23f;
                bit.Element.style.top = middle.y + bit.From.y - 6f;
            }
            bit.Turn = i < Cuts.Length ? 0f : Random.Range(0f, 180f);
            bit.Speed = new Vector2(bit.From.x * 2.2f + Random.Range(-60f, 60f), -Random.Range(150f, 520f));
            bit.Spin = (bit.From.x < 0f ? -1f : 1f) * Random.Range(40f, 170f) * (i < Cuts.Length ? 1f : 3f);
        }
        Step(0f);
    }

    /// <summary>Moves the pieces.</summary>
    public void Step(float seconds)
    {
        if (!Breaking) return;
        age += seconds;
        float t = age / (gather ? GatherSeconds : FallSeconds);
        if (t >= 1f) { Hide(); return; }
        foreach (Bit bit in bits)
        {
            Vector2 way;
            float size = 1f, turn;
            if (gather)
            {
                float on = t < 0.25f ? -0.12f * Mathf.Sin(t / 0.25f * Mathf.PI / 2f) : Mathf.Lerp(-0.12f, 1f, Mathf.Pow((t - 0.25f) / 0.75f, 2f)); // apart a little first
                way = -bit.From * on;
                size = 1f - 0.9f * Mathf.Max(0f, on);
                turn = bit.Spin * 1.5f * Mathf.Max(0f, on);
            }
            else
            {
                way = bit.Speed * age + new Vector2(0f, 1900f * age * age);
                turn = bit.Spin * age;
            }
            way = Quaternion.Euler(0f, 0f, -Tilt) * way; // it moves in the frame of the cuts
            bit.Element.style.translate = new Translate(way.x, way.y);
            bit.Element.style.rotate = new Rotate(bit.Turn + turn);
            bit.Element.style.scale = new Scale(new Vector2(size, size));
        }
        cut.style.opacity = gather ? 1f : Mathf.Min(1f, (1f - t) * 3f);
    }

    /// <summary>Until the next <see cref="Show"/>.</summary>
    public void Hide()
    {
        age = -1f;
        Points = "0";
        signs[0].style.visibility = Visibility.Hidden;
        cut.style.display = DisplayStyle.None;
    }

    private static void Place(VisualElement element, Rect box)
    {
        element.style.left = box.x;
        element.style.top = box.y;
        element.style.width = box.width;
        element.style.height = box.height;
    }
}
