using System;
using FairyGUI;

namespace XingShuRuntime.Utilities;

internal enum ChatTab { Menu, Match, Friends }

// The three tabs. They are drawn on the sheet of whoever has them, measured from its corner.
internal sealed class ChatTabs
{
    private readonly PanelLabel _menu, _match, _matchNumber, _chat, _chatNumber;
    private readonly ChatSpot _menuSpot, _matchSpot, _chatSpot;

    internal ChatTabs(GComponent layer, Action<ChatTab> click)
    {
        _menu = new PanelLabel(layer, PanelLabel.Words);
        _match = new PanelLabel(layer, PanelLabel.Words);
        _matchNumber = new PanelLabel(layer, PanelLabel.Digits);
        _chat = new PanelLabel(layer, PanelLabel.Words);
        _chatNumber = new PanelLabel(layer, PanelLabel.Digits);
        _menuSpot = new ChatSpot(layer, () => click(ChatTab.Menu));
        _matchSpot = new ChatSpot(layer, () => click(ChatTab.Match));
        _chatSpot = new ChatSpot(layer, () => click(ChatTab.Friends));
    }

    internal void Place(ChatPlan plan)
    {
        _menuSpot.Show(plan.MenuTab);
        _matchSpot.Show(plan.MatchTab);
        _chatSpot.Show(plan.ChatTab);
    }

    internal void Hide()
    {
        _menuSpot.Hide();
        _matchSpot.Hide();
        _chatSpot.Hide();
        _menu.Hide();
        _match.Hide();
        _matchNumber.Hide();
        _chat.Hide();
        _chatNumber.Hide();
    }

    // below: what the chosen one opens into. here, unread: what nobody has read yet, of this match and of friends.
    internal void Draw(PanelMesh mesh, ChatPlan plan, ChatSize size, ChatTab open, PanelBox below, int here, int unread)
    {
        Plate(mesh, plan.MenuTab, open == ChatTab.Menu);
        Plate(mesh, plan.MatchTab, open == ChatTab.Match);
        Plate(mesh, plan.ChatTab, open == ChatTab.Friends);
        mesh.RoundRect(below, Math.Min(14f, below.H * .5f), ChatInk.Card);
        PanelBox chosen = open == ChatTab.Menu ? plan.MenuTab : open == ChatTab.Match ? plan.MatchTab : plan.ChatTab;
        mesh.RoundRect(new PanelBox(chosen.X, below.Y - 2f, chosen.W, Math.Min(20f, below.H * .5f + 2f)), 0f, ChatInk.Card);
        Write(mesh, _menu, null, plan.MenuTab, "菜单", size.Words + 4, open == ChatTab.Menu, 0);
        Write(mesh, _match, _matchNumber, plan.MatchTab, "本局聊天", size.Words + 4, open == ChatTab.Match, here);
        Write(mesh, _chat, _chatNumber, plan.ChatTab, "好友聊天", size.Words + 4, open == ChatTab.Friends, unread);
    }

    // Round at the top only.
    private static void Plate(PanelMesh mesh, PanelBox at, bool chosen)
    {
        int face = chosen ? ChatInk.Card : ChatInk.Deep;
        if (chosen)
        {
            mesh.RoundRect(at, 14f, PanelInk.Lit);
            mesh.RoundRect(new PanelBox(at.X, at.Y + 5f, at.W, at.H - 5f), 11f, face);
        }
        else mesh.RoundRect(at, 14f, face);
        mesh.RoundRect(new PanelBox(at.X, at.MiddleY, at.W, at.H * .5f), 0f, face);
    }

    private static void Write(PanelMesh mesh, PanelLabel label, PanelLabel number, PanelBox at, string words, int size, bool chosen, int count)
    {
        float wide = label.Write(words, size, chosen ? PanelInk.Text : PanelInk.Soft), badge = count > 0 ? 46f : 0f;
        float from = at.MiddleX - (wide + badge) * .5f;
        label.Place(from, at.MiddleY + size * PanelLabel.HalfWord + (chosen ? 2f : 0f));
        if (number != null) ChatInk.Badge(mesh, number, count, from + wide + badge + (count > 9 ? 8f : 0f), at.MiddleY + 2f, 34f);
    }
}
