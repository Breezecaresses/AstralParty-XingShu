using System;
using System.Collections.Generic;
using Core.Scene;
using Core.Unit;
using FairyGUI;
using GameLogic;
using Tools;
using UI;
using UnityEngine;
using XingShu.Runtime;
using XingShuRuntime.UI;

namespace XingShuRuntime.Utilities;

// A number that one part of the player panel leaves for the others. It goes out of
// date by itself, because any module can be switched off at any time.
internal sealed class PanelNote
{
    private float _value, _until;
    private int _frame = -10;

    // The frames keep it alive when the game stands still for a moment.
    internal float Value => Time.unscaledTime < _until || Time.frameCount - _frame < 3 ? _value : 0f;

    internal void Leave(float value)
    {
        _value = value;
        _until = Time.unscaledTime + .6f;
        _frame = Time.frameCount;
    }

    internal void Drop()
    {
        _until = 0f;
        _frame = -10;
    }
}

// Keeps one faulty part from being tried, and written to the log, in every frame. It has to
// be our own log: the game turns off the one of Unity before it loads us.
internal sealed class PanelGuard
{
    private readonly string _name;
    private float _again, _quiet;

    internal PanelGuard(string name) => _name = name;

    internal bool Ready => Time.unscaledTime >= _again;

    internal void Report(Exception ex)
    {
        _again = Time.unscaledTime + 3f;
        if (Time.unscaledTime < _quiet) return;
        _quiet = Time.unscaledTime + 60f;
        XingShuRuntimeHost.LogLifecycle("[XingShu PlayerPanel] " + _name + ": " + ex);
    }
}

// Another size for a native part, and its own one back.
internal sealed class PanelResize
{
    private GObject _part;
    private float _w, _h;

    internal void To(GObject part, float w, float h)
    {
        if (_part != part)
        {
            Restore();
            if (!PanelParts.Alive(part)) return;
            _part = part;
            _w = part.width;
            _h = part.height;
        }
        if (PanelParts.Alive(_part)) _part.SetSize(w, h, true);
    }

    internal void Restore()
    {
        if (PanelParts.Alive(_part)) _part.SetSize(_w, _h, true);
        _part = null;
    }
}

// A native part that is out of sight while ours takes its place.
internal sealed class PanelCover
{
    private GObject _part;

    internal bool On => _part != null;

    internal void Hide(GObject part)
    {
        if (_part != part)
        {
            Restore();
            if (!PanelParts.Alive(part)) return;
            _part = part;
        }
        PanelParts.Show(_part, false);
    }

    internal void Restore()
    {
        PanelParts.Show(_part, true);
        _part = null;
    }
}

// One of the four cards on the left.
internal sealed class PanelRow
{
    internal readonly int Index;
    internal UIBattleInfo_Button_PlayerInfo Card;
    internal UICom_PlayerInfo Info;
    internal BattlePlayerData Player;
    internal long Id;
    // The card is on the screen and belongs to somebody.
    internal bool Shown;
    // Where it is on the screen, and how far from there to the next pixel. A layer that
    // starts on a pixel has sharp edges at every resolution.
    internal Vector2 Origin, Nudge;
    // Where the name ends. The chips of the player above and the upper line of the buffs are
    // on one line: how far those need it, and where these begin.
    internal readonly PanelNote NameEnd = new PanelNote(), ChipsEnd = new PanelNote(), BuffsLeft = new PanelNote();

    // What our parts take of the screen. Each of them has a layer, which knows whether it
    // is still there and where it is.
    private readonly List<GComponent> _layers = new List<GComponent>();
    private readonly List<PanelBox> _spaces = new List<PanelBox>();

    internal PanelRow(int index) => Index = index;

    // space: of a part that has just been drawn, from the corner of its layer.
    internal void Cover(GComponent layer, PanelBox space)
    {
        int at = _layers.IndexOf(layer);
        if (at >= 0)
        {
            _spaces[at] = space;
            return;
        }
        for (int i = _layers.Count - 1; i >= 0; i--)
        {
            if (!_layers[i].isDisposed) continue;
            _layers.RemoveAt(i);
            _spaces.RemoveAt(i);
        }
        _layers.Add(layer);
        _spaces.Add(space);
    }

    // Adds where these parts are right now, in pixels of the screen, for the plates over
    // the heads on the board: they would be hidden behind them. but: the names of those that do not count.
    internal void Taken(List<Rect> into, Predicate<string> but = null)
    {
        for (int i = 0; i < _layers.Count; i++)
        {
            GComponent layer = _layers[i];
            if (layer.isDisposed || !layer.visible || but != null && but(layer.name)) continue;
            Vector2 from = layer.LocalToGlobal(new Vector2(_spaces[i].X, _spaces[i].Y));
            Vector2 to = layer.LocalToGlobal(new Vector2(_spaces[i].Right, _spaces[i].Bottom));
            into.Add(new Rect(from.x, from.y, to.x - from.x, to.y - from.y));
        }
    }

    // The asymmetric mode writes above the name who is a defender, and nothing for the
    // attackers.
    internal bool HasSide => Info != null && !Info.isDisposed && Info.GameMode != null && Info.GameMode.selectedIndex == 1
        && Info.Camp != null && Info.Camp.selectedIndex == 1;

    internal void Take(UIBattleInfo_Button_PlayerInfo card)
    {
        if (card != null && card.isDisposed) card = null;
        if (Card != card)
        {
            NameEnd.Drop();
            ChipsEnd.Drop();
            BuffsLeft.Drop();
        }
        Card = card;
        Info = card?.com_player as UICom_PlayerInfo;
        Player = card?.PlayerData;
        Id = Player?.player != null ? Player.player.Id : 0L;
        Shown = Id != 0L && Info != null && !Info.isDisposed && Player.player.Hero != null
            && Player.characterType == CharacterType.Hero && PanelParts.OnScreen(card);
        if (!Shown) return;
        float pixel = PlayerPanelRows.Pixel;
        Origin = PanelParts.Origin(card);
        Nudge = new Vector2(PanelGrid.Snap(Origin.x, pixel) - Origin.x, PanelGrid.Snap(Origin.y, pixel) - Origin.y);
    }
}

// The four cards, and what the modules that add something to them have in common.
// Everything is a child of its card. So it goes where the card goes, vanishes with it
// for a fight and is gone when the match is over.
internal static class PlayerPanelRows
{
    internal static readonly PanelRow[] All = { new PanelRow(0), new PanelRow(1), new PanelRow(2), new PanelRow(3) };
    // Where an open hand starts, if hand cards are shown at all. Where the strips end: their
    // right and their lower edge. How far down the tags of plugins go, if there are any.
    internal static readonly PanelNote Hand = new PanelNote(), StripRight = new PanelNote(), StripBottom = new PanelNote(),
        TagBottom = new PanelNote();
    // The statistics have unfolded beside the cards, where the open hands are.
    internal static readonly PanelNote Ribbons = new PanelNote();

    private static UIBattleInfo_Com_Player _column;
    private static UIBattleInfo_Com_PVEProgress _tasks;
    private static int _lookedInFrame = -1, _drawnInFrame = -1, _coveredInFrame = -1;
    private static bool _found, _covered;

    // One pixel of the screen, in units.
    internal static float Pixel
    {
        get
        {
            float factor = UIContentScaler.scaleFactor;
            return factor > .01f ? 1f / factor : 1f;
        }
    }

    // The scene of a match is open.
    internal static bool InMatch => SimpleSingletonProvider<SceneManager>.hasInstance
        && SimpleSingletonProvider<GameLogicManager>.hasInstance && SimpleSingletonProvider<SceneManager>.inst.currentType != null
        && SimpleSingletonProvider<SceneManager>.inst.currentType.Value == SceneType.Battle;

    // A target is being chosen: the card gets every click.
    internal static bool Choosing => _column != null && !_column.isDisposed && _column.showCancelBtn != null
        && _column.showCancelBtn.selectedIndex == 1;

    // A window or our own settings lie over the match.
    internal static bool Covered
    {
        get
        {
            if (_coveredInFrame == Time.frameCount) return _covered;
            _coveredInFrame = Time.frameCount;
            return _covered = XingShuUICenter.Covers || HandCardVisibility.BlockingWindow != null;
        }
    }

    // Whether something on a card may take a click, or tell what it is.
    internal static bool Clickable => !Choosing && !Covered;

    // For a module that adds something to the cards, in every frame of a match. False
    // while the column is not on the screen, which leaves nothing to do.
    internal static bool Find()
    {
        PlayerPanelKeeper.Want();
        return Look();
    }

    internal static bool Look()
    {
        // The match can end between two modules that ask in the same frame.
        if (_lookedInFrame == Time.frameCount) return _found && _column != null && !_column.isDisposed;
        _lookedInFrame = Time.frameCount;
        _found = false;
        _column = null;
        UIBattleInfoPanel panel = null;
        if (InMatch)
        {
            panel = SimpleSingletonProvider<GameLogicManager>.inst.battle?.battleInfo?.UIObject;
            _column = panel?.com_BattlePlayer;
            if (_column != null && _column.isDisposed) _column = null;
        }
        LookForTasks(panel?.com_GameModeComponent);
        // The fields stay the same while the cards move between their two containers.
        UIBattleInfo_Com_PlayerContainer cards = _column?.com_Container;
        All[0].Take(cards?.com_Player_1);
        All[1].Take(cards?.com_Player_2);
        All[2].Take(cards?.com_Player_3);
        All[3].Take(cards?.com_Player_4);
        foreach (PanelRow row in All)
        {
            if (!row.Shown) continue;
            _found = true;
            string digits = row.Info.txt_Gold?.textFormat.font;
            if (!string.IsNullOrEmpty(digits)) PanelLabel.SharpDigits = digits;
        }
        return _found;
    }

    private static void LookForTasks(GComponent mode)
    {
        if (mode == null || mode.isDisposed) _tasks = null;
        else if (_tasks == null || _tasks.isDisposed || _tasks.parent != mode)
        {
            _tasks = null;
            for (int i = 0; i < mode.numChildren && _tasks == null; i++) _tasks = mode.GetChildAt(i) as UIBattleInfo_Com_PVEProgress;
        }
    }

    // What hangs down from the upper edge while the list of tasks in a PVE match is open, or null.
    internal static GObject OpenTasks =>
        _tasks == null || _tasks.showTaskInfo == null || _tasks.showTaskInfo.selectedIndex != 1 || !PanelParts.OnScreen(_tasks)
            ? null : _tasks.GetChild("n74");

    // The card below this one, if somebody has it.
    internal static PanelRow Below(PanelRow row) => row.Index + 1 < All.Length && All[row.Index + 1].Shown ? All[row.Index + 1] : null;

    // The left edge of the screen, seen from a card. On a phone the game stays clear of
    // the notch, so its own edge is further in.
    internal static float Edge(PanelRow row) => (_column != null && !_column.isDisposed ? PanelParts.Origin(_column).x : 0f) - row.Origin.x;
    internal static float ScreenEdge(PanelRow row) => Mathf.Min(-row.Origin.x, Edge(row));

    // How far to the right something between these two lines of a card may reach. The bar
    // in the middle of the screen covers the first card there, and the open list of tasks
    // in a PVE match hangs down over the upper ones. bar: whether it has to stay clear of the
    // bar, which is there only now and then.
    internal static float Room(PanelRow row, float top, float bottom, float most, bool bar = true)
    {
        Vector2 card = row.Origin;
        if (bar && card.y + top < PanelNative.BarBottom && card.y + bottom > PanelNative.BarTop)
            most = Mathf.Min(most, Mathf.Floor(GRoot.inst.width * .5f - PanelNative.BarHalfWidth - card.x - 3f));
        GObject list = OpenTasks;
        if (list == null) return most;
        Vector2 from = PanelParts.Origin(list) - card;
        return from.y < bottom && from.y + list.height > top ? Mathf.Min(most, Mathf.Floor(from.x - 6f)) : most;
    }

    // The same for the tags behind the strip.
    internal static float TagRoom(PanelRow row) =>
        Room(row, PanelTags.Top, PanelTags.Bottom, Hand.Value > 0f ? PanelTags.BesideHand : PanelTags.Most);

    // Drawing means new meshes. One part of the panel per frame keeps the start of a
    // match, when all of it is drawn, from being felt.
    internal static bool MayDraw()
    {
        if (_drawnInFrame == Time.frameCount) return false;
        _drawnInFrame = Time.frameCount;
        return true;
    }

    // Leaves the tutorial maps alone: they point at the native parts.
    internal static bool Tutorial
    {
        get
        {
            RoomInfo room = SimpleSingletonProvider<GameLogicManager>.hasInstance
                ? SimpleSingletonProvider<GameLogicManager>.inst.room?.curRoomInfo : null;
            return room != null && (room.MapType == 2 || room.MapType == 10);
        }
    }
}

// Takes care of the native parts that more than one module touches, as long as any of
// them adds something to the cards, and puts them back after that.
public sealed class PlayerPanelKeeper : MonoBehaviour
{
    private sealed class Card
    {
        internal readonly PanelResize Label = new PanelResize(), Tip = new PanelResize(), Hover = new PanelResize();
        internal readonly PanelOfflineMark Offline = new PanelOfflineMark();
    }

    private static readonly PanelNote Wanted = new PanelNote();
    private static PlayerPanelKeeper _instance;

    private readonly Card[] _cards = { new Card(), new Card(), new Card(), new Card() };
    private readonly PanelGuard _guard = new PanelGuard("cards");
    private bool _changed, _pictures;

    internal static void Want()
    {
        Wanted.Leave(1f);
        if (_instance != null) return;
        GameObject host = XSRuntimeBridge.GetCanonicalHostObject();
        if (host != null) _instance = host.AddComponent<PlayerPanelKeeper>();
    }

    private void LateUpdate()
    {
        if (Wanted.Value <= 0f)
        {
            if (_changed) Restore();
            // Whatever else shows the same pictures goes on with them until the match is over.
            if (_pictures && !PlayerPanelRows.InMatch) DropPictures();
            return;
        }
        if (!_guard.Ready) return;
        try
        {
            PlayerPanelArt.Pump();
            PanelTip.Tick();
            if (!PlayerPanelRows.Look()) return;
            _changed = _pictures = true;
            bool strip = PlayerPanelRows.StripRight.Value > 0f, hand = PlayerPanelRows.Hand.Value > 0f;
            bool tutorial = PlayerPanelRows.Tutorial;
            for (int i = 0; i < _cards.Length; i++)
            {
                PanelRow row = PlayerPanelRows.All[i];
                if (!row.Shown) continue;
                Fit(row, _cards[i], strip && !tutorial, hand && !tutorial, tutorial);
                _cards[i].Offline.Tick(row);
            }
        }
        catch (Exception ex)
        {
            _guard.Report(ex);
        }
    }

    // What a click on the card opens reaches down to the strip and over to the hand
    // card, and the frames around a player one can choose are as large as the rest.
    private static void Fit(PanelRow row, Card mine, bool strip, bool hand, bool tutorial)
    {
        if (tutorial) mine.Label.Restore();
        else
        {
            mine.Label.To(row.Card.btn_Label, PanelNative.LabelWidthWith(hand),
                strip ? PanelNative.LabelHeightWithStrip : PanelNative.LabelHeight);
        }
        if (strip)
        {
            mine.Tip.To(row.Card.image_Tip, PanelNative.TipWidth, PanelNative.TipHeight);
            mine.Hover.To(row.Card.image_Hover, PanelNative.HoverWidth, PanelNative.HoverHeight);
        }
        else
        {
            mine.Tip.Restore();
            mine.Hover.Restore();
        }
    }

    private void Restore()
    {
        _changed = false;
        foreach (Card mine in _cards)
        {
            mine.Label.Restore();
            mine.Tip.Restore();
            mine.Hover.Restore();
            mine.Offline.Restore();
        }
        PanelTip.Reset();
    }

    private void DropPictures()
    {
        _pictures = false;
        PlayerPanelArt.Reset();
    }

    private void OnDestroy()
    {
        Restore();
        DropPictures();
        if (_instance == this) _instance = null;
    }
}
