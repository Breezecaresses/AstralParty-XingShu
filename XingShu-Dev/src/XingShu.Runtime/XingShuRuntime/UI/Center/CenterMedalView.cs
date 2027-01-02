using UnityEngine;
using UnityEngine.UI;
using XingShuRuntime.UI.Ball;
using XingShuRuntime.Utilities;

namespace XingShuRuntime.UI.Center;

/// <summary>What the medals of the window have in common.</summary>
internal static class CenterMedalArt
{
    // A page full of them would make the game wait if they were all drawn in the same moment.
    private static int _drawnIn = -1, _waitedIn = -1;

    /// <summary>Whether there is time for a new one in this frame. It is used up with that. seen: those that are not wait for all that are.</summary>
    internal static bool Turn(bool seen)
    {
        int frame = Time.frameCount;
        if (_drawnIn == frame || !seen && _waitedIn >= frame - 1)
        {
            if (seen) _waitedIn = frame;
            return false;
        }
        Use();
        return true;
    }

    /// <summary>For one that cannot wait.</summary>
    internal static void Use()
    {
        _drawnIn = Time.frameCount;
    }

    /// <summary>One that is not earned yet does not turn.</summary>
    internal static void Paint(BallSheet sheet, CenterMedal medal, double spin, double sheen)
    {
        BallCoin coin = BallCoin.Of(medal.Art, medal.Tier);
        if (medal.Locked || medal.Empty) coin.PaintLocked(medal.Secret);
        else coin.Paint(spin, sheen);
        sheet.Paint(coin.Ink, coin.Side, coin.Side);
    }

    internal static RawImage Image(string name, GameObject into)
    {
        GameObject go = XingShuUIFactory.CreateUIObject(name, into);
        var at = (RectTransform)go.transform;
        at.anchorMin = at.anchorMax = new Vector2(0f, 1f);
        at.pivot = new Vector2(.5f, .5f);
        RawImage image = go.AddComponent<RawImage>();
        image.raycastTarget = false;
        image.enabled = false;
        return image;
    }

    /// <summary>
    /// x and y are its middle, from the upper left corner. wide, high: how large it is of side, before it is turned. roll: how far
    /// it is turned to the right, in degrees.
    /// </summary>
    internal static void Put(RectTransform at, float x, float y, float side, float wide, float high, float roll)
    {
        var place = new Vector2(x, -y);
        var room = new Vector2(side, side);
        var scale = new Vector3(wide, high, 1f);
        Quaternion turned = Quaternion.Euler(0f, 0f, -roll);
        if (at.anchoredPosition != place) at.anchoredPosition = place;
        if (at.sizeDelta != room) at.sizeDelta = room;
        if (at.localScale != scale) at.localScale = scale;
        if (at.localRotation != turned) at.localRotation = turned;
    }
}

/// <summary>A medal in the window. On the shelves one after the other rocks; the one beside them jumps and turns again and again.</summary>
internal sealed class CenterMedalView : MonoBehaviour
{
    // In milliseconds.
    private const double Beat = 33, Falls = 500, FallsApart = 120;
    // In frames.
    private const int MostFalling = 6;

    private readonly BallSheet _sheet = new BallSheet();
    private RawImage _image;
    private CenterNode _node;
    private CenterMedal _medal;
    private bool _drawn, _rocks, _fresh, _falls;
    private BallStance _stance;
    private double _from, _fallsFrom, _spin, _sheen;
    private long _beat;

    internal void Show(CenterNode node)
    {
        if (_image == null)
        {
            _image = CenterMedalArt.Image("medal", gameObject);
            // Only then it is known whether it is in sight.
            _image.enabled = true;
        }
        bool same = node.Medal.Same(_medal);
        _node = node;
        _medal = node.Medal;
        // What is there stays until the other one is ready.
        if (!same) _drawn = _rocks = false;
        if (_medal.Fresh && (!same || !_fresh))
        {
            _drawn = false;
            _falls = true;
            _fallsFrom = -1;
            _image.color = Color.clear;
        }
        else if (!_medal.Fresh) _falls = false;
        // Without a picture it would be a white square.
        if (!_drawn && _image.texture == null) _image.color = Color.clear;
        _fresh = _medal.Fresh;
        Tick();
    }

    internal void Tick()
    {
        if (_medal == null) return;
        double now = ThinkingClock.RealSeconds() * 1000.0;
        if (!_drawn) Begin(now);
        if (_drawn && !_medal.Locked && !_medal.Empty)
        {
            if (_medal.Live) Stage(now);
            else Shelf(now);
        }
        Put(now);
    }

    private void Begin(double now)
    {
        // The large one is what is looked at, and after a merge it has to be there at once.
        if (_medal.Live) CenterMedalArt.Use();
        else if (!CenterMedalArt.Turn(!_image.canvasRenderer.cull)) return;
        _stance = new BallStance { Sheen = -1 };
        Paint();
        _drawn = true;
        _from = _medal.Made ? now - BallTurn.Rests : now;
        if (_falls && _fallsFrom < 0) _fallsFrom = now + _medal.Order % MostFalling * FallsApart;
    }

    private void Paint()
    {
        _spin = _stance.Spin;
        _sheen = _stance.Sheen;
        CenterMedalArt.Paint(_sheet, _medal, _spin, _sheen);
        _image.color = Color.white;
    }

    private void Stage(double now)
    {
        if (now < _from) _from = now;
        _stance = BallTurn.Jump((now - _from) % BallTurn.Round, _medal.Tier == BallMedal.Grand);
        if (_stance.Spin == _spin && _stance.Sheen == _sheen) return;
        // At the end it is drawn once more as it is from the front, and that does not wait.
        var beat = (long)(now / Beat);
        if (beat == _beat && (_stance.Spin != 0 || _stance.Sheen >= 0)) return;
        _beat = beat;
        Paint();
    }

    private void Shelf(double now)
    {
        bool mine = false;
        if (_medal.Of > 0 && !_falls && !_image.canvasRenderer.cull)
        {
            var turn = (long)(now / BallTurn.Each);
            double at = now - turn * BallTurn.Each;
            // One that only now comes into sight does not begin in the middle of it.
            mine = at < BallTurn.Lasts && turn % _medal.Of == _medal.Order && (_rocks || at < 3 * Beat);
            if (mine) _stance = BallTurn.Shelf(at, _medal.Tier == BallMedal.Grand);
        }
        _rocks = mine;
    }

    private void Put(double now)
    {
        float side = _node.W, x = side * .5f, y = side * .5f, wide = 1f, high = 1f, roll = 0f;
        if (_drawn)
        {
            float cell = side / _sheet.Wide;
            _sheet.Soft(_image, cell * Mathf.Max(.01f, Mathf.Abs(transform.lossyScale.x)));
            if (_rocks || _medal.Live)
            {
                _stance.Place(_medal.Tier == BallMedal.Grand, out float aside, out float down, out wide, out high, out roll);
                x += aside * cell;
                y += down * cell;
            }
        }
        if (_falls && _fallsFrom >= 0)
        {
            double part = (now - _fallsFrom) / Falls;
            if (part >= 1) _falls = false;
            else
            {
                part = BallParade.Clamp(part);
                x += (float)BallParade.Mix(260, 0, BallParade.Both(part));
                y -= (float)BallParade.Mix(760, 0, part * part);
                wide = high = (float)BallParade.Mix(1.6, 1, part);
                // It comes from the right, so it rolls to the left.
                roll = (float)BallParade.Mix(360, 0, part);
            }
        }
        CenterMedalArt.Put(_image.rectTransform, x, y, side, wide, high, roll);
    }

    private void OnEnable()
    {
        _sheet.MarkDirty();
        // Whenever the one beside the shelves comes back it begins anew.
        if (_medal != null && _medal.Live) _drawn = false;
    }

    private void OnDisable()
    {
        _sheet.Drop();
    }

    private void OnDestroy()
    {
        _sheet.Destroy();
    }
}
