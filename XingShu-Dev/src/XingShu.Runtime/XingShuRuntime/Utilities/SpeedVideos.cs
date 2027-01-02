using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using Core.Unit;
using UI;
using UnityEngine;

namespace XingShuRuntime.Utilities;

/// <summary>
/// Plays the videos the match waits for, and the backgrounds of battles, as fast as the rest of the game: from their
/// first frame on, and at most three times as fast. Endless backgrounds keep their pace, and so do videos with sound,
/// which the player cannot speed up while they run. The videos of XingShu itself look after themselves.
/// The assembly of the player is not referenced here.
/// </summary>
internal sealed class SpeedVideos
{
    private const double SayAgain = .25d;
    private const int Ready = 3, Playing = 5, ByTimeline = 3, ByHand = 4, DropMost = 10;
    private const BindingFlags Hidden = BindingFlags.Instance | BindingFlags.Static | BindingFlags.NonPublic | BindingFlags.Public;

    private static readonly Type Base = FindBase();
    private static readonly FieldInfo Everything = Base?.Assembly.GetType("CriWare.CriMonoBehaviourManager")?.GetField("criMonoBehaviourList", Hidden);
    private static readonly PropertyInfo PlayerOf = Base?.GetProperty("player", Hidden);
    private static readonly PropertyInfo DropOf = Base?.GetProperty("maxFrameDrop", Hidden);
    private static readonly PropertyInfo StatusOf = PlayerOf?.PropertyType.GetProperty("status", Hidden);
    private static readonly PropertyInfo InfoOf = PlayerOf?.PropertyType.GetProperty("movieInfo", Hidden);
    private static readonly PropertyInfo TimerOf = PlayerOf?.PropertyType.GetProperty("timerType", Hidden);
    private static readonly FieldInfo CallbackOf = PlayerOf?.PropertyType.GetField("statusChangeCallback", Hidden);
    private static readonly MethodInfo SetSpeed = PlayerOf?.PropertyType.GetMethod("SetSpeed", Hidden, null, new[] { typeof(float) }, null);
    private static readonly FieldInfo BackgroundSpeed = typeof(BattleFullScreenQuad).GetField("_trackSpeed", Hidden);
    private static readonly FieldInfo KeyOf = typeof(CriManaMovieControllerForGGraph).GetField("CurrentVideoKey", Hidden);
    private static readonly FieldInfo CustomSpeed = typeof(BattleCustomVideoQuad).GetField("speed", Hidden);

    // Previews in the hall. Being over only makes them start again.
    private static readonly HashSet<string> Previews = new HashSet<string>(StringComparer.Ordinal)
    {
        "UI.UIFashion_Button_Video", "UI.UIShowSkin_Button_Video", "UI.ActivityLightPanel",
    };

    private static readonly Dictionary<object, Film> Films = new Dictionary<object, Film>();
    private readonly List<object> _over = new List<object>();
    private int _round;

    private sealed class Film
    {
        internal object Player, Controller, Callback, Drop;
        internal Component Quad;
        internal bool Ours, OwnPace;
        internal double Pixels, SaidAt;
        internal float Speed = float.NaN;
        internal int Status, Round;
    }

    private static Type FindBase()
    {
        Type type = typeof(CriManaMovieControllerForGGraph);
        while (type != null && type.Name != "CriManaMovieMaterialBase") type = type.BaseType;
        return type;
    }

    /// <summary>Whether the speed of this video is set here. Skipping animations then only says what it wants.</summary>
    internal static bool Has(object player) => player != null && Films.TryGetValue(player, out Film film) && film.Ours;

    internal void Tick(float clock)
    {
        if (Everything == null || DropOf == null || StatusOf == null || InfoOf == null || TimerOf == null || CallbackOf == null || SetSpeed == null)
            throw new MissingMemberException("CriMana player");
        _round++;
        var all = (IList)Everything.GetValue(null);
        for (int i = 0; all != null && i < all.Count; i++)
        {
            object controller = all[i];
            if (controller == null || !Base.IsInstanceOfType(controller) || !(controller is Component host) || host == null) continue;
            object player = PlayerOf.GetValue(controller, null);
            if (player == null) continue;
            int status = Convert.ToInt32(StatusOf.GetValue(player, null));
            if (status < Ready || status > Playing) continue;
            Look(host, player, status, clock);
        }

        _over.Clear();
        foreach (KeyValuePair<object, Film> film in Films)
            if (film.Value.Round != _round) _over.Add(film.Key);
        foreach (object player in _over)
        {
            PutBack(Films[player]);
            Films.Remove(player);
        }
    }

    private void Look(Component host, object player, int status, float clock)
    {
        object callback = CallbackOf.GetValue(player);
        // The game plays one video after the other with the same player, each with a callback of its own.
        if (!Films.TryGetValue(player, out Film film) || !ReferenceEquals(film.Callback, callback))
        {
            if (film != null) PutBack(film);
            object info = InfoOf.GetValue(player, null);
            // Known a moment before the first frame.
            if (info == null) return;
            film = new Film { Player = player, Controller = host, Callback = callback, Quad = QuadOf(host) };
            film.OwnPace = IsOpeningOfFight(callback);
            film.Pixels = Pixels(info);
            film.Ours = Count(info, "numAudioStreams") == 0 && (film.Quad != null || IsWaitedFor(host, callback));
            Films[player] = film;
        }
        film.Round = _round;
        if (!film.Ours) return;
        int timer = Convert.ToInt32(TimerOf.GetValue(player, null));
        // These go along with a timeline, which has the speed already.
        if (timer == ByTimeline || timer == ByHand) return;

        bool kept = KeyOf != null && KeyOf.DeclaringType.IsInstanceOfType(host) && Engine.XingShuGameSpeed.KeepsPace(KeyOf.GetValue(host) as string);
        float speed = SpeedRules.VideoSpeed(OwnSpeed(film), kept ? 1f : clock, SkipAnimationRuntime.VideoRate(player), film.Pixels, XingShuMobileUIHelper.IsMobile);
        double now = ThinkingClock.RealSeconds();
        // The game sets the speed itself right after it has started some of them.
        if (speed == film.Speed && status == film.Status && now - film.SaidAt < SayAgain) return;
        film.Status = status;
        film.SaidAt = now;
        Say(film, speed);
        if (film.Drop != null || speed <= 1f) return;
        film.Drop = DropOf.GetValue(host, null);
        DropOf.SetValue(host, Enum.ToObject(DropOf.PropertyType, DropMost), null);
    }

    private static void Say(Film film, float speed)
    {
        film.Speed = speed;
        SetSpeed.Invoke(film.Player, new object[] { speed });
    }

    private static Component QuadOf(Component host)
    {
        if (BackgroundSpeed != null && host.GetComponent<BattleFullScreenQuad>() is BattleFullScreenQuad background && background != null) return background;
        return CustomSpeed != null && host.GetComponent<BattleCustomVideoQuad>() is BattleCustomVideoQuad custom && custom != null ? custom : null;
    }

    private static float OwnSpeed(Film film)
    {
        if (film.Quad is BattleFullScreenQuad) return (float)BackgroundSpeed.GetValue(film.Quad);
        if (film.Quad is BattleCustomVideoQuad) return (float)CustomSpeed.GetValue(film.Quad);
        return film.OwnPace ? SkipAnimationRuntime.GameRoleSpeed : 1f;
    }

    /// <summary>Somebody does something when it is over, or it is taken down then. An endless one has neither.</summary>
    private static bool IsWaitedFor(Component host, object callback)
    {
        if (host.GetType() != typeof(CriManaMovieControllerForGGraph) || host.GetComponent<CriManaMovieBridge>() != null) return false;
        object closure = (callback as Delegate)?.Target;
        if (closure == null) return false;
        if (Kept(closure, "onPlayFinished") is Delegate finished) return !Previews.Contains(Outermost(finished.Method.DeclaringType)?.FullName ?? "");
        return Kept(closure, "PlayEndImmediatelyStop") is bool stops && stops;
    }

    /// <summary>The one video that the game plays at the speed of its characters.</summary>
    private static bool IsOpeningOfFight(object callback)
    {
        object closure = (callback as Delegate)?.Target;
        return closure != null && Kept(closure, "onPlayFinished") is Delegate finished && finished.Method.Name == "CloseFightVideo";
    }

    private static Type Outermost(Type type)
    {
        while (type?.DeclaringType != null) type = type.DeclaringType;
        return type;
    }

    private static object Kept(object closure, string name) => closure.GetType().GetField(name, Hidden)?.GetValue(closure);

    private static double Count(object info, string name) => Convert.ToDouble(info.GetType().GetField(name, Hidden)?.GetValue(info) ?? throw new MissingFieldException("MovieInfo." + name));

    private static double Pixels(object info)
    {
        double each = Count(info, "framerateD");
        return Count(info, "width") * Count(info, "height") * (each > 0d ? Count(info, "framerateN") / each : 30d);
    }

    /// <summary>The same player may show the next video, and nobody sets its speed for that.</summary>
    private static void PutBack(Film film)
    {
        RestoreDrop(film);
        if (!film.Ours || float.IsNaN(film.Speed) || film.Controller is UnityEngine.Object gone && gone == null) return;
        try
        {
            float own = Math.Max(OwnSpeed(film), SkipAnimationRuntime.VideoRate(film.Player));
            if (own != film.Speed) Say(film, own);
        }
        catch { }
    }

    private static void RestoreDrop(Film film)
    {
        object drop = film.Drop;
        film.Drop = null;
        if (drop == null || film.Controller is UnityEngine.Object gone && gone == null) return;
        try { DropOf.SetValue(film.Controller, drop, null); }
        catch { }
    }

    internal void Release()
    {
        foreach (Film film in Films.Values)
        {
            if (!film.Ours || float.IsNaN(film.Speed)) continue;
            RestoreDrop(film);
            try
            {
                if (film.Controller is UnityEngine.Object gone && gone == null) continue;
                int status = Convert.ToInt32(StatusOf.GetValue(film.Player, null));
                if (status >= Ready && status <= Playing) Say(film, Math.Max(OwnSpeed(film), SkipAnimationRuntime.VideoRate(film.Player)));
            }
            catch { }
        }
        Films.Clear();
    }
}
