using System;

namespace XingShuRuntime.Utilities;

// The menu of a match as one page, with the same frame as the pages of the chat: the buttons of the game at the
// left, who is playing in the middle, the missions at the right. Each of them may be missing. Independent of
// FairyGUI, so tests can inspect it. Everything but Sheet is measured from the corner of the sheet.
internal struct MenuPlan
{
    internal const int Lines = 4;
    internal const float Pad = 16f, Beside = 22f, Header = 52f, HeadMiddle = 20f, Apart = 12f;
    // A button of the game. Around what one sees of it there is an edge of nothing.
    internal const float KeyWide = 331f, KeyHigh = 106f, KeyEdge = 6f;
    // Longer lines than this only move the number away from its name, and shorter ones cannot be read.
    private const float MostMissions = 760f, LeastMissions = 520f;

    internal PanelBox Sheet, Body, Keys, People, Missions;
    // Where the tabs are, if there is a chat.
    internal ChatPlan Chat;
    internal bool Tabs;
    internal float Row;
    // How many of the buttons stand side by side.
    internal int Across;

    internal static int Title(bool phone) => phone ? 33 : 29;

    // width, high: of the window. left: what the notch of a phone takes away. right: where the heads to mute begin.
    // lines: how many players there are.
    internal static MenuPlan Make(bool phone, float width, float high, float left, float right, bool tabs, bool people, bool missions, int lines = Lines)
    {
        ChatSize size = ChatSize.Of(phone);
        var plan = new MenuPlan { Chat = ChatPlan.Make(size, width, high, left, right, 0f, false), Tabs = tabs, Across = 1 };
        PanelBox sheet = plan.Chat.Sheet, body = plan.Chat.Body;
        if (!tabs)
        {
            // Without them the page begins where they would be.
            float more = body.Y - ChatPlan.Edge;
            sheet = new PanelBox(sheet.X, sheet.Y, sheet.W, sheet.H - more);
            body = new PanelBox(body.X, ChatPlan.Edge, body.W, body.H);
        }
        float keys = Pad + KeyWide + Beside, rest = body.W - keys - Pad;
        if (people && missions && rest - Share(rest, phone) - Beside < LeastMissions) missions = false;
        plan.Row = (body.H - 2f * Pad - Header) / Lines;
        float cut = 0f;
        if (!people && !missions)
        {
            // Nothing but the buttons, two by two, under the tabs.
            plan.Across = 2;
            cut = body.W - Math.Max(tabs ? plan.Chat.ChatTab.Right + ChatPlan.Edge - 2f * ChatPlan.Edge : 0f, 2f * (KeyWide + Pad));
            sheet.H -= 2f * plan.Row;
            body.H -= 2f * plan.Row;
        }
        else if (!people) cut = Math.Max(rest - MostMissions, 0f);
        cut = Math.Max(0f, cut);
        sheet.W -= cut;
        body.W -= cut;
        rest -= cut;
        plan.Sheet = sheet;
        plan.Body = body;
        float top = body.Y + Pad, tall = body.H - 2f * Pad, from = body.X + keys;
        plan.Keys = new PanelBox(body.X + Pad, top, plan.Across == 2 ? body.W - 2f * Pad : KeyWide, tall);
        if (people) plan.People = new PanelBox(from, top, missions ? Share(rest, phone) : rest, tall);
        if (missions) plan.Missions = new PanelBox(people ? plan.People.Right + Beside : from, top, people ? rest - plan.People.W - Beside : rest, tall);
        return plan;
    }

    // Two buttons beside each other need more room under a finger.
    private static float Share(float rest, bool phone) => rest * (phone ? .48f : .455f);

    // The whole picture of the button that is shown at this place.
    internal PanelBox KeyAt(int index)
    {
        float middle = Keys.Y + Header + Row * (index / Across + .5f) - Apart * .5f;
        float x = Across == 2 ? Keys.MiddleX - KeyWide + index % 2 * KeyWide : Keys.X - KeyEdge;
        return new PanelBox(x, middle - KeyHigh * .5f, KeyWide, KeyHigh);
    }

    // The card of a player, from the corner of the column.
    internal static PanelBox CardAt(float width, float high, int index, int count)
    {
        float row = (high - Header) / Math.Max(Lines, count);
        return new PanelBox(0f, Header + index * row, width, row - Apart);
    }

    internal bool Same(MenuPlan other) => Is(Sheet, other.Sheet) && Is(Body, other.Body) && Is(Keys, other.Keys) && Is(People, other.People)
        && Is(Missions, other.Missions) && Tabs == other.Tabs;

    private static bool Is(PanelBox one, PanelBox other) => one.X == other.X && one.Y == other.Y && one.W == other.W && one.H == other.H;
}
