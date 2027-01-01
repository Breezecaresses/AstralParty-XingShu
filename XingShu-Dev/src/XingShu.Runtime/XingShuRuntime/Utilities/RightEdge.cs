using System;
using System.Collections.Generic;
using FairyGUI;
using Tools;
using UI;
using UnityEngine;

namespace XingShuRuntime.Utilities;

// What comes up at the right edge of the screen for a while: what the players say, the lists from which
// one chooses something to say, the statistics, and the clues of a cooperative match. In units of GRoot.
internal static class RightEdge
{
    // The windows of the game are looked for among all that are open.
    private const float LookAgain = .2f;
    // The plates behind the lists are a little larger than those: at the left, above and below.
    private const float ListLeft = 35f, ListAbove = 21f, ListBelow = 14f;

    // The buttons of the game in the upper corner, from the top down.
    private static readonly string[] Column = { "btn_OpenExpr", "btn_OpenChat", "btn_MapTool", "btn_MapChat" };

    private static ExpressionListWindow _said;
    private static ExpressionWindow _saying;
    private static BattleLandTipWindow _tile;
    private static float _look;

    internal static void Statistics(List<PanelBox> into)
    {
        GObject board = GRoot.inst.GetChild(StatsBoardView.CoverName);
        if (board != null && board.visible && board.width > 0f) into.Add(new PanelBox(board.x, board.y, board.width, board.height));
    }

    // The large table of it, as long as somebody has it open.
    internal static void Table(List<PanelBox> into)
    {
        GObject board = GRoot.inst.GetChild(StatsBoardView.CoverName);
        if (board != null && board.visible && board.data is PanelBox table) into.Add(table);
    }

    // The strip with the chips, which is a part of the board of the game.
    internal static GObject Strip;

    internal static void Chips(List<PanelBox> into)
    {
        if (!Seen(Strip) || Strip.alpha <= 0f) return;
        PanelBox strip = On(Strip);
        // The tag stands out above it.
        float over = strip.W * InsightStrip.Over / InsightStrip.Width;
        into.Add(new PanelBox(strip.X, strip.Y - over, strip.W, strip.H + over));
    }

    // What a tile or the building on it does.
    internal static void Tiles(List<PanelBox> into)
    {
        LookForWindows();
        if (!Open(_tile) || !(_tile.contentPane is UIBattleLandTipWindow tile)) return;
        if (Seen(tile.com_land)) into.Add(On(tile.com_land));
        if (Seen(tile.com_landBuilding)) into.Add(On(tile.com_landBuilding));
    }

    internal static void Clues(List<PanelBox> into)
    {
        if (StatsBoardSource.CluesOpen(out PanelBox clues)) into.Add(clues.Grow(-StatsBoardView.ClueEdge));
    }

    internal static void Messages(List<PanelBox> into)
    {
        LookForWindows();
        if (Open(_said) && _said.contentPane is UIExpressionListWindow said) Said(said.list_Plaform, into);
    }

    internal static void Lists(List<PanelBox> into)
    {
        LookForWindows();
        if (!Open(_saying) || !(_saying.contentPane is UIExpressionWindow saying)) return;
        UIExpression_Com_Interact_PC desk = saying.com_Interact_PC;
        if (Seen(desk)) Saying(desk.style, desk.list_Expression, desk.list_Chat, desk.btn_QuickReply, into);
        UIExpression_Com_Interact_Mobile phone = saying.com_Interact_Mobile;
        if (Seen(phone)) Saying(phone.style, phone.list_Expression, phone.list_Chat, phone.btn_QuickReply, into);
    }

    // Around all of those buttons that can be seen. The pages after a match do without the last one, and
    // somebody who only watches has none.
    internal static bool Buttons(out PanelBox box)
    {
        box = default;
        LookForWindows();
        if (!Open(_saying) || !(_saying.contentPane is UIExpressionWindow saying)) return false;
        bool phone = Seen(saying.com_Interact_Mobile);
        GComponent column = phone ? (GComponent)saying.com_Interact_Mobile : saying.com_Interact_PC;
        if (!Seen(column)) return false;
        // They shrink as long as they are held down, and nothing beside them has to follow that.
        float scale = phone ? 1f : SideColumnPlace.Desktop;
        float left = float.MaxValue, top = float.MaxValue, right = float.MinValue, bottom = float.MinValue;
        foreach (string name in Column)
        {
            GObject button = column.GetChild(name);
            if (!Seen(button)) continue;
            float x = button.x + (button.pivotAsAnchor ? 0f : button.pivotX * button.width) - button.pivotX * button.width * scale;
            float y = button.y + (button.pivotAsAnchor ? 0f : button.pivotY * button.height) - button.pivotY * button.height * scale;
            Vector2 from = column.TransformPoint(new Vector2(x, y), GRoot.inst);
            Vector2 to = column.TransformPoint(new Vector2(x + button.width * scale, y + button.height * scale), GRoot.inst);
            left = Math.Min(left, from.x);
            top = Math.Min(top, from.y);
            right = Math.Max(right, to.x);
            bottom = Math.Max(bottom, to.y);
        }
        if (!(right > left) || !(bottom > top)) return false;
        box = new PanelBox(left, top, right - left, bottom - top);
        return true;
    }

    private static void LookForWindows()
    {
        if (Open(_said) && Open(_saying) && Open(_tile) || Time.unscaledTime < _look || !SimpleSingletonProvider<UIManager>.hasInstance) return;
        _look = Time.unscaledTime + LookAgain;
        UIManager manager = SimpleSingletonProvider<UIManager>.inst;
        _said = ShownNativeWindows.Find<ExpressionListWindow>(manager);
        _saying = ShownNativeWindows.Find<ExpressionWindow>(manager);
        _tile = ShownNativeWindows.Find<BattleLandTipWindow>(manager);
    }

    private static bool Open(BaseWindow window) => window != null && !window.isDisposed && window.isShowing && window.contentPane != null;

    private static bool Seen(GObject part) => part != null && !part.isDisposed && part.visible && part.onStage;

    // One of them can be far wider than its place in the list, and stays in the list when it has faded.
    private static void Said(GList list, List<PanelBox> into)
    {
        if (!Seen(list)) return;
        bool asked = false;
        for (int i = 0; i < list.numChildren; i++)
        {
            if (!(list.GetChildAt(i) is GComponent one) || !Seen(one)) continue;
            // A new one has no place before the next time the list is drawn.
            if (!asked) list.EnsureBoundsCorrect();
            asked = true;
            float left = float.MaxValue, top = float.MaxValue, right = float.MinValue, bottom = float.MinValue;
            for (int k = 0; k < one.numChildren; k++)
            {
                GObject part = one.GetChildAt(k);
                if (!Seen(part)) continue;
                PanelBox box = On(part);
                left = Math.Min(left, box.X);
                top = Math.Min(top, box.Y);
                right = Math.Max(right, box.Right);
                bottom = Math.Max(bottom, box.Bottom);
            }
            if (right > left && bottom > top) into.Add(new PanelBox(left, top, right - left, bottom - top));
        }
    }

    // style: 1 for the pictures, 2 for the sentences.
    private static void Saying(Controller style, GObject pictures, GObject sentences, GObject reply, List<PanelBox> into)
    {
        if (Seen(reply)) into.Add(On(reply));
        GObject list = style == null ? null : style.selectedIndex == 1 ? pictures : style.selectedIndex == 2 ? sentences : null;
        if (!Seen(list)) return;
        PanelBox box = On(list);
        into.Add(new PanelBox(box.X - ListLeft, box.Y - ListAbove, GRoot.inst.width - box.X + ListLeft, box.H + ListAbove + ListBelow));
    }

    private static PanelBox On(GObject part)
    {
        Rect rect = part.displayObject.TransformRect(new Rect(0f, 0f, part.width, part.height), GRoot.inst.displayObject);
        return new PanelBox(rect.x, rect.y, rect.width, rect.height);
    }
}
