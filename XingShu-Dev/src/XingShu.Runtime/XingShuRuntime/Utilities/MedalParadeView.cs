using System;
using UnityEngine;
using UnityEngine.UI;
using XingShuRuntime.UI;
using XingShuRuntime.UI.Ball;
using XingShuRuntime.UI.Center;

namespace XingShuRuntime.Utilities;

/// <summary>
/// Shows a new medal over the lobby, once, and takes itself away. BallParade says where everything is. Nothing of it can be
/// clicked: a click goes where it would have gone, and ends this early.
/// </summary>
internal sealed class MedalParadeView : MonoBehaviour
{
    // Above the game. Below the settings (31000), and below the ball (31020), which has to be seen whatever it does.
    private const int Order = 30995;
    private const float High = 1080f;
    // In milliseconds, and in seconds how often it is looked whether something has come up.
    private const double Beat = 50, LookAgain = .1;
    // Before that there is nothing of it but a little shade, so it can be gone at once.
    private const double Nothing = 300;
    private const int Ink = 0x0E0B15, Panel = 0x221E2E, Yellow = 0xFFC83D, Pink = 0xA3154F;
    // The lines along the bar, from its edge, and how long one dash and the gap after it are.
    private const float Line = 6f, Stripe = 18f, Dash = 24f, DashLong = 120f;
    // How far the dashes run in a millisecond.
    private const double DashRuns = .5;

    private readonly BallParade _parade = new BallParade();
    private readonly BallSheet _face = new BallSheet(), _light = new BallSheet();
    private readonly Image[] _sparks = new Image[BallParade.Sparks];
    private Canvas _canvas;
    private Texture2D _dashes;
    private Image _shade, _flash;
    private RectTransform _bar, _medalAt, _raysWide, _raysAt;
    private RawImage _upper, _lower, _medal, _rays;
    private Text _name, _line;
    private Outline[] _nameEdges, _lineEdges;
    private BallMedal _what;
    private BallCoin _coin;
    private bool _mobile, _leaves;
    private double _from = -1, _beat = -1, _looked;
    // What was drawn last.
    private double _spin = double.NaN, _sheen;

    /// <summary>line: what stands below the name. Null if it could not be made.</summary>
    internal static MedalParadeView Begin(BallMedal medal, string line)
    {
        GameObject go = null;
        try
        {
            go = new GameObject("XINGSHU_MedalParade", typeof(RectTransform));
            DontDestroyOnLoad(go);
            MedalParadeView view = go.AddComponent<MedalParadeView>();
            view.Build(medal, line);
            return view;
        }
        catch (Exception error)
        {
            Debug.LogWarning("[XingShu Medals] " + error.Message);
            if (go != null) Destroy(go);
            return null;
        }
    }

    private void Build(BallMedal medal, string line)
    {
        _what = medal;
        _coin = BallCoin.Of(medal.Art, medal.Tier);
        _mobile = XingShuMobileUIHelper.IsMobile;
        _canvas = gameObject.AddComponent<Canvas>();
        _canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        _canvas.sortingOrder = Order;
        _canvas.scaleFactor = Mathf.Max(.1f, Screen.height / High);

        _shade = Box(gameObject, "shade", 0x000000);
        Fill(_shade.rectTransform, 0f, 0f);
        _bar = At(XingShuUIFactory.CreateUIObject("bar", gameObject));
        _bar.localRotation = Quaternion.Euler(0f, 0f, BallParade.BarTilt);
        Fill(Box(_bar.gameObject, "edge", Ink).rectTransform, 0f, 0f);
        Fill(Box(_bar.gameObject, "stripes", Yellow).rectTransform, 0f, Line);
        Fill(Box(_bar.gameObject, "panel", Panel).rectTransform, 0f, Line + Stripe);
        _dashes = new Texture2D(2, 1, TextureFormat.RGBA32, false) { filterMode = FilterMode.Point, wrapMode = TextureWrapMode.Repeat, hideFlags = HideFlags.HideAndDontSave };
        _dashes.SetPixels32(new[] { (Color32)Of(Pink, 1f), default(Color32) });
        _dashes.Apply(false, false);
        _upper = Dashes("upper", 1f);
        _lower = Dashes("lower", 0f);

        // It turns inside of what makes it wide, so that it stays as wide as it is.
        _raysWide = At(XingShuUIFactory.CreateUIObject("wide", gameObject));
        _raysWide.localScale = new Vector3((float)BallRays.Wide / BallRays.High, 1f, 1f);
        _rays = Picture(_raysWide.gameObject, "rays");
        _raysAt = _rays.rectTransform;
        _raysAt.anchorMin = _raysAt.anchorMax = new Vector2(.5f, .5f);
        _light.Paint(BallRays.Ink(), BallRays.Wide, BallRays.High);

        _medal = Picture(gameObject, "medal");
        _medalAt = At(_medal.gameObject);
        for (int i = 0; i < _sparks.Length; i++)
        {
            _sparks[i] = Box(gameObject, "spark", 0xFFFFFF);
            At(_sparks[i].gameObject);
            _sparks[i].enabled = false;
        }
        _flash = Box(gameObject, "flash", 0xFFFFFF);
        Fill(_flash.rectTransform, 0f, 0f);
        _name = Words("name", medal.Name, out _nameEdges);
        _name.rectTransform.localRotation = Quaternion.Euler(0f, 0f, BallParade.NameTilt);
        _line = Words("line", line, out _lineEdges);
        Draw(0);
    }

    // ── Parts ──

    private static Color Of(int color, float alpha) => new Color((color >> 16 & 255) / 255f, (color >> 8 & 255) / 255f, (color & 255) / 255f, alpha);

    private static Image Box(GameObject parent, string name, int color)
    {
        Image image = XingShuUIFactory.CreateUIObject(name, parent).AddComponent<Image>();
        image.raycastTarget = false;
        image.color = Of(color, 1f);
        return image;
    }

    private static RawImage Picture(GameObject parent, string name)
    {
        RawImage image = XingShuUIFactory.CreateUIObject(name, parent).AddComponent<RawImage>();
        image.raycastTarget = false;
        return image;
    }

    // All of what it is in, but for so much on the sides and above and below.
    private static void Fill(RectTransform at, float side, float end)
    {
        at.anchorMin = Vector2.zero;
        at.anchorMax = Vector2.one;
        at.offsetMin = new Vector2(side, end);
        at.offsetMax = new Vector2(-side, -end);
    }

    // BallParade has the middle of each, from the upper left corner.
    private static RectTransform At(GameObject thing)
    {
        var at = (RectTransform)thing.transform;
        at.anchorMin = at.anchorMax = new Vector2(0f, 1f);
        at.pivot = new Vector2(.5f, .5f);
        return at;
    }

    private RawImage Dashes(string name, float end)
    {
        RawImage image = Picture(_bar.gameObject, name);
        image.texture = _dashes;
        RectTransform at = image.rectTransform;
        at.anchorMin = new Vector2(0f, end);
        at.anchorMax = new Vector2(1f, end);
        at.pivot = new Vector2(.5f, end);
        at.sizeDelta = new Vector2(0f, Dash);
        at.anchoredPosition = new Vector2(0f, (end > 0f ? -1f : 1f) * (Line + Stripe));
        return image;
    }

    private Text Words(string name, string says, out Outline[] edges)
    {
        GameObject go = XingShuUIFactory.CreateUIObject(name, gameObject);
        At(go);
        Text text = go.AddComponent<Text>();
        text.raycastTarget = false;
        text.supportRichText = false;
        text.alignment = TextAnchor.MiddleCenter;
        text.horizontalOverflow = HorizontalWrapMode.Overflow;
        text.verticalOverflow = VerticalWrapMode.Overflow;
        text.font = CenterType.FontOf(says, false);
        text.text = says;
        // One of them only goes to the corners. Two fill what is between.
        edges = new[] { go.AddComponent<Outline>(), go.AddComponent<Outline>() };
        foreach (Outline edge in edges) edge.effectColor = Of(Ink, 1f);
        return text;
    }

    private static void Say(Text text, Outline[] edges, int color, float x, float y, float size, float scale, float alpha)
    {
        if (text.enabled != alpha > 0f) text.enabled = alpha > 0f;
        if (alpha <= 0f) return;
        int whole = CenterType.SizeOf(size);
        if (text.fontSize != whole) text.fontSize = whole;
        text.color = Of(color, alpha);
        foreach (Outline edge in edges) edge.effectDistance = new Vector2(size * .045f, size * .045f);
        text.rectTransform.anchoredPosition = new Vector2(x, -y);
        text.rectTransform.localScale = new Vector3(scale, scale, 1f);
    }

    // ── While it is there ──

    private void Update()
    {
        try
        {
            double now = ThinkingClock.RealSeconds();
            // Whatever it took to make it does not count.
            if (_from < 0) _from = _looked = now;
            double t = (now - _from) * 1000.0;
            if (!_leaves && (t < 0 || Ends(now)))
            {
                _leaves = true;
                if (t < BallParade.Named) AssistBallGUI.ParadeCut();
                if (t < Nothing) t = BallParade.Ends;
                else if (t < BallParade.Leaves)
                {
                    t = BallParade.Leaves;
                    _from = now - t / 1000.0;
                }
            }
            if (t < 0 || t >= BallParade.Ends)
            {
                End();
                return;
            }
            Draw(t);
        }
        catch (Exception error)
        {
            Debug.LogWarning("[XingShu Medals] " + error.Message);
            End();
        }
    }

    private bool Ends(double now)
    {
        if (Input.GetMouseButtonDown(0) || Input.GetMouseButtonDown(1)) return true;
        for (int i = 0; i < Input.touchCount; i++)
            if (Input.GetTouch(i).phase == TouchPhase.Began) return true;
        if (Math.Abs(now - _looked) < LookAgain) return false;
        _looked = now;
        return !AssistBallGUI.ParadeMayStay;
    }

    private void End()
    {
        enabled = false;
        _canvas.enabled = false;
        Destroy(gameObject);
    }

    private void Draw(double t)
    {
        float scale = Mathf.Max(.1f, Screen.height / High), width = Screen.width / scale;
        if (_canvas.scaleFactor != scale) _canvas.scaleFactor = scale;
        _parade.Step(t, width, _mobile, _coin.Side);
        Shade(_shade, 0x000000, _parade.Dim);
        Shade(_flash, 0xFFFFFF, _parade.Flash);

        bool bar = _parade.BarW > 1f;
        if (_bar.gameObject.activeSelf != bar) _bar.gameObject.SetActive(bar);
        if (bar)
        {
            _bar.anchoredPosition = new Vector2(_parade.BarX, -_parade.BarY);
            _bar.sizeDelta = new Vector2(_parade.BarW, _parade.BarH);
            // They run by themselves, not with the end of the bar.
            double left = (_parade.BarX - _parade.BarW * .5f + t * DashRuns) / DashLong;
            _upper.uvRect = _lower.uvRect = new Rect((float)(left - Math.Floor(left)), 0f, _parade.BarW / DashLong, 1f);
        }

        bool rays = _parade.RaysSize > 1f;
        if (_rays.enabled != rays) _rays.enabled = rays;
        if (rays)
        {
            _light.Soft(_rays, BallParade.RaysHigh / BallRays.High * scale);
            _raysWide.anchoredPosition = new Vector2(_parade.RaysX, -_parade.RaysY);
            _raysAt.sizeDelta = new Vector2(_parade.RaysSize, _parade.RaysSize);
            _raysAt.localRotation = Quaternion.Euler(0f, 0f, -_parade.RaysTurn);
        }

        bool medal = _parade.MedalSide > 1f;
        if (_medal.enabled != medal) _medal.enabled = medal;
        if (medal)
        {
            double beat = Math.Floor(t / Beat);
            if (beat != _beat && (_parade.Spin != _spin || _parade.Sheen != _sheen))
            {
                _beat = beat;
                _spin = _parade.Spin;
                _sheen = _parade.Sheen;
                _coin.Paint(_spin, _sheen);
                _face.Paint(_coin.Ink, _coin.Side, _coin.Side);
            }
            // As large as it is once it has come down. Another picture for each size on the way would take too long.
            _face.Soft(_medal, BallParade.Cell(_mobile) * scale);
            _medalAt.anchoredPosition = new Vector2(_parade.MedalX, -_parade.MedalY);
            _medalAt.sizeDelta = new Vector2(_parade.MedalSide, _parade.MedalSide);
            _medalAt.localScale = new Vector3(_parade.MedalWide, _parade.MedalHigh, 1f);
            _medalAt.localRotation = Quaternion.Euler(0f, 0f, -_parade.MedalRoll);
        }

        for (int i = 0; i < _sparks.Length; i++)
        {
            Image spark = _sparks[i];
            BallSpark at = _parade.Spark[i];
            bool seen = at.Alpha > 0f;
            if (spark.enabled != seen) spark.enabled = seen;
            if (!seen) continue;
            spark.color = Of(at.Color, at.Alpha);
            spark.rectTransform.anchoredPosition = new Vector2(at.X, -at.Y);
            spark.rectTransform.sizeDelta = new Vector2(at.W, at.H);
        }

        Say(_name, _nameEdges, BallCoin.Color(_what.Tier), _parade.NameX, _parade.NameY, _parade.NameSize, _parade.NameScale, _parade.NameAlpha);
        Say(_line, _lineEdges, 0xFFFFFF, _parade.NameX, _parade.LineY, _parade.LineSize, 1f, _parade.LineAlpha);
    }

    private static void Shade(Image image, int color, float alpha)
    {
        if (image.enabled != alpha > 0f) image.enabled = alpha > 0f;
        if (alpha > 0f) image.color = Of(color, alpha);
    }

    private void OnDestroy()
    {
        _face.Destroy();
        _light.Destroy();
        if (_dashes != null) Destroy(_dashes);
        _dashes = null;
    }
}
