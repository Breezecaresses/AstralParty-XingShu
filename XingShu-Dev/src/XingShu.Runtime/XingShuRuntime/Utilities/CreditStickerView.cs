using System;
using System.Collections.Generic;
using FairyGUI;
using UI;
using UnityEngine;

namespace XingShuRuntime.Utilities;

// The stickers on the name plates of the pages after a match, for whoever gets a like of XingShu. For a few seconds a press
// on one takes the like back. The buttons of the game below them stay as they are.
internal sealed class CreditStickerView
{
    // The black frame on the name plate of the game, in units of that plate.
    private const float FrameRight = 736f, FrameMiddle = 85f, FrameHalf = 75f;

    private sealed class Sticker
    {
        internal readonly string Id;
        internal readonly UIBattleSettlement_Com_Item Item;
        private readonly GComponent _layer, _hint, _all, _turned, _press;
        private readonly PanelCanvas _sparks, _picture, _label;
        private readonly PanelLabel _number, _words;
        private double _since, _gone = -99d, _told = -99d;
        private LikeMark _mark;
        private bool _on;
        private int _likes = -1;
        private float _wide;

        internal Sticker(string id, UIBattleSettlement_Com_Item item, Action<string> press)
        {
            Id = id;
            Item = item;
            _layer = PanelParts.Layer(item, "XINGSHU_CreditSticker", PanelParts.TagOrder);
            _layer.visible = false;
            _hint = PanelParts.Group(_layer);
            _label = new PanelCanvas(_hint);
            _words = new PanelLabel(_hint, PanelLabel.Words);
            _sparks = new PanelCanvas(_layer);
            _all = PanelParts.Group(_layer);
            _turned = PanelParts.Group(_all);
            _turned.rotation = CreditStickerLook.Tilt;
            _picture = new PanelCanvas(_turned);
            _number = new PanelLabel(_all, PanelLabel.Digits, false, CreditStickerLook.NumberRim);
            _press = new GComponent { opaque = true, touchable = true };
            _layer.AddChild(_press);
            _press.onClick.Add((EventCallback1)(context =>
            {
                context.StopPropagation();
                press(Id);
            }));
        }

        internal bool Alive => !_layer.isDisposed && !Item.isDisposed && _layer.parent == Item;

        internal void Tick(LikeMark mark, int likes, float left, double now, float pixel, bool away)
        {
            bool on = mark == LikeMark.Held || mark == LikeMark.Sending || mark == LikeMark.Given, held = mark == LikeMark.Held;
            if (on != _on)
            {
                if (on) _since = now;
                else _gone = now;
                _on = on;
            }
            if (mark != _mark)
            {
                if (held) Write(CreditStickerLook.TakeBack);
                else if (mark == LikeMark.Taken && _mark == LikeMark.Held)
                {
                    _told = now;
                    Write(CreditStickerLook.TakenBack);
                }
                _mark = mark;
            }
            if (on && likes != _likes)
            {
                _likes = likes;
                _picture.Mesh.Clear(pixel);
                CreditStickerLook.Draw(_picture.Mesh);
                _picture.Paint(new PanelBox(-CreditStickerLook.Reach, -CreditStickerLook.Reach, 2f * CreditStickerLook.Reach, 2f * CreditStickerLook.Reach));
                float wide = _number.Write(CreditStickerLook.Number(likes), CreditStickerLook.NumberSize, CreditStickerLook.NumberColor, CreditStickerLook.NumberEdge);
                _number.Place(Mathf.Min(CreditStickerLook.NumberX - wide * .5f, CreditStickerLook.FromRight - 6f - wide), CreditStickerLook.NumberY);
            }
            float since = (float)(now - _since), gone = (float)(now - _gone), told = (float)(now - _told);
            bool falls = !on && gone < CreditStickerLook.Peels, says = mark == LikeMark.Taken && told < CreditStickerLook.Reads;
            GComponent plate = Item.com_PlayerLabel;
            bool seen = (on || falls || says) && !away && plate != null && plate.visible && PanelParts.OnScreen(Item);
            PanelParts.Show(_layer, seen);
            _layer.touchable = held;
            if (!seen) return;
            // The plate comes flying in with each page.
            _layer.SetXY(plate.x + FrameRight * plate.scaleX - CreditStickerLook.FromRight, plate.y + FrameMiddle * plate.scaleY - CreditStickerLook.Above);
            _layer.alpha = plate.alpha;

            float scale = CreditStickerLook.Land(since), turn = 0f, down = 0f, seenOf = on ? 1f : falls ? CreditStickerLook.Peel(gone, out turn, out down, out scale) : 0f;
            PanelParts.Show(_all, seenOf > 0f);
            _all.SetScale(scale, scale);
            _all.SetXY(-down * .4f, down);
            _all.rotation = turn;
            _all.alpha = seenOf;
            _sparks.Mesh.Clear(pixel);
            if (on && CreditStickerLook.Sparks(_sparks.Mesh, since)) _sparks.Paint(new PanelBox(-CreditStickerLook.Spread, -CreditStickerLook.Spread, 2f * CreditStickerLook.Spread, 2f * CreditStickerLook.Spread));
            else _sparks.Clear();

            PanelParts.Show(_hint, held && since >= CreditStickerLook.Lands || says);
            PanelParts.Show(_press, held);
            if (!held && !says) return;
            _hint.alpha = held ? Mathf.Clamp01((since - CreditStickerLook.Lands) / CreditStickerLook.Fades) : Mathf.Clamp01((CreditStickerLook.Reads - told) / CreditStickerLook.Fades);
            _label.Mesh.Clear(pixel);
            CreditStickerLook.DrawHint(_label.Mesh, _wide, held ? left : 0f);
            _label.Paint(new PanelBox(CreditStickerLook.HintRight - _wide, CreditStickerLook.HintY - CreditStickerLook.HintHigh * .5f, _wide, CreditStickerLook.HintHigh).Grow(4f));
            // The words and the picture, as high as the plate and not beyond it.
            float half = FrameHalf * plate.scaleY;
            _press.SetXY(CreditStickerLook.HintRight - _wide, CreditStickerLook.Above - half);
            _press.SetSize(_wide - CreditStickerLook.HintRight + CreditStickerLook.FromRight, 2f * half - 4f);
        }

        private void Write(string words)
        {
            float wide = _words.Write(words, CreditStickerLook.HintSize, PanelInk.Ink);
            _wide = wide + 2f * CreditStickerLook.HintPad;
            _words.Place(CreditStickerLook.HintRight - CreditStickerLook.HintPad - wide, CreditStickerLook.HintY + CreditStickerLook.HintSize * PanelLabel.HalfWord);
        }

        internal void Drop()
        {
            if (!_layer.isDisposed) _layer.Dispose();
        }
    }

    private readonly List<Sticker> _stickers = new List<Sticker>();
    private readonly Action<string> _press;

    internal CreditStickerView(Action<string> press) => _press = press;

    // Now and then, with everybody who is on the page.
    internal void Look(List<UIBattleSettlement_Com_Item> items, Func<UIBattleSettlement_Com_Item, long> who)
    {
        for (int i = _stickers.Count - 1; i >= 0; i--)
        {
            Sticker sticker = _stickers[i];
            if (sticker.Alive && items.Contains(sticker.Item) && who(sticker.Item).ToString() == sticker.Id) continue;
            sticker.Drop();
            _stickers.RemoveAt(i);
        }
        foreach (UIBattleSettlement_Com_Item item in items)
        {
            long id = who(item);
            if (id > 0 && !_stickers.Exists(sticker => sticker.Item == item)) _stickers.Add(new Sticker(id.ToString(), item, _press));
        }
    }

    // In every frame. likes: how many there are altogether, or 0. left: of the time to take it back. away: nothing of it must
    // be seen in this one.
    internal void Tick(Func<string, LikeMark> mark, Func<string, int> likes, Func<string, float> left, double now, bool away)
    {
        float pixel = PlayerPanelRows.Pixel;
        foreach (Sticker sticker in _stickers) if (sticker.Alive) sticker.Tick(mark(sticker.Id), likes(sticker.Id), left(sticker.Id), now, pixel, away);
    }

    internal void Clear()
    {
        foreach (Sticker sticker in _stickers) sticker.Drop();
        _stickers.Clear();
    }
}
