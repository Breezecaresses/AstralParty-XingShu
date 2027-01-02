using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;
using XingShuRuntime.UI.Ball;
using XingShuRuntime.Utilities;

namespace XingShuRuntime.UI.Center;

/// <summary>The medals of a batch leave their shelves and become the large one. It plays once and then tells that it is over.</summary>
internal sealed class CenterMergeView : MonoBehaviour
{
    // In milliseconds. The sparks are large cells, so they do not have to move in every frame.
    private const double Beat = 50, SparkBeat = 33, Calm = 200;
    private const float Around = 230f, RaysWide = 400f, RocketsWide = 176f, RocketsHigh = 210f, SparkCell = 4f;
    private const int AllSparks = BallMerge.Rockets * BallMerge.Sparks;

    private sealed class Flyer
    {
        internal readonly BallSheet Sheet = new BallSheet();
        internal RawImage Image;
        internal bool Drawn;
    }

    private readonly List<Flyer> _flyers = new List<Flyer>();
    private readonly BallSheet _large = new BallSheet(), _rays = new BallSheet();
    private readonly Image[] _sparks = new Image[AllSparks];
    private GameObject _flying;
    private RawImage _largeImage, _raysImage;
    private Image _flash;
    private CenterNode _node;
    private CenterMerge _merge;
    private int _turn;
    private bool _over = true;
    // When the medals set out (or below 0), and what was drawn last.
    private double _from, _beat, _sparkBeat;
    private BallSpark _spark;

    internal void Show(CenterNode node)
    {
        if (node?.Merge == null) return;
        if (_flash == null) Build();
        _node = node;
        _merge = node.Merge;
        if (_merge.Turn != _turn)
        {
            _turn = _merge.Turn;
            Begin();
        }
        Tick();
    }

    private void Build()
    {
        _raysImage = CenterMedalArt.Image("rays", gameObject);
        _flying = XingShuUIFactory.CreateUIObject("medals", gameObject);
        var all = (RectTransform)_flying.transform;
        all.anchorMin = all.anchorMax = all.pivot = new Vector2(0f, 1f);
        all.anchoredPosition = all.sizeDelta = Vector2.zero;
        _largeImage = CenterMedalArt.Image("large", gameObject);
        for (int i = 0; i < AllSparks; i++)
        {
            _sparks[i] = Plain("spark");
            RectTransform at = _sparks[i].rectTransform;
            at.anchorMin = at.anchorMax = new Vector2(0f, 1f);
        }
        _flash = Plain("flash");
        RectTransform whole = _flash.rectTransform;
        whole.anchorMin = Vector2.zero;
        whole.anchorMax = Vector2.one;
        whole.offsetMin = whole.offsetMax = Vector2.zero;
    }

    private Image Plain(string name)
    {
        Image image = XingShuUIFactory.CreateUIObject(name, gameObject).AddComponent<Image>();
        image.raycastTarget = false;
        image.enabled = false;
        return image;
    }

    private void Begin()
    {
        _over = false;
        _from = _beat = _sparkBeat = -1;
        while (_flyers.Count < _merge.Medals.Count) _flyers.Add(new Flyer { Image = CenterMedalArt.Image("medal", _flying) });
        for (int i = 0; i < _flyers.Count; i++)
        {
            Flyer flyer = _flyers[i];
            flyer.Drawn = false;
            flyer.Image.enabled = false;
            if (i >= _merge.Medals.Count) flyer.Sheet.Drop();
        }
        _raysImage.enabled = _largeImage.enabled = _flash.enabled = false;
        foreach (Image spark in _sparks) spark.enabled = false;
    }

    internal void Tick()
    {
        if (_merge == null || _over) return;
        double now = ThinkingClock.RealSeconds() * 1000.0;
        // They wait on their shelves until all of them are drawn.
        if (_from < 0 && Ready()) _from = now + Calm;
        if (_from >= 0 && _from - now > Calm) _from = now;
        double t = _from < 0 ? 0 : Math.Max(0, now - _from);
        if (t >= BallMerge.Ends)
        {
            _over = true;
            _merge.Done?.Invoke();
            return;
        }
        float scale = Mathf.Max(.01f, Mathf.Abs(transform.lossyScale.x));
        Fly(t, scale);
        if (t < BallMerge.Meets) return;
        Large(t, scale);
        Rays(t, scale);
        float flash = BallMerge.Flash(t);
        _flash.enabled = flash > 0f;
        if (flash > 0f) _flash.color = new Color(1f, 1f, 1f, flash);
        Sparks(t);
    }

    private bool Ready()
    {
        bool all = true;
        for (int i = 0; i < _merge.Medals.Count; i++)
        {
            Flyer flyer = _flyers[i];
            if (flyer.Drawn) continue;
            all = false;
            if (!CenterMedalArt.Turn(true)) break;
            CenterMedalArt.Paint(flyer.Sheet, _merge.Medals[i], 0, -1);
            flyer.Drawn = flyer.Image.enabled = true;
        }
        return all;
    }

    private void Fly(double t, float scale)
    {
        int count = Math.Min(_merge.Medals.Count, _flyers.Count);
        for (int i = 0; i < count; i++)
        {
            Flyer flyer = _flyers[i];
            if (!flyer.Drawn) continue;
            bool seen = t < BallMerge.Meets;
            if (flyer.Image.enabled != seen) flyer.Image.enabled = seen;
            if (!seen) continue;
            BallMerge.Fly(t, i, count, _merge.X[i], _merge.Y[i], _merge.ToX, _merge.ToY, Around, out float x, out float y, out float size, out float roll);
            flyer.Sheet.Soft(flyer.Image, _merge.Side / flyer.Sheet.Wide * scale);
            CenterMedalArt.Put(flyer.Image.rectTransform, x, y, _merge.Side, size, size, roll);
        }
    }

    private void Large(double t, float scale)
    {
        double beat = Math.Floor(t / Beat);
        if (beat != _beat)
        {
            _beat = beat;
            CenterMedalArt.Paint(_large, _merge.Large, BallMerge.LargeSpin(t), -1);
            _largeImage.enabled = true;
        }
        _large.Soft(_largeImage, _merge.LargeSide / _large.Wide * scale);
        float size = BallMerge.LargeSize(t);
        CenterMedalArt.Put(_largeImage.rectTransform, _merge.ToX, _merge.ToY, _merge.LargeSide, size, size, 0f);
    }

    private void Rays(double t, float scale)
    {
        float size = BallMerge.Rays(t);
        if (_rays.Wide == 0) _rays.Paint(BallRays.Ink(), BallRays.Wide, BallRays.High);
        bool seen = size > 0f;
        if (_raysImage.enabled != seen) _raysImage.enabled = seen;
        if (!seen) return;
        // Squeezed to a square it is round, so it can be turned.
        _rays.Soft(_raysImage, RaysWide / _rays.High * scale);
        CenterMedalArt.Put(_raysImage.rectTransform, _merge.ToX, _merge.ToY, RaysWide, size, size, (float)(t * .038));
    }

    private void Sparks(double t)
    {
        double beat = Math.Floor(t / SparkBeat);
        if (beat == _sparkBeat) return;
        _sparkBeat = beat;
        for (int i = 0; i < AllSparks; i++)
        {
            BallMerge.Firework(t, i, RocketsWide, RocketsHigh, SparkCell, ref _spark);
            Image image = _sparks[i];
            bool seen = _spark.Alpha > 0f;
            if (image.enabled != seen) image.enabled = seen;
            if (!seen) continue;
            image.color = CenterPaint.Of(_spark.Color, 1f);
            image.rectTransform.anchoredPosition = new Vector2(_merge.ToX + _spark.X, -_merge.ToY - _spark.Y);
            image.rectTransform.sizeDelta = new Vector2(_spark.W, _spark.H);
        }
    }

    private void OnEnable()
    {
        foreach (Flyer flyer in _flyers) flyer.Sheet.MarkDirty();
        _large.MarkDirty();
        _rays.MarkDirty();
    }

    // Nobody sees the rest of it.
    private void OnDisable()
    {
        _over = true;
        foreach (Flyer flyer in _flyers) flyer.Sheet.Drop();
        _large.Drop();
        _rays.Drop();
    }

    private void OnDestroy()
    {
        foreach (Flyer flyer in _flyers) flyer.Sheet.Destroy();
        _large.Destroy();
        _rays.Destroy();
    }
}
