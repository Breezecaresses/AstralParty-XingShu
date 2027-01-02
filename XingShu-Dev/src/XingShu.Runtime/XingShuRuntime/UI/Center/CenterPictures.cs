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
        // Of a fight, and drawn in the style that is chosen for them.
        internal bool Fight;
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
        ["chip-price"] = Match(560, 60, 340, ChipPrice),
        ["mutator-aid"] = Match(450, 98, 320, MutatorAid),
        ["knockback-preview"] = Fight(Knockback),
        ["player-combat-hud"] = Match(0, 200, 330, CombatHud),
        ["player-star-buffs"] = Match(0, 50, 260, StarBuffs),
        ["hero-tools"] = Moment(290, 130, 380, HeroTools, true),
        ["hero-tools/bonnie"] = Match(196, 296, 250, BonnieStages),
        ["hero-tools/emma"] = Moment(240, 132, 480, EmmaCardPeek, true),
        ["hero-tools/hiro"] = Fight(HiroCourse),
        ["auto-praise"] = Moment(10, 104, 400, AutoPraise, true),
        ["party-detector"] = Match(-34, 110, 290, PartyDetector),
        ["battle-profile"] = Moment(240, 110, 480, BattleProfile, true),
        ["battle-stats"] = Match(660, 20, 300, BattleStats),
        ["shop-tracker"] = Moment(0, 62, 330, ShopTracker),
        ["chip-tracker"] = Moment(0, 62, 330, ChipTracker),
        ["defense-hint"] = Fight(DefenseHint),
        ["combat-card-points"] = Fight(CardPoints),
        ["combat-detail-hud"] = Fight(CombatDetail),
        ["megath-damage"] = Moment(280, 150, 400, Megath, true),
        ["skill-choice-showcase"] = Moment(0, 134, 330, SkillChoice),
        ["voice-subtitle"] = Match(280, 330, 400, VoiceSubtitle),
        ["mission-panel"] = Moment(240, 110, 480, MissionPanel, true),
        ["auto-thanks"] = Match(0, 60, 300, AutoThanks),
        ["quick-phrases"] = Match(0, 60, 300, QuickPhrases),
        ["friend-chat"] = Moment(240, 110, 480, FriendChat, true),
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
        ["bring-to-front"] = Lobby(150, 60, 660, BringToFront),
        ["lazy-helper"] = Lobby(150, 60, 660, LazyHelper),
        ["credit-guard"] = Lobby(150, 60, 660, CreditGuard),
        ["friend-watch"] = Lobby(150, 60, 660, FriendWatch),
        ["room-record-helper"] = Lobby(150, 60, 660, RoomRecord),
        ["color-nickname"] = Lobby(150, 60, 660, ColorNickname),
        ["select-map-name"] = Lobby(150, 60, 660, SelectMap),
        ["portrait-choice"] = Lobby(150, 60, 660, PortraitChoice),
        ["card-art-choice"] = Lobby(150, 60, 660, CardArtChoicePicture),
        ["static-portraits"] = Lobby(150, 60, 660, StaticPortraits),
    };

    private static Picture Match(float x, float y, float w, Action<CenterSketch> draw) => new Picture { X = x, Y = y, W = w, Draw = draw };

    private static Picture Moment(float x, float y, float w, Action<CenterSketch> draw, bool dark = false) => new Picture { X = x, Y = y, W = w, Draw = draw, Moment = true, Dark = dark };

    private static Picture Lobby(float x, float y, float w, Action<CenterSketch> draw) => new Picture { X = x, Y = y, W = w, Draw = draw, Lobby = true };

    // Everything is closer together than it is, or nobody could read it. What can be seen is 480 by 210.
    private static Picture Fight(Action<CenterSketch> draw) => new Picture { X = 0f, Y = -30f, W = 480f, Draw = draw, Moment = true, Fight = true };

    /// <summary>The style in which a fight is shown, as its number among the options. Whoever knows the settings puts it here.</summary>
    internal static Func<int> FightStyle = () => 0;

    /// <summary>The same for the stages of Bonnie.</summary>
    internal static Func<int> BonnieStyle = () => 0;

    /// <summary>The same for the steps of the match while Hiro fights.</summary>
    internal static Func<int> HiroStyle = () => 0;

    internal static bool Has(string id) => Pictures.ContainsKey(id);

    /// <summary>It is there all the time during a match, right behind the window.</summary>
    internal static bool OnTheBoard(string id) => Pictures.TryGetValue(id, out Picture picture) && !picture.Lobby && !picture.Moment;

    // Apart from its style a picture does not change while the window is open, so it is drawn only once.
    private static readonly Dictionary<string, CenterNode> Drawn = new Dictionary<string, CenterNode>();

    internal static void Forget() => Drawn.Clear();

    internal static void Draw(CenterNode into, string id, bool on, float w, float h)
    {
        Picture picture = Pictures[id];
        string key = id + (on ? "+" : "-") + (picture.Fight ? FightStyle() + "/" : "") + (id == "hero-tools/bonnie" ? BonnieStyle() + "/" : id == "hero-tools/hiro" ? HiroStyle() + "/" : "") + (int)w;
        if (!Drawn.TryGetValue(key, out CenterNode art))
        {
            Drawn[key] = art = new CenterNode(CenterShape.Group, 0f, 0f, w, h, key) { Clip = true };
            float scale = w / picture.W;
            var sketch = new CenterSketch(art, picture.X, picture.Y + (picture.W * 9f / 16f - h / scale) * .5f, scale, w, h);
            art.Box(CenterPlate.Night, 0f, 0f, w, h);
            art.Add(new CenterNode(CenterShape.Dots, 0f, 0f, w, h) { Color = 0x2F2942 });
            if (picture.Dark && on) sketch.Light = .42f;
            if (picture.Lobby) TheLobby(sketch);
            else if (picture.Fight) TheFight(sketch);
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

    private static void TheFight(CenterSketch s)
    {
        s.Oval(240f, 138f, 268f, 50f, 0x342D49);
        s.Oval(240f, 138f, 196f, 34f, 0x3E3756);
        for (int side = -1; side <= 1; side += 2)
        {
            // The plate with the points, the health, and one of the two buttons of whoever is attacked.
            s.Box(240f + side * 122f - 56f, 77f, 112f, 17f, 0x5C5479, 8.5f);
            s.Coin(240f + side * 74f, 85.5f, 13f, 0x6D648C);
            s.Box(240f + side * 151f - 21f, 121f, 42f, 16f, 0x5C5479, 8f);
            s.Heart(240f + side * 151f - 17f, 122.5f, 13f, 0x9D96B4);
            s.Coin(240f + side * 34f, 196f, 21f, 0x5C5479, 4f);
        }
        Blade(s, 158f, 77.5f, 16f, 0x9D96B4);
        s.Shield(305.5f, 77f, 17f, 0x9D96B4);
        s.Head(1071, 112f, 94f, 38f);
        s.Head(116, 330f, 94f, 38f);
        s.Words("ATTACK", 106f, 90.5f, 13f, CenterInk.Soft, Middle, true);
        s.Words("DEFENSE", 374f, 90.5f, 13f, CenterInk.Soft, Middle, true);
        s.Words("防御", 206f, 201.5f, 15f, CenterInk.Soft, Middle, true);
        s.Words("闪避", 274f, 201.5f, 15f, CenterInk.Soft, Middle, true);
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

    private static void ChipPrice(CenterSketch s)
    {
        PriceTag(s, U3[0], U3[1] + 20f, "够买", 10, true);
    }

    private static void MutatorAid(CenterSketch s)
    {
        // A teammate on the way to the next tile.
        s.Head(102, U1[0] - 22f, U1[1] - 40f, 44f, 1f);
        float x = U2[0] + 20f, y = U2[1] + 40f;
        float[] paper = { x - 86f, y - 18f, x + 94f, y - 18f, x + 86f, y + 18f, x - 94f, y + 18f };
        s.Shape(paper, 3f, Ink);
        s.Shape(paper, 0f, Yellow);
        s.Words("路过队友 -1", x - 15f, y + 7f, 20f, OnYellow);
        s.Heart(x + 66f, y - 9f, 22f);
    }

    private static void PriceTag(CenterSketch s, float x, float y, string word, int price, bool enough)
    {
        s.Box(x - 62f, y, 124f, 32f, Plate, 8f);
        s.Box(x - 62f, y, 58f, 32f, enough ? Yellow : CenterInk.Lift, 8f);
        s.Words(word, x - 33f, y + 22f, 17f, enough ? OnYellow : White);
        s.Coin(x + 16f, y + 16f, 9f, Yellow, 2.5f);
        s.Words(price.ToString(), x + 41f, y + 23.5f, 21f, White);
    }

    private static void EventSpawn(CenterSketch s)
    {
        float x = U4[0], y = U4[1];
        s.Head(1048, x - 24f, y - 44f, 48f, .72f);
        s.Chip(x - 38f, y - 74f, 76f, "2 轮后", CenterSketch.Violet, CenterSketch.OnViolet, 15f);
        s.Box(650f, 20f, 184f, 28f, CenterSketch.Violet, 8f);
        s.Words("2 轮后出现 1 只怪", 742f, 39.5f, 15f, CenterSketch.OnViolet);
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
        // The list in the menu of a match.
        s.Box(40f, 122f, 340f, 190f, Plate, 18f, 4f);
        for (int i = 0; i < 3; i++)
        {
            float y = 132f + i * 58f;
            bool on = i != 1;
            s.Head(Heads[i], 58f, y + 3f, 46f);
            s.Box(122f, y + 6f, 84f, 40f, 0x5C5479, 11f, 3f);
            s.Words("主页", 164f, y + 33f, 19f, White);
            s.Box(222f, y + 6f, 136f, 40f, on ? Pink : 0x5C5479, 11f, 3f);
            s.Glyph("auto-praise", 234f, y + 14f, 24f, White);
            s.Words(on ? "会点赞" : "不点赞", 306f, y + 33f, 19f, White);
        }
    }

    private static void PartyDetector(CenterSketch s)
    {
        for (int i = 0; i < 4; i++)
        {
            float y = Row(i) - 12f;
            // The two in the middle are the ones to be seen.
            bool first = i == 1 || i == 2;
            s.Head(107, -23f, y - 4f, 28f);
            Figure(s, Pair, -9.5f, y + 48f, 2f, 0xA5A5A5, 0xC6C6CE, 1.6f, first ? 0x19B8AE : 0xEE5A9E);
        }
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

    // What is added to a fight, in the style that is chosen. Dark strips say what there is, slips of paper how likely something
    // is and what to do.
    private enum Part { Points, States, Odds, Advice }

    private const int Good = 0xB9EC5C, Mute = 0x5E5776, Defending = 0x12DDF2, Well = 0x1B1726;

    private static void CardPoints(CenterSketch s) => InFight(s, Part.Points);

    private static void CombatDetail(CenterSketch s) => InFight(s, Part.States);

    private static void Knockback(CenterSketch s) => InFight(s, Part.Odds);

    private static void DefenseHint(CenterSketch s) => InFight(s, Part.Advice);

    // The parts of the other three features are there as well, but not lit: one also chooses the style by this picture.
    private static void InFight(CenterSketch s, Part own)
    {
        int style = FightStyle();
        // First all shapes and then all words, so the shapes stay one mesh.
        for (int pass = 0; pass < 2; pass++)
        {
            if (style == 1) OnBoard(s, own, pass > 0);
            else if (style == 2) OnShelf(s, own, pass > 0);
            else Beside(s, own, pass > 0);
        }
    }

    private static void Lit(CenterSketch s, bool lit) => s.Light = lit ? 1f : .42f;

    private static void Beside(CenterSketch s, Part own, bool words)
    {
        Lit(s, own == Part.Points);
        Points(s, 178f, 62f, true, true, true, words);
        Points(s, 302f, 62f, false, true, true, words);
        Lit(s, own == Part.States);
        States(s, 62f, 129f, true, 24f, words);
        States(s, 418f, 129f, false, 24f, words);
        Lit(s, own == Part.Odds || own == Part.Advice);
        // Whoever is told what to do is not told the odds as well.
        if (own != Part.Advice)
        {
            Chance(s, 346f, 153f, 90f, "击飞", "50%", Yellow, words);
            return;
        }
        Paper(s, 22f, 192f, 68f, 23f, Mute, words, "掉 2~7 血");
        Chance(s, 90f, 192f, 90f, "存活", "83%", Good, words);
        Advised(s, 96f, 174f, words);
        Chance(s, 300f, 192f, 90f, "躲开", "33%", White, words);
        Paper(s, 390f, 192f, 62f, 23f, Mute, words, "失手会倒");
    }

    private static void OnBoard(CenterSketch s, Part own, bool words)
    {
        const float Mid = 28f, Gap = 50f;
        float left = Gap + Wide(true, false, true) + 7f, right = Gap + Wide(false, false, true) + 7f;
        Lit(s, own != Part.States);
        if (!words) Strip(s, 240f - left, Mid - 17f, left + right, 34f, 17f);
        Lit(s, own == Part.Points);
        Points(s, 240f - Gap, Mid, true, false, true, words);
        Points(s, 240f + Gap, Mid, false, false, true, words);
        Lit(s, own == Part.States);
        States(s, 115f, 62.5f, true, 24f, words);
        States(s, 365f, 62.5f, false, 24f, words);
        Lit(s, own == Part.Odds || own == Part.Advice);
        if (own != Part.Advice)
        {
            Chance(s, 195f, Mid, 90f, "击飞", "50%", Yellow, words);
            return;
        }
        Chance(s, 195f, Mid, 90f, "存活", "83%", Good, words);
        Paper(s, 122f, 62f, 74f, 20f, Good, words, "建议点防御");
        Paper(s, 196f, 62f, 162f, 20f, White, words, "掉 2~7 血；闪避躲开 33%");
    }

    private static void OnShelf(CenterSketch s, Part own, bool words)
    {
        const float Mid = 156f, Icon = 20f, Icons = 2f * Icon + 10f;
        // With both answers on it there is no room for the cards.
        bool cards = own != Part.Advice;
        float gap = cards ? 50f : 88f, left = gap + Wide(true, false, cards) + 7f, right = gap + Wide(false, false, cards) + 7f;
        Lit(s, true);
        if (!words) Strip(s, 240f - left - Icons, Mid - 16f, left + right + 2f * Icons, 32f, 9f);
        Lit(s, own == Part.Points);
        Points(s, 240f - gap, Mid, true, false, cards, words);
        Points(s, 240f + gap, Mid, false, false, cards, words);
        Lit(s, own == Part.States);
        States(s, 240f - left, Mid, true, Icon, words);
        States(s, 240f + right, Mid, false, Icon, words);
        Lit(s, own == Part.Odds || own == Part.Advice);
        if (own != Part.Advice)
        {
            Chance(s, 195f, Mid, 90f, "击飞", "50%", Yellow, words);
            return;
        }
        Chance(s, 157f, Mid, 80f, "存活", "83%", Good, words);
        Advised(s, 163f, Mid - 18f, words);
        Chance(s, 243f, Mid, 80f, "躲开", "33%", White, words);
    }

    // What the points of one side are made of, from its inner end at x outwards: the sum, the die, a card with what it adds, and
    // what he has himself. strip: with a strip of its own. Then the sum is only there once the die has been thrown.
    private static void Points(CenterSketch s, float x, float y, bool attacker, bool strip, bool cards, bool words)
    {
        float side = attacker ? -1f : 1f, at = 7f;
        if (!words)
        {
            float wide = Wide(attacker, strip, cards), left = attacker ? x - wide : x;
            if (strip) Strip(s, left, y - 11f, wide, 22f, 11f);
            else s.Rect(left, y - 11f, wide, 22f, 11f, Well);
        }
        if (attacker || !strip)
        {
            float middle = x + side * 13f, mid = strip ? y - 2f : y;
            if (words) s.Words(attacker ? (cards ? "15" : "10") : (cards ? "7" : "4"), middle, mid + 6f, 17f, White, Middle, attacker);
            else
            {
                s.Rect(middle - 16f, mid - 15f, 32f, 30f, 8.5f, Ink);
                s.Box(middle - 13f, mid - 12f, 26f, 24f, attacker ? CenterSketch.Red : Plate, 6f, 2f, attacker ? White : Defending);
            }
            at = 31f;
        }
        if (attacker)
        {
            float middle = x - at - 8f;
            if (!words)
            {
                s.Box(middle - 8f, y - 8f, 16f, 16f, White, 3.5f, 2f);
                for (int i = 0; i < 4; i++) s.Circle(middle + (i % 2 == 0 ? -3.7f : 3.7f), y + (i < 2 ? -3.7f : 3.7f), 1.7f, Ink);
            }
            at += 21f;
        }
        if (cards)
        {
            float card = x + side * (at + 13f) - 11.5f, top = y - 19f;
            if (words) s.Words(attacker ? "+5" : "+3", card + 18f, top + 6.5f, 12f, White);
            else
            {
                s.Card(card, top, 23f, 29f, attacker ? 0 : 1);
                s.Box(card + 7f, top - 4f, 22f, 14f, attacker ? CenterSketch.Red : 0x1E86F0, 4f, 2f);
            }
            at += 32f;
        }
        if (words) s.Words(attacker ? "6" : "4", x + side * (at + 6f), y + 6.5f, 19f, White);
        else if (attacker) Blade(s, x - at - 30f, y - 8f, 16f, CenterSketch.Red);
        else s.Shield(x + at + 14f, y - 7.5f, 15f);
    }

    private static float Wide(bool attacker, bool strip, bool cards) => (attacker || !strip ? 31f : 7f) + (attacker ? 21f : 0f) + (cards ? 32f : 0f) + 35f;

    // Two of them, from the inner end at x outwards.
    private static void States(CenterSketch s, float x, float y, bool attacker, float size, bool words)
    {
        float top = y - size * .5f, near = attacker ? x - size : x, far = attacker ? near - size - 5f : near + size + 5f, half = size * .5f;
        if (words)
        {
            s.Words("2", near + size - 1f, top + size + 1.5f, size * .54f, White, Middle, true);
            s.Words("3", near + size - 1f, top + size * .3f, size * .46f, Yellow, Middle, true);
            return;
        }
        s.Box(near, top, size, size, attacker ? 0xD9202C : 0x1E86F0, 4f, 2.4f);
        if (attacker)
        {
            for (int i = 0; i < 2; i++)
                s.Lines(size * .14f, i == 0 ? White : Yellow, near + size * .22f, top + size * (.5f + i * .28f), near + half, top + size * (.24f + i * .28f), near + size * .78f, top + size * (.5f + i * .28f));
            // A skill that is ready.
            s.Circle(far + half, y, half + 1.4f, Ink);
            s.Coin(far + half, y, half - 1.6f, Well, 3f, 0x6BE65A);
            s.Star(far + half, y, size * .32f, Yellow);
            return;
        }
        s.Shield(near + size * .16f, top + size * .16f, size * .68f, White);
        // He will hit back.
        s.Box(far, top, size, size, White, 4f, 2.4f);
        Blade(s, far + size * .12f, top + size * .12f, size * .76f, CenterSketch.Red);
    }

    private static void Chance(CenterSketch s, float x, float y, float w, string what, string percent, int paper, bool words)
    {
        float size = w * .15f;
        Paper(s, x, y, w, 23f, paper, words);
        if (!words) return;
        s.Words(what, x + w * .085f, y + size * .37f, size, Ink, Left);
        s.Words(percent, x + w * .925f, y + size * .48f, size * 1.36f, Ink, Right);
    }

    private static void Advised(CenterSketch s, float x, float y, bool words) => Paper(s, x, y, 34f, 15f, Yellow, words, "建议");

    // A slip that leans to the right. y: its middle.
    private static void Paper(CenterSketch s, float x, float y, float w, float h, int color, bool words, string text = null)
    {
        const float Size = 12f;
        if (words)
        {
            if (text != null) s.Words(text, x + w * .5f, y + Size * .37f, Size, color == Mute ? White : Ink);
            return;
        }
        float half = h * .5f, lean = h * .13f;
        float[] paper = { x + lean, y - half, x + w + lean, y - half, x + w - lean, y + half, x - lean, y + half };
        s.Shape(paper, 2.2f, Ink);
        s.Shape(paper, 0f, color);
    }

    private static void Strip(CenterSketch s, float x, float y, float w, float h, float round)
    {
        s.Rect(x - 2.8f, y - 2.8f, w + 5.6f, h + 5.6f, round + 2.8f, Ink);
        s.Rect(x - 1.4f, y - 1.4f, w + 2.8f, h + 2.8f, round + 1.4f, 0xE4DFEE);
        s.Rect(x, y, w, h, round, Plate);
    }

    // The sword of the sketch is made to lie behind a picture. Alone and this small nobody would take it for one.
    private static void Blade(CenterSketch s, float x, float y, float size, int color)
    {
        s.Line(x + size * .12f, y + size * .88f, x + size * .4f, y + size * .6f, size * .16f, color);
        s.Line(x + size * .16f, y + size * .46f, x + size * .54f, y + size * .84f, size * .15f, color);
        s.Shape(new[] { x + size * .34f, y + size * .5f, x + size * .8f, y + size * .04f, x + size * .96f, y + size * .04f, x + size * .96f, y + size * .2f, x + size * .5f, y + size * .66f }, 0f, color);
    }

    // The attack of the game, what is added to it, and the chips that do so.
    private static void Megath(CenterSketch s)
    {
        s.Box(318f, 218f, 78f, 74f, Ink, 12f);
        s.Words("7", 356f, 275f, 54f, White, Middle, true);
        s.Box(440f, 224f, 208f, 62f, Plate, 10f);
        s.Box(402f, 232f, 80f, 46f, Yellow, 9f);
        s.Words("+16", 442f, 268f, 32f, OnYellow);
        int[] inks = { CenterSketch.Red, CenterSketch.Blue, CenterSketch.Violet };
        string[] adds = { "+4", "+8", "+4" };
        for (int i = 0; i < 3; i++)
        {
            float x = 517f + i * 52f;
            s.Coin(x, 249f, 15f, inks[i], 3f);
            s.Words(adds[i], x + 4f, 278f, 18f, CenterSketch.Green, Middle, true);
        }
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

    // Nobody in particular: with ears, with a hat, with buns. f is the face, e an eye.
    private static readonly string[][] Anybody =
    {
        new[] { "##........##", "###......###", "############", "############", "##ffffffff##", "##feffffef##", "##feffffef##", ".#ffffffff#.", "..########..", "...######...", "..########..", "..########..", "...##..##..." },
        new[] { ".....###....", "....#####...", "...#######..", "...#######..", "############", "############", "##ffffffff##", "##feffffef##", "##feffffef##", ".#ffffffff#.", "..########..", "..########..", ".##########.", "...##..##..." },
        new[] { ".##......##.", "####....####", "####....####", ".##########.", "############", "##ffffffff##", "##feffffef##", "##feffffef##", ".#ffffffff#.", "...######...", "..########..", "..########..", "...##..##..." },
    };

    // Two mice: these came together. f is the one behind, d their feet.
    private static readonly string[] Pair =
    {
        ".ee...ee......", "effe.effe.....", "effeeeffe.....", ".eefffee...ee.",
        ".efefe##e.e##e", ".efffe##eee##e", ".edfffee###ee.", "..eeeee#e#e#e.",
        "......e#####e.", "......ed###de.", ".......eeeee.."
    };

    private static void Figure(CenterSketch s, string[] rows, float x, float foot, float cell, int color, int face, float line = 3f, int edge = Ink)
    {
        float left = x - 6f * cell, top = foot - rows.Length * cell;
        for (int pass = 0; pass < 2; pass++)
        {
            float rim = pass == 0 ? line : 0f;
            for (int row = 0; row < rows.Length; row++)
                for (int from = 0, to; from < rows[row].Length; from = to)
                {
                    char kind = rows[row][from];
                    for (to = from + 1; to < rows[row].Length && rows[row][to] == kind; to++) { }
                    if (kind != '.') s.Rect(left + from * cell - rim, top + row * cell - rim, (to - from) * cell + 2f * rim, cell + 2f * rim, 0f, pass == 0 ? edge : kind == 'e' ? Ink : kind == 'f' ? face : kind == 'd' ? 0x6E6C78 : color);
                }
        }
    }

    // Three of the cast, and the light on one of them: this one has something of its own.
    private static void HeroTools(CenterSketch s)
    {
        // Somebody of the game stands on the board. Here is only a road.
        s.Rect(280f, 120f, 400f, 240f, 0f, CenterInk.Deep);
        s.Line(270f, 292f, 690f, 292f, 70f, Ink);
        s.Line(270f, 292f, 690f, 292f, 62f, 0x3E3756);
        for (int i = 0; i < 3; i++)
        {
            bool lit = i == 1;
            float x = 380f + i * 100f, y = lit ? 298f : 288f, wide = lit ? 56f : 40f;
            s.Oval(x, y + 6f, wide, wide * .5f, Ink);
            s.Oval(x, y, wide, wide * .5f, Ink);
            s.Oval(x, y, wide - 3.5f, wide * .5f - 3.5f, lit ? Yellow : 0x5C5479);
            s.Oval(x, y, wide - 13f, wide * .5f - 8f, lit ? 0xFFE08A : 0x6D648C);
            Figure(s, Anybody[i], x, y + 5f, lit ? 8f : 5.6f, lit ? Pink : 0x8A829E, lit ? 0xFFE9D6 : 0xB9B1CB);
        }
        s.Star(545f, 190f, 24f, Ink);
        s.Star(545f, 190f, 19f, Yellow);
        s.Star(417f, 206f, 11f, Yellow);
    }

    // Two of four steps are done, the third is next.
    private static void BonnieStages(CenterSketch s)
    {
        const float x = 226f, y = 344f;
        int style = BonnieStyle();
        if (style == 2)
        {
            s.Turned(x + 97f, y + 28f, 202f, 66f, -1f, 2f, Ink);
            s.Turned(x + 95f, y + 26f, 196f, 60f, -1f, 1f, 0xEBF1F4);
            s.Box(x + 6f, y + 4f, 44f, 44f, Pink, 1f, 2.5f);
            s.Rect(x + 57f, y + 27f, 128f, 22f, 0f, 0xE52266);
        }
        else
        {
            s.Box(x + 60f, y + 27f, 128f, 24f, Ink, 7f, 2f, style == 1 ? 0xE52266 : Pink);
            if (style == 1)
            {
                int[] steps = { White, White, Pink, 0xCAD0D8, 0xCAD0D8 };
                for (int i = 0; i < 5; i++) s.Box(x + i * 11f, y + 44f - i * 7f, 12.5f, 8f + i * 7f, steps[i], 0f, 2f);
                s.Line(x + 26f, y + 30f, x + 26f, y + 2f, 2f, Ink);
                s.Shape(new[] { x + 26f, y + 1f, x + 42f, y + 7f, x + 26f, y + 13f }, 1.5f, Ink);
                s.Shape(new[] { x + 26f, y + 1f, x + 42f, y + 7f, x + 26f, y + 13f }, 0f, 0xE52266);
            }
            else
            {
                float[] petals = { 0f, -12f, 12f, 0f, 0f, 12f, -12f, 0f };
                for (int i = 0; i < 4; i++) s.Circle(x + 27f + petals[i * 2], y + 26f + petals[i * 2 + 1], 16f, Ink);
                for (int i = 0; i < 4; i++) s.Circle(x + 27f + petals[i * 2], y + 26f + petals[i * 2 + 1], 13.5f, i < 2 ? Pink : 0xEBF1F4);
                s.Star(x + 27f, y + 26f, 13f, Ink);
                s.Star(x + 27f, y + 26f, 10f, 0xFBE09C);
            }
        }
        if (style == 2) s.Head(127, x + 10f, y + 8f, 36f);
        s.Words("阶段 2", x + (style == 2 ? 58f : 62f), y + 21f, 21f, style == 2 ? Ink : White, Left, style != 2);
        s.Words("击倒后 → 阶段 3", x + (style == 2 ? 121f : 124f), y + (style == 2 ? 43f : 44f), 14f, White);
    }

    // Where the match stands while she fights, and where it goes when she falls.
    private static void HiroCourse(CenterSketch s)
    {
        if (HiroStyle() == 1) HiroBlade(s);
        else HiroCourt(s);
    }

    // The windows of the court, and the verdict she holds up with an arrow to the next one.
    private static void HiroCourt(CenterSketch s)
    {
        const float foot = 52f;
        int[] glass = { 0xFFE7DC, 0xFFC23D, 0x3B2F55, 0xFFC23D, 0xB3182F }, lead = { 0xF3C9BD, 0xFF8447, 0x56467A, 0xFF8447, 0xE0485A };
        float[] at = { 52f, 196f, 250f, 304f, 358f };
        for (int i = 0; i < at.Length; i++)
        {
            float x = at[i], mid = x + 22f;
            float[] arch = { x, foot, x, 24f, x + 3f, 16f, x + 11f, 8f, mid, 3f, x + 33f, 8f, x + 41f, 16f, x + 44f, 24f, x + 44f, foot };
            s.Shape(arch, 4.5f, White);
            s.Shape(arch, 2.8f, Ink);
            s.Shape(arch, 0f, glass[i]);
            s.Lines(1.6f, lead[i], x + 2f, 24f, mid, 42f, x + 42f, 24f);
            s.Line(mid, 5f, mid, 42f, 1.6f, lead[i]);
        }
        foreach (int layer in new[] { 0, 1, 2 })
        {
            int color = layer == 0 ? White : layer == 1 ? Ink : 0xD3213C;
            float grow = layer == 0 ? 4f : layer == 1 ? 2.5f : 0f;
            s.Shape(new[] { 122f, 17f, 166f, 17f, 166f, 41f, 122f, 41f }, grow, color);
            s.Shape(new[] { 165f, 7f, 188f, 29f, 165f, 51f }, grow, color);
        }
        s.Words("倒下", 155f, 34.5f, 16f, White, outlined: true);
        s.Rect(38f, foot, 378f, 11f, 2f, Ink);
        s.Rect(40f, foot + 2f, 374f, 7f, 1f, 0x7D3A34);
        s.Line(118f, 44f, 118f, 60f, 6f, Ink);
        s.Line(118f, 44f, 118f, 59f, 3.4f, 0xE9DCCD);
        s.Coin(118f, 29f, 16.5f, White, 2.8f);
        foreach (bool line in new[] { true, false })
        {
            s.Line(111f, 22f, 125f, 36f, line ? 8f : 4.6f, line ? Ink : 0xD3213C);
            s.Line(125f, 22f, 111f, 36f, line ? 8f : 4.6f, line ? Ink : 0xD3213C);
        }
        s.Head(307, at[0] + 5f, 18f, 34f);
        s.Head(1071, at[1] + 5f, 18f, 34f);
        s.Head(1001, at[3] + 5f, 18f, 34f);
        s.Words("8", at[2] + 22f, 42f, 19f, White);
        s.Words("终", at[4] + 22f, 42f, 20f, White, outlined: true);
    }

    // The blade of glass, shattered where somebody comes.
    private static void HiroBlade(CenterSketch s)
    {
        const float top = 10f, foot = 52f, mid = 31f;
        float[] blade = { 48f, top - 3f, 394f, top - 3f, 424f, mid, 394f, foot + 3f, 48f, foot + 3f, 37f, mid };
        s.Shape(blade, 4f, White);
        s.Shape(blade, 2f, Ink);
        s.Shape(new[] { 397f, top + 2f, 418f, mid - 1f, 397f, mid - 1f }, 0f, 0xE0507F);
        s.Shape(new[] { 397f, mid + 1f, 418f, mid + 1f, 397f, foot - 2f }, 0f, 0x8A2C86);
        float[] at = { 50f, 98f, 178f, 232f, 286f, 340f }, wide = { 44f, 76f, 50f, 50f, 50f, 50f };
        int[] glass = { 0xFFE7DC, 0xD3213C, 0xFFC4D2, 0x4A1A3A, 0xFFC4D2, 0xB3182F }, other = { 0xFDD5CB, 0xB3182F, White, 0x651C38, White, 0x8E1226 };
        for (int i = 0; i < at.Length; i++)
        {
            float x = at[i], right = x + wide[i], c = x + wide[i] * .5f;
            s.Rect(x, top, wide[i], foot - top, 0f, glass[i]);
            if (i == 2 || i == 4)
            {
                s.Shape(new[] { x, top, x + 14f, top, c, mid }, 0f, other[i]);
                s.Shape(new[] { right - 14f, top, right, top, c, mid }, 0f, other[i]);
                s.Shape(new[] { right, mid - 7f, right, mid + 8f, c, mid }, 0f, other[i]);
                s.Shape(new[] { c, mid, x + 22f, foot, x + 6f, foot }, 0f, other[i]);
                s.Shape(new[] { c, mid, right - 6f, foot, right - 22f, foot }, 0f, other[i]);
                s.Shape(new[] { c, mid, x, mid + 10f, x, mid - 5f }, 0f, other[i]);
                float[] up = { right - 12f, top - 7f, right - 3f, top + 1f, right - 15f, top + 3f }, down = { x + 8f, foot - 2f, x + 19f, foot, x + 11f, foot + 8f };
                foreach (float[] splinter in new[] { up, down })
                {
                    s.Shape(splinter, 1.8f, Ink);
                    s.Shape(splinter, 0f, 0xF25054);
                }
            }
            else s.Shape(new[] { x + wide[i] * .58f, top, right, top, right, foot, x + wide[i] * .42f, foot }, 0f, other[i]);
        }
        s.Words("倒下", at[1] + 31f, 37f, 17f, White, outlined: true);
        s.Shape(new[] { at[1] + 57f, mid - 7f, at[1] + 68f, mid, at[1] + 57f, mid + 7f }, 2f, Ink);
        s.Shape(new[] { at[1] + 57f, mid - 7f, at[1] + 68f, mid, at[1] + 57f, mid + 7f }, 0f, White);
        s.Head(307, at[0] + 5f, 15f, 34f);
        s.Head(1071, at[2] + 8f, 15f, 34f);
        s.Head(1001, at[4] + 8f, 15f, 34f);
        s.Words("8", at[3] + 25f, 38f, 19f, White);
        s.Words("终", at[5] + 25f, 38f, 20f, White, outlined: true);
    }

    // Three skill cards with the confirm button below, and the eye button at the lower right to fold them away.
    private static void EmmaCardPeek(CenterSketch s)
    {
        for (int i = 0; i < 3; i++)
        {
            float cx = 312f + i * 116f;
            bool picked = i == 2;
            s.Box(cx, 170f, 100f, 134f, 0x352E4A, 8f, 3f, picked ? Pink : Ink);
            s.Rect(cx + 8f, 178f, 84f, 70f, 4f, picked ? 0x5B4A73 : 0x4A4163);
            s.Rect(cx + 12f, 256f, 76f, 12f, 4f, 0x6A6087);
            s.Rect(cx + 12f, 276f, 58f, 8f, 3f, 0x544C6D);
        }
        s.Box(434f, 316f, 92f, 28f, Pink, 14f, 2.5f);
        s.Words("确认", 480f, 336f, 14f, White);
        // The eye button added at the lower right.
        const float ex = 668f, ey = 320f;
        s.Coin(ex, ey, 26f, Yellow, 3.5f, Ink);
        s.Oval(ex, ey, 16f, 10f, Ink);
        s.Oval(ex, ey, 12.5f, 7f, White);
        s.Circle(ex, ey, 5f, Ink);
        s.Circle(ex + 1.5f, ey - 1.5f, 1.8f, White);
        s.Words("隐藏", ex, ey + 38f, 12f, White, Middle, true);
    }

    // One square for every time: yellow what was there before, pink what this match has added.
    private static void MissionPanel(CenterSketch s)
    {
        s.Box(266f, 148f, 428f, 194f, Plate, 16f, 4f);
        int[] most = { 6, 3, 4 }, before = { 3, 1, 1 }, now = { 4, 2, 1 };
        for (int row = 0; row < 3; row++)
        {
            bool faint = row == 2;
            float y = 158f + row * 60f, wide = (244f - (most[row] - 1) * 6f) / most[row];
            s.Rect(278f, y, 404f, 54f, 10f, faint ? 0x363049 : CenterInk.Cell);
            s.Box(289f, y + 8f, 38f, 38f, faint ? CenterInk.Cell : 0x6D648C, 8f);
            for (int i = 0; i < most[row]; i++)
            {
                float x = 342f + i * (wide + 6f);
                bool done = i < now[row];
                s.Box(x, y + 14f, wide, 26f, faint ? done ? CenterInk.Idle : Plate : i < before[row] ? Yellow : done ? Pink : Plate, 5f);
                if (i == most[row] - 1) s.Star(x + wide * .5f, y + 27f, 10f, faint ? CenterInk.Idle : White);
            }
        }
        for (int row = 0; row < 3; row++)
        {
            float y = 158f + row * 60f;
            s.Head(row == 1 ? 1071 : 1001, 291f, y + 10f, 34f, row == 2 ? .4f : 1f);
            s.Words(row == 2 ? "要选极限" : now[row] + "/" + most[row], 672f, y + 35f, row == 2 ? 18f : 24f, row == 2 ? CenterInk.Faint : White, Right);
        }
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

    private static void QuickPhrases(CenterSketch s)
    {
        float y = Row(1);
        float[] tail = { 164f, y + 2f, 164f, y + 16f, 148f, y + 14f };
        s.Shape(tail, 3f, Ink);
        s.Box(160f, y - 14f, 132f, 40f, White, 12f);
        s.Shape(tail, 0f, White);
        s.Rect(161f, y + 2.5f, 6f, 13f, 0f, White);
        s.Words("集火它！", 226f, y + 14f, 21f, Pink);
    }

    private static void FriendChat(CenterSketch s)
    {
        s.Box(266f, 136f, 428f, 200f, Plate, 16f, 4f);
        for (int i = 0; i < 3; i++)
        {
            float y = 148f + i * 60f;
            s.Box(278f, y, 124f, 54f, i == 0 ? 0x2F6BFF : CenterInk.Cell, 10f, i == 0 ? 3f : 0f, White);
            s.Head(Heads[i], 285f, y + 7f, 40f);
            s.Rect(334f, y + 14f, 54f, 9f, 3f, i == 0 ? White : CenterInk.Idle);
            s.Rect(334f, y + 31f, 38f, 8f, 3f, i == 0 ? 0xB9CCFF : 0x6D648C);
        }
        s.Head(Heads[0], 416f, 150f, 38f);
        s.Box(464f, 150f, 130f, 38f, White, 10f);
        s.Words("来一局吗？", 529f, 176f, 19f, Ink);
        s.Box(560f, 206f, 122f, 38f, Yellow, 10f);
        s.Words("打完就来", 621f, 232f, 19f, OnYellow);
        s.Box(414f, 282f, 196f, 40f, White, 10f);
        s.Words("这把快赢", 424f, 309f, 19f, Ink, Left);
        s.Rect(506f, 290f, 3f, 24f, 0f, Pink);
        s.Box(620f, 282f, 62f, 40f, Pink, 10f);
        s.Words("发送", 651f, 309f, 19f, White);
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
        s.Chip(U3[0] - 84f, U3[1] - 62f, 168f, "买不起，已离开", Yellow, OnYellow, 17f);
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

    private static void BringToFront(CenterSketch s)
    {
        // Another program, pale and with its text running on behind the game.
        s.Box(428f, 104f, 300f, 206f, 0xC2BDCF, 12f, 4f);
        s.Rect(430f, 106f, 296f, 32f, 10f, 0x8D869F);
        s.Rect(430f, 122f, 296f, 16f, 0f, 0x8D869F);
        for (int i = 0; i < 4; i++) s.Rect(604f, 158f + i * 30f, i % 2 == 0 ? 104f : 76f, 12f, 6f, White);
        // The game in front of it, and why it came.
        s.Box(232f, 168f, 352f, 214f, Plate, 14f, 5f, Yellow);
        s.Rect(236f, 172f, 344f, 34f, 11f, CenterInk.Cell);
        s.Words("吉星派对", 252f, 197f, 21f, White, Left);
        s.Box(262f, 232f, 292f, 60f, Yellow, 12f, 4f);
        s.Words("轮到你行动", 408f, 272f, 30f, OnYellow);
        for (int i = 0; i < 4; i++)
        {
            s.Box(262f + i * 76f, 316f, 64f, 42f, CenterInk.Cell, 8f, 3f);
            s.Tick(284f + i * 76f, 337f, 5f, Yellow);
        }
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
        for (int i = 0; i < 2; i++) s.Box(562f, 148f + i * 73f, 98f, 42f, 0xFF1C93, 8f);
        Faces(s);
        for (int i = 0; i < 2; i++) s.Words("观战", 611f, 177.5f + i * 73f, 24f, White);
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

    private static void CardArtChoicePicture(CenterSketch s)
    {
        string[] tags = { "原版", "自定义", "默认" };
        for (int i = 0; i < 3; i++)
        {
            bool own = i == 1;
            float x = 246f + i * 162f, y = own ? 112f : 128f, h = own ? 268f : 236f;
            s.Box(x, y, 144f, h, own ? CenterSketch.Violet : CenterInk.Cell, 14f, own ? 6f : 4f, own ? Yellow : Ink);
            s.Box(x + 16f, y + 22f, 112f, 112f, own ? Pink : 0x4E4668, 10f, 3f, own ? Yellow : Ink);
            if (own)
            {
                s.Shape(new[] { x + 72f, y + 40f, x + 82f, y + 66f, x + 108f, y + 78f, x + 82f, y + 90f, x + 72f, y + 116f, x + 62f, y + 90f, x + 36f, y + 78f, x + 62f, y + 66f }, 2f, Yellow);
            }
            else
            {
                s.Circle(x + 72f, y + 78f, 24f, 0x7A719C);
            }
            s.Chip(x + 14f, y + h - 54f, 116f, tags[i], own ? Yellow : Plate, own ? OnYellow : CenterInk.Soft, 24f);
        }
    }
}
