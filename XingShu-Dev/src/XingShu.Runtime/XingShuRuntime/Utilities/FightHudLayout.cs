using System;
using System.Collections.Generic;

namespace XingShuRuntime.Utilities;

internal enum FightStage
{
    // Whether there will be a fight is still open.
    Challenge,
    Cards,
    AttackDie,
    // Defend or dodge.
    Answer
}

internal enum FightSeat
{
    Watcher,
    Attacker,
    Defender
}

// Where the game has put its own things, in units of the window of the fight.
internal struct FightRoom
{
    internal float Wide, High;
    // Everything of ours is larger on a phone.
    internal float Grow;
    internal FightStage Stage;
    internal FightSeat Seat;
    // The upper left corners of what the game shows about the two fighters, and how large one unit is on it. It moves with
    // them, and with the camera.
    internal float AttackerX, AttackerY, DefenderX, DefenderY, Plate;
    // How much its buttons take at the right edge of the screen, down to the middle of it.
    internal float Corner;
    // What stays free at the edges: more than usual beside a notch, and under a bar of ours at the top.
    internal float Left, Right, Top;
    // How much of the upper edge is taken, from the left on, and down to where.
    internal float Beside, BesideFoot;
    // There is no pointer that could rest on something, only a finger that can be held there.
    internal bool Hold;
    // It says so below a fighter who plays no more cards. The shelf lies over that and has to say it itself.
    internal bool AttackerReady, DefenderReady;

    // The two of them stand close together as long as cards are played. Then each takes this step back, as a share of the height.
    internal const float Step = .25f;

    // Where it is after that step. How much fits is reckoned from there, or everything would be drawn anew while they take it.
    internal float FarX(bool attacker) => Wide * .5f + (attacker ? -High * .5f - 182.8f : High * .34375f - 70.3f);

    // How high the plates are as long as the camera of the fight stands still.
    internal static float PlateY(float high) => high * .484375f - 286.9f;

    // As far as it can be said without looking.
    internal static FightRoom Usual(float wide, float high, FightStage stage)
    {
        float close = stage == FightStage.Cards ? high * Step : 0f, y = PlateY(high);
        var room = new FightRoom { Wide = wide, High = high, Grow = 1f, Stage = stage, Plate = 1f, Corner = 84f, Left = FightHudLayout.Edge, Right = FightHudLayout.Edge, AttackerY = y, DefenderY = y };
        room.AttackerX = room.FarX(true) + close;
        room.DefenderX = room.FarX(false) - close;
        return room;
    }
}

// What the player has changed about the places and sizes. X counts away from the middle for whatever is there twice.
internal struct FightMoves
{
    internal float PointsX, PointsY, StatesX, StatesY, OddsX, OddsY;
    internal float BoardX, BoardY, BoardSize, ShelfX, ShelfY, ShelfSize;
    // The icons stand above the points, or at the edge of the screen, instead of beside the health.
    internal FightStatesPlace StatesPlace;
    // He is just moving the odds about, and must not lose them.
    internal bool OddsHeld;
}

internal enum FightStatesPlace
{
    Health,
    Points,
    Edge
}

// Each of them is drawn for itself, and only when something about it has changed.
internal enum FightPart
{
    AttackerPoints,
    DefenderPoints,
    AttackerStates,
    DefenderStates,
    Odds,
    Defend,
    Dodge,
    Advice,
    // All of it together, on a board or on a shelf.
    Board,
    // Where the match stands, at the upper edge.
    Course,
    Count
}

internal struct FightPiece
{
    internal FightPart Part;
    internal float X, Y, Scale;
    // How much further down that is than it has been moved to, as there was no room for it there.
    internal float Held;
    // Whether it belongs to the board, or to the shelf, and stays beside that where the screen ends.
    internal bool Along;
    // What it is drawn from.
    internal object One, Two, Three, Four, Five, Six;
    // How: what the numbers are depends on the part.
    internal FightLook Look;
    internal int Count, Rows;
    internal float Room, Icon, Paper;
    // How much room there is to the left, when it is not the same (0 when it is), and how high the window is, where that matters.
    internal float Left, High;
    internal string Whose;

    // Whether what has been drawn for the other one looks the same.
    internal bool Same(in FightPiece other) =>
        Look == other.Look && Count == other.Count && Rows == other.Rows && Room == other.Room && Icon == other.Icon && Paper == other.Paper && Left == other.Left && High == other.High && Whose == other.Whose &&
        ReferenceEquals(One, other.One) && ReferenceEquals(Two, other.Two) && ReferenceEquals(Three, other.Three) &&
        ReferenceEquals(Four, other.Four) && ReferenceEquals(Five, other.Five) && ReferenceEquals(Six, other.Six);
}

internal enum FightLook
{
    Icons,
    NamedIcons,
    Details,
    Pair,
    NamedPair,
    Board,
    Shelf,
    // Its right end is at its place, and not its middle.
    AtEnd,
    Sentence
}

// Where each part of the display in a fight goes, for each of the three styles. Independent of Unity.
internal static class FightHudLayout
{
    internal const float Edge = 6f;
    private const float Step = FightHudDraw.IconSize + FightHudDraw.IconGap;
    // The mirror image of a place on the plate of the attacker is on the plate of the defender.
    private const float PlateWide = 456f, PlateBottom = 104f, PointsAt = 238f, HealthEnd = 24f, HealthMiddle = 466f;
    // The line of the game that says what is going on: from there to there, seen from the middle, and between these heights.
    private const float LineLeft = -277f, LineRight = 364f, LineTop = 126f, LineBottom = 188f;
    // Where the lowest of the buttons at the right edge ends, and where it ends on a phone.
    private const float CornerBottom = 364f, PhoneCornerBottom = 530f;

    internal static void Place(FightHudStyle style, FightFacts facts, in FightRoom all, in FightMoves moves, List<FightPiece> pieces)
    {
        pieces.Clear();
        FightRoom room = all;
        FightPiece course = facts.Course == null ? default : Course(style, facts, ref room);
        if (room.Stage == FightStage.Challenge) Pairs(facts, room, pieces);
        else if (style == FightHudStyle.Board) Board(facts, room, moves, pieces);
        else if (style == FightHudStyle.Shelf) Shelf(facts, room, moves, pieces);
        else Beside(facts, room, moves, pieces);
        if (facts.Course != null) pieces.Add(course);
    }

    // The board is at the upper edge as well. Then this goes to the left corner, and the board keeps clear of it.
    private const float BoardLeast = 430f, CourseLeast = .62f;

    // room: receives what is left of it for everything else.
    private static FightPiece Course(FightHudStyle style, FightFacts facts, ref FightRoom room)
    {
        bool corner = style == FightHudStyle.Board && room.Stage != FightStage.Challenge && HasBoard(facts);
        float top = corner ? Edge : Math.Max(Edge, room.Top), free = corner ? room.Wide * .5f - BoardLeast - room.Left : room.Wide - room.Left - room.Right;
        // Rather without the last of them than too small to be read. Where he goes when he falls is always there.
        int steps = facts.Course.Steps.Count;
        while (steps > 2 && free / FightCourseDraw.Wide(facts.Course, steps) < CourseLeast) steps--;
        float wide = FightCourseDraw.Wide(facts.Course, steps);
        float scale = Math.Min(room.Grow * facts.CourseSize, Math.Min((LineTop - 1f - top) / (2f * FightCourseDraw.Half), free / wide));
        if (corner)
        {
            room.Beside = room.Left + wide * scale + 12f;
            room.BesideFoot = top + 2f * FightCourseDraw.Half * scale;
        }
        else room.Top = top + 2f * FightCourseDraw.Half * scale + 4f;
        return new FightPiece
        {
            Part = FightPart.Course, X = corner ? room.Left : room.Wide * .5f, Y = top + FightCourseDraw.Half * scale, Scale = scale, One = facts.Course, Look = corner ? FightLook.Board : FightLook.Sentence, Count = steps
        };
    }

    // Nothing leaves the window, however large it is and wherever it has been moved to. box: all that has been drawn, seen
    // from its place.
    internal static void Keep(in FightRoom room, PanelBox box, ref float x, ref float y)
    {
        x = Math.Max(room.Left - box.X, Math.Min(x, room.Wide - room.Right - box.Right));
        y = Math.Max(Edge - box.Y, Math.Min(y, room.High - Edge - box.Bottom));
    }

    private static bool Any(List<FightState> states) => states != null && states.Count > 0;

    // ── Before the fight ──

    // Beside the two buttons. Who is challenged is on the left, like his picture and his numbers. Whoever cannot press the
    // buttons is told so in their place, and has them above that line.
    private static void Pairs(FightFacts facts, in FightRoom room, List<FightPiece> pieces)
    {
        bool decides = room.Seat == FightSeat.Attacker, watching = room.Seat == FightSeat.Watcher, mirrored = room.Seat == FightSeat.Defender;
        float away = decides ? 272.4f : 40f, y = room.High * .5f + (decides ? 412.5f : 350f), scale = room.Grow * facts.StatesSize;
        List<FightState> left = mirrored ? facts.AttackerStates : facts.DefenderStates, right = mirrored ? facts.DefenderStates : facts.AttackerStates;
        FightLook look = facts.Named ? FightLook.NamedPair : FightLook.Pair;
        // The button that hides all of it is on the right.
        int most = (int)PanelGrid.Clamp(((decides ? 770f - away : 500f) / scale - 80f) / Step, 1f, FightHudDraw.MostInChallenge);
        if (Any(left))
            pieces.Add(new FightPiece
            {
                Part = mirrored ? FightPart.AttackerStates : FightPart.DefenderStates, X = room.Wide * .5f - away, Y = y, Scale = scale, One = left, Look = look, Count = most,
                Rows = -1, Whose = watching ? FightWords.Defender : FightWords.Theirs
            });
        if (Any(right))
            pieces.Add(new FightPiece
            {
                Part = mirrored ? FightPart.DefenderStates : FightPart.AttackerStates, X = room.Wide * .5f + away, Y = y, Scale = scale, One = right, Look = look, Count = most,
                Rows = 1, Whose = watching ? FightWords.Attacker : FightWords.Mine
            });
    }

    // While cards are chosen: right above the button that ends it, up to its right edge. The hand of the player spreads to the
    // left of there, and it lies over everything of ours. These are from the middle, and from the lower edge of the window.
    private const float DoneRight = 866f, DoneTop = 241f;

    // ── Each part at the native thing it is about ──

    private static void Beside(FightFacts facts, in FightRoom room, in FightMoves moves, List<FightPiece> pieces)
    {
        float plate = room.Plate;
        for (int side = 0; side < 2; side++)
        {
            bool attacker = side == 0;
            float size = room.Grow * facts.PointsSize;
            float x = attacker ? room.AttackerX : room.DefenderX, y = attacker ? room.AttackerY : room.DefenderY, outwards = attacker ? -1f : 1f;
            FightPoints points = attacker ? facts.Attack : facts.Defense;
            float above = 0f;
            // The game shows the sum. What it is made of is only worth a word when there is more than one thing.
            if (points != null && !points.Plain)
            {
                // How large it is does not depend on where the player has moved it.
                float from = (attacker ? PointsAt : PlateWide - PointsAt) * plate, inner = x + from, far = room.FarX(attacker) + from, foot = y + Foot * plate;
                float middle = room.Wide * .5f;
                // While cards are played the signs on them stay below the line of the game.
                if (room.Stage == FightStage.Cards && room.Seat != FightSeat.Watcher && (attacker ? inner > middle + LineLeft : inner < middle + LineRight))
                    size = Math.Min(size, Math.Max(.7f, (foot - LineBottom - 1f) / ((Foot + (points.Boost == FightBoost.None ? Signs : Added)) * plate)));
                // Its lower edge stays where it is when it is larger.
                pieces.Add(new FightPiece
                {
                    Part = attacker ? FightPart.AttackerPoints : FightPart.DefenderPoints, X = inner + outwards * moves.PointsX, Y = foot - Foot * plate * size + moves.PointsY, Scale = plate * size, One = points,
                    Room = Math.Max(120f, Round(attacker ? far - room.Left : room.Wide - room.Corner - far))
                });
                above = Above(size, points.Cards.Count > 0) * plate;
            }
            List<FightState> states = attacker ? facts.AttackerStates : facts.DefenderStates;
            if (Any(states)) pieces.Add(StatesBeside(facts, room, moves, attacker, states, x, y, above));
        }
        FightOdds odds = facts.OddsShown;
        FightAdvice advice = facts.Advice;
        if (odds != null && advice != null && Meet(facts, room, moves))
        {
            advice = facts.AdviceBefore(odds);
            if (advice != null) odds = null;
        }
        if (odds != null)
        {
            float scale = plate * room.Grow * facts.OddsSize;
            // Below the health, and not beyond its outer end: that is where the icons begin.
            pieces.Add(new FightPiece
            {
                Part = FightPart.Odds, X = room.DefenderX + 361f * plate + moves.OddsX, Y = room.DefenderY + 505f * plate + FightHudDraw.OddsHigh * .5f * scale + moves.OddsY, Scale = scale, One = odds,
                // To the left of it the game says when the defender plays no more cards.
                Room = 68f * plate, Left = room.DefenderReady ? 183f * plate : 0f
            });
        }
        if (advice != null) Answers(facts, room, pieces);
    }

    // How long the longest advice is for the one who attacks, and for the one who defends.
    internal const float AttackLong = 460f, DefenseLong = 432f;

    // The advice for the one who attacks ends before the word of the game for a defender who plays no more cards. He may do so
    // at any time, and it is not to change its size then.
    private static float Largest(in FightRoom room) => (DoneRight - (room.FarX(false) - FightRoom.Step * room.High - room.Wide * .5f + 246f * room.Plate)) / AttackLong;

    // Whether the advice for the one who attacks would lie on the odds, as on a phone. It is reckoned with where the two of them
    // stand while cards are played, and with a long advice, so that it does not change its mind in the middle of it.
    private static bool Meet(FightFacts facts, in FightRoom room, in FightMoves moves)
    {
        const float OddsWide = 230f;
        if (room.Stage == FightStage.Answer || moves.OddsHeld) return false;
        float plate = room.Plate, odds = plate * room.Grow * facts.OddsSize, slip = Math.Min(room.Grow * facts.AdviceSize, Largest(room));
        float middle = room.FarX(false) - FightRoom.Step * room.High + 361f * plate + moves.OddsX, top = FightRoom.PlateY(room.High) + 505f * plate + moves.OddsY;
        float right = room.Wide * .5f + DoneRight, bottom = room.High - DoneTop;
        return middle + OddsWide * .5f * odds > right - AttackLong * slip && middle - OddsWide * .5f * odds < right &&
            top + (FightHudDraw.OddsHigh + 3f) * odds > bottom - (FightHudDraw.AdviceHigh + 13f) * slip && top < bottom;
    }

    // How far the strip with the points reaches with all that stands on it: down, up to the signs on the cards, and up to what
    // is still added to the sum.
    private const float Foot = 22f, Signs = 47f, Added = 57f;

    // How much of the room over the plate the points take.
    private static float Above(float size, bool cards) => size * (cards ? 52f : 32f) + (size - 1f) * Foot;

    private static FightPiece StatesBeside(FightFacts facts, in FightRoom room, in FightMoves moves, bool attacker, List<FightState> states, float x, float y, float above)
    {
        float plate = room.Plate, scale = plate * room.Grow * facts.StatesSize, outwards = attacker ? -1f : 1f, step = Step * scale;
        var piece = new FightPiece
        {
            Part = attacker ? FightPart.AttackerStates : FightPart.DefenderStates, Scale = scale, One = states, Look = facts.Detailed ? FightLook.Details : facts.Named ? FightLook.NamedIcons : FightLook.Icons
        };
        float from = (attacker ? HealthEnd : PlateWide - HealthEnd) * plate + outwards * 10f * scale, end = x + from, far = room.FarX(attacker) + from;
        float edge = attacker ? room.Left : Right(room), free = attacker ? far - room.Left : room.Wide - room.Right - far, under = y + PlateBottom * plate;
        FightStatesPlace place = moves.StatesPlace;
        // With a bar at the top, or on a phone, not even one text fits over the points when there are cards in them.
        if (place == FightStatesPlace.Points && facts.Detailed && FightRoom.PlateY(room.High) - Above(room.Grow * facts.PointsSize, true) * plate - 6f * scale - Math.Max(Edge, room.Top) < 150f * scale) place = FightStatesPlace.Health;
        // Nor is there for the icons, under both the bar and the steps of the match.
        if (place == FightStatesPlace.Points && !facts.Detailed && facts.Course != null && FightRoom.PlateY(room.High) - Above(room.Grow * facts.PointsSize, true) * plate - ((facts.Named ? 46f : 30f) + FightHudDraw.IconSize * .5f + 4f) * scale < room.Top) place = FightStatesPlace.Health;
        if (place == FightStatesPlace.Points)
        {
            // Over the points, and over the plate while there are none. The line of the game is in between while he plays cards.
            float inner = (attacker ? PointsAt : PlateWide - PointsAt) * plate, outside = room.FarX(attacker) + inner;
            piece.X = x + inner;
            if (room.Stage == FightStage.Cards && room.Seat != FightSeat.Watcher)
                piece.X = attacker ? Math.Min(piece.X, room.Wide * .5f + LineLeft - 8f) : Math.Max(piece.X, room.Wide * .5f + LineRight + 8f);
            piece.Y = y - above - (facts.Named ? 46f : 30f) * scale;
            piece.Count = (int)PanelGrid.Clamp(((attacker ? outside - room.Left : room.Wide - room.Corner - outside) + FightHudDraw.IconGap * scale) / step, 1f, 6f);
            piece.Rows = 1;
            if (facts.Detailed)
            {
                piece.Y = y - above - 34f * scale;
                if (!attacker) piece.X = Math.Min(piece.X, room.Wide - room.Corner - FightHudDraw.DetailsWide * scale);
                under = Math.Max(Edge, room.Top);
            }
        }
        else if (place == FightStatesPlace.Edge)
        {
            piece.X = edge - outwards * (4f * step - FightHudDraw.IconGap * scale);
            piece.Y = room.High * .5f;
            piece.Count = FightHudDraw.IconsInRow;
            piece.Rows = FightHudDraw.IconRows;
            if (facts.Detailed)
            {
                piece.X = edge - outwards * FightHudDraw.DetailsWide * scale;
                piece.Y = Math.Min(room.High * .5f + 120f * scale, y + 432f * plate - DetailsFoot * scale);
                if (!attacker && room.Grow <= 1f) under = Math.Max(under, CornerBottom);
            }
        }
        else if (facts.Detailed)
        {
            float wide = FightHudDraw.DetailsWide * scale;
            free = attacker ? free : Right(room) - far;
            piece.X = end;
            piece.Y = y + HealthMiddle * plate;
            // A little smaller is better than somewhere else.
            if (free < wide && free >= .88f * wide) piece.Scale = free / FightHudDraw.DetailsWide;
            else if (free < wide)
            {
                // There is no room beside the health: over it, at the edge of the screen.
                piece.X = edge - outwards * wide;
                piece.Y = y + 432f * plate - DetailsFoot * scale;
            }
            if (!attacker && room.Grow <= 1f && far + wide > room.Wide - room.Corner) under = Math.Max(under, CornerBottom);
        }
        else
        {
            int inRow = (int)Math.Floor((free + FightHudDraw.IconGap * scale) / step + .02f);
            piece.X = end;
            piece.Y = y + HealthMiddle * plate;
            piece.Count = Math.Min(FightHudDraw.IconsInRow, inRow);
            piece.Rows = piece.Count >= 4 ? 2 : piece.Count == 3 ? 3 : 4;
            if (inRow < 2)
            {
                piece.X = edge - outwards * (4f * step - FightHudDraw.IconGap * scale);
                piece.Y = y + 432f * plate - (facts.Named ? 48f : 28f) * scale;
                piece.Count = FightHudDraw.IconsInRow;
                piece.Rows = FightHudDraw.IconRows;
            }
            else
            {
                // The rows above must not reach the plate, nor the buttons at the edge of the screen.
                float top = FightRoom.PlateY(room.High), highest = top + HealthMiddle * plate - (FightHudDraw.IconSize * .5f + 3f) * scale, limit = top + PlateBottom * plate;
                if (!attacker && far + piece.Count * step > room.Wide - room.Corner) limit = Math.Max(limit, room.Grow > 1f ? PhoneCornerBottom : CornerBottom);
                float over = (FightHudDraw.IconSize + (facts.Named ? FightHudDraw.NamedOver : FightHudDraw.IconOver)) * scale;
                piece.Rows = (int)PanelGrid.Clamp(1f + (highest - limit) / over, 1f, piece.Rows);
            }
        }
        if (facts.Detailed) Tall(room, under, ref piece);
        piece.X += outwards * moves.StatesX;
        piece.Y += moves.StatesY;
        return piece;
    }

    private const float DetailsFoot = 28f;

    // How high the panel with the details may grow: up to this line.
    private static void Tall(in FightRoom room, float under, ref FightPiece piece)
    {
        piece.Room = Math.Max(100f, Round(piece.Y + DetailsFoot * piece.Scale - under));
        piece.Whose = room.Hold ? FightWords.Hold : FightWords.Rest;
    }

    // On a phone the buttons at the right edge go down to its middle.
    private static float Right(in FightRoom room) => room.Wide - (room.Grow > 1f ? room.Corner : room.Right);

    // At the outer sides of the two round buttons, or above the costs while cards can be played.
    private static void Answers(FightFacts facts, in FightRoom room, List<FightPiece> pieces)
    {
        // The corner of a slip leans towards the button. It touches it, no more.
        const float Out = 139.5f + 100.5f + 5f, Down = 355.5f;
        float scale = room.Grow * facts.AdviceSize;
        if (facts.Advice.Attacking) scale = Math.Min(scale, Largest(room));
        if (room.Stage != FightStage.Answer) pieces.Add(Aside(facts.Advice, null, room, scale));
        else
        {
            pieces.Add(new FightPiece { Part = FightPart.Defend, X = room.Wide * .5f - Out, Y = room.High * .5f + Down, Scale = scale, One = facts.Advice });
            // The game crosses it out when it cannot be chosen.
            if (facts.Advice.CanDodge) pieces.Add(new FightPiece { Part = FightPart.Dodge, X = room.Wide * .5f + Out, Y = room.High * .5f + Down, Scale = scale, One = facts.Advice });
        }
    }

    private static FightPiece Aside(FightAdvice advice, FightOdds odds, in FightRoom room, float scale) => new FightPiece
    {
        Part = advice != null ? FightPart.Advice : FightPart.Odds, X = room.Wide * .5f + DoneRight, Y = room.High - DoneTop - (FightHudDraw.AdviceHigh * .5f + 3.4f) * scale, Scale = scale, One = advice ?? (object)odds, Look = FightLook.AtEnd
    };

    // ── Everything on one board at the upper edge ──

    private static void Board(FightFacts facts, in FightRoom room, in FightMoves moves, List<FightPiece> pieces)
    {
        // Right below it is the line of the game. It does not lie in the middle: the icons begin where its longer end is.
        const float LineEnd = LineRight + 20f;
        float whole = room.Grow * moves.BoardSize, top = Math.Max(Edge, room.Top), foot = LineTop - 1f + moves.BoardY;
        // The cards stand out above it, and there has to be room for them too. Wherever it has been moved further down it can be larger.
        float size = Math.Min(whole, Math.Max(0f, Math.Max(foot, LineTop - 1f) - top) / (BoardHalf + 3f + BoardTop));
        float half = (BoardHalf + 3f) * size, middle = room.Wide * .5f + moves.BoardX, asked = foot - half, y = Math.Max(top + BoardTop * size, asked), below = y + half;
        // What is in the corner may be in its way: it is not moved over that, only away from it.
        bool beside = room.Beside > 0f && y - BoardTop * size < room.BesideFoot + 4f;
        if (beside) middle = Math.Max(middle, room.Wide * .5f);
        // What is below it has to end above the round signs on the plates of the game, and above the die between them.
        float under = FightRoom.PlateY(room.High) - LineTop + 1f;
        whole = Math.Min(whole, (under + 6f) / 80f);
        // Below it the game tells whose turn it is as long as cards are played, so there is no room for a second line.
        bool cards = room.Stage == FightStage.Cards;
        FightAdvice plan = facts.AdviceBefore(facts.OddsShown);
        if (HasBoard(facts))
            pieces.Add(new FightPiece
            {
                Part = FightPart.Board, X = middle, Y = y, Held = y - asked, Scale = size, One = facts.Attack, Two = facts.Defense, Three = facts.OddsShown, Four = plan, Look = FightLook.Board, Count = cards ? 1 : 0,
                Room = Round(Math.Max(1f, room.Wide - (beside ? middle : room.Wide * .5f) - Math.Max(room.Corner, room.Left))), Left = beside ? Round(middle - room.Beside) : 0f, Paper = PanelGrid.Clamp(facts.AdviceSize, .8f, 1.2f)
            });
        else below = Math.Max(top, y - half);
        for (int side = 0; side < 2; side++)
        {
            bool attacker = side == 0;
            List<FightState> states = attacker ? facts.AttackerStates : facts.DefenderStates;
            if (!Any(states)) continue;
            float scale = whole * facts.StatesSize, outwards = attacker ? -1f : 1f, free = room.Wide * .5f - LineEnd - Math.Max(room.Corner, room.Left);
            var piece = new FightPiece
            {
                Part = attacker ? FightPart.AttackerStates : FightPart.DefenderStates, X = middle + outwards * LineEnd, Y = below + 9f * Math.Max(1f, scale) + FightHudDraw.IconSize * .5f * scale, Scale = scale, One = states,
                Look = facts.Detailed ? FightLook.Details : facts.Named ? FightLook.NamedIcons : FightLook.Icons, Count = (int)PanelGrid.Clamp((free / scale + FightHudDraw.IconGap) / Step, 1f, 8f), Rows = 1,
                Along = !facts.Detailed
            };
            // The panels hang at the sides of the screen, below the plates of the game.
            if (facts.Detailed) AtTheSide(room, attacker, scale, ref piece);
            pieces.Add(piece);
        }
        if (facts.Advice == null || cards) return;
        float advice = Math.Min(whole * facts.AdviceSize, (under - 23f) / 56f);
        // It has to stay between the icons.
        bool between = !facts.Detailed && (Any(facts.AttackerStates) || Any(facts.DefenderStates));
        pieces.Add(new FightPiece
        {
            Part = FightPart.Advice, X = middle, Y = below + 10f * Math.Max(1f, advice) + FightHudDraw.AdviceHigh * .5f * advice, Scale = advice, One = facts.Advice, Look = FightLook.Sentence,
            Room = between ? 2f * LineEnd - 40f : 0f, Along = true
        });
    }

    private static void AtTheSide(in FightRoom room, bool attacker, float scale, ref FightPiece piece)
    {
        float y = attacker ? room.AttackerY : room.DefenderY, under = y + PlateBottom * room.Plate;
        piece.X = attacker ? room.Left + FightHudDraw.DetailsWide * scale : Right(room) - FightHudDraw.DetailsWide * scale;
        piece.Y = y + 432f * room.Plate - DetailsFoot * scale;
        Tall(room, attacker || room.Grow > 1f ? under : Math.Max(under, CornerBottom), ref piece);
    }

    private static bool Middle(FightFacts facts) => facts.OddsShown != null || facts.Advice != null;

    private static bool HasBoard(FightFacts facts) => facts.Attack != null || facts.Defense != null || Middle(facts);

    // ── Everything on one shelf above the hand cards and the buttons ──

    private static void Shelf(FightFacts facts, in FightRoom room, in FightMoves moves, List<FightPiece> pieces)
    {
        // Between the health and the buttons there is no room for a larger one on a phone.
        float size = (room.Stage == FightStage.Cards ? room.Grow : 1f) * moves.ShelfSize;
        // A card that is lifted or dragged would cover the middle.
        bool aside = room.Stage == FightStage.Cards && room.Seat != FightSeat.Watcher && Middle(facts), detailed = facts.Detailed, icons = !detailed && (Any(facts.AttackerStates) || Any(facts.DefenderStates));
        // Once it has been moved away, the words of the game can be seen again.
        int ready = room.Stage != FightStage.Cards || Math.Abs(moves.ShelfY) > ShelfHalf * size + 24f ? 0 : (room.AttackerReady ? 1 : 0) + (room.DefenderReady ? 2 : 0);
        float left = ShelfRoom(room, size), right = left, slip = Math.Min(1.3f, size * (facts.Advice != null ? facts.AdviceSize : 1.15f * facts.OddsSize));
        // It ends before the slip above the button.
        if (aside) right = Math.Min(right, DoneRight - (facts.Advice == null ? 230f : facts.Advice.Attacking ? AttackLong : DefenseLong) * slip);
        if (facts.Attack != null || facts.Defense != null || Middle(facts) && !aside || icons)
            pieces.Add(new FightPiece
            {
                Part = FightPart.Board, X = room.Wide * .5f + moves.ShelfX, Y = room.High * .5f + ShelfAt(room, size) + moves.ShelfY, Scale = size, One = facts.Attack, Two = facts.Defense, Three = aside ? null : facts.OddsShown,
                Four = aside ? null : facts.Advice, Five = detailed ? null : facts.AttackerStates, Six = detailed ? null : facts.DefenderStates, Look = FightLook.Shelf, Count = room.Stage == FightStage.Answer ? 1 : 0,
                Rows = ready, High = ready == 0 ? 0f : room.High, Left = Round(left), Room = Round(right), Icon = PanelGrid.Clamp(facts.StatesSize, .7f, 1.2f), Paper = PanelGrid.Clamp(facts.AdviceSize, .8f, 1.2f)
            });
        if (aside)
        {
            FightAdvice plan = facts.AdviceBefore(facts.OddsShown);
            // The odds are in the size of their own again.
            FightPiece piece = Aside(plan, facts.OddsShown, room, plan == null && facts.Advice != null ? Math.Min(1.3f, size * 1.15f * facts.OddsSize) : slip);
            piece.X += moves.ShelfX;
            piece.Y += moves.ShelfY;
            piece.Along = true;
            pieces.Add(piece);
        }
        if (!detailed) return;
        for (int side = 0; side < 2; side++)
        {
            bool attacker = side == 0;
            List<FightState> states = attacker ? facts.AttackerStates : facts.DefenderStates;
            if (!Any(states)) continue;
            var piece = new FightPiece { Part = attacker ? FightPart.AttackerStates : FightPart.DefenderStates, Scale = room.Grow * facts.StatesSize, One = states, Look = FightLook.Details };
            AtTheSide(room, attacker, piece.Scale, ref piece);
            pieces.Add(piece);
        }
    }

    // Between the health of the fighters and the round buttons. As long as cards are played the health is right above it, and
    // it covers the words of the game for whoever is ready, all of them. Later the buttons are right below it.
    private static float ShelfAt(in FightRoom room, float size) => room.Stage == FightStage.Cards ? 190f + 43.4f * size : 258.4f - 34.4f * size;

    // How far it may go to either side. When it is larger than usual it has to stay between the two of them, or it would lie
    // on their health.
    private static float ShelfRoom(in FightRoom room, float size)
    {
        float free = room.Wide * .5f - Math.Max(24f, Math.Max(room.Left, room.Right));
        if (room.Stage != FightStage.Cards && size > 1.02f) free = Math.Min(free, room.High * .5f + 8f);
        return free;
    }

    // A window that is dragged larger does not have everything drawn again with every pixel.
    private static float Round(float wide) => (float)Math.Floor(wide / 16f) * 16f;

    // ── Drawing them ──

    internal static void Draw(FightInk ink, in FightPiece piece)
    {
        bool attacker = piece.Part == FightPart.AttackerPoints || piece.Part == FightPart.AttackerStates;
        switch (piece.Part)
        {
            case FightPart.AttackerPoints:
            case FightPart.DefenderPoints:
                var points = (FightPoints)piece.One;
                ink.Dry = true;
                float room = ink.Room(piece.Room) - 6f, length = Length(ink, points, attacker, false, 1f, room, out float save);
                ink.Dry = false;
                FightInk.Spot place = ink.Go(0f, 0f, Math.Min(1f, room / length));
                FightHudDraw.Points(ink, points, attacker, false, FightHudDraw.Ground.Strip, save);
                ink.Back(place);
                break;
            case FightPart.AttackerStates:
            case FightPart.DefenderStates:
                var states = (List<FightState>)piece.One;
                if (piece.Look == FightLook.Details) FightHudDraw.Details(ink, states, attacker, ink.Room(piece.Room), piece.Whose);
                else if (piece.Look == FightLook.Pair || piece.Look == FightLook.NamedPair) FightHudDraw.Pair(ink, states, piece.Rows < 0, piece.Whose, piece.Count, piece.Look == FightLook.NamedPair);
                else FightHudDraw.States(ink, states, attacker, piece.Count, piece.Rows, piece.Look == FightLook.NamedIcons);
                break;
            case FightPart.Odds:
                var odds = (FightOdds)piece.One;
                ink.Dry = true;
                float wide = FightHudDraw.Knock(ink, odds), fit = piece.Left > 0f ? Math.Min(1f, ink.Room(piece.Left) / wide) : 1f;
                ink.Dry = false;
                wide *= fit;
                FightInk.Spot home = ink.Go(piece.Look == FightLook.AtEnd ? -wide : Math.Min(-wide * .5f, ink.Room(piece.Room) - wide), 0f, fit);
                FightHudDraw.Knock(ink, odds);
                ink.Back(home);
                break;
            case FightPart.Defend:
            case FightPart.Dodge:
                FightHudDraw.Choice(ink, (FightAdvice)piece.One, piece.Part == FightPart.Dodge, piece.Part == FightPart.Defend);
                break;
            case FightPart.Advice:
                var advice = (FightAdvice)piece.One;
                FightHudDraw.Line line = piece.Look == FightLook.Sentence ? FightHudDraw.Say(advice) : FightHudDraw.Plan(advice);
                ink.Dry = true;
                float whole = FightHudDraw.Advice(ink, line);
                ink.Dry = false;
                FightInk.Spot start = ink.Go(piece.Look == FightLook.AtEnd ? -whole * .5f : 0f, 0f, piece.Room > 0f ? Math.Min(1f, ink.Room(piece.Room) / whole) : 1f);
                FightHudDraw.Advice(ink, line);
                ink.Back(start);
                break;
            case FightPart.Course:
                FightCourseDraw.Draw(ink, (FightCourse)piece.One, piece.Look != FightLook.Board, piece.Count);
                break;
            default:
                if (piece.Look == FightLook.Board) DrawBoard(ink, piece);
                else DrawShelf(ink, piece);
                break;
        }
    }

    // How long the points are in this size. When that is more than there is room for, the cards in them move closer together:
    // save says how much. ink has to be dry.
    private static float Length(FightInk ink, FightPoints points, bool attacker, bool always, float size, float room, out float save)
    {
        save = 0f;
        if (points == null) return 0f;
        float wide = FightHudDraw.Points(ink, points, attacker, always, FightHudDraw.Ground.None);
        if (wide * size <= room) return wide * size;
        save = wide - Math.Max(0f, room) / size;
        return FightHudDraw.Points(ink, points, attacker, always, FightHudDraw.Ground.None, save) * size;
    }

    // How likely the defender gets through, or is knocked out. Returns how wide it is.
    private static float Paper(FightInk ink, in FightPiece piece)
    {
        if (piece.Four is FightAdvice advice)
        {
            int percent = advice.DodgeBetter ? advice.Escape : advice.Survive;
            return FightHudDraw.Odds(ink, advice.DodgeBetter ? FightWords.Escape : FightWords.Survive, percent, -1.0, FightHudDraw.Safety(percent));
        }
        return piece.Three is FightOdds odds ? FightHudDraw.Knock(ink, odds) : 0f;
    }

    // Which cards to play, from 0 to the width it returns.
    private static float Plan(FightInk ink, FightAdvice advice)
    {
        bool dry = ink.Dry;
        FightHudDraw.Line line = FightHudDraw.Plan(advice);
        ink.Dry = true;
        float whole = FightHudDraw.Advice(ink, line) + 8f;
        ink.Dry = dry;
        FightInk.Spot home = ink.Go(whole * .5f, 0f);
        FightHudDraw.Advice(ink, line);
        ink.Back(home);
        return whole;
    }

    private static float Middle(FightInk ink, in FightPiece piece)
    {
        if (piece.Count != 1 || !(piece.Four is FightAdvice advice)) return Paper(ink, piece);
        FightInk.Spot home = ink.Go(0f, 0f, piece.Paper);
        float wide = Plan(ink, advice) * piece.Paper;
        ink.Back(home);
        return wide;
    }

    // BoardTop: how far the highest part of the board is above its middle.
    private const float Big = 1.2f, BoardHalf = 34f, BoardTop = 56f, ShelfHalf = 31f;

    private static void DrawBoard(FightInk ink, in FightPiece piece)
    {
        var attack = (FightPoints)piece.One;
        var defense = (FightPoints)piece.Two;
        ink.Dry = true;
        float paper = Middle(ink, piece), gap = paper > 0f ? paper * .5f + 26f : 30f;
        // With something beside it there is not as much room on both sides. It moves over as far as it has to.
        float most = ink.Room(piece.Room), least = piece.Left > 0f ? ink.Room(piece.Left) : most, room = (most + least) * .5f;
        FightInk.Spot measured = ink.Go(0f, 0f, Big);
        float left = Length(ink, attack, true, true, Big, room - gap - 8f, out float attackSave), right = Length(ink, defense, false, true, Big, room - gap - 8f, out float defenseSave);
        ink.Back(measured);
        ink.Dry = false;
        float half = Math.Max(left, right) + gap + 8f, shrink = Math.Min(1f, room / half);
        FightInk.Spot all = ink.Go(Math.Max(0f, (left + gap + 8f) * shrink - least) - Math.Max(0f, (right + gap + 8f) * shrink - most), 0f, shrink);
        ink.Plate(-left - gap - 8f, -BoardHalf, left + right + 2f * gap + 16f, 2f * BoardHalf, BoardHalf);
        if (paper <= 0f) ink.Rect(-1.5f, -18f, 3f, 36f, 1.5f, PanelInk.Mark);
        if (attack != null)
        {
            FightInk.Spot home = ink.Go(-gap, 4f, Big);
            FightHudDraw.Points(ink, attack, true, true, FightHudDraw.Ground.Well, attackSave);
            ink.Back(home);
        }
        if (defense != null)
        {
            FightInk.Spot home = ink.Go(gap, 4f, Big);
            FightHudDraw.Points(ink, defense, false, true, FightHudDraw.Ground.Well, defenseSave);
            ink.Back(home);
        }
        if (paper > 0f)
        {
            FightInk.Spot home = ink.Go(-paper * .5f, 0f);
            Middle(ink, piece);
            ink.Back(home);
        }
        ink.Back(all);
    }

    // The two answers beside each other, the plan for the cards, or the odds.
    private static float Core(FightInk ink, in FightPiece piece)
    {
        if (!(piece.Four is FightAdvice advice)) return Paper(ink, piece);
        bool answer = piece.Count == 1, dry = ink.Dry;
        FightInk.Spot all = ink.Go(0f, 0f, piece.Paper);
        float wide;
        if (answer)
        {
            ink.Dry = true;
            float first = FightHudDraw.Choice(ink, advice, false, true), second = advice.CanDodge ? FightHudDraw.Choice(ink, advice, true, false) : 0f;
            ink.Dry = dry;
            wide = first + second + (advice.CanDodge ? 22f : 8f);
            FightInk.Spot home = ink.Go(first + 3f, 0f);
            FightHudDraw.Choice(ink, advice, false, true);
            ink.Back(home);
            if (advice.CanDodge)
            {
                home = ink.Go(first + 19f, 0f);
                FightHudDraw.Choice(ink, advice, true, false);
                ink.Back(home);
            }
        }
        else wide = Plan(ink, advice);
        ink.Back(all);
        return wide * piece.Paper;
    }

    private static void DrawShelf(FightInk ink, in FightPiece piece)
    {
        const float Between = 8f;
        var attack = (FightPoints)piece.One;
        var defense = (FightPoints)piece.Two;
        var attackers = (List<FightState>)piece.Five;
        var defenders = (List<FightState>)piece.Six;
        ink.Dry = true;
        float core = Core(ink, piece), gap = core > 0f ? core * .5f + 20f : 26f, icon = 40f * piece.Icon, step = icon + Between;
        float leftRoom = ink.Room(piece.Left), rightRoom = ink.Room(piece.Room), attackSize = Many(attack), defenseSize = Many(defense);
        float left = Length(ink, attack, true, true, attackSize, leftRoom - gap - 8f, out float attackSave), right = Length(ink, defense, false, true, defenseSize, rightRoom - gap - 8f, out float defenseSave);
        ink.Dry = false;
        int first = Fitting(attackers, leftRoom - gap - left - 18f, step), second = Fitting(defenders, rightRoom - gap - right - 18f, step);
        float from = gap + left + Icons(attackers, first) * step + (first > 0 ? 18f : 8f), to = gap + right + Icons(defenders, second) * step + (second > 0 ? 18f : 8f);
        // The words of the game are under it, all of them. They end where the two of them stand while cards are played.
        const float Word = 186f, Rim = 3.4f;
        bool attackerReady = (piece.Rows & 1) != 0, defenderReady = (piece.Rows & 2) != 0;
        float attackerEnd = ink.Room(piece.High * FightRoom.Step - 27.2f), defenderEnd = ink.Room(piece.High * .09375f + 175.7f), half = ink.Room(Word * .5f);
        if (attackerReady) from = Math.Max(from, attackerEnd + Rim);
        if (defenderReady) to = Math.Max(to, defenderEnd + Rim);
        FightInk.Spot all = ink.Go(0f, 0f, Math.Min(1f, Math.Min(leftRoom / from, rightRoom / to)));
        ink.Plate(-from, -ShelfHalf, from + to, 2f * ShelfHalf, 15f);
        if (core <= 0f) ink.Rect(-1.5f, -18f, 3f, 36f, 1.5f, PanelInk.Mark);
        if (attack != null)
        {
            FightInk.Spot home = ink.Go(-gap, attack.Cards.Count > 0 ? 4f : 0f, attackSize);
            FightHudDraw.Points(ink, attack, true, true, FightHudDraw.Ground.Well, attackSave);
            ink.Back(home);
        }
        if (defense != null)
        {
            FightInk.Spot home = ink.Go(gap, defense.Cards.Count > 0 ? 4f : 0f, defenseSize);
            FightHudDraw.Points(ink, defense, false, true, FightHudDraw.Ground.Well, defenseSave);
            ink.Back(home);
        }
        if (first > 0) Row(ink, attackers, true, -gap - left - 12f, first, icon, step);
        if (second > 0) Row(ink, defenders, false, gap + right + 12f, second, icon, step);
        if (core > 0f)
        {
            FightInk.Spot home = ink.Go(-core * .5f, 0f);
            Core(ink, piece);
            ink.Back(home);
        }
        if (attackerReady) FightHudDraw.Ready(ink, half - attackerEnd, ShelfHalf + 1f);
        if (defenderReady) FightHudDraw.Ready(ink, defenderEnd - half, ShelfHalf + 1f);
        ink.Back(all);
    }

    // Many cards reach as far as the health of the fighters. They must not stand out above the shelf there.
    private static float Many(FightPoints points) => points != null && points.Cards.Count > 2 ? .86f : 1f;

    // How many icons there is room for, with the number of those that are left over.
    private static int Fitting(List<FightState> states, float room, float step) => !Any(states) ? 0 : (int)PanelGrid.Clamp(room / step, 1f, 6f);
    private static int Icons(List<FightState> states, int most) => states == null ? 0 : Math.Min(states.Count, most);

    private static void Row(FightInk ink, List<FightState> states, bool attacker, float x, int most, float icon, float step)
    {
        FightInk.Spot home = ink.Go(x, 0f);
        FightHudDraw.States(ink, states, attacker, most, 1, false, icon, step);
        ink.Back(home);
    }
}
