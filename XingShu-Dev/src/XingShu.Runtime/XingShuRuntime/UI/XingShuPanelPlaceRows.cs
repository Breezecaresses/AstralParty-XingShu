using System;
using UnityEngine;
using UnityEngine.UI;
using XingShuRuntime.Utilities;

namespace XingShuRuntime.UI
{
    // What every part of the left player panel has on its page: size, position, whether
    // it can be dragged in a match, and the way back to the layout.
    internal sealed class XingShuPanelPlaceRows
    {
        private const float Row = 56f, Lead = 38f;

        private readonly PanelPlace _place;
        private readonly Toggle _lock;
        private readonly Slider _scale, _x, _y;
        private readonly Text _scaleText, _xText, _yText;
        private int _shown = -1;
        private bool _quiet;

        internal const float Height = Lead + 3f * Row;

        // id: without "Panel" or "Card", which the glass look takes for a frame to be drawn.
        // part: what it is called on the page.
        internal XingShuPanelPlaceRows(GameObject card, string id, string part, PanelPlace place, float top)
        {
            _place = place;
            XingShuHandPanelPeek peek = XingShuHandPanelPeek.FindFor(card);
            Action afterReset = null;

            _lock = XingShuUIFactory.CreateToggle(card, id + "Lock", "锁定位置", place.Locked,
                value => { if (!_quiet) _place.SetLocked(value); });
            XingShuViewCardHelper.PlaceTopLeft(_lock.GetComponent<RectTransform>(), new Vector2(20f, -top), new Vector2(130f, 30f));
            Text hint = XingShuUIFactory.CreateText(card, id + "LockHint", $"取消锁定后，{part}可以在对局里直接拖动", 12,
                XingShuUITheme.SecondaryText, TextAnchor.MiddleLeft);
            // Between the two others for the phone too, which stacks a line by where its parts are.
            hint.rectTransform.anchorMin = new Vector2(0f, 1f);
            hint.rectTransform.anchorMax = new Vector2(1f, 1f);
            hint.rectTransform.offsetMin = new Vector2(160f, -top - 30f);
            hint.rectTransform.offsetMax = new Vector2(-154f, -top);
            Button reset = XingShuViewCardHelper.CreateActionButton(card, id + "Reset", "恢复位置和大小",
                () => { _place.Reset(); Sync(); afterReset?.Invoke(); }, 124f, 30f, 12);
            XingShuViewCardHelper.PlaceTopRight(reset.GetComponent<RectTransform>(), new Vector2(-20f, -top), new Vector2(124f, 30f));
            if (peek != null) afterReset = peek.After(reset);

            float at = top + Lead;
            XingShuViewCardHelper.AddPercentSliderRow(card, id + "Scale",
                $"大小（{Percent(PanelPlace.LeastScale)}–{Percent(place.MostScale)}）", at, PanelPlace.LeastScale, place.MostScale,
                place.Scale, value => { _place.SetScale(Mathf.Round(value * 20f) / 20f); Sync(); }, () => _quiet,
                out _scale, out _scaleText, peek);
            XingShuViewCardHelper.AddSliderRow(card, id + "X", "水平位置（0 为默认，向右为正）", at + Row, PanelPlace.LeastX, PanelPlace.MostX,
                place.X, Units(place.X), value => { _place.SetX(Mathf.Round(value)); Sync(); }, () => _quiet, out _x, out _xText, peek);
            XingShuViewCardHelper.AddSliderRow(card, id + "Y", "垂直位置（0 为默认，向下为正）", at + 2f * Row, PanelPlace.LeastY, PanelPlace.MostY,
                place.Y, Units(place.Y), value => { _place.SetY(Mathf.Round(value)); Sync(); }, () => _quiet, out _y, out _yText, peek);
        }

        // Also follows what is dragged in a match or put back somewhere else.
        internal void Sync()
        {
            if (_shown == PanelPlace.Version) return;
            _shown = PanelPlace.Version;
            _quiet = true;
            if (_lock.isOn != _place.Locked) _lock.isOn = _place.Locked;
            if (Mathf.Abs(_scale.value - _place.Scale) > .005f) _scale.value = _place.Scale;
            if (Mathf.Abs(_x.value - _place.X) > .5f) _x.value = _place.X;
            if (Mathf.Abs(_y.value - _place.Y) > .5f) _y.value = _place.Y;
            _quiet = false;
            _scaleText.text = Percent(_place.Scale);
            _xText.text = Units(_place.X);
            _yText.text = Units(_place.Y);
        }

        private static string Percent(float value) => Mathf.RoundToInt(value * 100f) + "%";

        private static string Units(float value)
        {
            int whole = Mathf.RoundToInt(value);
            return (whole > 0 ? "+" : "") + whole;
        }
    }
}
