using System.Collections.Generic;
using Game.Core;
using UnityEngine;
using UnityEngine.UIElements;

/// <summary>
/// The sign with the player's coins. When the server has confirmed a run, its coins fly from the end screen's line to the sign, which counts them.
/// Only for the eye: <see cref="Account.Balance"/> has them already.
/// </summary>
public sealed class BalanceSign
{
    private const float Before = 0.4f, Flight = 0.5f, Apart = 0.07f, LeastCounting = 0.3f; // seconds
    private const int Most = 10; // coins in the air, however many the run has

    private readonly VisualElement sign, coin, from;
    private readonly Label text;
    private readonly List<VisualElement> flying = new();
    private IVisualElementScheduledItem unbump;
    private RunRecord paid;
    private int? known, before; // the balance as last told, and as it was before the run
    private float age;

    /// <param name="from">Where the coins start.</param>
    public BalanceSign(VisualElement sign, VisualElement from)
    {
        this.sign = sign;
        this.from = from;
        coin = sign.Q(className: "coin");
        text = sign.Q<Label>();
    }

    /// <summary>Call it in every frame in which the sign can be seen, and not during a run: so it still knows the balance from before it.</summary>
    /// <param name="run">The run on the end screen once the player has its coins, otherwise null.</param>
    public void Show(int? balance, RunRecord run)
    {
        if (run != paid) Begin(balance, run);
        known = balance;
        age += Time.deltaTime;
        float counted = Mathf.Clamp01((age - Before - Flight) / Mathf.Max(LeastCounting, Apart * flying.Count));
        if (counted >= 1f) Clear();
        for (int i = 0; i < flying.Count; i++) Place(flying[i], (age - Before - Apart * i) / Flight);
        text.text = (flying.Count == 0 || balance == null ? balance : before + Mathf.RoundToInt((balance - before).Value * counted))?.ToString();
    }

    private void Begin(int? balance, RunRecord run)
    {
        Clear();
        paid = run;
        before = known ?? balance;
        age = 0f;
        for (int i = 0; i < Mathf.Min(run?.Coins ?? 0, Most); i++)
        {
            var one = new VisualElement { pickingMode = PickingMode.Ignore };
            one.AddToClassList("flying-coin");
            one.style.display = DisplayStyle.None;
            sign.Add(one);
            flying.Add(one);
        }
    }

    private void Clear()
    {
        foreach (VisualElement one in flying) one.RemoveFromHierarchy();
        flying.Clear();
    }

    private void Place(VisualElement one, float t)
    {
        bool flew = one.style.display == DisplayStyle.Flex, flies = t is >= 0f and < 1f;
        one.style.display = flies ? DisplayStyle.Flex : DisplayStyle.None;
        if (flew && !flies) Hud.Bump(sign, ref unbump);
        if (!flies) return;
        float on = t * t; // slow at first, as the coins of the run
        Vector2 start = sign.WorldToLocal(from.worldBound.center), end = sign.WorldToLocal(coin.worldBound.center), bend = new(end.x, start.y);
        Vector2 at = Vector2.Lerp(Vector2.Lerp(start, bend, on), Vector2.Lerp(bend, end, on), on);
        one.style.left = at.x;
        one.style.top = at.y;
        one.style.scale = Vector2.one * (t < 0.2f ? Mathf.Lerp(0.8f, 1.35f, t / 0.2f) : Mathf.Lerp(1.35f, 1f, (t - 0.2f) / 0.8f));
    }
}
