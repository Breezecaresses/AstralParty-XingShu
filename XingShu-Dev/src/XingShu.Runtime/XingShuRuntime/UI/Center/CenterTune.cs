using System;

namespace XingShuRuntime.UI.Center;

/// <summary>The small panel in which the subtitles are set while a line of them is on the screen.</summary>
internal sealed partial class CenterWindow
{
    internal const string TuneOf = "voice-subtitle";
    // No wider, or it would lie on the cards that are laid out beside the players.
    private const float TuneWidth = 690f, UnderRounds = 92f;
    // The tiles show where on the screen a line is said, not what the board looks like.
    private const float SceneHeight = 82f;

    private static readonly CenterPlate Scene = new CenterPlate(0x3A4A66, 7f), SceneGround = new CenterPlate(0x50617F, 7f, 0f, CenterPlate.LowerLeft | CenterPlate.LowerRight);
    private static readonly CenterPlate Somebody = new CenterPlate(0x9FB0CC, 3f), Paper = new CenterPlate(CenterInk.White, 4f, 0f, CenterPlate.All, CenterInk.Ink, 2f);
    private static readonly CenterPlate Name = new CenterPlate(0x4485F3, 3f), Said = new CenterPlate(CenterInk.White, 2f, 0f, CenterPlate.All, CenterInk.Ink, 1.5f), Written = new CenterPlate(0x5E5870, 1.5f);

    /// <summary>It is drawn while the other windows are closed.</summary>
    internal bool TuneOpen;

    private CenterItem TuneItem(string id)
    {
        foreach (CenterItem item in Find(TuneOf).First)
            if (item.Id == id) return item;
        return null;
    }

    private void DrawTune(CenterNode root)
    {
        CenterBinding look = _world.Store.Item(TuneOf, "look"), solid = _world.Store.Item(TuneOf, "solid"), both = _world.Store.Item(TuneOf, "both"), on = _world.Store.Item(TuneOf, "on");
        if (Find(TuneOf) == null || look == null || solid == null || both == null) return;
        const float Side = 24f, Inner = TuneWidth - 2f * Side;
        bool off = on != null && !on.On;
        float high = 18f + 48f + 14f + 126f + 14f + 52f + (off ? 72f : 0f) + 16f;
        float k = Math.Min(_world.IsMobile ? 1.2f : 1f, (SafeWidth - 24f) / TuneWidth), x = _safeL + (SafeWidth - TuneWidth * k) * .5f, y = _safeT + UnderRounds;
        CenterNode panel = Window(root, x, y, TuneWidth, high, k);
        panel.Words("调整语音字幕", Side, 18f, 240f, 48f, 24f, CenterInk.White);
        if (!_world.IsMobile) panel.Words("按 F6 打开或收起", Side + Wide("调整语音字幕", 24f) + 18f, 20f, 260f, 48f, 16f, CenterInk.Faint);
        float done = ButtonWidth("完成");
        ButtonAt(panel, "完成", TuneWidth - Side - done, 18f, done, 48f, true, EndTune);
        float at = 80f;
        if (off) at = DrawTuneOff(panel, Side, at, Inner, on);
        const float Gap = 12f;
        float wide = (Inner - 3f * Gap) / 4f;
        for (int i = 0; i < 4; i++) TuneTile(panel, look, i, Side + i * (wide + Gap), at, wide, 126f);
        at += 140f;
        CenterItem item = TuneItem("solid");
        float name = Wide(item.Name, 19f) + 18f, track = Inner - 182f;
        panel.Words(item.Name, Side, at, name, 48f, 19f, CenterInk.White);
        CenterNode line = panel.Group(Side + name, at + 2f, track - name, 48f, "solid");
        SliderAt(line, TuneOf + "/solid", 0f, track - name, item, solid.Read(), off, solid.Write);
        TuneBoth(panel, both, off, Side + track + 28f, at, Inner - track - 28f);
    }

    private float DrawTuneOff(CenterNode into, float x, float y, float w, CenterBinding on)
    {
        float button = ButtonWidth("启用");
        into.Box(CenterPlate.Notice, x, y, w, 60f);
        into.Prose("字幕已停用，对局里不会显示", x + 16f, y + 6f, w - button - 38f, 48f, 16f, CenterInk.White).Centered = true;
        ButtonAt(into, "启用", x + w - button - 8f, y + 8f, button, 44f, true, () => Write(on, 1f));
        return y + 72f;
    }

    // All of the line can be pressed, not only the switch at its end.
    private void TuneBoth(CenterNode into, CenterBinding both, bool idle, float x, float y, float w)
    {
        string name = TuneItem("both").Name;
        Action flip = () => Write(both, both.On ? 0f : 1f);
        CenterNode line = into.Group(x, y, w, 52f, "both");
        line.Click(flip, name);
        line.Words(name, 0f, 0f, w - 78f, 52f, 19f, CenterInk.White);
        SwitchAt(line, w - 64f, 4f, both.On, idle, name, flip);
    }

    private void TuneTile(CenterNode into, CenterBinding look, int option, float x, float y, float w, float h)
    {
        bool now = Now(look) == option;
        string name = TuneItem("look").Options[option];
        CenterNode tile = into.Group(x, y, w, h, "look" + option);
        tile.Plate = now ? CenterPlate.TileOn : CenterPlate.TileOff;
        tile.Click(() => Write(look, option), name);
        float wide = w - 16f;
        CenterNode scene = tile.Group(8f, 8f, wide, SceneHeight);
        scene.Plate = Scene;
        DrawScene(scene, option, wide);
        tile.Words(name, 0f, h - 36f, w, 34f, 17f, now ? CenterInk.White : CenterInk.Soft, CenterAlign.Middle);
        if (now) into.Box(CenterPlate.Chosen, x, y, w, h);
    }

    private static void DrawScene(CenterNode s, int option, float w)
    {
        float m = w * .5f;
        s.Box(SceneGround, 0f, 50f, w, SceneHeight - 50f);
        float foot = option == 2 ? 74f : 58f;
        s.Box(Somebody, m - 7f, foot - 30f, 14f, 14f);
        s.Box(Somebody, m - 9f, foot - 14f, 18f, 14f);
        switch (option)
        {
            case 0:
                s.Box(Said, m - 42f, 66f, 84f, 8f);
                break;
            case 1:
                s.Box(Paper, m - 46f, 61f, 92f, 16f);
                s.Box(Name, m - 50f, 55f, 26f, 9f);
                s.Box(Written, m - 34f, 68f, 68f, 4f);
                break;
            case 2:
                s.Box(Paper, m - 36f, 12f, 72f, 20f);
                s.Box(Written, m - 28f, 20f, 56f, 4f);
                break;
            default:
                s.Box(Paper, w - 50f, 24f, 46f, 18f);
                s.Box(Name, w - 54f, 18f, 22f, 9f);
                s.Box(Written, w - 42f, 32f, 32f, 4f);
                break;
        }
    }

    internal void EndTune()
    {
        TuneOpen = false;
        Stale = true;
    }
}
