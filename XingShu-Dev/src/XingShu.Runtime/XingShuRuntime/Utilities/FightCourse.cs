using System;
using System.Collections.Generic;
using XingShuRuntime.Targeting;

namespace XingShuRuntime.Utilities;

// One point of the progress of a match, and what comes with it.
internal sealed class CourseStep
{
    internal int At, Turns;
    // The last one: there the match is lost.
    internal bool End;
    internal readonly List<SpawnWave> Waves = new List<SpawnWave>();
    // The pixel figures of those who come, as far as there is room, and how many come besides them.
    internal readonly List<int[]> Figures = new List<int[]>();
    internal int More;

    internal bool Comes => Waves.Count > 0;

    // Besides those shown somebody comes of whom nobody can say who it is.
    internal bool Others
    {
        get
        {
            if (Figures.Count == 0) return false;
            foreach (SpawnWave wave in Waves)
                if (wave.Faces.Count == 0) return true;
            return false;
        }
    }

    internal bool Same(CourseStep other)
    {
        if (At != other.At || Turns != other.Turns || End != other.End || More != other.More || Waves.Count != other.Waves.Count || Figures.Count != other.Figures.Count) return false;
        for (int i = 0; i < Waves.Count; i++)
            if (Waves[i].EventId != other.Waves[i].EventId) return false;
        for (int i = 0; i < Figures.Count; i++)
            if (!ReferenceEquals(Figures[i], other.Figures[i])) return false;
        return true;
    }
}

// How it looks. Both come from the story Hiro is from.
internal enum CourseStyle
{
    // The windows of the court over its rail. She holds up her verdict: falling now is right, or it is not.
    Court,
    // The blade of stained glass she objects with. Where somebody comes, it is shattered.
    Blade
}

// Where the match stands while somebody fights, and where it goes when he falls: that takes it one step further at once.
internal sealed class FightCourse
{
    // How many steps are shown after the present one.
    internal const int Ahead = 4;
    private const int MostFigures = 3;

    internal int Limit;
    internal CourseStyle Style;
    // The figure of the player who may fall.
    internal int[] Who;
    // He may fall, and the match stays where it is.
    internal bool Stays;
    // He gets up again at the beginning of his next turn, and takes the match one step back.
    internal bool Returns;
    // The first one is the present one.
    internal readonly List<CourseStep> Steps = new List<CourseStep>();

    internal int Now => Steps[0].At;
    internal CourseStep Next => Steps[1];
    // Falling now brings the next wave, or the end.
    internal bool Harms => !Stays && (Next.Comes || Next.End);

    // Null when there is nothing ahead. figure: of a monster, never null.
    internal static FightCourse Of(int now, int limit, IReadOnlyList<SpawnWave> waves, Func<int, int[]> figure, int[] who, bool stays, bool returns)
    {
        if (limit <= 0 || now < 0 || now >= limit) return null;
        var course = new FightCourse { Limit = limit, Who = who, Stays = stays, Returns = returns };
        for (int turns = 0; turns <= Ahead && now + turns <= limit; turns++)
        {
            var step = new CourseStep { At = now + turns, Turns = turns, End = now + turns == limit };
            // What has come with the present one is there already.
            for (int i = 0; turns > 0 && !step.End && i < waves.Count; i++)
                if (waves[i].Turns == turns) step.Waves.Add(waves[i]);
            Crowd(step, figure);
            course.Steps.Add(step);
        }
        return course;
    }

    // Everybody, when there is room for that. Otherwise one of each kind comes first.
    private static void Crowd(CourseStep step, Func<int, int[]> figure)
    {
        int all = 0;
        foreach (SpawnWave wave in step.Waves)
            foreach (SpawnFace face in wave.Faces) all += Math.Max(1, face.Count);
        foreach (SpawnWave wave in step.Waves)
        {
            foreach (SpawnFace face in wave.Faces)
            {
                for (int i = all <= MostFigures ? Math.Max(1, face.Count) : 1; i > 0 && step.Figures.Count < MostFigures; i--)
                    step.Figures.Add(figure(face.MonsterId));
            }
        }
        step.More = all - step.Figures.Count;
    }

    // The same in another style.
    internal FightCourse In(CourseStyle style)
    {
        var other = new FightCourse { Limit = Limit, Style = style, Who = Who, Stays = Stays, Returns = Returns };
        other.Steps.AddRange(Steps);
        return other;
    }

    // Looks the same: then it does not have to be drawn again.
    internal bool Same(FightCourse other)
    {
        if (other == null || Limit != other.Limit || Style != other.Style || Stays != other.Stays || Returns != other.Returns || !ReferenceEquals(Who, other.Who) || Steps.Count != other.Steps.Count) return false;
        for (int i = 0; i < Steps.Count; i++)
            if (!Steps[i].Same(other.Steps[i])) return false;
        return true;
    }
}
