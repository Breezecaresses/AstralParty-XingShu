using System;

namespace XingShuRuntime.Utilities;

// Where the parts of the in-match player column go, in the units of the native
// card: 290 x 118 with the origin in its upper left corner, one card every 141
// units. The parts belong to different modules, any of which can be off, so this
// is the one place that keeps them out of each other's way.
//
//   edge    ribbon with the team, at the left edge of the screen
//   line 1  name, buffs; more buffs on a line above them
//   card    native portrait with the offline mark, coins, like button, hand card
//   line 3  strip with cooldown, attack, defense and move; tags of plugins
//   line 4  key chips, between the strip and the name of the next player
//
// The open hand has everything right of the hand card for itself, from line 1 down
// to line 4. Chips and the upper line of the buffs below them share one line and
// come from its two ends.
//
// Independent of Unity, so tests can check the numbers.
internal struct PanelBox
{
    internal float X, Y, W, H;

    internal PanelBox(float x, float y, float w, float h)
    {
        X = x;
        Y = y;
        W = w;
        H = h;
    }

    internal float Right => X + W;
    internal float Bottom => Y + H;
    internal float MiddleX => X + W * .5f;
    internal float MiddleY => Y + H * .5f;

    // Side by side does not count.
    internal bool Meets(PanelBox other) => X < other.Right && Right > other.X && Y < other.Bottom && Bottom > other.Y;

    internal PanelBox Grow(float by) => new PanelBox(X - by, Y - by, W + 2f * by, H + 2f * by);

    // All four edges between two pixels of the screen.
    internal PanelBox Snap(float pixel)
    {
        float x = PanelGrid.Snap(X, pixel), y = PanelGrid.Snap(Y, pixel);
        return new PanelBox(x, y, PanelGrid.Snap(Right, pixel) - x, PanelGrid.Snap(Bottom, pixel) - y);
    }
}

internal static class PanelGrid
{
    internal const float CardWidth = 290f, CardHeight = 118f, Pitch = 141f;

    internal static float Snap(float value, float pixel) =>
        pixel > 0f ? (float)Math.Round(value / pixel) * pixel : value;

    // At least one pixel, and the same number of pixels everywhere.
    internal static float Thick(float value, float pixel) =>
        pixel > 0f ? Math.Max(1f, (float)Math.Round(value / pixel)) * pixel : value;

    internal static float Clamp(float value, float least, float most) =>
        float.IsNaN(value) ? least : Math.Max(least, Math.Min(most, value));

    internal static int Font(float size) => Math.Max(1, (int)Math.Round(size));
}

// The ribbon at the left edge of the screen, with the team of a player in letters from
// top to bottom. It is in the same place in every row, so one look down the edge shows
// who belongs together.
internal static class PanelRibbon
{
    // Out: how far it goes on beyond the edge, which makes it look fastened there.
    internal const float Width = 25f, Out = 12f, MiddleY = 74f, Corner = 8f, Rim = 2.6f, Pad = 7.5f, Step = 18f;
    internal const float DotStep = 5.4f, DotRadius = 2f;
    internal const int FontSize = 16, MostLetters = 6;
    // The game counts evidence right above, down to NumberBottom. A ribbon starts below that,
    // unless it is so long that it would reach the next row.
    internal const float NumberBottom = 35f, Highest = NumberBottom + Rim + 2.4f, Lowest = PanelGrid.Pitch - Rim - 4f;

    // edge: the left edge of the game, seen from the card. The letters stay inside it.
    // screen: that of the screen, which is further out on a phone with a notch.
    internal static PanelBox Around(int letters, float edge, float screen)
    {
        float height = Math.Max(1, letters) * Step + 2f * Pad;
        float y = Math.Max(MiddleY - height * .5f, Math.Min(Highest, Lowest - height));
        return new PanelBox(screen - Out, y, edge - screen + Out + Width, height);
    }

    // The middle of a letter.
    internal static float LetterX(float edge) => edge + Width * .5f - .5f;
    internal static float LetterY(PanelBox ribbon, int index) => ribbon.Y + Pad + (index + .5f) * Step;
}

// The tape across the portrait of a player who is offline. It lies on the hair, so that
// the face can still be seen, and turns with the head it is a part of.
internal static class PanelOffline
{
    internal const float MiddleX = 73f, MiddleY = 21f, Turn = -8f, Height = 23f, Pad = 9f, Rim = 2.6f, Tear = 3.6f;
    internal const int FontSize = 18, Teeth = 3;
    // How bright the gray portrait is.
    internal const float Light = .72f;

    // Around its own middle.
    internal static PanelBox Tape(float textWidth) =>
        new PanelBox(-textWidth * .5f - Pad, -Height * .5f, textWidth + 2f * Pad, Height);
}

// The tags of plugins, one after another behind the strip.
internal static class PanelTags
{
    internal const float MiddleY = 121.5f, Height = 17f, Pad = 6f, Gap = 8f, Rim = 2.6f, Baseline = 13.2f;
    internal const float AfterStrip = 11f, WithoutStrip = 119f;
    // How far to the right they may go: up to an open hand.
    internal const float BesideHand = 394f, Most = 600f;
    // Two letters and the dots. A tag that has to be shorter than this says nothing.
    internal const float LeastText = 39f;
    internal const int FontSize = 13;

    internal static float Y => MiddleY - Height * .5f;
    internal static float Top => Y - Rim;
    internal static float Bottom => Y + Height + Rim;

    internal static float Start(float stripRight) => stripRight > 0f ? stripRight + AfterStrip : WithoutStrip;

    internal static PanelBox Pill(float x, float textWidth) => new PanelBox(x, Y, textWidth + 2f * Pad, Height);

    // Shortens the longest ones until all of them fit. If they get too short to be read,
    // the last ones have to go. widths: of their texts, and then what each may take.
    // Returns how many of them are left.
    internal static int Share(float[] widths, int count, float room)
    {
        for (; count > 0; count--)
        {
            float free = room + Gap - count * (2f * Pad + Gap), most = Fill(widths, count, free);
            if (most < LeastText && count > 1) continue;
            for (int i = 0; i < count; i++) widths[i] = Math.Max(0f, Math.Min(widths[i], most));
            break;
        }
        return count;
    }

    // As long as the longest one may be. What the short ones do not need goes to the rest.
    private static float Fill(float[] widths, int count, float free)
    {
        float most = free / count;
        for (int pass = 0; pass < count; pass++)
        {
            float rest = free;
            int longer = 0;
            for (int i = 0; i < count; i++)
            {
                if (widths[i] > most) longer++;
                else rest -= widths[i];
            }
            if (longer == 0) return float.MaxValue;
            most = rest / longer;
        }
        return most;
    }
}

// Line 1.
internal static class PanelName
{
    internal const float X = 115f, Baseline = 53.2f, Stroke = 2.6f;
    // Seven Chinese characters, which is the longest the game shows. As many letters as
    // it allows are wider than that in this font.
    internal const float Most = 170f;
    internal const int FontSize = 24, LeastSize = 13;
    // Half the height of a letter, as a share of its size.
    private const float Half = .35f;

    // width: at the full size.
    internal static int Fit(float width) =>
        width <= Most ? FontSize : Math.Max(LeastSize, (int)(FontSize * Most / width));

    // Its baseline: the middle of a smaller name stays level with the buffs.
    internal static float Line(int size) => Baseline - (FontSize - size) * Half;
}

// The round chips below the strip, all in one line. They touch the strip, so that nobody
// takes them for those of the next player, whose name is right below them.
internal static class PanelChips
{
    internal const float Picture = 36f, Radius = 16.2f, Icon = 32.4f, Step = 30.2f, X = 118f;
    // How far their upper edge is below the plate of the strip or the tags, and where it is
    // without any of them.
    internal const float AfterStrip = .6f, WithoutStrip = 110f;
    // The asymmetric mode writes the side of a player above the name, on the same line.
    internal const float XBesideSide = 206f;
    // How far to the right they may go: up to the open hands, or as far as those would go.
    internal const float BesideHand = 394f, Room = 731f;
    // Any closer together they are hard to tell apart.
    internal const float LeastStep = 20f;

    // above: the lower edge of the strip and the tags, 0 if there is neither.
    internal static float Middle(float scale, float above) =>
        (above > 0f ? above + AfterStrip : WithoutStrip) + Radius * scale;

    internal static float Start(bool besideSide) => besideSide ? XBesideSide : X;

    // room: how far to the right they may reach on the card.
    internal static void Place(int count, float start, float scale, float room, out float first, out float step)
    {
        step = Step * scale;
        // Rather push them together than leave one out.
        if (count > 1) step = Math.Max(6f * scale, Math.Min(step, (room - start - 2f * Radius * scale) / (count - 1)));
        first = start + Radius * scale;
    }

    // Where they end when they are as close together as they should ever be.
    internal static float Needs(int count, float start, float scale) =>
        count > 0 ? start + (2f * Radius + (count - 1) * LeastStep) * scale : 0f;

    // Whether they are on one line with the upper buffs of the next player. middle: of the
    // chips on their own card. buffsY: how far somebody has moved the buffs.
    internal static bool Meet(float middle, float scale, float buffsScale, float buffsY)
    {
        float at = middle - PanelGrid.Pitch, bottom = PanelBuffs.Bottom + buffsY - PanelBuffs.Step * buffsScale;
        return at - Radius * scale < bottom && at + Radius * scale > bottom - PanelBuffs.Tile * buffsScale;
    }
}

// The like button, between the coins and the hand card.
internal static class PanelMedal
{
    // Radius: the ink around the native icon, which has no dark outline of its own.
    internal const float X = 309f, Y = 82f, Picture = 40f, Radius = 19f, NativeIcon = 33.2f;
    // For a finger both the picture and the space around it are larger.
    internal const float PhoneScale = 1.2f, Touch = 42f, PhoneTouch = 64f;

    internal static float Size(float scale, bool phone) => phone ? scale * PhoneScale : scale;

    internal static PanelBox Around(float size) => new PanelBox(X - size * .5f, Y - size * .5f, size, size);

    internal static PanelBox Reach(float scale, bool phone) =>
        Around(Math.Max(Touch * Size(scale, phone), phone ? PhoneTouch : 0f));
}

// The in-battle personal profile button on each human player's card: tucked at the lower-left
// edge of the native portrait, clear of the HP digits, name, coins, strip, like medal and hand card.
internal static class PanelProfile
{
    internal const float X = 88f, Y = 104f, Picture = 30f, Radius = 14.5f, Rim = 2.4f;
    internal const float PhoneScale = 1.2f, Touch = 36f, PhoneTouch = 52f;

    internal static float Size(float scale, bool phone) => phone ? scale * PhoneScale : scale;

    internal static PanelBox Around(float size) => new PanelBox(X - size * .5f, Y - size * .5f, size, size);

    internal static PanelBox Reach(float scale, bool phone) =>
        Around(Math.Max(Touch * Size(scale, phone), phone ? PhoneTouch : 0f));
}

// The square buffs, right of the longest name in every row and level with it. If there
// are more of them, their line grows to the left, up to the end of the name. The rest
// goes on the line above, where the chips of the player above are: from the right end,
// as far as those leave it free.
internal struct PanelBuffs
{
    internal const float Tile = 23f, Step = 26f, Corner = 5.5f, Rim = 2.2f, X = 292f, Bottom = 53.5f;
    // How many there are between the longest name and the hand, or without any hands.
    internal const int BesideHand = 4, Alone = 12;
    internal const float AfterName = 8f, AfterChips = 6f;
    internal const float CountRise = 4.5f, CountOut = 2f, CountSize = 15f, CountRim = 2f;
    // The rounds it still lasts, in the corner above the count.
    internal const float RoundsDrop = 4.6f, RoundsSize = 12f;

    // On the line of the name, and above it.
    internal int Lower, Upper;
    internal float Size, Pitch, Left, Right, Top;

    internal int Tiles => Lower + Upper;

    // The left edge of the ones above the name.
    internal float UpperLeft => Right - (Upper - 1) * Pitch - Size;

    // What all of them take up.
    internal PanelBox Bounds
    {
        get
        {
            float left = Upper > 0 ? Math.Min(Left, UpperLeft) : Left, top = Upper > 0 ? Top - Pitch : Top;
            float right = Upper > 0 ? Right : Left + Lower * Pitch - (Pitch - Size);
            return new PanelBox(left, top, right - left, Top + Size - top);
        }
    }

    internal bool Same(PanelBuffs other) => Lower == other.Lower && Upper == other.Upper && Size == other.Size
        && Pitch == other.Pitch && Left == other.Left && Right == other.Right && Top == other.Top;

    // nameEnd: 0 if nobody knows. chipsEnd: how far the chips above need the upper line, or 0.
    // room: how far to the right they may reach at most.
    internal static PanelBuffs Place(int count, bool besideHand, float nameEnd, float chipsEnd, float room, float scale, float pixel)
    {
        var at = new PanelBuffs { Size = PanelGrid.Snap(Tile * scale, pixel), Pitch = PanelGrid.Snap(Step * scale, pixel) };
        float x = PanelGrid.Snap(X, pixel), gap = at.Pitch - at.Size;
        int columns = Math.Max(1, Math.Min(besideHand ? BesideHand : Alone, Fit(room - x, at.Pitch, gap)));
        at.Right = x + columns * at.Pitch - gap;
        int lower = nameEnd > 0f ? Math.Max(columns, Fit(at.Right - nameEnd - AfterName, at.Pitch, gap)) : columns;
        int upper = chipsEnd > 0f ? Math.Min(columns, Fit(at.Right - chipsEnd - AfterChips, at.Pitch, gap)) : columns;
        at.Lower = Math.Min(count, lower);
        at.Left = Math.Min(x, at.Right + gap - at.Lower * at.Pitch);
        at.Upper = Math.Min(count - at.Lower, upper);
        at.Top = PanelGrid.Snap(Bottom, pixel) - at.Size;
        return at;
    }

    // How many of them fit side by side.
    private static int Fit(float width, float pitch, float gap) => Math.Max(0, (int)Math.Floor(Math.Min(9999f, width + gap) / pitch + .001f));

    internal PanelBox At(int index) => index < Lower
        ? new PanelBox(Left + index * Pitch, Top, Size, Size)
        : new PanelBox(UpperLeft + (index - Lower) * Pitch, Top - Pitch, Size, Size);
}

// The card back with the number of cards on it.
internal static class PanelHand
{
    internal const float MiddleX = 362f, MiddleY = 82f, Width = 34f, Height = 44f, Corner = 5f;
    internal const float Rim = 1.5f, LitRim = 2f, LitLine = 1f, NumberSize = 27f, NumberRim = 3f;
    internal const float ArrowX = 25.5f, ArrowHalfWidth = 2.6f, ArrowHalfHeight = 4.4f, ArrowRim = 1.5f;
    // Any larger, and its frame lies on the buffs above it. What takes the finger is larger
    // than the picture anyway.
    internal const float PhoneScale = 1.05f;

    internal static float Size(float scale, bool phone) => phone ? scale * PhoneScale : scale;

    internal static PanelBox Card(float size, float pixel) => new PanelBox(MiddleX - Width * .5f * size,
        MiddleY - Height * .5f * size, Width * size, Height * size).Snap(pixel);

    // Where its arrow ends.
    internal static float End(float size) => MiddleX + (ArrowX + ArrowHalfWidth + ArrowRim) * size;

    // What takes a click: from the like button to the end of the arrow. For a finger there
    // is more of it, above and below as well.
    internal static PanelBox Reach(float scale, bool phone) =>
        phone ? Around(24f, 37f, 35f, Math.Max(1f, scale)) : Around(27f, 31f, 28.5f, scale);

    private static PanelBox Around(float left, float right, float half, float k) =>
        new PanelBox(MiddleX - left * k, MiddleY - half * k, (left + right) * k, 2f * half * k);
}

// How far to the right the lines of an open hand may go: its only line, or both of them.
internal struct PanelRoom
{
    internal float Single, Upper, Lower;

    internal bool Same(PanelRoom other) => Single == other.Single && Upper == other.Upper && Lower == other.Lower;
}

// The open hand: square pictures, in two lines when there are more than three, so
// that a full hand neither shrinks to slivers nor reaches across the board. The bar in
// the middle of the screen is in the way of the upper line of the first player only,
// so the two can be of different length.
// Or, for whoever finds those too small, one line of larger ones. It shows a few of them
// at a time and scrolls to the rest.
internal struct PanelTray
{
    internal const float Tile = 62f, Least = 40f, Gap = 3f, Corner = 6.3f, Rim = 3f, AfterHand = 10.5f;
    // The middle of the two lines. Below the bar there is room for the lower one: in the
    // first card the bar ends at BarEnd.
    internal const float MiddleY = 85f, BarEnd = 83.5f;
    // As far as it goes from its left edge: five pictures side by side, or seven smaller ones.
    internal const float Most = 331f;
    internal const float NameSize = 14.5f, LeastName = 10f, NameRise = 5f, NameRim = 2.4f, NameSide = 1.2f;
    // The middle of the number in a badge is as far from the top as from the side.
    internal const float BadgeSize = 15f, BadgeMiddle = 8.8f;
    // The question mark for the cards nobody has seen, and the two lines in place of an
    // empty hand.
    internal const float MarkSize = 28f, MarkMiddle = 25f, BlankSize = 16f, BlankStep = 20f;
    // The arrow at either end while there is more in that direction, seen from the one
    // beside the hand card.
    internal const float MoreSize = 1.35f;
    internal const float StatusGap = 8f;
    internal const int InOneLine = 3;
    // The larger ones: how much larger, and how many of them lie side by side. Where the open
    // list of tasks is in the way they shrink a little rather than show one less, and more
    // than that to show Enough of them.
    internal const float Large = 87f / Tile, Shrunk = .85f;
    internal const int Abreast = 4, Enough = 3;

    // First: how many of them are on the upper line. Shown: how many columns can be seen.
    internal int Count, Lines, First, Columns, Shown;
    internal float X, Y, Size, Step, Width, Height, MostScroll, Scale;

    internal float Gutter => Step - Size;

    // The left edge of the first picture.
    internal static float Start(float handSize) => PanelHand.End(handSize) + AfterHand;

    // How far it goes from its left edge.
    internal static float Reach(float scale, bool large) =>
        (large ? Abreast * (Tile * Large + Gap) - Gap + Rim : Most) * scale;

    // Where a line of pictures is at its full size. line: 0 for the only one, 1 and 2 for
    // the upper and the lower one of two.
    internal static PanelBox Line(int line, float scale, bool large = false)
    {
        float size = Tile * (large ? Large : 1f) * scale;
        float y = line == 0 ? PanelHand.MiddleY - size * .5f : line == 1 ? Second(scale) - Gap * scale - size : Second(scale);
        return new PanelBox(0f, y, 0f, size).Grow(Rim * scale);
    }

    // Where the lower line starts. Enlarged, its rim would lie on the end of the bar.
    private static float Second(float scale) => Math.Max(MiddleY + Gap * .5f * scale, BarEnd + Rim * scale);

    // from: the left edge of the first picture. room: what the last ones must not reach,
    // unless that leaves no room even for the first.
    internal static PanelTray Build(int count, float scale, float from, PanelRoom room, float pixel)
    {
        var tray = new PanelTray { Count = Math.Max(1, count), Scale = scale, X = PanelGrid.Snap(from, pixel) };
        float gap = PanelGrid.Snap(Gap * scale, pixel), full = PanelGrid.Snap(Tile * scale, pixel);
        if (gap <= 0f) gap = Gap * scale;
        float least = Math.Min(full, Least * scale), used = tray.X + Rim * scale - gap, free;
        tray.Lines = tray.Count > InOneLine ? 2 : 1;
        // On a narrow screen there is no room at all beside the bar. Then all of them go below it.
        bool below = (tray.Lines == 1 ? room.Single : room.Upper) < used + least + gap && room.Lower >= used + least + gap;
        if (below) tray.Lines = 1;
        if (tray.Lines == 1)
        {
            free = Math.Max((below ? room.Lower : room.Single) - used, least + gap);
            tray.First = tray.Columns = tray.Count;
            tray.Size = Fit(free, tray.Count, gap, full, pixel);
        }
        else
        {
            float upper = Math.Max(room.Upper - used, least + gap), lower = Math.Max(room.Lower - used, least + gap);
            int even = (tray.Count + 1) / 2;
            free = Math.Min(upper, lower);
            // The way to share them out that leaves the largest pictures. If it makes no
            // difference, the two lines are equally long.
            for (int far = 0; far < tray.Count; far++)
            {
                for (int side = -1; side <= 1; side += 2)
                {
                    int first = even + side * far;
                    if (first < 1 || first >= tray.Count) continue;
                    float size = Math.Min(Fit(upper, first, gap, full, pixel), Fit(lower, tray.Count - first, gap, full, pixel));
                    if (size <= tray.Size) continue;
                    tray.Size = size;
                    tray.First = first;
                }
            }
            tray.Columns = Math.Max(tray.First, tray.Count - tray.First);
            // Both lines scroll together, so then they have to be the same.
            if (tray.Size < least) tray.First = tray.Columns = even;
        }
        bool scrolls = tray.Size < least;
        if (scrolls) tray.Size = least;
        tray.Step = tray.Size + gap;
        tray.Shown = scrolls ? Math.Max(1, Math.Min(tray.Columns, (int)Math.Floor(free / tray.Step + .001f))) : tray.Columns;
        tray.MostScroll = (tray.Columns - tray.Shown) * tray.Step;
        tray.Width = tray.Shown * tray.Step - gap;
        tray.Height = tray.Lines * tray.Step - gap;
        // Smaller ones keep the same middle, so that the lower line stays below the bar.
        float second = PanelGrid.Snap(Second(scale), pixel);
        tray.Y = below ? second : tray.Lines == 1 ? PanelGrid.Snap(PanelHand.MiddleY - tray.Size * .5f, pixel) : second - tray.Step;
        return tray;
    }

    // The same in one line of larger pictures. They stay level with the card back in every row.
    // The bar comes and goes, and leaves the names below it to be read.
    internal static PanelTray BuildLarge(int count, float scale, float from, PanelRoom room, float pixel)
    {
        var tray = new PanelTray { Count = Math.Max(1, count), Lines = 1, Scale = scale, X = PanelGrid.Snap(from, pixel) };
        float gap = PanelGrid.Snap(Gap * scale, pixel), full = PanelGrid.Snap(Tile * Large * scale, pixel);
        if (gap <= 0f) gap = Gap * scale;
        float plain = Math.Min(full, PanelGrid.Snap(Tile * scale, pixel)), used = tray.X + Rim * scale - gap;
        tray.First = tray.Columns = tray.Count;
        tray.Shown = Abreastly(room.Single - used, tray.Count, gap, full, plain, pixel, out tray.Size);
        tray.Step = tray.Size + gap;
        tray.MostScroll = (tray.Columns - tray.Shown) * tray.Step;
        tray.Width = tray.Shown * tray.Step - gap;
        tray.Height = tray.Size;
        tray.Y = PanelGrid.Snap(PanelHand.MiddleY - tray.Size * .5f, pixel);
        return tray;
    }

    // How many of them are seen side by side, and at which size. There is always one, even
    // without any room.
    private static int Abreastly(float free, int count, float gap, float full, float plain, float pixel, out float size)
    {
        size = full;
        int shown = Math.Min(count, Math.Max(0, (int)Math.Floor(free / (full + gap) + .001f)));
        for (int more = shown + 1; more <= Math.Min(count, Abreast); more++)
        {
            float smaller = Fit(free, more, gap, full, pixel);
            if (smaller < (more <= Enough ? plain : full * Shrunk)) break;
            size = smaller;
            shown = more;
        }
        if (shown > 0) return shown;
        size = Math.Max(Math.Min(plain, PanelGrid.Snap(plain * Least / Tile, pixel)), Math.Min(plain, Fit(free, 1, gap, full, pixel)));
        return 1;
    }

    // The size at which so many of them fit side by side.
    private static float Fit(float free, int count, float gap, float full, float pixel)
    {
        float size = free / count - gap;
        return size >= full ? full : pixel > 0f ? (float)Math.Floor(size / pixel + .001f) * pixel : size;
    }

    internal PanelBox At(int index, float scroll) => index < First
        ? new PanelBox(X + index * Step - scroll, Y, Size, Size)
        : new PanelBox(X + (index - First) * Step - scroll, Y + Step, Size, Size);

    internal PanelBox Bounds => new PanelBox(X, Y, Width, Height);

    // The pictures of the last line that can be seen.
    internal PanelBox Last
    {
        get
        {
            int count = Lines == 1 ? Count : Count - First;
            return new PanelBox(X, Y + (Lines - 1) * Step, Math.Min(count, Shown) * Step - Gutter, Size);
        }
    }

    // A note about them: behind the last line of the pictures, or in their lower right corner.
    internal static PanelBox Beside(PanelBox pictures, float width, float height, float pixel) =>
        new PanelBox(PanelGrid.Snap(pictures.Right + StatusGap, pixel), PanelGrid.Snap(pictures.MiddleY - height * .5f, pixel), width, height);

    internal static PanelBox Over(PanelBox pictures, PanelBox note, float rim, float pixel) => new PanelBox(
        PanelGrid.Snap(pictures.Right - rim - note.W, pixel), PanelGrid.Snap(pictures.Bottom - rim - note.H, pixel), note.W, note.H);
}

// Blocked: ready or not, it cannot be used in this round.
internal enum StripDial { None, Ready, Cooling, Unknown, Passive, Blocked }

internal enum StripLabel { Attack, AttackChange, Defense, DefenseChange, Move, Cooldown }

internal enum StripIcon { Attack, Defense, Move }

internal struct StripReading
{
    internal bool HasStats, HideDelta;
    internal int Attack, AttackChange, Defense, DefenseChange, Move;
    internal StripDial Dial;
    internal int Remaining, Rounds;

    internal bool Same(StripReading other) => HasStats == other.HasStats && HideDelta == other.HideDelta && Attack == other.Attack &&
        AttackChange == other.AttackChange && Defense == other.Defense && DefenseChange == other.DefenseChange &&
        Move == other.Move && Dial == other.Dial && Remaining == other.Remaining && Rounds == other.Rounds;

    internal string Text(StripLabel label)
    {
        switch (label)
        {
            case StripLabel.Attack: return HasStats ? Number(Attack) : "";
            case StripLabel.AttackChange: return HasStats && !HideDelta && AttackChange != 0 ? Number(Math.Abs(AttackChange)) : "";
            case StripLabel.Defense: return HasStats ? Number(Defense) : "";
            case StripLabel.DefenseChange: return HasStats && !HideDelta && DefenseChange != 0 ? Number(Math.Abs(DefenseChange)) : "";
            case StripLabel.Move: return Move == 0 ? "" : (Move > 0 ? "+" : "") + Number(Move);
            default: return Dial == StripDial.Cooling && Remaining > 0 ? Number(Remaining) : "";
        }
    }

    private static string Number(int value) => value.ToString(System.Globalization.CultureInfo.InvariantCulture);
}

// The columns that all four strips share, so that a value sits in the same place
// in every row and the strips end in one line.
internal struct StripColumns
{
    // The size at which the numbers match the native ones on the card.
    private const float Base = .9f;
    private const float Top = 108f, DialLeft = 112.62f, PlateHeight = 30f, Radius = 18.2f, Gap = 9f;
    private const float StatLeast = 66.7f, MoveLeast = 36.7f, PadRight = 9f;
    private const float IconWidth = 21.5f, ChangeLead = 14.9f, MoveLead = 17.8f;

    internal float K, Pixel, Middle, DialX, DialR, Left, Attack, Defense, Move, Right, Height, Corner, Edge, Line;
    internal bool HasDial, HasStats, Long;

    // The lower edge of the plate.
    internal float Bottom => Middle + Height * .5f;

    internal bool Same(StripColumns other) => K == other.K && Pixel == other.Pixel && Attack == other.Attack &&
        Defense == other.Defense && Move == other.Move && Right == other.Right && HasDial == other.HasDial &&
        HasStats == other.HasStats && Long == other.Long;

    internal static int Size(StripLabel label, float scale, int digits)
    {
        float k = Base * scale;
        switch (label)
        {
            case StripLabel.Attack:
            case StripLabel.Defense: return PanelGrid.Font(22f * k);
            case StripLabel.AttackChange:
            case StripLabel.DefenseChange: return PanelGrid.Font(17f * k);
            case StripLabel.Move: return PanelGrid.Font(19f * k);
            default: return PanelGrid.Font((digits > 1 ? 16.2f : 20f) * k);
        }
    }

    // widths: one per label and row, row by row.
    internal static StripColumns Fit(float scale, float pixel, bool hasDial, bool hasStats, bool hasMove,
        StripReading[] rows, float[] widths, int count)
    {
        const int labels = 6;
        float k = Base * scale, gap = Gap * k;
        var at = new StripColumns
        {
            K = k, Pixel = pixel, HasDial = hasDial, HasStats = hasStats, Long = hasMove,
            Height = PanelGrid.Snap(PlateHeight * k, pixel), Corner = 14f * k,
            Edge = PanelGrid.Thick(2f, pixel), Line = PanelGrid.Thick(1f, pixel), DialR = Radius * k
        };
        at.Middle = PanelGrid.Snap(Top, pixel) + at.Height * .5f;
        at.DialX = DialLeft + at.DialR;
        at.Left = PanelGrid.Snap(hasDial ? at.DialX - k : DialLeft, pixel);
        at.Attack = at.Left + (hasDial ? 22.5f : 10f) * k;
        float attack = StatLeast * k, defense = attack, move = MoveLeast * k;
        for (int i = 0; i < count; i++)
        {
            int from = i * labels;
            int atkChange = rows[i].HideDelta ? 0 : rows[i].AttackChange;
            int defChange = rows[i].HideDelta ? 0 : rows[i].DefenseChange;
            attack = Math.Max(attack, Group(k, atkChange, widths[from], widths[from + 1]));
            defense = Math.Max(defense, Group(k, defChange, widths[from + 2], widths[from + 3]));
            if (rows[i].Move != 0) move = Math.Max(move, MoveLead * k + widths[from + 4]);
        }
        at.Defense = at.Attack + attack + gap;
        at.Move = hasStats ? at.Defense + defense + gap : at.Attack;
        float right = hasMove ? at.Move + move + PadRight * k
            : hasStats ? at.Defense + defense + PadRight * k
            : at.DialX + at.DialR;
        at.Right = PanelGrid.Snap(right, pixel);
        return at;
    }

    private static float Group(float k, int change, float value, float difference) =>
        IconWidth * k + value + (change != 0 ? ChangeLead * k + difference : 0f);
}

// One strip.
internal sealed class StripLayout
{
    internal const int LabelCount = 6, IconCount = 3;
    // Half the height of a digit of the native number font, as a share of its size.
    private const float HalfDigit = .379f;
    private const float SwordSize = 17.6f, ShieldSize = 15.8f, FootSize = 16f, Text = 21.5f;
    private const float ArrowLead = 3.4f, ArrowText = 11.5f, ArrowSide = 9.4f, MoveText = 17.8f;
    internal const int WordSize = 13;

    internal StripColumns Columns;
    internal PanelBox Plate;
    internal readonly PanelBox[] Icons = new PanelBox[IconCount];
    internal readonly float[] X = new float[LabelCount], Baseline = new float[LabelCount];
    internal float AttackArrow, DefenseArrow, ArrowMiddle, ArrowSize, WordX, WordBaseline;
    internal bool HasPlate;

    // The part of the card this strip can cover, with its outline.
    internal PanelBox Bounds
    {
        get
        {
            float rim = Columns.Edge + Columns.Line + Columns.Pixel, up = Columns.DialR * 1.2f;
            float left = Columns.HasDial ? Columns.DialX - up : Columns.Left;
            return new PanelBox(left - rim, Columns.Middle - up - rim,
                Math.Max(Columns.Right, Columns.DialX + up) - left + 2f * rim, 2f * (up + rim));
        }
    }

    internal void Place(StripColumns columns, StripReading reading, float[] widths, int from, int[] sizes)
    {
        Columns = columns;
        float k = columns.K, middle = columns.Middle;
        bool passive = reading.Dial == StripDial.Passive;
        bool dial = columns.HasDial && !passive;
        // A hero without an active skill has no dial. The plate starts where it would.
        float left = passive && columns.HasDial ? PanelGrid.Snap(columns.DialX - columns.DialR, columns.Pixel) : columns.Left;
        HasPlate = columns.HasStats || columns.Long || passive || !dial;
        Plate = new PanelBox(left, middle - columns.Height * .5f, columns.Right - left, columns.Height);
        Icons[(int)StripIcon.Attack] = new PanelBox(columns.Attack, middle - SwordSize * .5f * k, SwordSize * k, SwordSize * k);
        Icons[(int)StripIcon.Defense] = new PanelBox(columns.Defense + .9f * k, middle - ShieldSize * .5f * k, ShieldSize * k, ShieldSize * k);
        Icons[(int)StripIcon.Move] = new PanelBox(columns.Move, middle - FootSize * .5f * k, FootSize * k, FootSize * k);

        ArrowSize = ArrowSide * k;
        AttackArrow = Group(StripLabel.Attack, columns.Attack, widths, from, sizes);
        DefenseArrow = Group(StripLabel.Defense, columns.Defense, widths, from, sizes);
        X[(int)StripLabel.Move] = columns.Move + MoveText * k;
        Baseline[(int)StripLabel.Move] = middle + sizes[(int)StripLabel.Move] * HalfDigit;
        int cooldown = (int)StripLabel.Cooldown;
        X[cooldown] = columns.DialX + .4f * k - widths[from + cooldown] * .5f;
        Baseline[cooldown] = middle + .2f + sizes[cooldown] * HalfDigit;
        WordX = columns.DialX - 13.55f * k;
        WordBaseline = middle + 5.33f * k;
    }

    // Value and change stand on one line. Returns where the arrow starts.
    private float Group(StripLabel value, float start, float[] widths, int from, int[] sizes)
    {
        int at = (int)value;
        float k = Columns.K, baseline = Columns.Middle + sizes[at] * HalfDigit;
        X[at] = start + Text * k;
        float arrow = X[at] + widths[from + at] + ArrowLead * k;
        X[at + 1] = arrow + ArrowText * k;
        Baseline[at] = Baseline[at + 1] = baseline;
        ArrowMiddle = baseline - sizes[at + 1] * HalfDigit;
        return arrow;
    }
}

// Sizes of native parts of the card while ours are shown.
internal static class PanelNative
{
    // What a click on the card opens, reaching down to the strip and over to the
    // hand card, but never into the next row.
    internal const float LabelWidth = 193f, LabelHeight = 118f;
    internal static float LabelWidthWith(bool hand) => hand ? 273f : 210f;
    internal const float LabelHeightWithStrip = 137f;
    // The frame around a player one can choose.
    internal const float TipWidth = 352f, TipHeight = 104f, HoverWidth = 361f, HoverHeight = 115f;
    // The arrow that points at them, in its own place and beside the hand card.
    internal const float ArrowX = 325f, ArrowY = 64f, ArrowFrom = 396f, ArrowTo = 417f, ArrowSeconds = .25f;
    // The bar in the middle of the screen that says who is thinking and which round
    // starts, on the screen and not on a card.
    internal const float BarTop = 104f, BarBottom = 170f, BarHalfWidth = 321f;
}
