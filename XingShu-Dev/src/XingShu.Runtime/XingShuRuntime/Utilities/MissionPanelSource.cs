using System;
using System.Collections.Generic;
using GameLogic;
using Google.Protobuf.Collections;
using Tools;
using UI;
using UnityEngine;
using party.protocol;

namespace XingShuRuntime.Utilities;

// Reads the missions of the events that are open, and counts along during a match.
internal sealed class MissionPanelSource : IMissionNames
{
    // Events that never end are the everyday tasks and the pass. They are not what one plays a map for.
    private const double LongestDays = 200d;
    // The clues exist on this map only, and the missions do not name it.
    private const int ClueMap = 82016;
    // Nobody tells when a reward has been collected or an event has ended.
    private const float ReadAgain = 1f;

    internal readonly MissionTally Tally = new MissionTally();
    // Grows whenever something may have changed.
    internal int Version { get; private set; }

    private readonly List<MissionFact> _facts = new List<MissionFact>();
    private readonly Action _changed;
    private readonly Action<long> _died;
    private readonly Action<HeroHpChangeS2C, bool> _hurt;
    private TaskLogic _task;
    private BattleSignal _signal;
    private string _known = "";
    private float _readAt;
    private bool _dirty = true;
    private static MissionScene _scene;
    private static bool _matchScene;
    private static int _asked;

    internal MissionPanelSource()
    {
        _changed = () => _dirty = true;
        _died = Died;
        // Some get up again where they fell, and nothing else is told about those.
        _hurt = (change, fight) => { if (change != null) Died(change.PlayerId); };
    }

    private static GameLogicManager Logic =>
        SimpleSingletonProvider<GameLogicManager>.hasInstance ? SimpleSingletonProvider<GameLogicManager>.inst : null;

    // What is on the screen happens to somebody else, or has happened long ago.
    internal static string Aside
    {
        get
        {
            GameLogicManager logic = Logic;
            if (logic?.replay?.Session?.IsReplay == true) return "回放不计入进度";
            return logic?.watch != null && logic.watch.PlayerIsWatcher() ? "观战不计入进度" : "";
        }
    }

    // In every frame, whether anything is shown or not.
    internal void Tick()
    {
        GameLogicManager logic = Logic;
        Listen(logic?.task, logic?.battle?.signal);
        RoomInfo room = logic?.room?.curRoomInfo;
        if (room == null) return;
        if (Aside.Length > 0 || room.State != party.model.Room.Types.State.Running)
        {
            // One stays in the same room for the next match. After a lost connection it is still the same one.
            if (!PlayerPanelRows.InMatch || Aside.Length > 0) Tally.Enter("");
            return;
        }
        if (!PlayerPanelRows.InMatch || logic.task == null || logic.task.MissionRecordsDict.Count == 0) return;
        if (!Tally.Enter(room.Id.ToString())) return;
        foreach (MissionFact fact in Facts()) Tally.Begin(fact);
    }

    internal void Stop()
    {
        Listen(null, null);
        Tally.Enter("");
    }

    private void Listen(TaskLogic task, BattleSignal signal)
    {
        if (_task != task)
        {
            _task?.OnTaskChange?.RemoveListener(_changed);
            _task = task;
            _task?.OnTaskChange?.AddListener(_changed);
            _dirty = true;
        }
        if (_signal == signal) return;
        _signal?.deadDeal?.RemoveListener(_died);
        _signal?.playerHpChange?.RemoveListener(_hurt);
        _signal = signal;
        _signal?.deadDeal?.AddListener(_died);
        _signal?.playerHpChange?.AddListener(_hurt);
    }

    // The game calls this in the middle of its own work, and twice for most of them.
    private void Died(long id)
    {
        try
        {
            if (Aside.Length > 0 || !PlayerPanelRows.InMatch) return;
            BattlePlayerData data = Logic?.battle?.GetPlayerDataById(id);
            if (data?.player?.Hero == null || data.characterType != CharacterType.Monster) return;
            if (data.Property?.HP != null && data.Property.HP.Value > 0) Tally.Rise(id);
            else Tally.Defeat(id, data.player.Hero.HeroId);
        }
        catch (Exception ex)
        {
            Debug.LogWarning("[XingShu MissionPanel] " + ex.Message);
        }
    }

    internal List<MissionFact> Facts()
    {
        if (!_dirty && Time.unscaledTime < _readAt) return _facts;
        _dirty = false;
        _readAt = Time.unscaledTime + ReadAgain;
        _facts.Clear();
        if (_task != null && StaticConfigure.Activity != null)
            foreach (ActivityInfoConfigure info in StaticConfigure.Activity.Infos) Read(info);
        var known = new System.Text.StringBuilder();
        foreach (MissionFact fact in _facts) known.Append(fact.Id).Append(':').Append(fact.Progress).Append(':').Append(fact.Status).Append(' ');
        string now = known.ToString();
        if (now == _known) return _facts;
        _known = now;
        Version++;
        if (Tally.Playing)
            foreach (MissionFact fact in _facts) Tally.Begin(fact);
        return _facts;
    }

    private void Read(ActivityInfoConfigure info)
    {
        if (info == null || info.MissionIDs == null || info.MissionIDs.Count == 0 || info.BeginTime == null || info.EndTime == null) return;
        if (StaticConfigure.Mission?.DataDict == null) return;
        if ((info.EndTime.ToDateTime() - info.BeginTime.ToDateTime()).TotalDays > LongestDays) return;
        if (!TimeHelper.ValidityTime(info.BeginTime, info.EndTime)) return;
        foreach (int id in info.MissionIDs)
        {
            // Asking the game for one it does not have makes it complain in its log.
            if (!StaticConfigure.Mission.DataDict.TryGetValue(id, out MissionDataConfigure config)) continue;
            MissionKind kind = Kind(config.MissionConditionType);
            if (kind == MissionKind.None) continue;
            MissionData data = _task.TryGetMissionById(id);
            if (data == null || !data.ValidityTime() || !Open(config)) continue;
            _facts.Add(Fact(info.Id, kind, config, data));
        }
    }

    // Some only begin once the ones before them have been collected.
    private bool Open(MissionDataConfigure config)
    {
        if (config?.FrontID == null || StaticConfigure.Mission?.DataDict == null) return true;
        foreach (int front in config.FrontID)
            if (StaticConfigure.Mission.DataDict.TryGetValue(front, out _) && _task.TryGetMissionById(front)?.Status != MissionFact.Claimed) return false;
        return true;
    }

    private static MissionKind Kind(MissionConditionType type) => type switch
    {
        MissionConditionType.TotalMapWinTimes or MissionConditionType.TotalPvewinDifficultyTimes
            or MissionConditionType.TotalPvewinDifficultyOrHarderTimes => MissionKind.Win,
        MissionConditionType.TotalKillUnitCount or MissionConditionType.TotalTeamKillCount => MissionKind.Kill,
        MissionConditionType.TotalPvebranchWinTimes => MissionKind.Branch,
        MissionConditionType.TotalPlayDaysPve => MissionKind.CoopDays,
        MissionConditionType.TotalPlayDays or MissionConditionType.TotalValidModePlayDays => MissionKind.Days,
        MissionConditionType.TotalWinGameCount or MissionConditionType.TotalValidModeWinTimes => MissionKind.AnyWin,
        MissionConditionType.TotalMapModePlayCount or MissionConditionType.TotalValidModePlayCount => MissionKind.Plays,
        MissionConditionType.SettlementLike => MissionKind.Likes,
        MissionConditionType.MgwtpveCollectedCluesCount => MissionKind.Clues,
        _ => MissionKind.None
    };

    private static MissionFact Fact(int activity, MissionKind kind, MissionDataConfigure config, MissionData data)
    {
        var fact = new MissionFact
        {
            Id = config.Id, Event = activity, Kind = kind, Progress = data.AchieveProgress, Target = config.ParamProgress, Status = data.Status,
            Daily = config.TaskRefreshType == TaskRefreshType.Daily, Team = config.MissionConditionType != MissionConditionType.TotalKillUnitCount
        };
        if (kind == MissionKind.Clues) fact.Map = ClueMap;
        var units = new List<int>();
        RepeatedField<MissionParamType> keys = config.ParamKey;
        for (int i = 0; i < keys.Count && i < config.ParamValue.Count; i++)
        {
            int value = config.ParamValue[i];
            switch (keys[i])
            {
                case MissionParamType.Map: fact.Map = value; break;
                case MissionParamType.GameMode: fact.Mode = value; break;
                case MissionParamType.DifficultyFrom: fact.From = value; break;
                case MissionParamType.DifficultyEqual: fact.Only = value; break;
                case MissionParamType.Unit: units.Add(value); break;
            }
        }
        fact.Units = units.ToArray();
        foreach (KeyValuePair<int, int> reward in config.Reward)
        {
            if (fact.Reward.Length == 0) fact.Reward = reward.Key.GetItemInfoConfigure()?.NameID.GetLocal(UIStringType.Item) ?? "";
            if (StaticConfigure.Fashion?.AccountHeadShotDict != null && StaticConfigure.Fashion.AccountHeadShotDict.TryGetValue(reward.Key, out FashionAccountHeadShotConfigure head)) fact.Head = head.ProfilePicture;
        }
        return fact;
    }

    // ── Where one is ──

    internal static MissionScene Match()
    {
        RoomInfo room = Logic?.room?.curRoomInfo;
        if (room == null) return null;
        MissionScene scene = Known(true, room.MapId, room.MapType, room.Difficulty);
        scene.Aside = Aside;
        return scene;
    }

    // Where a room is set up, with what has been chosen so far.
    internal static MissionScene Room(int map, int mode, int difficulty)
    {
        MissionScene scene = Known(false, map, mode, difficulty);
        scene.Waiting = false;
        return scene;
    }

    // The room one is in, until the match begins.
    internal static MissionScene Waiting()
    {
        RoomInfo room = Logic?.room?.curRoomInfo;
        if (room == null) return null;
        MissionScene scene = Known(false, room.MapId, room.MapType, room.Difficulty);
        scene.Waiting = true;
        return scene;
    }

    // Asked for in every frame. A map without difficulties has none, whatever was chosen.
    private static MissionScene Known(bool match, int map, int mode, int difficulty)
    {
        if (_scene != null && _matchScene == match && _scene.Map == map && _scene.Mode == mode && _asked == difficulty) return _scene;
        MissionScene scene = Scene(map, mode, difficulty);
        scene.Match = _matchScene = match;
        _asked = difficulty;
        // The map may not have been loaded yet.
        _scene = scene.MapName.Length > 0 ? scene : null;
        return scene;
    }

    private static MissionScene Scene(int map, int mode, int difficulty)
    {
        var scene = new MissionScene { Map = map, Mode = mode };
        MapInfoConfigure info = map.GetMapDataConfigure();
        if (info == null) return scene;
        scene.MapName = Local(info.MapName, UIStringType.Map);
        foreach (int id in info.DifficultyIds)
        {
            RepeatedField<MapGameDifficultyConfigureItem> items = id.GetMapGameDifficultyItems();
            if (items == null) continue;
            foreach (MapGameDifficultyConfigureItem item in items)
            {
                if (!scene.ByDifficulty.TryGetValue(item.Index, out ICollection<int> units))
                    scene.ByDifficulty[item.Index] = units = new HashSet<int>(info.PreloadCharacterIds);
                foreach (int unit in item.PreloadCharacterIds) units.Add(unit);
            }
        }
        if (scene.ByDifficulty.Count == 0)
        {
            scene.Here = new HashSet<int>(info.PreloadCharacterIds);
            return scene;
        }
        scene.Difficulty = difficulty;
        if (scene.ByDifficulty.TryGetValue(difficulty, out ICollection<int> here)) scene.Here = here;
        return scene;
    }

    // ── Names ──

    string IMissionNames.Map(int map) => map.GetMapDataConfigure() is MapInfoConfigure info ? Local(info.MapName, UIStringType.Map) : "";
    string IMissionNames.Mode(int mode) => mode.GetGameModeInfoConfigure() is GameModeInfoConfigure info ? Local(info.NameID, UIStringType.GameMode) : "";
    string IMissionNames.Difficulty(int difficulty) =>
        difficulty.GetChoosingTimeLimitDifficultyConfigure() is ChoosingTimeLimitdifficultyConfigure info ? Local(info.DescriptionID, UIStringType.ChoosingTimeLimit) : "";
    string IMissionNames.Monster(int monster, int difficulty) => CharacterHandle.GetCharacterName(monster, difficulty) ?? "";

    private static string Local(int id, UIStringType type) => id.GetLocal(type) ?? "";

    internal static string Avatar(int monster) =>
        StaticConfigure.Monster?.InfoDict != null && StaticConfigure.Monster.InfoDict.TryGetValue(monster, out MonsterInfoConfigure info) ? info.CharacterMap ?? "" : "";
}
