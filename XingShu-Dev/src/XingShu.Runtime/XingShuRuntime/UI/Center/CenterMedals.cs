using System;
using System.Collections.Generic;
using XingShuRuntime.UI.Ball;
using XingShuRuntime.Utilities;

namespace XingShuRuntime.UI.Center;

/// <summary>A medal as a picture in the window. Two that are the same are one and the same picture.</summary>
internal sealed class CenterMedal
{
    // What is on it, in BallMedalArt, or null for an empty place.
    internal string Art;
    internal int Tier;
    // Only its shape is seen. A secret one has a question mark instead, and an empty place waits for a medal there is not yet.
    internal bool Locked, Secret, Empty;
    // The one beside the shelves that goes on jumping.
    internal bool Live;
    // The merge has just ended with it, so it stands still for a while first.
    internal bool Made;
    // Which one it is of all those on the shelves that rock, one after the other.
    internal int Order, Of;
    // It is new and falls into its place.
    internal bool Fresh;

    internal bool Same(CenterMedal other) =>
        other != null && Art == other.Art && Tier == other.Tier && Locked == other.Locked && Secret == other.Secret && Empty == other.Empty && Live == other.Live;
}

/// <summary>The medals of a batch on their way to become the large one. Places are the middles, in what it is shown in.</summary>
internal sealed class CenterMerge
{
    internal readonly List<CenterMedal> Medals = new List<CenterMedal>();
    internal readonly List<float> X = new List<float>(), Y = new List<float>();
    internal CenterMedal Large;
    // How large the pictures are.
    internal float Side, LargeSide;
    internal float ToX, ToY;
    // It plays once when this goes up, and then tells that it is over.
    internal int Turn;
    internal Action Done;
}

/// <summary>The medals for what the ball has shown: each batch on its shelves, and the large one that they make.</summary>
internal sealed partial class CenterWindow
{
    private const int MedalsAcross = 5;
    // How large the cells of the pictures are: on a shelf, of the large one there, and of the one that is looked at.
    private const float ShelfCell = 2f, ShelfLargeCell = 3f, StageCell = 5f;
    private const float MedalSide = ShelfCell * BallCoin.Cells;
    // From the top of a place on a shelf to the board.
    private const float MedalTop = 4f, Board = MedalTop + ShelfCell * BallCoin.Foot;
    private const string Unnamed = "？？？", NotFound = "还没发现的成就";

    private static readonly CenterPlate Shelf = new CenterPlate(0x6A5A9C, 3f, 0f, CenterPlate.All, CenterInk.Ink, 2f), ShelfToCome = new CenterPlate(CenterInk.Cell, 3f, 0f, CenterPlate.All, CenterInk.Ink, 2f);
    private static readonly CenterPlate MedalGround = new CenterPlate(0x1F1B2B, 0f), MedalMissing = new CenterPlate(CenterInk.Cell, 2f), MedalNews = new CenterPlate(CenterInk.Yellow, 5f, 0f, CenterPlate.All, CenterInk.Ink, 3f);
    private static readonly CenterPlate[] MedalParts = { MedalMissing, new CenterPlate(BallCoin.Color(1), 2f), new CenterPlate(BallCoin.Color(2), 2f), new CenterPlate(BallCoin.Color(3), 2f) };

    private static CenterMesh _medalChecks;

    private bool _medalling, _medalSeek;
    // The new ones are in their places, and do not fall again.
    private bool _medalsFell;
    // _medal is the large one that was just merged.
    private bool _medalMade;
    private BallMedal _medal;
    private BallBook _merging;
    private int _mergeTurn, _medalOrder;

    private bool Medalling => _medalling && _world.Medals != null;

    private void BeginMedals()
    {
        BallCase record = _world.Medals;
        if (record == null || _medalling) return;
        _medalling = _medalSeek = true;
        _medalsFell = _medalMade = false;
        // The best of the new ones, or else the last one there is.
        _medal = null;
        bool news = false;
        long newest = 0;
        BallBook whole = null;
        foreach (BallBook book in BallMedals.Books)
        foreach (BallMedal medal in WithLarge(book))
        {
            long got = record.Got(medal.Id);
            if (got == 0) continue;
            if (record.IsFresh(medal.Id))
            {
                if (!news || medal.Tier > _medal.Tier) _medal = medal;
                news = true;
                if (medal == book.Large) whole = book;
            }
            else if (!news && got > newest)
            {
                newest = got;
                _medal = medal;
            }
        }
        _medal ??= BallMedals.Books[0].Medals[0];
        if (whole != null) BeginMerge(whole);
        Stale = true;
    }

    private void LeaveMedals()
    {
        if (!_medalling) return;
        _medalling = false;
        _merging = null;
        _world.MedalsLookedAt();
        Stale = true;
    }

    private void BeginMerge(BallBook book)
    {
        _merging = book;
        _medal = book.Large;
        _mergeTurn++;
        Stale = true;
    }

    private void EndMerge()
    {
        if (_merging == null) return;
        _merging = null;
        _medalsFell = _medalMade = true;
        Stale = true;
    }

    private static IEnumerable<BallMedal> WithLarge(BallBook book)
    {
        foreach (BallMedal medal in book.Medals) yield return medal;
        yield return book.Large;
    }

    private string MedalsLine()
    {
        int all = 0, got = 0;
        foreach (BallBook book in BallMedals.Books)
        foreach (BallMedal medal in WithLarge(book))
        {
            all++;
            if (_world.Medals.Got(medal.Id) != 0) got++;
        }
        return all + " 枚里拿到 " + got + " 枚";
    }

    private bool AnyMedalNews()
    {
        foreach (BallBook book in BallMedals.Books)
        foreach (BallMedal medal in WithLarge(book))
            if (_world.Medals.IsFresh(medal.Id)) return true;
        return false;
    }

    // Answers where it ends.
    private float DrawEggTabs(CenterNode window, float x)
    {
        const float Tabs = 208f;
        Options(window, x, Border + 10f, Tabs, new[] { "彩蛋", "成就" }, _medalling ? 1 : 0, CenterPlate.PickedTab, CenterInk.White, tab =>
        {
            if (tab == 1) BeginMedals();
            else LeaveMedals();
        });
        if (!_medalling && AnyMedalNews()) window.Add(new CenterNode(CenterShape.Plate, x + Tabs - 27f, Border + 18f, 16f, 16f, "medal-news") { Plate = MedalNews });
        return x + Tabs;
    }

    private CenterMedal MedalPicture(BallMedal medal, bool locked, bool live = false) =>
        new CenterMedal { Art = medal.Art, Tier = medal.Tier, Locked = locked, Secret = locked && Unsaid(medal), Live = live };

    // Nothing is said of it, not even that it is a rare one.
    private bool Unsaid(BallMedal medal) => medal.Hidden && _world.Medals.Got(medal.Id) == 0;

    private void DrawMedals(CenterNode window, float x, float top, float side)
    {
        bool phone = _world.IsMobile;
        float low = PageHeight - Border, ground = Border + Header;
        window.Box(MedalGround, Border, ground, side - Border, low - ground - 16f);
        window.Add(new CenterNode(CenterShape.Mesh, Border, ground, side - Border, low - ground) { Mesh = _medalChecks ??= Checks(side - Border, low - ground) });

        float right = side + 28f, room = PickSide - 52f;
        var merge = new CenterMerge { Turn = _mergeTurn, Done = EndMerge, LargeSide = StageCell * BallCoin.LargeCells };
        // What is first here is also drawn first, and the large one does not wait.
        DrawMedal(window, right, ground + 20f, room, merge, phone);
        CenterNode list = window.Add(new CenterNode(CenterShape.Scroll, x, top, side - x - 22f, low - top, "medals"));
        DrawMedalList(list, merge, phone);
        if (_merging == null) return;

        float scrolled = Math.Min(list.ScrollTo ?? 0f, Math.Max(0f, list.Content - list.H));
        merge.Large = MedalPicture(_merging.Large, false, true);
        merge.ToX -= Border;
        merge.ToY -= ground;
        for (int i = 0; i < merge.X.Count; i++)
        {
            merge.X[i] += list.X - Border;
            merge.Y[i] += list.Y - ground - scrolled;
        }
        CenterNode over = window.Group(Border, ground, PageWidth - 2f * Border, low - ground, "merge");
        over.Clip = over.Quiet = true;
        over.Click(EndMerge, "跳过");
        over.Add(new CenterNode(CenterShape.Merge, 0f, 0f, over.W, over.H) { Merge = merge });
    }

    private static CenterMesh Checks(float w, float h)
    {
        const float One = 32f;
        var mesh = new CenterMesh();
        mesh.Add(into =>
        {
            for (int row = 0; row * One < h; row++)
            for (int column = row % 2; column * One < w; column += 2)
            {
                // The corner of the window is round.
                if (column == 0 && (row + 1) * One > h - 16f) continue;
                into.RoundRect(new PanelBox(column * One, row * One, Math.Min(One, w - column * One), Math.Min(One, h - row * One)), 0f, 0x262134);
            }
        });
        return mesh;
    }

    private void DrawMedalList(CenterNode list, CenterMerge merge, bool phone)
    {
        BallCase record = _world.Medals;
        int got = 0;
        foreach (BallBook book in BallMedals.Books)
        foreach (BallMedal medal in WithLarge(book))
            if (record.Got(medal.Id) != 0) got++;
        _medalOrder = 0;
        float y = 0f;
        foreach (BallBook book in BallMedals.Books) y = DrawBook(list, book, y, got, merge, phone);
        list.Content = DrawNextBook(list, y, phone);
        _medalSeek = false;
    }

    private float DrawBook(CenterNode list, BallBook book, float y, int allGot, CenterMerge merge, bool phone)
    {
        const float LargeWide = 232f;
        BallCase record = _world.Medals;
        bool merging = book == _merging;
        float start = y, step = phone ? 176f : 166f, shelves = list.W - 16f - LargeWide - 18f, wide = (float)Math.Floor((shelves - 8f) / MedalsAcross);
        int had = 0;
        foreach (BallMedal medal in book.Medals)
            if (record.Got(medal.Id) != 0) had++;
        float words = Wide(book.Name, 21f);
        string count = had + " / " + book.Medals.Length;
        list.Words(book.Name, 4f, y, words + 4f, 34f, 21f, CenterInk.White);
        float at = words + 20f;
        float counted = Wide(count, 17f);
        list.Words(count, at, y + 1f, counted + 4f, 34f, 17f, CenterInk.Soft);
        at += counted + 18f;
        foreach (BallMedal medal in book.Medals)
        {
            int part = Math.Max(0, Math.Min(medal.Tier, MedalParts.Length - 1));
            list.Box(record.Got(medal.Id) != 0 ? MedalParts[part] : MedalMissing, at, y + 13f, 18f, 10f);
            at += 22f;
        }
        y += 42f;
        int rows = Math.Max(2, (book.Medals.Length + MedalsAcross - 1) / MedalsAcross);
        for (int row = 0; row < rows; row++) list.Box(Shelf, 0f, y + row * step + Board, shelves, 9f);
        for (int i = 0; i < book.Medals.Length; i++)
        {
            BallMedal medal = book.Medals[i];
            bool mine = record.Got(medal.Id) != 0;
            CenterNode cell = MedalCell(list, medal, 4f + i % MedalsAcross * wide, y + i / MedalsAcross * step, wide, step - 6f, phone ? 20f : 17f, allGot, merging, phone);
            if (!merging || !mine) continue;
            merge.Medals.Add(MedalPicture(medal, false));
            merge.X.Add(cell.X + wide * .5f);
            merge.Y.Add(cell.Y + MedalTop + MedalSide * .5f);
        }
        merge.Side = MedalSide;
        bool waits = record.Got(book.Large.Id) == 0;
        // It stands as low as those on the last shelf.
        float low = y + (rows - 1) * step + Board, large = MedalTop + ShelfLargeCell * BallCoin.LargeFoot;
        list.Box(Shelf, shelves + 18f, low, LargeWide, 9f);
        CenterNode whole = MedalCell(list, book.Large, shelves + 18f, low - large, LargeWide, large + (waits ? 66f : 42f), phone ? 22f : 20f, allGot, merging, phone);
        if (waits)
            whole.Words(book.Large.Have(record) + " / " + book.Large.Need, 0f, large + 38f, LargeWide, 26f, phone ? 20f : 17f, CenterInk.Faint, CenterAlign.Middle);
        y += rows * step + 24f;
        if (merging) list.ScrollTo = start;
        else if (_medalSeek && (_medal == book.Large || Array.IndexOf(book.Medals, _medal) >= 0))
        {
            list.KeepFrom = start;
            list.KeepTo = y - 24f;
        }
        return y;
    }

    private CenterNode MedalCell(CenterNode list, BallMedal medal, float x, float y, float w, float h, float size, int allGot, bool merging, bool phone)
    {
        bool grand = medal.Tier == BallMedal.Grand;
        float side = grand ? ShelfLargeCell * BallCoin.LargeCells : MedalSide, foot = MedalTop + (grand ? ShelfLargeCell * BallCoin.LargeFoot : ShelfCell * BallCoin.Foot);
        bool mine = _world.Medals.Got(medal.Id) != 0, unsaid = Unsaid(medal), now = medal == _medal, news = mine && _world.Medals.IsFresh(medal.Id);
        CenterNode cell = list.Group(x, y, w, h, medal.Id);
        cell.Click(() =>
        {
            _medal = medal;
            _medalMade = false;
            Stale = true;
        }, unsaid ? NotFound : medal.Name);
        CenterMedal picture = MedalPicture(medal, !mine || merging);
        if (mine)
        {
            picture.Order = _medalOrder++;
            picture.Of = allGot;
            picture.Fresh = news && !merging && !_medalsFell;
        }
        cell.Add(new CenterNode(CenterShape.Medal, (float)Math.Floor((w - side) * .5f), MedalTop, side, side, "medal") { Medal = picture });
        cell.Words(unsaid ? Unnamed : Cut(medal.Name, size, w - 6f), 3f, foot + 10f, w - 6f, phone ? 28f : 24f, size, now ? CenterInk.White : mine ? CenterInk.Soft : CenterInk.Faint, CenterAlign.Middle);
        if (news && !merging) NewsMark(cell, w - 4f, 2f, phone);
        if (now) cell.Box(CenterPlate.PartRing, 0f, 0f, w, h);
        return cell;
    }

    // right: where it ends.
    private void NewsMark(CenterNode into, float right, float y, bool phone)
    {
        float size = phone ? 16f : 14f, high = phone ? 28f : 24f, wide = Wide("新获得", size) + 14f;
        into.Box(CenterPlate.Picked, right - wide, y, wide, high);
        into.Words("新获得", right - wide, y, wide, high - 1f, size, CenterInk.OnYellow, CenterAlign.Middle);
    }

    private float DrawNextBook(CenterNode list, float y, bool phone)
    {
        float shelves = list.W - 16f, wide = (float)Math.Floor((shelves - 8f) / 7f), size = phone ? 19f : 17f;
        list.Words("下一批", 4f, y, 200f, 34f, 21f, CenterInk.White);
        y += 42f;
        list.Box(ShelfToCome, 0f, y + Board, shelves, 9f);
        for (int i = 0; i < 7; i++)
            list.Add(new CenterNode(CenterShape.Medal, 4f + i * wide + (float)Math.Floor((wide - MedalSide) * .5f), y + MedalTop, MedalSide, MedalSide) { Medal = new CenterMedal { Empty = true, Tier = BallMedal.Common } });
        y += Board + 20f;
        const string Says = "敬请期待。以后出了新彩蛋，会在这里多出一批，已经拿到的不受影响。";
        float high = High(Says, size, shelves - 8f, true);
        list.Prose(Says, 4f, y, shelves - 8f, high, size, CenterInk.Soft);
        return y + high + 18f;
    }

    private void DrawMedal(CenterNode window, float x, float y, float w, CenterMerge merge, bool phone)
    {
        // A small one has just so much room above it as it needs to jump. A large one reaches a little over the frame.
        const float Seen = 392f, Above = 65f, LargeAbove = Seen - 6f - StageCell * BallCoin.LargeFoot;
        BallCase record = _world.Medals;
        BallMedal medal = _medal;
        long got = record.Got(medal.Id);
        bool mine = got != 0, unsaid = Unsaid(medal);
        float hint = phone ? 17f : HintSize, prose = phone ? 19f : 17f;
        window.Box(EggStageLarge, x, y, w, Seen);
        merge.ToX = x + w * .5f;
        merge.ToY = y + LargeAbove + merge.LargeSide * .5f;
        bool grand = medal.Tier == BallMedal.Grand;
        float side = StageCell * (grand ? BallCoin.LargeCells : BallCoin.Cells);
        window.Box(CenterPlate.Frame, x, y, w, Seen);
        // While they become one it is only seen there.
        if (_merging == null)
        {
            CenterMedal picture = MedalPicture(medal, !mine, true);
            picture.Made = _medalMade;
            window.Add(new CenterNode(CenterShape.Medal, x + (w - side) * .5f, y + (grand ? LargeAbove : Above), side, side, "medal-stage") { Medal = picture });
        }
        y += Seen + 14f;

        window.Words(unsaid ? NotFound : Cut(medal.Name, 26f, w), x, y, w, 34f, 26f, unsaid ? CenterInk.White : BallCoin.Color(medal.Tier));
        y += 38f;
        if (!unsaid)
        {
            float tier = Wide(medal.TierName, hint, true);
            window.Add(new CenterNode(CenterShape.Text, x, y, tier + 4f, 28f) { Text = medal.TierName, Size = hint, Color = CenterInk.Soft, Plain = true });
            if (mine && record.IsFresh(medal.Id)) NewsMark(window, x + tier + 16f + Wide("新获得", phone ? 16f : 14f) + 14f, y + (phone ? 0f : 2f), phone);
            y += 34f;
        }
        string how = unsaid ? "继续看彩蛋，也许会遇到" : medal.How;
        float high = High(how, prose, w, true);
        window.Prose(how, x, y, w, high, prose, CenterInk.White);
        y += high + 14f;
        if (unsaid) return;
        if (!mine)
        {
            if (medal.Need <= 1) return;
            int have = medal.Have(record);
            string share = have + " / " + medal.Need;
            float number = Math.Max(64f, Wide(share, 19f) + 4f), track = w - number - 12f;
            window.Box(CenterPlate.Groove, x, y + 10f, track, 14f);
            if (have > 0) window.Box(CenterPlate.Filled, x, y + 10f, Math.Max(14f, track * have / medal.Need), 14f);
            window.Words(share, x + w - number, y, number, 34f, 19f, CenterInk.White, CenterAlign.Right);
            return;
        }
        window.Add(new CenterNode(CenterShape.Text, x, y, w, 26f) { Text = "获得于 " + BallMoment.Words(got), Size = hint, Color = CenterInk.Soft, Plain = true });
        if (!grand) return;
        foreach (BallBook book in BallMedals.Books)
            if (book.Large == medal) ButtonAt(window, "再合成一次", x, y + 42f, w, phone ? 60f : 52f, true, () => BeginMerge(book), phone ? 22f : 20f);
    }
}
