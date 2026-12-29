using System;
using System.Collections.Generic;

namespace XingShuRuntime.UI.Center;

/// <summary>
/// What a feature adds to the game, as a little picture: grey is the game itself, coloured what is new. Drawn from shapes,
/// so that nothing of the game has to be delivered with it; the pixel figures are asked from the running game.
/// </summary>
internal static class CenterPictures
{
    private sealed class Picture
    {
        // The part of the screen that is shown, 16 by 9.
        internal float X, Y, W;
        // Shows only for a moment in a match, so it is not on the board when the window is open.
        internal bool Moment, Lobby, Dark;
        internal Action<CenterSketch> Draw;
    }

    private const int Ink = CenterSketch.Ink, Plate = CenterSketch.Plate, White = CenterSketch.White, Yellow = CenterSketch.Yellow, OnYellow = CenterSketch.OnYellow, Pink = CenterSketch.Pink;
    private const CenterAlign Left = CenterAlign.Left, Middle = CenterAlign.Middle, Right = CenterAlign.Right;

    // The cells of the board. The road forks after the fifth and meets again in the last one.
    private static readonly float[][] Upper = { At(118, 372), At(196, 340), At(278, 308), At(360, 276), At(442, 244), At(520, 206), At(604, 176), At(692, 160), At(782, 166), At(852, 250) };
    private static readonly float[][] Lower = { At(442, 244), At(522, 284), At(604, 312), At(690, 334), At(780, 346), At(852, 250) };
    private static readonly float[] A2 = Upper[2], A3 = Upper[3], Fork = Upper[4], U1 = Upper[5], U2 = Upper[6], U3 = Upper[7], U4 = Upper[8], D1 = Lower[1], D2 = Lower[2], D3 = Lower[3], D4 = Lower[4];
    private static readonly int[] Heads = { 101, 116, 123, 108 };

    private static float[] At(float x, float y) => new[] { x, y };

    private static float Row(int i) => 74f + i * 72f;

    private static readonly Dictionary<string, Picture> Pictures = new Dictionary<string, Picture>
    {
        ["hand-organizer"] = Match(290, 356, 330, HandOrganizer),
        ["hand-monitor"] = Match(0, 62, 330, HandMonitor),
        ["action-assist"] = Match(170, 176, 330, ActionAssist),
        ["landing-threat-count"] = Match(340, 170, 330, LandingThreat),
        ["monster-fork-arrows"] = Match(330, 150, 300, ForkArrows),
        ["monster-route"] = Match(430, 110, 330, MonsterRoute),
        ["monster-status"] = Match(680, 230, 260, MonsterStatus),
        ["event-spawn-preview"] = Match(600, 0, 330, EventSpawn),
        ["knockback-preview"] = Match(640, 220, 300, Knockback),
        ["player-combat-hud"] = Match(0, 200, 330, CombatHud),
        ["player-star-buffs"] = Match(0, 50, 260, StarBuffs),
        ["auto-praise"] = Match(0, 50, 260, AutoPraise),
        ["party-detector"] = Match(0, 50, 260, PartyDetector),
        ["battle-profile"] = Moment(240, 110, 480, BattleProfile, true),
        ["battle-stats"] = Match(660, 20, 300, BattleStats),
        ["shop-tracker"] = Moment(0, 62, 330, ShopTracker),
        ["chip-tracker"] = Moment(0, 62, 330, ChipTracker),
        ["defense-hint"] = Moment(280, 150, 400, DefenseHint, true),
        ["combat-card-points"] = Moment(280, 140, 400, CardPoints, true),
        ["combat-detail-hud"] = Moment(280, 140, 400, CombatDetail, true),
        ["megath-damage"] = Moment(280, 150, 400, Megath, true),
        ["skill-choice-showcase"] = Moment(0, 134, 330, SkillChoice),
        ["voice-subtitle"] = Match(280, 330, 400, VoiceSubtitle),
        ["auto-thanks"] = Match(0, 60, 300, AutoThanks),
        ["game-speed"] = Match(720, 330, 240, GameSpeed),
        ["skip-animation"] = Moment(240, 120, 480, SkipAnimation, true),
        ["thinking-time"] = Match(700, 380, 260, ThinkingTime),
        ["auto-skip"] = Moment(560, 60, 340, AutoSkip),
        ["fps-unlock"] = Match(0, 0, 240, FpsUnlock),
        ["free-camera"] = Match(260, 116, 460, FreeCamera),
        ["action-guard"] = Match(640, 330, 320, ActionGuard),
        ["replay-player"] = Moment(250, 290, 460, ReplayPlayer),
        ["auto-screenshot"] = Moment(230, 110, 500, AutoScreenshot),
        ["lobby-background"] = Lobby(180, 60, 600, LobbyBackground),
        ["popup-skip-boost"] = Lobby(150, 60, 660, PopupSkip),
        ["lazy-helper"] = Lobby(150, 60, 660, LazyHelper),
        ["credit-guard"] = Lobby(150, 60, 660, CreditGuard),
        ["friend-watch"] = Lobby(150, 60, 660, FriendWatch),
        ["room-record-helper"] = Lobby(150, 60, 660, RoomRecord),
        ["color-nickname"] = Lobby(150, 60, 660, ColorNickname),
        ["select-map-name"] = Lobby(150, 60, 660, SelectMap),
        ["portrait-choice"] = Lobby(150, 60, 660, PortraitChoice),
        ["static-portraits"] = Lobby(150, 60, 660, StaticPortraits),
    };

    private static Picture Match(float x, float y, float w, Action<CenterSketch> draw) => new Picture { X = x, Y = y, W = w, Draw = draw };

    private static Picture Moment(float x, float y, float w, Action<CenterSketch> draw, bool dark = false) => new Picture { X = x, Y = y, W = w, Draw = draw, Moment = true, Dark = dark };

    private static Picture Lobby(float x, float y, float w, Action<CenterSketch> draw) => new Picture { X = x, Y = y, W = w, Draw = draw, Lobby = true };

    internal static bool Has(string id) => Pictures.ContainsKey(id);

    /// <summary>It is there all the time during a match, right behind the window.</summary>
    internal static bool OnTheBoard(string id) => Pictures.TryGetValue(id, out Picture picture) && !picture.Lobby && !picture.Moment;

    // The picture does not change while the window is open, so it is drawn only once.
    private static readonly Dictionary<string, CenterNode> Drawn = new Dictionary<string, CenterNode>();

    internal static void Forget() => Drawn.Clear();

    internal static void Draw(CenterNode into, string id, bool on, float w, float h)
    {
        string key = id + (on ? "+" : "-") + (int)w;
        if (!Drawn.TryGetValue(key, out CenterNode art))
        {
            Picture picture = Pictures[id];
            Drawn[key] = art = new CenterNode(CenterShape.Group, 0f, 0f, w, h, key) { Clip = true };
            float scale = w / picture.W;
            var sketch = new CenterSketch(art, picture.X, picture.Y + (picture.W * 9f / 16f - h / scale) * .5f, scale, w, h);
            art.Box(CenterPlate.Night, 0f, 0f, w, h);
            art.Add(new CenterNode(CenterShape.Dots, 0f, 0f, w, h) { Color = 0x2F2942 });
            if (picture.Dark && on) sketch.Light = .42f;
            if (picture.Lobby) TheLobby(sketch);
            else TheMatch(sketch);
            sketch.Light = 1f;
            // Still there, but clearly not in use.
            if (!on) sketch.Layer(.22f);
            picture.Draw(sketch);
        }
        into.Children.Add(art);
    }

    // ── The game ──

    private static void TheMatch(CenterSketch s)
    {
        for (int pass = 0; pass < 2; pass++)
        {
            float width = pass == 0 ? 62f : 54f;
            int color = pass == 0 ? Ink : 0x3E3756;
            for (int i = 1; i < Upper.Length; i++) s.Line(Upper[i - 1][0], Upper[i - 1][1], Upper[i][0], Upper[i][1], width, color);
            for (int i = 1; i < Lower.Length; i++) s.Line(Lower[i - 1][0], Lower[i - 1][1], Lower[i][0], Lower[i][1], width, color);
        }
        for (int i = 0; i < Upper.Length + 4; i++)
        {
            float[] at = i < Upper.Length ? Upper[i] : Lower[i - Upper.Length + 1];
            s.Oval(at[0], at[1] + 5f, 29.5f, 18.5f, Ink);
            s.Oval(at[0], at[1], 29.5f, 18.5f, Ink);
            s.Oval(at[0], at[1], 26.5f, 15.5f, 0x5C5479);
            s.Oval(at[0], at[1], 19f, 11f, 0x6D648C);
        }
        // The rounds at the top.
        s.Box(330f, 12f, 300f, 24f, 0x3E3756, 12f);
        s.Rect(369f, 13.5f, 36f, 21f, 0f, 0x6D648C);
        for (int i = 1; i < 8; i++) s.Rect(328.5f + i * 37.5f, 13f, 3f, 22f, 0f, Ink);
        // The four players on the left.
        for (int i = 0; i < 4; i++)
        {
            s.Box(46f, Row(i) + 8f, 98f, 18f, 0x5C5479, 9f);
            s.Coin(34f, Row(i) + 16f, 22f, 0x6D648C);
        }
        // The hand, fanned out.
        for (int i = -2; i <= 2; i++)
        {
            float x = 480f + i * 66f, y = 516f + i * i * 5f, turn = i * 6f;
            s.Turned(x, y, 65f, 95f, turn, 7.5f, Ink, 0f, 2f);
            s.Turned(x, y, 59f, 89f, turn, 4.5f, 0x5C5479, 0f, 2f);
            s.Turned(x, y, 50f, 42f, turn, 4f, Ink, 0f, -16f);
            s.Turned(x, y, 46f, 38f, turn, 2f, 0x6D648C, 0f, -16f);
            s.Turned(x, y, 40f, 5f, turn, 2f, 0x6D648C, 0f, 16.5f);
        }
        s.Coin(884f, 472f, 48f, 0x5C5479, 4f);
        s.Coin(28f, 28f, 15f, 0x5C5479);
        for (int i = 0; i < 3; i++) s.Rect(21f, 21.5f + i * 5f, 14f, 3f, 0f, Ink);
        for (int i = 0; i < 4; i++) s.Head(Heads[i], 18f, Row(i) - 1f, 32f, .55f);
        s.Head(101, A2[0] - 20f, A2[1] - 36f, 40f);
        s.Head(116, D2[0] - 20f, D2[1] - 36f, 40f);
        s.Head(1001, U2[0] - 22f, U2[1] - 40f, 44f);
        s.Head(1071, D4[0] - 22f, D4[1] - 40f, 44f);
        string[] coins = { "16", "10", "13", "12" };
        for (int i = 0; i < 4; i++) s.Words(coins[i], 108f, Row(i) + 23f, 14f, CenterInk.Soft, Middle, true);
        s.Words("移动", 884f, 481f, 24f, CenterInk.Soft, Middle, true);
    }

    private static void TheLobby(CenterSketch s)
    {
        s.Rect(-10f, -10f, 980f, 560f, 0f, 0x2E2842);
        // Somebody stands there, without being anybody.
        s.Oval(470f, 560f, 172f, 242f, Ink);
        s.Oval(470f, 560f, 167f, 237f, 0x4A4363);
        s.Oval(470f, 230f, 120f, 114f, Ink);
        s.Oval(470f, 230f, 115f, 109f, 0x4A4363);
        string[] menu = { "角色", "商城", "抽奖", "活动" };
        for (int i = 0; i < 4; i++) s.Box(748f, 40f + i * 78f, 190f, 68f, 0x5C5479, 10f);
        s.Box(728f, 362f, 210f, 84f, 0x6D648C, 12f);
        s.Rect(-10f, 480f, 980f, 70f, 0f, Ink);
        for (int i = 0; i < 7; i++) s.Box(560f + i * 56f, 494f, 34f, 32f, 0x5C5479, 6f, 2f);
        s.Box(20f, 488f, 190f, 44f, 0x5C5479, 8f);
        s.Head(127, 26f, 492f, 36f, .6f);
        for (int i = 0; i < 4; i++) s.Words(menu[i], 886f, 84f + i * 78f, 26f, CenterInk.Soft, Middle, true);
        s.Words("开始游戏", 833f, 415f, 32f, CenterInk.Soft, Middle, true);
    }

    // ── What is added ──

    private static void HandOrganizer(CenterSketch s)
    {
        string[] kinds = { "攻", "守", "效" }, counts = { "3", "1", "5" };
        int[] colors = { CenterSketch.Red, 0x12DDF2, 0xBDEB00 };
        s.Box(330f, 434f, 62f, 32f, Yellow, 8f);
        for (int i = 0; i < 3; i++)
        {
            s.Box(396f + i * 60f, 434f, 56f, 32f, Plate, 8f);
            s.Circle(412f + i * 60f, 450f, 11f, Ink);
        }
        s.Words("9/7", 361f, 456.5f, 17f, OnYellow);
        for (int i = 0; i < 3; i++)
        {
            s.Words(kinds[i], 412f + i * 60f, 455f, 13.5f, colors[i]);
            s.Words(counts[i], 437f + i * 60f, 456.5f, 18f, White);
        }
    }

    private static void HandMonitor(CenterSketch s)
    {
        int[][] hands = { null, new[] { 0, 1, 2 }, new[] { 3, 0 } };
        for (int row = 1; row < 3; row++)
            for (int i = 0; i < hands[row].Length; i++) s.Card(156f + i * 35f, Row(row) - 6f, 31f, 44f, hands[row][i]);
    }

    private static void ActionAssist(CenterSketch s)
    {
        float[] way = { A2[0], A2[1], A3[0], A3[1], Fork[0], Fork[1], D1[0], D1[1] };
        s.Dotted(11f, 6f, Ink, way);
        s.Dotted(5.5f, 13f, Yellow, way);
        s.OvalLine(D1[0], D1[1], 34f, 21f, 9f, Ink);
        s.OvalLine(D1[0], D1[1], 34f, 21f, 4f, Yellow);
        s.Chip(D1[0] - 28f, D1[1] + 22f, 56f, "3 步", Yellow, OnYellow, 15f);
    }

    private static void LandingThreat(CenterSketch s)
    {
        Slip(s, U1, "20%", 1001, false);
        Slip(s, D1, "70%", 1071, true);
        Slip(s, D3, "怪物打不到", 0, false);
    }

    // The slip of paper in front of a tile. monster: whose head is on it, 0 for nobody.
    private static void Slip(CenterSketch s, float[] tile, string text, int monster, bool red)
    {
        float half = monster != 0 ? 40f : 45f, tall = monster != 0 ? 13f : 11f, x = tile[0], y = tile[1] + 30f;
        float[] paper = { x - half + 4f, y - tall, x + half + 4f, y - tall, x + half - 4f, y + tall, x - half - 4f, y + tall };
        s.Shape(paper, 3f, Ink);
        s.Shape(paper, 0f, red ? 0xF0323C : White);
        if (monster != 0) s.Head(monster, x - half - 1f, y - 20f, 32f);
        s.Words(text, monster != 0 ? x + 15f : x, y + (monster != 0 ? 7f : 5.5f), monster != 0 ? 20f : 15f, red ? White : Ink);
    }

    private static void ForkArrows(CenterSketch s)
    {
        for (int pass = 0; pass < 2; pass++)
        {
            Arrow(s, 482f, 222f, -26f, pass == 0 ? Ink : Pink, pass == 0 ? 2.5f : 0f);
            Arrow(s, 484f, 266f, 24f, pass == 0 ? Ink : Yellow, pass == 0 ? 2.5f : 0f);
        }
        s.Words("1", 480f, 229f, 17f, White, Middle, true);
        s.Words("2", 482f, 273f, 17f, White, Middle, true);
    }

    private static void Arrow(CenterSketch s, float x, float y, float degrees, int color, float grow)
    {
        double turn = degrees * Math.PI / 180.0;
        float cos = (float)Math.Cos(turn), sin = (float)Math.Sin(turn);
        float[] Turn(params float[] p)
        {
            for (int i = 0; i < p.Length; i += 2)
            {
                float px = p[i], py = p[i + 1];
                p[i] = x + px * cos - py * sin;
                p[i + 1] = y + px * sin + py * cos;
            }
            return p;
        }
        s.Shape(Turn(-20f, -7f, 4f, -7f, 4f, 7f, -20f, 7f), grow, color);
        s.Shape(Turn(2f, -16f, 24f, 0f, 2f, 16f), grow, color);
    }

    private static void MonsterRoute(CenterSketch s)
    {
        float[] way = { U2[0] - 26f, U2[1] - 6f, U1[0], U1[1], Fork[0], Fork[1], A3[0], A3[1], A2[0] + 30f, A2[1] - 10f };
        s.Lines(12f, Ink, way);
        s.Lines(6f, Pink, way);
        float[] tip = { A2[0] + 16f, A2[1] - 5f, A2[0] + 37f, A2[1] - 20f, A2[0] + 40f, A2[1] + 3f };
        s.Shape(tip, 2.5f, Ink);
        s.Shape(tip, 0f, Pink);
        s.Box(U2[0] + 26f, U2[1] - 34f, 66f, 28f, White, 6f);
        s.Head(101, U2[0] + 30f, U2[1] - 32f, 24f);
        s.Words("4格", U2[0] + 73f, U2[1] - 14.5f, 15f, 0x17141F);
    }

    private static void MonsterStatus(CenterSketch s)
    {
        float x = D4[0], y = D4[1];
        s.Box(x - 60f, y - 76f, 122f, 28f, Plate, 14f);
        s.Coin(x - 17f, y - 62f, 9.5f, Ink, 3f, Yellow);
        s.Coin(x + 12f, y - 62f, 8.5f, Yellow, 3f, 0xB87A00);
        s.Head(1071, x - 57f, y - 75f, 26f);
        s.Words("2", x - 17f, y - 57f, 14f, White);
        s.Words("+6", x + 39f, y - 56f, 17f, Yellow);
    }

    private static void EventSpawn(CenterSketch s)
    {
        float x = U4[0], y = U4[1];
        s.Head(1048, x - 24f, y - 44f, 48f, .72f);
        s.Chip(x - 38f, y - 74f, 76f, "2 轮后", CenterSketch.Violet, CenterSketch.OnViolet, 15f);
        s.Box(650f, 20f, 184f, 28f, CenterSketch.Violet, 8f);
        s.Words("2 轮后出现 1 只怪", 742f, 39.5f, 15f, CenterSketch.OnViolet);
    }

    private static void Knockback(CenterSketch s)
    {
        float x = D4[0], y = D4[1];
        var arc = new float[26];
        for (int i = 0; i < 13; i++)
        {
            float t = i / 12f, u = 1f - t;
            arc[i * 2] = x + 24f + 2f * u * t * 34f + t * t * 74f;
            arc[i * 2 + 1] = y - 26f - 2f * u * t * 42f - t * t * 52f;
        }
        s.Lines(10f, Ink, arc);
        s.Dotted(5f, 10f, Yellow, arc);
        s.Chip(x + 24f, y - 14f, 96f, "击飞 75%", Yellow, OnYellow, 16f);
    }

    private static void CombatHud(CenterSketch s)
    {
        float x = A2[0], y = A2[1];
        s.Box(x - 60f, y - 74f, 120f, 30f, Plate, 15f);
        s.Heart(x - 55f, y - 68f, 19f);
        s.Sword(x - 16f, y - 68f, 18f);
        s.Shield(x + 22f, y - 68f, 18f);
        for (int i = 0; i < 4; i++)
        {
            float v = Row(i) + 29f;
            s.Box(48f, v, 96f, 17f, Plate, 8f, 2f);
            s.Sword(55f, v + 2f, 13f);
            s.Shield(86f, v + 2f, 13f);
            s.Lines(3f, CenterSketch.Green, 116f, v + 4.5f, 120f, v + 8.5f, 116f, v + 12.5f);
        }
        s.Words("9", x - 28f, y - 53f, 17f, White);
        s.Words("4", x + 10f, y - 53f, 17f, White);
        s.Words("2", x + 48f, y - 53f, 17f, White);
        for (int i = 0; i < 4; i++)
        {
            float v = Row(i) + 42.5f;
            s.Words("4", 76f, v, 12.5f, White);
            s.Words("2", 107f, v, 12.5f, White);
            s.Words("+2", 133f, v, 11.5f, CenterSketch.Green);
        }
    }

    private static void StarBuffs(CenterSketch s)
    {
        int[][] states = { new[] { 0, 1, 2 }, new[] { 3 }, new[] { 2, 0 }, new[] { 1, 4 } };
        int[] back = { 0x7A1C26, 0x14556B, 0x6A5312, 0x4C2C86, 0x2C6B22 };
        for (int row = 0; row < 4; row++)
        for (int i = 0; i < states[row].Length; i++)
        {
            float x = 66f + i * 22f, y = Row(row) - 14f;
            int kind = states[row][i];
            s.Box(x, y, 20f, 20f, back[kind], 4f, 2f);
            if (kind == 0) s.Sword(x + 3f, y + 3f, 14f, 0xFF8A90);
            else if (kind == 1) s.Shield(x + 3f, y + 3f, 14f, 0x7FE3FA);
            else if (kind == 2) s.Star(x + 10f, y + 10f, 8f, Yellow);
            else if (kind == 3) s.Heart(x + 3f, y + 2.5f, 14f, 0xD0B5FF);
            else s.Lines(3f, CenterSketch.Green, x + 6f, y + 5f, x + 14f, y + 10f, x + 6f, y + 15f);
        }
    }

    private static void AutoPraise(CenterSketch s)
    {
        foreach (int row in new[] { 1, 3 })
        {
            s.Coin(158f, Row(row) + 17f, 13f, Yellow);
            s.Glyph("auto-praise", 149.5f, Row(row) + 8f, 17f, OnYellow);
        }
    }

    private static void PartyDetector(CenterSketch s)
    {
        s.Box(2f, Row(0) - 8f, 9f, 118f, Pink, 3f, 2f);
        s.Box(2f, Row(2) - 8f, 9f, 118f, Yellow, 3f, 2f);
    }

    private static void BattleProfile(CenterSketch s)
    {
        // Miniature official profile card floating over the darkened match
        s.Box(280f, 142f, 300f, 200f, Plate, 14f, 4f);
        s.Box(296f, 158f, 108f, 168f, CenterInk.Cell, 10f, 3f);
        s.Head(116, 308f, 178f, 84f);
        s.Box(418f, 160f, 146f, 30f, White, 8f, 3f);
        s.Words("UID 1681134", 491f, 182f, 16f, Ink);
        s.Box(418f, 202f, 146f, 124f, White, 10f, 3f);
        s.Words("胜场 2376", 491f, 240f, 17f, Ink);
        s.Words("对局战绩", 491f, 282f, 16f, CenterSketch.Gone);
        // Right-edge action buttons: 加好友 / 拉黑
        s.Box(588f, 168f, 94f, 38f, Yellow, 10f, 3.5f);
        s.Words("加好友", 635f, 195f, 18f, OnYellow);
        s.Box(588f, 218f, 94f, 38f, Pink, 10f, 3.5f);
        s.Words("拉黑", 635f, 245f, 18f, White);
    }

    private static void SkipAnimation(CenterSketch s)
    {
        // Miniature battle cutscene frame with bold yellow skip badge
        s.Box(290f, 160f, 380f, 170f, Plate, 14f, 4f);
        s.Box(314f, 184f, 112f, 122f, CenterInk.Cell, 10f, 3f);
        s.Head(101, 326f, 198f, 88f);
        s.Box(534f, 184f, 112f, 122f, CenterInk.Cell, 10f, 3f);
        s.Head(123, 546f, 198f, 88f);
        s.Words("VS", 480f, 256f, 26f, Pink);
        s.Box(386f, 300f, 188f, 40f, Yellow, 12f, 3.5f);
        s.Glyph("skip-animation", 406f, 310f, 20f, OnYellow);
        s.Words("跳过演出", 494f, 327f, 18f, OnYellow);
    }

    private static void BattleStats(CenterSketch s)
    {
        float[] high = { 41f, 32f, 60f, 14f };
        int[] colors = { 0xFF4646, CenterSketch.Green, 0x4485F3, 0xFFB346 };
        string[] damage = { "178", "142", "298", "38" };
        for (int i = 0; i < 4; i++) s.Box(812f + i * 34f, 130f - high[i], 28f, high[i], colors[i], 2f);
        s.Box(806f, 130f, 142f, 30f, Plate, 8f);
        for (int i = 0; i < 4; i++)
        {
            s.Head(Heads[i], 813f + i * 34f, 105f - high[i], 26f);
            s.Words(damage[i], 826f + i * 34f, 150.5f, 14f, i == 2 ? Yellow : White);
        }
    }

    // A strip of paper beside the row of whoever chooses, in the color of the row.
    private static void Strip(CenterSketch s, int row, float block, float wide, int color)
    {
        float x = StripX, y = Row(row) + 16f;
        s.Shape(new[] { x - 11f, y + 1f, x + 3f, y - 8f, x + 3f, y + 10f }, 3f, Ink);
        s.Shape(new[] { x + 7f, y - 19f, x + wide + 7f, y - 19f, x + wide, y + 19f, x, y + 19f }, 3f, Ink);
        s.Shape(new[] { x + 7f, y - 19f, x + wide + 7f, y - 19f, x + wide, y + 19f, x, y + 19f }, 0f, White);
        s.Shape(new[] { x + 7f, y - 19f, x + block + 7f, y - 19f, x + block, y + 19f, x, y + 19f }, 0f, color);
        s.Shape(new[] { x - 11f, y + 1f, x + 3f, y - 8f, x + 3f, y + 10f }, 0f, color);
    }

    private const float StripX = 168f;

    private static void StripCards(CenterSketch s, int row, float block, int taken, params int[] kinds)
    {
        for (int i = 0; i < kinds.Length; i++)
        {
            float x = StripX + block + 12f + i * 36f, y = Row(row) - 3f;
            if (i == taken)
            {
                s.Rect(x - 6f, y - 6f, 42f, 50f, 9f, Ink);
                s.Rect(x - 4f, y - 4f, 38f, 46f, 8f, Yellow);
            }
            s.Card(x, y, 30f, 38f, kinds[i]);
        }
    }

    private static void ShopTracker(CenterSketch s)
    {
        Strip(s, 1, 24f, 146f, CenterSketch.Green);
        s.Coin(StripX + 15f, Row(1) + 7f, 8f, Yellow, 2.5f);
        s.Words("4", StripX + 13f, Row(1) + 31f, 15f, White, Middle, true);
        StripCards(s, 1, 24f, 1, 0, 1, 2);
    }

    private static void ChipTracker(CenterSketch s)
    {
        Strip(s, 1, 14f, 124f, CenterSketch.Green);
        for (int i = 0; i < 3; i++) s.Coin(StripX + 44f + i * 33f, Row(1) + 16f, 13f, i == 1 ? CenterSketch.Violet : CenterSketch.Blue, 3f);
        Strip(s, 3, 14f, 62f, 0xFFAB3A);
        s.Coin(StripX + 41f, Row(3) + 16f, 16f, Yellow, 3f);
        s.Coin(StripX + 41f, Row(3) + 16f, 11f, CenterSketch.Blue, 0f);
    }

    private static void DefenseHint(CenterSketch s)
    {
        s.Box(330f, 192f, 142f, 108f, Plate, 10f, 4f, Yellow);
        s.Box(488f, 192f, 142f, 108f, Plate, 10f, 4f);
        s.Words("防御", 401f, 226f, 22f, White);
        s.Words("62%", 401f, 279f, 40f, Yellow);
        s.Words("闪避", 559f, 226f, 22f, CenterInk.Soft);
        s.Words("38%", 559f, 279f, 40f, CenterInk.Soft);
        s.Chip(336f, 312f, 130f, "存活率更高", Yellow, OnYellow, 16f);
    }

    private static void CardPoints(CenterSketch s)
    {
        s.Card(346f, 166f, 100f, 136f, 0);
        s.Card(514f, 166f, 100f, 136f, 1);
        s.Box(360f, 288f, 72f, 38f, CenterSketch.Red, 8f);
        s.Box(528f, 288f, 72f, 38f, CenterSketch.Blue, 8f);
        s.Words("+5", 396f, 316.5f, 27f, White, Middle, true);
        s.Words("+3", 564f, 316.5f, 27f, White, Middle, true);
        s.Words("VS", 480f, 248f, 34f, Yellow, Middle, true);
    }

    private static void CombatDetail(CenterSketch s)
    {
        for (int side = 0; side < 2; side++)
        {
            float x = side == 0 ? 318f : 506f;
            s.Box(x, 268f, 136f, 34f, Plate, 9f);
            for (int i = 0; i < 3; i++)
            {
                s.Box(x + 5f + i * 44f, 184f, 38f, 38f, i == 0 ? 0x7A1C26 : i == 1 ? 0x14556B : 0x6A5312, 7f);
                if (i == 0) s.Sword(x + 11f, 190f, 26f, 0xFF8A90);
                else if (i == 1) s.Shield(x + 55f, 190f, 26f, 0x7FE3FA);
                else s.Star(x + 112f, 203f, 15f, Yellow);
            }
        }
        for (int side = 0; side < 2; side++)
        {
            float x = side == 0 ? 318f : 506f;
            s.Words("+2", x + 24f, 243f, 20f, White, Middle, true);
            s.Words("+1", x + 68f, 243f, 20f, White, Middle, true);
            s.Words("2 轮", x + 112f, 243f, 17f, Yellow, Middle, true);
            s.Words(side == 0 ? "攻击 6" : "防御 4", x + 68f, 292f, 20f, Yellow);
        }
    }

    private static void Megath(CenterSketch s)
    {
        s.Head(115, 366f, 186f, 92f);
        s.Head(1020, 512f, 184f, 96f);
        s.Dotted(9f, 15f, Yellow, 470f, 240f, 502f, 240f);
        s.Box(346f, 290f, 130f, 38f, Plate, 9f);
        s.Box(496f, 290f, 130f, 38f, Plate, 9f);
        s.Words("治疗 3", 411f, 317f, 22f, CenterSketch.Green);
        s.Words("伤害 12", 561f, 317f, 22f, Yellow);
    }

    private static void SkillChoice(CenterSketch s)
    {
        Strip(s, 2, 14f, 136f, CenterSketch.Blue);
        StripCards(s, 2, 14f, 1, 2, 3, 0);
    }

    private static void VoiceSubtitle(CenterSketch s)
    {
        s.Box(320f, 382f, 320f, 38f, White, 9f);
        s.Box(310f, 368f, 78f, 25f, 0x4485F3, 6f);
        s.Words("小町", 349f, 386f, 16f, White);
        s.Words("这一把，交给我吧！", 492f, 408.5f, 20f, 0x17141F);
    }

    private static void AutoThanks(CenterSketch s)
    {
        float y = Row(1);
        float[] tail = { 164f, y + 2f, 164f, y + 16f, 148f, y + 14f };
        s.Shape(tail, 3f, Ink);
        s.Box(160f, y - 14f, 116f, 40f, White, 12f);
        s.Shape(tail, 0f, White);
        s.Rect(161f, y + 2.5f, 6f, 13f, 0f, White);
        s.Words("谢谢！", 218f, y + 14f, 21f, Pink);
    }

    private static void GameSpeed(CenterSketch s)
    {
        s.Box(800f, 372f, 76f, 34f, Yellow, 8f);
        s.Words("2x", 838f, 397f, 24f, OnYellow);
    }

    private static void ThinkingTime(CenterSketch s)
    {
        s.Ring(884f, 472f, 58f, 15f, 0f, 360f, Ink);
        s.Ring(884f, 472f, 58f, 8f, 0f, 247f, Yellow);
        s.Box(722f, 440f, 96f, 42f, Plate, 9f);
        s.Words("145 秒", 770f, 469f, 22f, Yellow);
    }

    private static void AutoSkip(CenterSketch s)
    {
        s.Line(U3[0], U3[1] - 34f, U3[0], U3[1] - 16f, 5f, Ink);
        s.Chip(U3[0] - 62f, U3[1] - 62f, 136f, "商店，已离开", Yellow, OnYellow, 17f);
        s.Line(D3[0], D3[1] - 34f, D3[0], D3[1] - 16f, 5f, Ink);
        s.Chip(U2[0] - 12f, U2[1] + 26f, 136f, "怪物，已放过", Yellow, OnYellow, 17f);
    }

    private static void FpsUnlock(CenterSketch s)
    {
        s.Box(54f, 34f, 92f, 32f, Plate, 7f);
        s.Words("144 帧", 100f, 57f, 19f, Yellow);
    }

    private static void FreeCamera(CenterSketch s)
    {
        for (int pass = 0; pass < 2; pass++)
        {
            float width = pass == 0 ? 12f : 6f;
            int color = pass == 0 ? Ink : Yellow;
            s.Lines(width, color, 300f, 190f, 300f, 156f, 334f, 156f);
            s.Lines(width, color, 646f, 156f, 680f, 156f, 680f, 190f);
            s.Lines(width, color, 680f, 306f, 680f, 340f, 646f, 340f);
            s.Lines(width, color, 334f, 340f, 300f, 340f, 300f, 306f);
        }
    }

    private static void ActionGuard(CenterSketch s) => s.Chip(716f, 376f, 172f, "已恢复，可以操作", 0x5BD67C, 0x0B2412, 17f);

    private static void ReplayPlayer(CenterSketch s)
    {
        s.Box(286f, 372f, 388f, 52f, Plate, 13f);
        s.Shape(new[] { 308f, 388f, 326f, 398f, 308f, 408f }, 2f, Yellow);
        s.Rect(346f, 394f, 220f, 8f, 4f, CenterInk.Lift);
        s.Rect(346f, 394f, 96f, 8f, 4f, Yellow);
        s.Box(434f, 386f, 15f, 24f, White, 4f);
        s.Words("第 7 轮", 620f, 405f, 20f, White);
    }

    private static void AutoScreenshot(CenterSketch s)
    {
        s.Lines(8f, White, 282f, 190f, 282f, 156f, 316f, 156f);
        s.Lines(8f, White, 644f, 156f, 678f, 156f, 678f, 190f);
        s.Lines(8f, White, 678f, 312f, 678f, 346f, 644f, 346f);
        s.Lines(8f, White, 316f, 346f, 282f, 346f, 282f, 312f);
        s.Chip(376f, 232f, 208f, "结算画面已保存", Yellow, OnYellow, 24f);
    }

    private static void LobbyBackground(CenterSketch s)
    {
        s.Rect(-10f, -10f, 980f, 490f, 0f, 0x7FC8F8);
        s.Circle(640f, 150f, 52f, Yellow);
        // The hills, in pieces without dents.
        Hills(s, 0x8E6FE0, 0f, 340f, 180f, 200f, 330f, 330f, 520f, 160f, 740f, 330f, 860f, 250f, 960f, 320f);
        Hills(s, 0x5A3FB8, 0f, 400f, 240f, 310f, 480f, 400f, 700f, 340f, 960f, 410f);
        s.Rect(-10f, 480f, 980f, 70f, 0f, Ink);
    }

    private static void Hills(CenterSketch s, int color, params float[] line)
    {
        for (int i = 2; i < line.Length; i += 2)
            s.Shape(new[] { line[i - 2] - .6f, line[i - 1], line[i] + .6f, line[i + 1], line[i] + .6f, 480f, line[i - 2] - .6f, 480f }, 0f, color);
    }

    private static void PopupSkip(CenterSketch s)
    {
        int[] paper = { 0x8D869F, 0xC2BDCF, White }, head = { 0x7C2A52, 0xB62C68, Pink };
        for (int i = 0; i < 3; i++)
        {
            float x = 300f + i * 40f, y = 116f + i * 30f;
            s.Box(x, y, 260f, 190f, paper[i], 12f, 4f);
            s.Rect(x + 2f, y + 2f, 256f, 42f, 10f, head[i]);
            s.Rect(x + 2f, y + 24f, 256f, 20f, 0f, head[i]);
        }
        for (int i = 0; i < 3; i++) s.Rect(406f, 244f + i * 30f, i == 2 ? 120f : 208f, 12f, 6f, 0xD9D4E6);
        s.Coin(640f, 176f, 28f, Yellow, 4f);
        s.Line(630f, 166f, 650f, 186f, 6f, OnYellow);
        s.Line(650f, 166f, 630f, 186f, 6f, OnYellow);
        s.Words("公告", 510f, 208f, 24f, White);
    }

    private static void LazyHelper(CenterSketch s)
    {
        s.Box(274f, 122f, 412f, 244f, Plate, 16f, 4f);
        string[] tasks = { "每日奖励", "通行证", "邮件", "星币商品" };
        for (int i = 0; i < 4; i++)
        {
            s.Box(300f, 146f + i * 53f, 32f, 32f, i < 3 ? Yellow : CenterInk.Cell, 7f);
            if (i < 3) s.Tick(307.5f, 162f + i * 53f, 5f, OnYellow);
        }
        for (int i = 0; i < 4; i++)
        {
            s.Words(tasks[i], 352f, 171f + i * 53f, 25f, i < 3 ? White : CenterSketch.Gone, Left);
            if (i < 3) s.Words("已领取", 662f, 170f + i * 53f, 21f, Yellow, Right);
        }
    }

    private static readonly int[] Friends = { 102, 121, 129 };
    private static readonly string[] Names = { "晴天", "小满", "阿巡" };

    private static void People(CenterSketch s)
    {
        s.Box(264f, 118f, 432f, 254f, Plate, 16f, 4f);
        for (int i = 0; i < 3; i++) s.Box(284f, 138f + i * 73f, 392f, 62f, CenterInk.Cell, 10f);
    }

    private static void Faces(CenterSketch s)
    {
        for (int i = 0; i < 3; i++)
        {
            s.Head(Friends[i], 296f, 146f + i * 73f, 46f);
            s.Words(Names[i], 358f, 178f + i * 73f, 25f, White, Left);
        }
    }

    private static void CreditGuard(CenterSketch s)
    {
        People(s);
        Faces(s);
        string[] credit = { "98", "86", "61" };
        for (int i = 0; i < 3; i++) s.Words("信誉 " + credit[i], 658f, 178f + i * 73f, 24f, i == 2 ? 0xFF8A1F : Yellow, Right);
    }

    private static void FriendWatch(CenterSketch s)
    {
        People(s);
        for (int i = 0; i < 2; i++) s.Box(562f, 148f + i * 73f, 98f, 42f, Yellow, 8f);
        Faces(s);
        for (int i = 0; i < 2; i++) s.Words("观战", 611f, 177.5f + i * 73f, 24f, OnYellow);
        s.Words("在大厅", 656f, 323.5f, 21f, CenterSketch.Gone, Right);
    }

    private static void RoomRecord(CenterSketch s)
    {
        s.Box(264f, 118f, 432f, 254f, Plate, 16f, 4f);
        string[] rooms = { "合作，噩梦", "对战，四人", "合作，普通" }, notes = { "密码 1234", "无密码", "不补人机" };
        for (int i = 0; i < 3; i++) s.Box(284f, 138f + i * 73f, 392f, 62f, i == 0 ? Yellow : CenterInk.Cell, 10f);
        for (int i = 0; i < 3; i++)
        {
            s.Words(rooms[i], 306f, 178f + i * 73f, 25f, i == 0 ? OnYellow : White, Left);
            s.Words(notes[i], 656f, 177f + i * 73f, 21f, i == 0 ? OnYellow : CenterInk.Soft, Right);
        }
    }

    private static void ColorNickname(CenterSketch s)
    {
        s.Box(250f, 190f, 460f, 110f, Plate, 18f, 4f);
        s.Head(127, 268f, 203f, 84f);
        const string Name = "我的名字";
        int[] colors = { 0xFF5B93, 0xFF9A5C, Yellow, 0xA78BFF };
        for (int i = 0; i < Name.Length; i++) s.Words(Name.Substring(i, 1), 406f + i * 70f, 268f, 62f, colors[i], Middle, true);
    }

    private static void SelectMap(CenterSketch s)
    {
        int[] heroes = { 101, 121, 115, 126 };
        for (int i = 0; i < 4; i++)
        {
            float x = 172f + i * 126f;
            s.Box(x, 116f, 114f, 262f, CenterInk.Cell, 12f, 4f);
            s.Rect(x + 12f, 340f, 90f, 24f, 8f, 0x6D648C);
        }
        for (int i = 0; i < 4; i++) s.Head(heroes[i], 182f + i * 126f, 204f, 94f);
        // It stands at the edge of the screen and goes on behind it.
        s.Box(704f, 140f, 140f, 222f, Plate, 16f, 4f);
        s.Box(700f, 118f, 92f, 42f, Yellow, 9f, 4f);
        s.Words("地图", 746f, 148.5f, 27f, OnYellow);
        const string Name = "落日森林", Level = "噩梦";
        for (int i = 0; i < Name.Length; i++) s.Words(Name.Substring(i, 1), 774f, 202f + i * 45f, 40f, White);
        for (int i = 0; i < Level.Length; i++) s.Words(Level.Substring(i, 1), 728f, 198f + i * 30f, 26f, Yellow);
    }

    // Three in a room. One of them has a version of its own, the others keep that of the game.
    private static void PortraitChoice(CenterSketch s)
    {
        int[] who = { 101, 103, 128 };
        for (int i = 0; i < 3; i++)
        {
            bool own = i == 1;
            float x = 246f + i * 162f, y = own ? 112f : 128f, h = own ? 268f : 236f;
            s.Box(x, y, 144f, h, own ? CenterSketch.Violet : CenterInk.Cell, 14f, own ? 6f : 4f, own ? Yellow : Ink);
            s.Head(who[i], x + 16f, y + (own ? 46f : 36f), 112f, own ? 1f : .5f);
            s.Chip(x + 14f, y + h - 54f, 116f, own ? "正常版" : "纯真天使", own ? Yellow : Plate, own ? OnYellow : CenterInk.Soft, 24f);
        }
    }

    private static void StaticPortraits(CenterSketch s)
    {
        s.Box(296f, 114f, 160f, 262f, CenterInk.Cell, 14f, 4f);
        s.Circle(376f, 200f, 40f, 0x6D648C);
        s.Oval(376f, 372f, 60f, 112f, 0x6D648C);
        s.Rect(298f, 366f, 156f, 8f, 0f, CenterInk.Cell);
        s.Line(474f, 245f, 502f, 245f, 10f, Yellow);
        s.Shape(new[] { 500f, 226f, 522f, 245f, 500f, 264f }, 2f, Yellow);
        s.Box(540f, 114f, 160f, 262f, Pink, 14f, 4f);
        s.Head(115, 556f, 180f, 128f);
    }
}
