using System;
using System.Collections.Generic;
using System.Reflection;
using GameLogic;
using party.model;
using Tools;
using UI;
using UnityEngine;
using XingShuRuntime.Core;
using XingShuRuntime.Engine;
using XingShuRuntime.MatchPort;
using XingShuRuntime.Targeting;

namespace XingShuRuntime.Utilities;

/// <summary>
/// Part of the module "hero-tools", for everything that is made for one character: while Hiro fights in a co-op match it
/// shows where the match stands, who comes next, and where it goes when she falls. Her "从头开始" takes the match one step
/// back, so falling in the right fight can be worth it. In a replay, and while watching others, it is about whoever is
/// being watched.
/// It only reads what the game knows already.
/// </summary>
[DefaultExecutionOrder(122)] // After the forecast, which tells what is coming.
internal sealed class HiroCourseRuntime : MonoBehaviour
{
    internal const int Hero = 307;
    internal const float LeastSize = .6f, MostSize = 1.3f;
    private const float LookAgain = .15f;
    // Ready as long as it has a layer left: she gets up at the beginning of her next turn, and the progress goes back by 1.
    private const int Anew = 3071301;
    // Only on one map the progress stays where it is when somebody falls who has this chip.
    private const int StillChip = 50063, StillMap = 82014;

    // As long as there is only an offer to fight, nobody but the window itself knows who it is about.
    private static readonly FieldInfo Attacker = typeof(FightWindow).GetField("_AttackerData", BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public);
    private static readonly FieldInfo Defender = typeof(FightWindow).GetField("_DefenderData", BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public);

    private static HiroCourseRuntime _instance;
    private static float _size = -1f;
    private static int[] _nobody;

    private readonly PanelGuard _guard = new PanelGuard("hiro course");
    private FightCourse _course;
    private float _again;

    internal static bool IsEnabled
    {
        get => XingShuConfigService.GetBool(XingShuConfigKeys.HiroCourseEnabled, XingShuConfigKeys.HiroCourseEnabledDefault);
        set => Save(() => XingShuConfigService.SetBool(XingShuConfigKeys.HiroCourseEnabled, value));
    }

    internal static CourseStyle Style
    {
        get => XingShuConfigService.GetInt(XingShuConfigKeys.HiroCourseStyle, 0) == (int)CourseStyle.Blade ? CourseStyle.Blade : CourseStyle.Court;
        set => Save(() => XingShuConfigService.SetInt(XingShuConfigKeys.HiroCourseStyle, (int)value));
    }

    internal static float Size
    {
        get => _size >= 0f ? _size : _size = FloatingHintLayoutMath.FiniteClamp(XingShuConfigService.GetFloat(XingShuConfigKeys.HiroCourseSize, 1f), LeastSize, MostSize, 1f);
        set => Save(() => XingShuConfigService.SetFloat(XingShuConfigKeys.HiroCourseSize, _size = PanelGrid.Clamp(value, LeastSize, MostSize)));
    }

    private static void Save(System.Action change)
    {
        change();
        XingShuConfigService.Save();
        if (_instance != null) _instance._again = 0f;
    }

    public static void Install(GameObject host)
    {
        if (host == null || !LauncherModules.CanLoad(nameof(HiroCourseRuntime))) return;
        if (host.GetComponent<HiroCourseRuntime>() == null) host.AddComponent<HiroCourseRuntime>();
    }

    private void Awake()
    {
        if (_instance != null && _instance != this)
        {
            Destroy(this);
            return;
        }
        _instance = this;
    }

    private void OnDisable()
    {
        if (_course == null) return;
        _course = null;
        FightHudRuntime.ClearCourse();
    }

    private void OnDestroy()
    {
        OnDisable();
        if (_instance == this) _instance = null;
    }

    private void LateUpdate()
    {
        if (!_guard.Ready || Time.unscaledTime < _again) return;
        _again = Time.unscaledTime + LookAgain;
        try
        {
            Look();
        }
        catch (Exception ex)
        {
            _course = null;
            _guard.Report(ex);
        }
    }

    private void Look()
    {
        BattlePlayerData her = IsEnabled && PlayerPanelRows.InMatch && !PlayerPanelRows.Tutorial ? Her() : null;
        if (her == null)
        {
            if (_course != null)
            {
                _course = null;
                FightHudRuntime.ClearCourse();
            }
            return;
        }
        // The forecast may be a module that is not there. It has to hear of every event from now on.
        EventMonsterSpawnRuntime.Follow(gameObject);
        List<SpawnWave> waves = EventMonsterSpawnRuntime.Ahead(FightCourse.Ahead, out int now, out int limit);
        if (!SimpleSingletonProvider<GameLogicManager>.hasInstance) return;
        GameLogicManager logic = SimpleSingletonProvider<GameLogicManager>.inst;
        FightCourse course = waves != null && Fights(logic, her.player.Id)
            ? FightCourse.Of(now, limit, waves, Figure, Picture(CharacterHandle.GetCharacterMap(Hero, CharacterType.Hero)), Stays(logic.room.curRoomInfo, her), Has(her, Anew))
            : null;
        if (course != null) course.Style = Style;
        // Whatever looks the same has to stay the same object, or it would be drawn again every time.
        if (course == null || !course.Same(_course)) _course = course;
        FightHudRuntime.LeaveCourse(_course, Size);
    }

    // Whoever plays here, or is being watched, if that is Hiro in a co-op match.
    private static BattlePlayerData Her()
    {
        if (!SimpleSingletonProvider<GameLogicManager>.hasInstance) return null;
        GameLogicManager logic = SimpleSingletonProvider<GameLogicManager>.inst;
        RoomInfo room = logic?.room?.curRoomInfo;
        if (logic?.battle?.PlayerDatas == null || room?.info == null || room.State != Room.Types.State.Running || !room.IsPVE()) return null;
        BattlePlayerData self = logic.battle.GetSelfPlayerData();
        return self?.player?.Hero != null && self.player.Hero.HeroId == Hero ? self : null;
    }

    private static bool Fights(GameLogicManager logic, long id)
    {
        FightWindow window = SimpleSingletonProvider<UIManager>.hasInstance ? ShownNativeWindows.Find<FightWindow>(SimpleSingletonProvider<UIManager>.inst) : null;
        if (!(window?.contentPane is UIFightWindow view) || view.isDisposed) return false;
        if (view.step.selectedIndex < 2) return Is(Attacker, window, id) || Is(Defender, window, id);
        BattleFightData fight = logic.fight?.battleFightData;
        return fight != null && (fight.attackerInfo?.PlayerId == id || fight.defenderInfo?.PlayerId == id);
    }

    private static bool Is(FieldInfo side, FightWindow window, long id) => side?.GetValue(window) is BattlePlayerData who && who.player != null && who.player.Id == id;

    // The progress does not move when she falls.
    private static bool Stays(RoomInfo room, BattlePlayerData her)
    {
        if (room.MapId == StillMap && her.GetRelicIds()?.Contains(StillChip) == true) return true;
        // Neither does it for the very first time that somebody new falls.
        return her.player.Hero.Cond != null && her.player.Level <= StaticGlobalData.NEWPLAYER_PRIVILEGE_LEVEL && her.player.Hero.Cond.TotalDie == 0 && her.player.Hero.Cond.SelfDie == 0;
    }

    private static bool Has(BattlePlayerData her, int state)
    {
        Dictionary<long, Buff> buffs = her.buffContainer?._buffDict;
        if (buffs == null) return false;
        // One without any layer may still be in the list.
        foreach (KeyValuePair<long, Buff> one in buffs)
            if (one.Value != null && one.Value.BuffId == state && one.Value.Progress >= 1) return true;
        return false;
    }

    private static int[] Figure(int monster) => Picture(SpawnFigures.Picture(monster)) ?? (_nobody ??= BadgeDraw.Nobody());

    // Null as long as the game has not got it.
    private static int[] Picture(string name) => string.IsNullOrEmpty(name) ? null : PlayerHeadFigure.Get(name);
}
