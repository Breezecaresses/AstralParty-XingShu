using System;
using System.Collections.Generic;
using FairyGUI;
using UnityEngine;
using XingShuRuntime.Engine;
using XingShuRuntime.Utilities;

namespace XingShuRuntime.Targeting;

// The pixel head of a monster on paper: its ink, and over it the head with a white rim.
internal sealed class LandingHead
{
    private readonly PanelCanvas _ink, _face;

    internal LandingHead(GComponent parent)
    {
        _ink = new PanelCanvas(parent);
        _face = new PanelCanvas(parent);
    }

    // x, y: its upper left cell. False when its picture has not come yet.
    internal bool Draw(int monster, float x, float y, float cell, float pixel)
    {
        string picture = SpawnFigures.Picture(monster);
        float side = BadgePaper.FaceCells * cell, grow = BadgePaper.InkRim + pixel;
        var area = new PanelBox(-grow, -grow, side + 2f * grow, side + 2f * grow);
        x = PanelGrid.Snap(x, pixel);
        y = PanelGrid.Snap(y, pixel);
        _ink.Paint(BadgeHeads.Get(picture, cell, pixel, BadgeHeads.InkOnly), area);
        _face.Paint(BadgeHeads.Get(picture, cell, pixel, BadgePaper.White), area);
        _ink.Graph.SetXY(area.X + x, area.Y + y);
        _face.Graph.SetXY(area.X + x, area.Y + y);
        return SpawnFigures.Ready(monster);
    }

    internal void Hide()
    {
        PanelParts.Show(_ink.Graph, false);
        PanelParts.Show(_face.Graph, false);
    }
}

// A tile where somebody may stop, with the note at it.
internal sealed class LandingMark
{
    internal LandingThreatResult Result { get; private set; }
    internal int NodeId => Result.LandingNodeId;
    // The middle of its upper side in the world, and half its width there.
    internal Vector3 At;
    internal float Radius;
    // Somebody stands on it, or something else is written above it.
    internal bool Taken;
    // On the screen, in this frame.
    internal bool Seen { get; private set; }
    internal bool HasNote { get; private set; }
    internal PanelBox Tile { get; private set; }
    internal PanelBox Note { get; private set; }
    // The reader is the one who is going to stand there. A teammate moves before the monsters do.
    internal bool Self, Waiting;
    // The monster on it, when a gate would send the player there. The tile that has been tapped, or the
    // card that has been chosen.
    internal long Monster;
    internal bool Chosen;

    private readonly List<LandingHead> _heads = new List<LandingHead>(LandingNote.MostHeads);
    private readonly Func<string> _say;
    private readonly Func<GComponent, Vector2> _fill;
    private GComponent _group, _faces;
    private PanelCanvas _paper;
    private PanelLabel _lead, _number, _sign, _word, _more;
    private LandingNote _layout;
    private float _size, _pixel, _scale;
    private int _spot, _readyMask;
    private bool _drawn, _waits, _onCard;
    // Where the buttons of the window end that it hangs in.
    private float _floor;

    internal LandingMark(LandingCardView card)
    {
        _say = () => card.Say(this);
        _fill = card.Fill;
    }

    internal void Tell(LandingThreatResult result, float size)
    {
        // Another size is no reason to hide it until there is time to draw it.
        if (Result == null || !Same(Result, result)) _drawn = false;
        Result = result;
        _size = size;
    }

    // Whether the note says the same.
    private static bool Same(LandingThreatResult a, LandingThreatResult b)
    {
        if (a.Percent != b.Percent || LandingNote.Say(a) != LandingNote.Say(b) || LandingNote.Sign(a) != LandingNote.Sign(b) || a.Threats.Count != b.Threats.Count) return false;
        for (int i = 0; i < a.Threats.Count && i < LandingNote.MostHeads; i++)
            if (a.Threats[i].HeroId != b.Threats[i].HeroId) return false;
        return true;
    }

    // Where it is on the screen now. What has to be drawn anew is, unless there has been enough
    // of that in this frame.
    internal void Project(Camera camera, GComponent layer, ref int work)
    {
        Seen = HasNote = false;
        _floor = 0f;
        if (camera == null || Result == null) return;
        Vector3 forward = camera.transform.forward;
        forward.y = 0f;
        forward = forward.sqrMagnitude > .0001f ? forward.normalized * Radius : Vector3.forward * Radius;
        Vector3 at = camera.WorldToScreenPoint(At), side = camera.WorldToScreenPoint(At + camera.transform.right * Radius);
        Vector3 near = camera.WorldToScreenPoint(At - forward), far = camera.WorldToScreenPoint(At + forward);
        float wide = 2f * Math.Abs(side.x - at.x);
        if (!(at.z > .1f) || !(near.z > .1f) || !BadgePlate.Real(at.x + at.y + wide + near.y + far.y) || wide < 4f) return;
        // A note at the edge of the screen would not tell which tile it belongs to.
        if (at.x < 0f || at.x > Screen.width || at.y < 0f || at.y > Screen.height) return;
        float pixel = PlayerPanelRows.Pixel;
        float scale = _size * (XingShuMobileUIHelper.IsMobile ? 1.2f : 1f) * PanelGrid.Clamp(wide * pixel / 92f, .84f, 1f);
        // In steps, because the texts have to be drawn again for every other size.
        if (!Drawn(layer, pixel, (float)Math.Round(scale * 12f) / 12f, false, ref work)) return;
        Vector2 middle = GRoot.inst.GlobalToLocal(new Vector2(at.x, Screen.height - at.y));
        float top = GRoot.inst.GlobalToLocal(new Vector2(at.x, Screen.height - far.y)).y;
        float bottom = GRoot.inst.GlobalToLocal(new Vector2(at.x, Screen.height - near.y)).y;
        Tile = new PanelBox(middle.x - wide * .5f * pixel, top, wide * pixel, Math.Max(1f, bottom - top));
        Seen = true;
    }

    // The same at the card of the monster on this tile. shown: the part of the screen in which the cards
    // are. buffs: some of them have buffs. floor: where the buttons below them end.
    internal void ProjectCard(PanelBox card, PanelBox shown, bool buffs, float floor, GComponent layer, ref int work)
    {
        Seen = HasNote = false;
        _floor = floor;
        // The others are behind the edge of the list.
        if (Result == null || card.MiddleX < shown.X + card.W * .3f || card.MiddleX > shown.Right - card.W * .3f) return;
        if (!Drawn(layer, PlayerPanelRows.Pixel, Math.Min(_size, LandingSpots.MostOnCard), true, ref work)) return;
        LandingSpots.OnCard(card, buffs, out float x, out float y);
        Tile = card;
        Note = Around(x, y);
        Seen = HasNote = true;
    }

    // Whether it looks as it should, or at least says what is still so.
    private bool Drawn(GComponent layer, float pixel, float scale, bool onCard, ref int work)
    {
        if (onCard != _onCard) _drawn = false;
        if (_drawn && !(_waits && HeadReadyMask(onCard) != _readyMask) && pixel == _pixel && scale == _scale && !PanelParts.Lost(_group, layer)) return true;
        if (work-- > 0) Draw(layer, pixel, scale, onCard);
        // It can look like before for a moment, but it must not say what is over.
        return _drawn && !PanelParts.Lost(_group, layer);
    }

    // Tracks which drawn heads have finished async loading, so one missing portrait never stalls the rest.
    private int HeadReadyMask(bool onCard)
    {
        int heads = LandingNote.HeadsOf(Result.Threats.Count, onCard);
        int mask = 0;
        for (int i = 0; i < heads && i < Result.Threats.Count; i++)
            if (SpawnFigures.Ready(Result.Threats[i].HeroId)) mask |= 1 << i;
        return mask;
    }

    private void Draw(GComponent layer, float pixel, float scale, bool onCard)
    {
        if (PanelParts.Lost(_group, layer)) Build(layer);
        _drawn = true;
        _pixel = pixel;
        _scale = scale;
        _onCard = onCard;
        _waits = false;
        _readyMask = 0;
        LandingWord word = LandingNote.Say(Result);
        bool counts = word == LandingWord.Number, alarm = counts && LandingNote.Alarms(Result);
        int ink = alarm ? PanelInk.Text : PanelInk.Ink, heads = LandingNote.HeadsOf(Result.Threats.Count, onCard);
        int size = word == LandingWord.Maybe ? LandingNote.MaybeSize : LandingNote.WordSize, rest = Result.Threats.Count - heads;
        int number = PanelGrid.Font(LandingNote.NumberSize * scale), said = PanelGrid.Font(size * scale), more = PanelGrid.Font(LandingNote.MoreSize * scale), before = PanelGrid.Font(LandingNote.WordSize * scale);
        float lead = _lead.Write(onCard && heads > 0 ? LandingNote.LeadOnCard : "", before, ink);
        float text = _number.Write(counts ? Result.Percent.ToString() : "", number, ink) + _word.Write(onCard ? LandingNote.TextOnCard(word) : LandingNote.Text(word), said, ink);
        float sign = _sign.Write(counts ? LandingNote.Sign(Result) : "", PanelGrid.Font(LandingNote.SignSize * scale), ink);
        float others = _more.Write(rest > 0 ? "+" + rest : "", more, ink);
        _layout = LandingNote.Place(heads, LandingNote.CellSide(scale, pixel), others, text, sign, scale, lead);
        float line = number * PanelLabel.HalfDigit;
        _lead.Place(_layout.LeadX, before * PanelLabel.HalfWord);
        _number.Place(_layout.TextX, line);
        _sign.Place(_layout.SignX, line);
        _word.Place(_layout.TextX, said * PanelLabel.HalfWord);
        _more.Place(_layout.MoreX, more * PanelLabel.HalfDigit);
        for (int i = 0; i < Math.Max(heads, _heads.Count); i++)
        {
            if (i == _heads.Count) _heads.Add(new LandingHead(_faces));
            // The likeliest one lies on top, and what has been added last is drawn last.
            LandingHead head = _heads[i];
            int who = heads - 1 - i;
            if (i >= heads) head.Hide();
            else if (head.Draw(Result.Threats[who].HeroId, _layout.HeadX(who), _layout.HeadY, _layout.Cell, pixel)) _readyMask |= 1 << who;
            else _waits = true;
        }
        _paper.Mesh.Clear(pixel);
        _layout.Draw(_paper.Mesh, alarm);
        _paper.Paint(_layout.Bounds);
        PanelParts.Finish(_group);
    }

    private void Build(GComponent layer)
    {
        PanelParts.Drop(ref _group);
        _heads.Clear();
        _group = new GComponent { name = "XINGSHU_LandingNote", touchable = false, opaque = false, visible = false };
        layer.AddChild(_group);
        _paper = new PanelCanvas(_group);
        _faces = PanelParts.Group(_group);
        _lead = new PanelLabel(_group, PanelLabel.Words);
        _number = new PanelLabel(_group, PanelLabel.Digits);
        _sign = new PanelLabel(_group, PanelLabel.Words);
        _word = new PanelLabel(_group, PanelLabel.Words);
        _more = new PanelLabel(_group, PanelLabel.Digits);
    }

    // Takes the first of its places that is free, but stays where it is as long as it can.
    // crowd: how much something else is in the way there, and nothing for a free one. onScreen:
    // whether all of it can be seen.
    internal void PlaceNote(Func<PanelBox, int> crowd, Func<PanelBox, bool> onScreen)
    {
        if (!Seen) return;
        int best = -1, least = int.MaxValue;
        for (int i = -1; i < LandingSpots.Count; i++)
        {
            int spot = i < 0 ? _spot : i;
            // Over somebody who stands there it would be in their face.
            if (spot == 1 && Taken) continue;
            PanelBox box = Reach(spot);
            if (!onScreen(box)) continue;
            int here = crowd(LandingSpots.Room(spot, Tile, box));
            if (here >= least) continue;
            best = spot;
            least = here;
            if (here == 0) break;
        }
        // Where it is crowded everywhere, what it says is worth more than what it covers, and the
        // plates of the players make room for it.
        if (best >= 0) Take(best);
    }

    private PanelBox Reach(int spot)
    {
        LandingSpots.At(spot, Tile, _layout, out float x, out float y);
        return Around(x, y);
    }

    private PanelBox Around(float x, float y)
    {
        PanelBox reach = _layout.Bounds;
        return new PanelBox(PanelGrid.Snap(x, _pixel) + reach.X, PanelGrid.Snap(y, _pixel) + reach.Y, reach.W, reach.H);
    }

    private void Take(int spot)
    {
        _spot = spot;
        Note = Reach(spot);
        HasNote = true;
    }

    internal void Show()
    {
        if (!PanelParts.Alive(_group)) return;
        PanelParts.Show(_group, HasNote);
        if (HasNote) _group.SetXY(Note.X - _layout.Bounds.X, Note.Y - _layout.Bounds.Y);
    }

    internal bool Under() => HasNote && (PanelTip.Points(Tile) || PanelTip.Points(Note));

    // window: a window that belongs to the choice lies over the match.
    internal void Rest(bool window)
    {
        float x = Math.Min(Tile.X, Note.X), y = Math.Min(Tile.Y, Note.Y);
        // Below the buttons, or it would lie on them.
        var box = new PanelBox(x, y, Math.Max(Tile.Right, Note.Right) - x, Math.Max(_floor, Math.Max(Tile.Bottom, Note.Bottom)) - y);
        PanelTip.Rest(this, box, _say, _fill, window);
    }

    internal void Hide()
    {
        Seen = HasNote = false;
        PanelTip.Leave(this);
        PanelParts.Show(_group, false);
    }

    internal void Dispose()
    {
        PanelTip.Leave(this);
        PanelParts.Drop(ref _group);
        _heads.Clear();
        _drawn = false;
    }
}

// Lays out what PanelTip shows for a landing tile.
internal sealed class LandingCardView
{
    private sealed class Line
    {
        internal LandingHead Head;
        internal PanelLabel Name, Say, Number, Sign, Maybe;
    }

    private readonly LandingCard _card = new LandingCard();
    private readonly List<Line> _lines = new List<Line>(LandingThreatMath.CardRows);
    private readonly List<LandingCard.Texts> _wide = new List<LandingCard.Texts>(LandingThreatMath.CardRows);
    private GComponent _home, _faces;
    private PanelLabel _title, _extra, _remark;
    private LandingMark _mark;

    // Everything it says, by which PanelTip knows that something has changed.
    internal string Say(LandingMark mark)
    {
        _mark = mark;
        LandingThreatResult result = mark.Result;
        var text = new System.Text.StringBuilder(LandingThreatMath.Title(result));
        for (int i = 0; i < result.Threats.Count && i < LandingThreatMath.CardRows; i++)
        {
            LandingMonsterThreatDetail threat = result.Threats[i];
            text.Append('\n').Append(threat.HeroId).Append(SpawnFigures.Ready(threat.HeroId) ? ' ' : '?').Append(threat.MonsterName)
                .Append(' ').Append(LandingThreatMath.Say(threat, mark.Self)).Append(' ').Append(LandingThreatMath.Percent(threat.Chance));
        }
        return text.Append('\n').Append(LandingThreatMath.FromAfar(result, mark.Self)).Append('\n').Append(LandingThreatMath.Remark(result, mark.Waiting)).ToString();
    }

    // Returns how large it is.
    internal Vector2 Fill(GComponent into)
    {
        if (_home != into || !PanelParts.Alive(_faces) || _faces.parent != into) Build(into);
        LandingThreatResult result = _mark.Result;
        float pixel = PlayerPanelRows.Pixel, cell = BadgePaper.Cells(pixel);
        float title = _title.Write(LandingThreatMath.Title(result), LandingCard.TitleSize, PanelInk.Text);
        float extra = _extra.Write(LandingThreatMath.FromAfar(result, _mark.Self), LandingCard.SaySize, PanelInk.Text);
        float remark = _remark.Write(LandingThreatMath.Remark(result, _mark.Waiting), LandingCard.SaySize, PanelInk.Soft);
        int count = Math.Min(result.Threats.Count, LandingThreatMath.CardRows);
        _wide.Clear();
        for (int i = 0; i < Math.Max(count, _lines.Count); i++)
        {
            if (i == _lines.Count) _lines.Add(Add(into));
            Line line = _lines[i];
            LandingMonsterThreatDetail threat = i < count ? result.Threats[i] : null;
            bool counts = threat != null && !threat.Unsure;
            var wide = new LandingCard.Texts
            {
                Name = line.Name.Write(threat?.MonsterName, LandingCard.NameSize, PanelInk.Text),
                Say = line.Say.Write(threat != null ? LandingThreatMath.Say(threat, _mark.Self) : "", LandingCard.SaySize, PanelInk.Soft),
                Odds = line.Number.Write(counts ? LandingThreatMath.Percent(threat.Chance).ToString() : "", LandingCard.NumberSize, PanelInk.Lit) +
                    line.Sign.Write(counts ? "%" : "", LandingCard.SignSize, PanelInk.Lit) +
                    line.Maybe.Write(threat != null && threat.Unsure ? LandingNote.Text(LandingWord.Maybe) : "", LandingCard.MaybeSize, PanelInk.Lit)
            };
            if (threat != null) _wide.Add(wide);
            else line.Head.Hide();
        }
        _card.Arrange(title, _wide, remark, cell, extra);
        _title.Place(LandingCard.TextX, _card.TitleMiddle + LandingCard.TitleSize * PanelLabel.HalfWord);
        _extra.Place(LandingCard.TextX, _card.ExtraMiddle + LandingCard.SaySize * PanelLabel.HalfWord);
        _remark.Place(LandingCard.TextX, _card.RemarkMiddle + LandingCard.SaySize * PanelLabel.HalfWord);
        for (int i = 0; i < count; i++)
        {
            Line line = _lines[i];
            LandingCard.Row row = _card.Rows[i];
            float digits = row.Middle + LandingCard.NumberSize * PanelLabel.HalfDigit;
            line.Head.Draw(result.Threats[i].HeroId, row.HeadX, row.HeadY, cell, pixel);
            line.Name.Place(row.NameX, row.Middle + LandingCard.NameSize * PanelLabel.HalfWord);
            line.Say.Place(row.SayX, row.Middle + LandingCard.SaySize * PanelLabel.HalfWord);
            line.Number.Place(row.OddsX, digits);
            line.Sign.Place(row.OddsX + line.Number.Width, digits);
            line.Maybe.Place(row.OddsX, row.Middle + LandingCard.MaybeSize * PanelLabel.HalfWord);
        }
        return new Vector2(_card.Width, _card.Height);
    }

    private Line Add(GComponent into) => new Line
    {
        Head = new LandingHead(_faces),
        Name = new PanelLabel(into, PanelLabel.Words),
        Say = new PanelLabel(into, PanelLabel.Words),
        Number = new PanelLabel(into, PanelLabel.Digits),
        Sign = new PanelLabel(into, PanelLabel.Words),
        Maybe = new PanelLabel(into, PanelLabel.Words)
    };

    private void Build(GComponent into)
    {
        into.RemoveChildren(0, -1, true);
        _lines.Clear();
        _home = into;
        _faces = PanelParts.Group(into);
        _title = new PanelLabel(into, PanelLabel.Words);
        _extra = new PanelLabel(into, PanelLabel.Words);
        _remark = new PanelLabel(into, PanelLabel.Words);
    }
}
