using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using Core.Net;
using XingShuRuntime.Core;
using XingShuRuntime.MatchPort;
using Core.Scene;
using GameLogic;
using Tools;
using UnityEngine;
using party.model;
using party.protocol;

namespace XingShuRuntime.Utilities;

public sealed class BattleStatsOverlay : MonoBehaviour
{
	private const string EnabledKey = XingShuConfigKeys.MatchObserveEnabled;

	private readonly MatchLedger _ledger = new MatchLedger();
	private readonly LastSettlementCache _lastSettlement = new LastSettlementCache();
	private readonly HealingSourceMap _healingSources = new HealingSourceMap();
	private readonly SupportSynergyLedger _synergy = new SupportSynergyLedger();
	private readonly Queue<object> _synergyAttrSeen = new Queue<object>();

	internal readonly HashSet<long> _live = new HashSet<long>();

	private BattleLogic _battle;

	private Signal<HeroHpChangeS2C, bool> _hp;

	private Action<HeroHpChangeS2C, bool> _hpListener;

	private long _generation;

	private bool _enabled;

	private bool _userWantsWidget;

	private bool _isWidgetShowing;

	private bool _lastHadBattleContext;

	private bool _hpAttached;
	private bool _settled;
	// When the match ended, in seconds as the server has it.
	private long _finished;
	// The state of the room that has been looked at last. It is only true for the moment it arrives.
	private Room _looked;
	private readonly Queue<object> _goldSeen = new Queue<object>();
	private readonly Queue<object> _skillTransferSeen = new Queue<object>();
	private long _skillTransferSeq;
	private RPCAsyncResult _healingRpc;
	private Action<RPCAsyncResult> _healingListener;
	private double _nextHealingSync, _healingDeadline;
	private double _lastHealingClock = ThinkingClock.RealSeconds(), _healingClock;
	private int _healingSlot;
	private readonly HashSet<long> _healingConfirmed = new HashSet<long>();
	private readonly Queue<long> _healingRefresh = new Queue<long>();
	private readonly HashSet<long> _healingQueued = new HashSet<long>();
	private readonly Dictionary<long, int> _healingLastValues = new Dictionary<long, int>();
	private GetHeroInfoS2C _healingReply;
	private long _healingRequestPlayer, _healingRequestGeneration;
	private string _healingRequestKey;
	private bool _healingEffectRefresh;

	private float _nextBind;

	private DateTime _observedSince;

	private string _state = "等待有效对局";

	private readonly StatsBoardView _board = new StatsBoardView();

	private readonly StatsReportView _report = new StatsReportView();

	private readonly PanelGuard _boardGuard = new PanelGuard("StatsBoard"), _reportGuard = new PanelGuard("StatsReport");

	// What both of them show.
	private StatsBoardData _numbers;

	private bool _drawn;

	private float _nextRefresh;

	private int _mask;

	public static BattleStatsOverlay Instance { get; private set; }

	internal MatchLedger Ledger => _ledger;

	internal static StatsWidgetFrame GetCurrentFrame()
	{
		if (Instance == null)
		{
			return null;
		}
		bool hasContext = Context(out _, out _, out var key, true);
		var retained = Instance._lastSettlement.Read(CurrentAccountId(), hasContext ? key : null);
		if (!HasActiveBattleContext && retained != null) return retained;
		return StatsWidgetPresenter.Build(Instance._ledger, Instance._live, Instance._enabled, Instance._observedSince, Instance.WidgetDetails());
	}

	private static long CurrentAccountId()
	{
		try
		{
			var account = SimpleSingletonProvider<GameLogicManager>.hasInstance ? SimpleSingletonProvider<GameLogicManager>.inst.account : null;
			return account != null && account.online ? account.GetPlayerID() : 0;
		}
		catch { return 0; }
	}

	internal static bool IsObserving
	{
		get => Instance != null && Instance._enabled;
		set
		{
			if (Instance != null)
			{
				Instance.SetObserving(value);
			}
		}
	}

	// Whether or not anything is counted in it.
	internal static bool IsInMatch => Context(out _, out _, out _, true);

	internal static bool HasActiveBattleContext
	{
		get
		{
			if (Instance == null || !Instance._enabled)
			{
				return false;
			}
			if (!Context(out RoomInfo room, out BattleLogic battle, out string key))
			{
				return Instance._settled && Context(out _, out var settledBattle, out var settledKey, true) &&
					Instance._ledger.Key == settledKey && Instance._battle == settledBattle;
			}
			if (Instance._ledger == null || Instance._ledger.Key == null || Instance._ledger.Key != key || Instance._battle != battle)
			{
				return false;
			}
			return true;
		}
	}

	internal static bool AutoShowPreference
	{
		get
		{
			if (Instance != null)
			{
				return Instance._userWantsWidget;
			}
			return XingShuConfigService.GetBool(XingShuConfigKeys.StatsWidgetAutoShow, XingShuConfigKeys.StatsWidgetAutoShowDefault);
		}
		set
		{
			if (Instance != null)
			{
				Instance._userWantsWidget = value;
				if (HasActiveBattleContext)
				{
					Instance._isWidgetShowing = value;
				}
				else
				{
					Instance._isWidgetShowing = false;
				}
			}
			XingShuConfigService.SetBool(XingShuConfigKeys.StatsWidgetAutoShow, value);
			XingShuConfigService.Save();
		}
	}

	internal static bool UserWantsWidget
	{
		get => AutoShowPreference;
		set => AutoShowPreference = value;
	}

	internal static bool IsFloatingHudVisible
	{
		get => AutoShowPreference;
		set => AutoShowPreference = value;
	}

	internal static bool IsWidgetActuallyShowing
	{
		get => Instance != null && Instance._isWidgetShowing && HasActiveBattleContext;
	}

	// Behind the settings, while they are open.
	internal static bool IsBoardInSight => Instance != null && Instance._board.InSight;

	internal static bool IsReportOpen => Instance != null && Instance._report.Open;

	internal static void RefreshWidgetPreferences()
	{
		MatchEconomyPanel.RefreshAppearance();
	}

	private string WidgetDetails()
	{
		StringBuilder stringBuilder = new StringBuilder();
		stringBuilder.Append(_state).Append("\n对局键：").Append(_ledger.Key ?? "—");
		stringBuilder.Append("\nHP：").Append(_hpAttached ? "已连接" : "未连接");
		stringBuilder.Append("\n治疗：合作模式累计已确认有效回血；来源不全显示 ≥、评分显示 ≈；结算按服务器校准");
		stringBuilder.Append("\n步数：").Append(MovementBridge.Status).Append("；未确认 ")
			.Append(MovementBridge.Unconfirmed);
		stringBuilder.Append("\n转账：").Append(TransferBridge.Status);
		stringBuilder.Append("\n击倒指 HP 归零，不代表永久消灭。\n— 是未知来源，不是 0；大数仅在挂件中缩写。");
		foreach (string issue in _ledger.Issues)
		{
			stringBuilder.Append("\n· ").Append(issue);
		}
		return stringBuilder.ToString();
	}

	private void LateUpdate()
	{
		if (!HasActiveBattleContext)
		{
			PutAway();
			return;
		}
		_drawn = true;
		if (_numbers == null || Time.unscaledTime >= _nextRefresh)
		{
			_nextRefresh = Time.unscaledTime + 0.25f;
			_numbers = StatsBoardSource.Read(StatsWidgetPresenter.Build(_ledger, _live, _enabled, _observedSince, null));
			_mask = XingShuRuntime.UI.XingShuStatsMetricsPanel.ReadMask();
		}
		if (_boardGuard.Ready)
		{
			try
			{
				if (_isWidgetShowing && (_board.Stays || StatsBoardSource.BoardShown)) _board.Tick(_numbers, _mask);
				else _board.Hide();
			}
			catch (Exception ex)
			{
				_boardGuard.Report(ex);
				_board.Clear();
			}
		}
		if (_reportGuard.Ready)
		{
			try
			{
				_report.Tick(_numbers, _finished);
			}
			catch (Exception ex)
			{
				_reportGuard.Report(ex);
				_report.Clear();
			}
		}
	}

	// The match is over, or nobody counts any more.
	private void PutAway()
	{
		if (!_drawn) return;
		_drawn = false;
		_numbers = null;
		_board.Clear();
		_report.Clear();
		StatsRuler.Forget();
	}

	public static void Install(GameObject host)
	{
		XingShu.Cards.CharacterEmoteRuntimeBridge.EnsureInstalled();
		if (!(host == null))
		{
			if (host.GetComponent<BattleStatsOverlay>() == null)
			{
				host.AddComponent<BattleStatsOverlay>();
			}
			AssistBall.RegisterAction("battle_stats", "对局统计", ToggleWindow, 30, "三种样式可切换 · 大小和位置可调 · 结算后有本局战报", "统计", () => Instance != null && Instance._enabled);
		}
	}

	public static void ToggleWindow()
	{
		if (Instance != null)
		{
			if (HasActiveBattleContext)
			{
				Instance._isWidgetShowing = !Instance._isWidgetShowing;
			}
			else
			{
				XingShuRuntime.UI.XingShuUICenter.OpenBattleStatsPage();
			}
		}
		else
		{
			XingShuRuntime.UI.XingShuUICenter.OpenBattleStatsPage();
		}
	}

	private void Awake()
	{
		Instance = this;
		XingShu.Cards.CharacterEmoteRuntimeBridge.EnsureInstalled();
		_enabled = XingShuConfigService.GetBool(XingShuConfigKeys.MatchObserveEnabled, XingShuConfigKeys.MatchObserveEnabledDefault);
		_userWantsWidget = XingShuConfigService.GetBool(XingShuConfigKeys.StatsWidgetAutoShow, XingShuConfigKeys.StatsWidgetAutoShowDefault);
	}

	internal static bool Context(out RoomInfo room, out BattleLogic battle, out string key, bool includeSettlement = false)
	{
		room = null;
		battle = null;
		key = null;
		if (!SimpleSingletonProvider<GameLogicManager>.hasInstance || SimpleSingletonProvider<GameLogicManager>.inst == null)
		{
			return false;
		}
		if (!SimpleSingletonProvider<SceneManager>.hasInstance || SimpleSingletonProvider<SceneManager>.inst == null || SimpleSingletonProvider<SceneManager>.inst.currentType == null || SimpleSingletonProvider<SceneManager>.inst.currentType.Value != SceneType.Battle)
		{
			return false;
		}
		GameLogicManager inst = SimpleSingletonProvider<GameLogicManager>.inst;
		room = ((inst.room == null) ? null : inst.room.curRoomInfo);
		battle = inst.battle;
		if (room == null || room.info == null || (!includeSettlement && room.State != Room.Types.State.Running) || room.info.Id <= 0 || room.info.StartTime <= 0 || battle == null)
		{
			return false;
		}
		key = room.info.Id.ToString(CultureInfo.InvariantCulture) + "/" + room.info.StartTime.ToString(CultureInfo.InvariantCulture);
		return true;
	}

	private bool SameContext(BattleLogic battle, string key, long generation)
	{
		if (_enabled && !_settled && generation == _generation && Context(out var _, out var battle2, out var key2) && battle == battle2)
		{
			return key == key2;
		}
		return false;
	}

	private void Update()
	{
		// Invalidate on logout/account changes even while the statistics page is
		// closed, so signing back in cannot resurrect another session's snapshot.
		_lastSettlement.Read(CurrentAccountId(), null);
		bool hasBattle = HasActiveBattleContext;
		if (hasBattle != _lastHadBattleContext)
		{
			if (hasBattle)
			{
				if (_userWantsWidget)
				{
					_isWidgetShowing = true;
				}
			}
			else
			{
				_isWidgetShowing = false;
			}
			_lastHadBattleContext = hasBattle;
		}

		if (!_enabled)
		{
			return;
		}
		try
		{
			if (!Context(out var room, out var battle, out var key))
			{
				if (_settled && HasActiveBattleContext) return;
				if (_ledger.Key != null)
				{
					ResetObservation();
				}
				_state = "等待有效对局（不读取旧缓存或离线历史）";
				return;
			}
			bool again = false, fresh = false;
			var soFar = _settled || ReferenceEquals(room.info, _looked) ? null : MatchSoFar.Read(room.info, BattleConfig.IsPVE(room.MapType));
			// Going back within a round of a replay shows as well: all of it is about to come once more.
			if (_ledger.Key != key || _battle != battle || !_settled && !_ledger.Follow(room.Round, IsReplay)
				|| soFar != null && IsReplay && _ledger.Beyond(soFar))
			{
				_lastSettlement.Read(CurrentAccountId(), key);
				bool num = again = _ledger.Key == key;
				fresh = true;
				ResetObservation();
				_battle = battle;
				_ledger.Clear(key);
				_ledger.Late = num || room.Round > 1;
				_healingSources.Clear(key);
				_synergy.Clear(key, BattleConfig.IsPVE(room.MapType));
				_synergyAttrSeen.Clear();
				_observedSince = DateTime.Now;
				_nextBind = 0f;
			}
			if (_settled) return;
			MovementBridge.Pump();
			if (Time.unscaledTime >= _nextBind)
			{
				_nextBind = Time.unscaledTime + 0.5f;
				ReadRoster(room);
				BindHp(battle, key);
				bool num2 = MovementBridge.Attach();
				bool flag = TransferBridge.Attach();
				if (!num2)
				{
					_ledger.Issue("步数来源不可用");
				}
				if (!flag)
				{
					_ledger.Issue("转账来源不可用");
				}
				foreach (MatchLedger.Row value in _ledger.Rows.Values)
				{
					value.HpReady |= _hpAttached;
					value.ActualDamageReady |= _hpAttached;
					value.TransferReady |= flag;
					value.MetricsReady = _hpAttached && flag;
				}
			}
			SyncHealing(battle, key);
			if (MovementBridge.Available)
			{
				foreach (KeyValuePair<long, long> total in MovementBridge.Totals)
				{
					if (_live.Contains(total.Key))
					{
						_ledger.Movement(key, total.Key, total.Value);
					}
				}
			}
			if (MovementBridge.Incomplete)
			{
				_ledger.Issue("部分移动未确认");
			}
			TransferBridge.Drain(delegate(string eventKey, string id, long sender, long recipient, long amount)
			{
				if (_live.Contains(sender) && _live.Contains(recipient))
				{
					_ledger.Transfer(eventKey, id, sender, recipient, amount);
				}
			});
			if (TransferBridge.Incomplete)
			{
				_ledger.Issue("部分转账无法唯一确认");
			}
			if ((soFar == null || !CatchUp(room, key, soFar, fresh)) && again)
			{
				_ledger.Issue("同局采集对象更换：已重新开始观察，不拼接缺口");
			}
			_state = "统计开始观察后已确认的事件，中途进入时加上服务器给出的整局累计；非服务器整局结算";
		}
		catch (Exception ex)
		{
			_ledger.Issue("来源异常: " + ex.GetType().Name);
			_state = "统计不完整，详见来源诊断";
		}
	}

	// Goes on from what the server has counted, whenever it has sent the whole room. The game holds back what
	// happens after it until the board is set up. Returns whether everybody was in it.
	private bool CatchUp(RoomInfo room, string key, Dictionary<long, MatchLedger.SoFar> soFar, bool fresh)
	{
		_looked = room.info;
		int found = _ledger.CatchUp(key, soFar, _live, fresh);
		_nextRefresh = 0f;
		XingShu.Runtime.XingShuRuntimeHost.LogLifecycle("[Stats] Counted by the server so far: players=" + found + "/" + _live.Count + ", round=" + room.Round +
			", late=" + _ledger.Late + ", watching=" + (SimpleSingletonProvider<GameLogicManager>.inst.watch?.PlayerIsWatcher() == true) + ", replay=" + IsReplay);
		return found > 0 && found == _live.Count;
	}

	private void SyncHealing(BattleLogic battle, string key)
	{
		// The game's hero-info reply supplies TreatmentScore directly. Stagger the
		// four public participant reads: at most one request every three real seconds.
		// Unity's unscaled clock and Stopwatch can both be accelerated on Windows.
		double clock = ThinkingClock.RealSeconds();
		_healingClock += Math.Max(0d, clock - _lastHealingClock);
		_lastHealingClock = Math.Max(_lastHealingClock, clock);
		double now = _healingClock;
		if (_healingRpc != null)
		{
			if (_healingRpc.keepWaiting && now < _healingDeadline) return;
			DetachHealing();
		}
		if (now < _nextHealingSync || !MonoSingletonProvider<NetManager>.hasInstance ||
			!MonoSingletonProvider<NetManager>.inst.IsConnected) return;
		MatchLedger.Row selected = null;
		while (_healingRefresh.Count > 0 && selected == null)
		{
			long pending = _healingRefresh.Dequeue();
			_healingQueued.Remove(pending);
			MatchLedger.Row row;
			if (_live.Contains(pending) && _ledger.Rows.TryGetValue(pending, out row)) selected = row;
		}
		bool effectRefresh = selected != null;
		for (int offset = 0; offset < 4 && selected == null; offset++)
		{
			int slot = (_healingSlot + offset) % 4;
			foreach (var row in _ledger.Rows.Values)
				if (row.Slot == slot && _live.Contains(row.Id)) { selected = row; break; }
		}
		_nextHealingSync = now + 3d;
		if (selected == null) return;
		_healingSlot = (selected.Slot + 1) % 4;
		long playerId = selected.Id, generation = _generation;
		var playerData = battle.GetPlayerDataById(playerId);
		if (playerData == null) return;
		_healingReply = null;
		_healingRequestPlayer = playerId;
		_healingRequestGeneration = generation;
		_healingRequestKey = key;
		_healingEffectRefresh = effectRefresh;
		var rpc = battle.RequestGetHeroInfoC2S(playerId);
		if (rpc == null) { _ledger.Issue("服务器治疗统计请求暂不可用"); return; }
		_healingRpc = rpc;
		_healingDeadline = now + 12d;
		_healingListener = result => {
			try
			{
				if (!ReferenceEquals(_healingRpc, result) || !SameContext(battle, key, generation)) return;
				// Read the typed reply observed at the official handler for this in-flight
				// participant request. Completion alone does not prove the cached field
				// was populated; a default zero must not masquerade as a fresh reply.
				var reply = _healingReply;
				if (result.errId == 0 && reply != null && reply.PlayerId == playerId &&
					_healingRequestKey == key && _healingRequestGeneration == generation &&
					ReferenceEquals(battle.GetPlayerDataById(playerId), playerData) &&
					SimpleSingletonProvider<GameLogicManager>.inst.room.roomController != null &&
					SimpleSingletonProvider<GameLogicManager>.inst.room.roomController.roomStateType == RoomStateType.RUNNING)
				{
					bool authoritative = !BattleConfig.IsPVE(SimpleSingletonProvider<GameLogicManager>.inst.room.curRoomInfo.MapType);
					_ledger.ServerHealing(key, playerId, reply.TreatmentScore, authoritative);
					int previous;
					bool first = _healingConfirmed.Add(playerId);
					if (first || effectRefresh || !_healingLastValues.TryGetValue(playerId, out previous) || previous != reply.TreatmentScore)
						XingShu.Runtime.XingShuRuntimeHost.LogLifecycle(
							"[Stats] Typed hero-info healing observed: slot=" + (selected.Slot + 1) + ", healing=" + reply.TreatmentScore + ", authoritative=" + authoritative +
							", effectRefresh=" + effectRefresh + ", cached=" + playerData.TreatmentScore);
					_healingLastValues[playerId] = reply.TreatmentScore;
				}
				else _ledger.Issue("服务器治疗统计暂未返回，保留已确认数据");
			}
			catch (Exception ex) { _ledger.Issue("治疗统计回包暂不可用: " + ex.GetType().Name); }
		};
		rpc.OnFinished.AddOnce(_healingListener);
		if (!rpc.keepWaiting) { rpc.OnFinished.RemoveListener(_healingListener); _healingListener(rpc); }
	}

	private void QueueHealingRefresh(long id)
	{
		if (_live.Contains(id) && _healingQueued.Add(id)) _healingRefresh.Enqueue(id);
	}

	private void DetachHealing()
	{
		if (_healingRpc != null && _healingListener != null) _healingRpc.OnFinished.RemoveListener(_healingListener);
		_healingRpc = null;
		_healingListener = null;
		_healingReply = null;
		_healingRequestPlayer = 0;
		_healingRequestKey = null;
		_healingEffectRefresh = false;
	}

	// Observes the decoded protocol message before the official handler applies it.
	// The patch checks errId == 0 and leaves the original handler unchanged.
	public static void ObserveHeroInfo(GetHeroInfoS2C message)
	{
		try
		{
			var instance = Instance;
			if (message == null || instance == null || instance._healingRequestPlayer != message.PlayerId ||
				!instance.SameContext(instance._battle, instance._healingRequestKey, instance._healingRequestGeneration)) return;
			instance._healingReply = message;
			MatchLedger.Row row;
			if (!instance._ledger.Rows.TryGetValue(message.PlayerId, out row)) return;
			int previous;
			if (instance._healingEffectRefresh || !instance._healingLastValues.TryGetValue(message.PlayerId, out previous) || previous != message.TreatmentScore)
				XingShu.Runtime.XingShuRuntimeHost.LogLifecycle("[Stats] Typed hero-info reply: slot=" + (row.Slot + 1) +
					", healing=" + message.TreatmentScore + ", damage=" + message.TotalDamage + ", kills=" + message.KillCount +
					", deaths=" + message.TotalDie + ", taken=" + message.TotalInjured);
		}
		catch (Exception ex) { Debug.LogWarning("[XingShu Stats] Hero-info observation: " + ex.GetType().Name); }
	}

	public static void ObserveCardOrSkillUse(UseEffectCardS2C model)
	{
		try
		{
			var instance = Instance;
			if (instance == null || model == null || instance._settled || !instance._enabled ||
				!Context(out var room, out var battle, out var key) || instance._battle != battle || instance._ledger.Key != key) return;
			if (!BattleConfig.IsPVE(room.MapType)) return;
			long[] targets = null;
			if (model.TargetIds != null && model.TargetIds.Count > 0)
			{
				targets = new long[model.TargetIds.Count];
				for (int i = 0; i < targets.Length; i++) targets[i] = model.TargetIds[i];
			}
			instance._synergy.RecordCardOrSkillCast(model.PlayerId, model.UseSkill ? 0 : model.CardId, model.UseSkill ? model.SkillId : 0, targets);
		}
		catch (Exception) { }
	}

	public static void ObserveSelectCardOffer(long actor, long targetPid, int skillId)
	{
		try
		{
			var instance = Instance;
			if (instance == null || instance._settled || !instance._enabled ||
				!Context(out var room, out var battle, out var key) || instance._battle != battle || instance._ledger.Key != key) return;
			if (!BattleConfig.IsPVE(room.MapType)) return;
			instance._synergy.RecordSelectCardOffer(actor, targetPid, skillId);
		}
		catch (Exception) { }
	}

	public static void ObserveRoundStart(int round)
	{
		try
		{
			var instance = Instance;
			if (instance == null || round <= 1 || instance._settled || !instance._enabled ||
				!Context(out var room, out var battle, out var key) || instance._battle != battle || instance._ledger.Key != key) return;
			if (!BattleConfig.IsPVE(room.MapType)) return;
			instance._synergy.RecordRoundBankAura(round, instance._live, pid => CountRelic(battle, pid, SupportSynergyLedger.ChipBankUnlimited));
			instance.SyncSynergyToLedger();
		}
		catch (Exception) { }
	}

	private static BattlePlayerData FindPlayerData(BattleLogic battle, long pid)
	{
		var list = battle?.PlayerDatas;
		if (list == null) return null;
		for (int i = 0; i < list.Count; i++)
		{
			var bpd = list[i];
			if (bpd != null && bpd.player != null && bpd.player.Id == pid) return bpd;
		}
		return null;
	}

	private static int CountRelic(BattleLogic battle, long pid, int relicId)
	{
		var bpd = FindPlayerData(battle, pid);
		if (bpd == null) return 0;
		var relics = bpd.GetRelicIds();
		if (relics == null) return 0;
		int count = 0;
		for (int i = 0; i < relics.Count; i++) if (relics[i] == relicId) count++;
		return count;
	}

	private static int KnifeCount(BattleLogic battle, long pid)
		=> CountRelic(battle, pid, SupportSynergyLedger.ChipKnifeBasic) + CountRelic(battle, pid, SupportSynergyLedger.ChipKnifeSharp);

	private static int KnifeFlatAtk(BattleLogic battle, long pid)
	{
		int flat = 0;
		if (CountRelic(battle, pid, SupportSynergyLedger.ChipKnifeBasic) > 0) flat += 2;
		if (CountRelic(battle, pid, SupportSynergyLedger.ChipKnifeSharp) > 0) flat += 4;
		return flat;
	}

	private void SyncSynergyToLedger()
	{
		foreach (var kv in _ledger.Rows)
		{
			var sum = _synergy.GetSummary(kv.Key);
			if (sum != null && sum.Points > 0)
			{
				kv.Value.SupportPoints = sum.Points;
				kv.Value.SupportEquivAtk = sum.EquivAtk;
				kv.Value.SupportSummary = sum.CompactText();
			}
		}
	}

	private void ObserveSynergyUpdate(RoomInfo room, BattleLogic battle, string key, UpdateHeroAttrS2C message)
	{
		if (room == null || battle == null || message == null || message.EffectDatas == null || !BattleConfig.IsPVE(room.MapType)) return;
		if (_synergy.Key != key) _synergy.Clear(key, true);
		foreach (var seen in _synergyAttrSeen) if (ReferenceEquals(seen, message)) return;
		_synergyAttrSeen.Enqueue(message);
		if (_synergyAttrSeen.Count > 128) _synergyAttrSeen.Dequeue();

		if (battle.PlayerDatas != null)
		{
			for (int i = 0; i < battle.PlayerDatas.Count; i++)
			{
				var bpd = battle.PlayerDatas[i];
				if (bpd == null || bpd.player == null || !_live.Contains(bpd.player.Id)) continue;
				int hc = bpd.cardContainer != null ? bpd.cardContainer.CardCount : 0;
				int atk = bpd.Property != null ? bpd.Property.ATK.Value : 0;
				int def = bpd.Property != null ? bpd.Property.DEF.Value : 0;
				_synergy.SyncPlayerBaseline(bpd.player.Id, hc, atk, def);
			}
		}

		_synergy.NextSeq();
		long actor = message.PlayerId;
		int causeS = message.Cause != null ? (int)message.Cause.S : 0;
		long causeId = message.Cause != null ? message.Cause.Id : 0;
		Func<long, bool> isLive = _live.Contains;

		foreach (var effect in message.EffectDatas)
		{
			if (effect == null) continue;
			long tgt = effect.PlayerId != 0 ? effect.PlayerId : actor;

			if (effect.Buff != null && effect.Buff.Buff != null && effect.Buff.Buff.BuffId > 0)
			{
				var b = effect.Buff.Buff;
				int bsS = b.Source != null ? (int)b.Source.S : 0;
				int bsId = b.Source != null ? b.Source.Id : 0;
				_synergy.RecordBuffChange(actor, tgt, (int)effect.Buff.Op, b.UniqueId, b.BuffId, causeS, causeId, bsS, bsId, isLive);
			}
			if (effect.Atk != null && _live.Contains(tgt))
			{
				_synergy.RecordAtkDefDelta(actor, tgt, causeS, causeId, true, effect.Atk.CurrAtk, isLive);
			}
			if (effect.Def != null && _live.Contains(tgt))
			{
				_synergy.RecordAtkDefDelta(actor, tgt, causeS, causeId, false, effect.Def.CurrDef, isLive);
			}
			if (effect.Card != null && effect.Card.Cards != null && _live.Contains(tgt))
			{
				int tgtHero = _ledger.Rows.TryGetValue(tgt, out var tr) ? tr.HeroId : 0;
				_synergy.RecordCardHandSize(actor, tgt, effect.Card.Cards.Count, causeS, causeId, tgtHero, isLive);
			}
			if (effect.CureNum != null && effect.CureNum.ChangeNum > 0 && _live.Contains(tgt))
			{
				_synergy.RecordCureChange(actor, tgt, effect.CureNum.ChangeNum, causeS, causeId, KnifeCount(battle, tgt), isLive);
			}
			if (effect.SalaryNum != null && effect.SalaryNum.ChangeNum > 0 && _live.Contains(tgt))
			{
				_synergy.RecordStarlight(actor, tgt, effect.SalaryNum.ChangeNum, causeS, causeId, isLive);
			}
			if (effect.CounterNum != null && effect.CounterNum.ChangeNum > 0 && _live.Contains(tgt))
			{
				_synergy.RecordCounterGiven(actor, tgt, effect.CounterNum.ChangeNum, causeS, causeId, isLive);
			}
			if (effect.ModifyNum != null && effect.ModifyNum.ChangeNum < 0 && _live.Contains(tgt))
			{
				_synergy.RecordModifyCleanse(actor, tgt, effect.ModifyNum.ChangeNum, causeS, causeId, isLive);
			}
			if (effect.UniqueNum != null && effect.UniqueNum.ChangeNum > 0 && _live.Contains(tgt))
			{
				_synergy.RecordMindGiven(actor, tgt, effect.UniqueNum.ChangeNum, causeS, causeId, isLive);
			}
			if (effect.MarkNum != null && effect.MarkNum.ChangeNum != 0 && !_live.Contains(tgt))
			{
				_synergy.RecordMonsterMark(actor, tgt, effect.MarkNum.ChangeNum, causeS, causeId, isLive);
			}
			if (effect.Gold != null && effect.Gold.ChangeGold > 0 && _live.Contains(tgt))
			{
				_synergy.RecordExtraEcoGold(actor, tgt, effect.Gold.ChangeGold, causeS, causeId, isLive);
			}
			if (effect.Hp != null)
			{
				var hp = effect.Hp;
				long attacker = hp.Killer != 0 ? hp.Killer : actor;
				bool hasEagle = _live.Contains(attacker) && CountRelic(battle, attacker, SupportSynergyLedger.ChipEagleScope) > 0;
				int flatKnife = _live.Contains(tgt) ? KnifeFlatAtk(battle, tgt) : 0;
				_synergy.RecordHpEvent(actor, tgt, hp.OriHp, hp.CurrHp, hp.MaxHp, hp.ChangeHp, (int)hp.DamageType, hp.Killer, causeS, causeId, flatKnife, hasEagle, isLive);
			}
		}
		SyncSynergyToLedger();
	}

	public static void ObserveHealingSources(UpdateHeroAttrS2C message)
	{
		try
		{
			var instance = Instance;
			if (instance == null || message == null || instance._settled ||
				!Context(out var room, out var battle, out var key) || instance._battle != battle || instance._ledger.Key != key ||
				!instance._enabled) return;
			instance.ObserveSynergyUpdate(room, battle, key, message);
			if (message.Cause == null || !instance._live.Contains(message.PlayerId)) return;
			// Card/skill show actions identify PlayerId as the user. Buff, terrain
			// and relic notifications do not establish a healing source.
			if (message.Cause.S != CauseOrigin.Types.source.Card && message.Cause.S != CauseOrigin.Types.source.Skill) return;
			foreach (var effect in message.EffectDatas)
				if (effect != null && effect.Hp != null && effect.Hp.Killer == 0 && effect.Hp.PlayerId == effect.PlayerId &&
					(effect.Hp.ChangeHp > 0 || effect.Hp.RealChangeHp > 0) && instance._live.Contains(effect.PlayerId))
					instance._healingSources.Remember(key, effect.Hp, effect.PlayerId, message.PlayerId);
			instance.ObserveSkillTransfers(room, key, message);
		}
		catch (Exception ex) { Debug.LogWarning("[XingShu Stats] Healing source: " + ex.GetType().Name); }
	}

	private void ObserveSkillTransfers(RoomInfo room, string key, UpdateHeroAttrS2C message)
	{
		if (room == null || message == null || message.Cause == null ||
			message.Cause.S != CauseOrigin.Types.source.Skill ||
			message.EffectDatas == null || message.EffectDatas.Count < 2 ||
			!BattleConfig.IsPVE(room.MapType))
		{
			return;
		}
		foreach (var seen in _skillTransferSeen)
		{
			if (ReferenceEquals(seen, message)) return;
		}
		_skillTransferSeen.Enqueue(message);
		if (_skillTransferSeen.Count > 128) _skillTransferSeen.Dequeue();

		var deltas = new List<SkillTransferGoldDelta>(message.EffectDatas.Count);
		foreach (var effect in message.EffectDatas)
		{
			if (effect == null || effect.Gold == null || effect.Gold.ChangeGold == 0) continue;
			long targetId = effect.Gold.PlayerId != 0
				? effect.Gold.PlayerId
				: (effect.PlayerId != 0 ? effect.PlayerId : message.PlayerId);
			deltas.Add(new SkillTransferGoldDelta
			{
				PlayerId = targetId,
				ChangeGold = effect.Gold.ChangeGold
			});
		}
		if (deltas.Count < 2) return;

		var matches = SkillTransferMatcher.Extract(true, true, message.PlayerId, deltas, _live.Contains);
		if (matches.Count == 0) return;
		for (int i = 0; i < matches.Count; i++)
		{
			var transfer = matches[i];
			string uniqueId = key + ":skill:" + (++_skillTransferSeq).ToString(CultureInfo.InvariantCulture) + ":" +
				transfer.Sender.ToString(CultureInfo.InvariantCulture) + ":" +
				transfer.Recipient.ToString(CultureInfo.InvariantCulture);
			_ledger.Transfer(key, uniqueId, transfer.Sender, transfer.Recipient, transfer.Amount);
			XingShu.Runtime.XingShuRuntimeHost.LogLifecycle(
				"[Stats] Skill transfer observed: causeId=" + message.Cause.Id +
				", sender=" + transfer.Sender +
				", recipient=" + transfer.Recipient +
				", amount=" + transfer.Amount);
		}
		_nextRefresh = 0f;
	}

	private void ReadRoster(RoomInfo room)
	{
		_live.Clear();
		HashSet<long> hashSet = new HashSet<long>();
		HashSet<int> hashSet2 = new HashSet<int>();
		foreach (RoomPlayer player in room.Players)
		{
			if (player == null || player.Slot < 0 || player.Slot > 3)
			{
				continue;
			}
			bool flag = false;
			foreach (RoomPlayer player2 in room.Players)
			{
				if (player2 != null && player != player2 && (player2.Id == player.Id || player2.Slot == player.Slot))
				{
					flag = true;
				}
			}
			if (flag || !hashSet.Add(player.Id) || !hashSet2.Add(player.Slot))
			{
				_ledger.Issue("重复身份/席位已排除");
				continue;
			}
			int heroId = 0;
			if (player.characterConfig != null)
			{
				heroId = player.characterConfig.Id;
			}
			if (heroId <= 0 && player.Hero != null)
			{
				heroId = player.Hero.HeroId;
			}
			string text = XingShu.Cards.CharacterEmoteRuntimeBridge.ResolveHeroName(player, heroId);
			_ledger.Register(player.Id, player.Slot, player.GetNick());
			var ledgerRow = _ledger.Rows[player.Id];
			ledgerRow.Character = text;
			ledgerRow.HeroId = heroId;
			// Hero.Round is not maintained by the client round notification.
			ledgerRow.Turns = Math.Max(0, room.Round);
			ledgerRow.Gold = Math.Max(0, player.Hero?.Gold ?? 0);
			string headUrl = null;
			try { headUrl = _battle.GetPlayerDataById(player.Id)?.GetCharacterHeadUrl(); } catch { }
			if (string.IsNullOrEmpty(headUrl) && heroId > 0)
			{
				headUrl = XingShu.Cards.CharacterEmoteRegistry.TryBuildCanonicalHeadShot(heroId);
			}
			ledgerRow.HeadUrl = headUrl;
			_live.Add(player.Id);
		}
		if (_live.Count != 4)
		{
			_ledger.Issue("四人席位信息不完整");
		}
	}

	private void BindHp(BattleLogic battle, string key)
	{
		Signal<HeroHpChangeS2C, bool> signal = ((battle.signal == null) ? null : battle.signal.playerHpChange);
		if (_hp != signal)
		{
			if (_hp != null)
			{
				_ledger.Issue("HP 来源已更换");
			}
			DetachHp();
			_hp = signal;
		}
		if (_hp == null)
		{
			_ledger.Issue("HP 来源不可用");
			return;
		}
		if (_hpListener == null)
		{
			long generation = _generation;
			_hpListener = delegate(HeroHpChangeS2C message, bool inFight)
			{
				try
				{
					if (message != null && SameContext(battle, key, generation))
					{
						int? currentHp = null;
						foreach (BattlePlayerData playerData in battle.PlayerDatas)
						{
							if (playerData != null && playerData.player != null && playerData.player.Id == message.PlayerId && playerData.Property != null)
							{
								currentHp = playerData.Property.HP.Value;
								break;
							}
						}
						long healingSource = _healingSources.Resolve(key, message, message.PlayerId, message.Killer);
						_ledger.Hp(key, message, message.PlayerId, healingSource, message.RealChangeHp, message.OriHp, currentHp);
						if (message.ChangeHp > 0 || message.RealChangeHp > 0)
						{
							// Refresh official totals after any healing effect, including cards,
							// chips and full-HP uses. An absent Killer is not proof of self-healing.
							QueueHealingRefresh(healingSource);
							QueueHealingRefresh(message.PlayerId);
							if (!_live.Contains(healingSource))
								foreach (var id in _live) QueueHealingRefresh(id);
							MatchLedger.Row target, source;
							_ledger.Rows.TryGetValue(message.PlayerId, out target);
							_ledger.Rows.TryGetValue(healingSource, out source);
							XingShu.Runtime.XingShuRuntimeHost.LogLifecycle(
								"[Stats] Healing effect observed: targetSlot=" + (target == null ? 0 : target.Slot + 1) +
								", sourceSlot=" + (source == null ? 0 : source.Slot + 1) +
								", effect=" + message.ChangeHp + ", reportedChange=" + message.RealChangeHp +
								", before=" + message.OriHp + ", after=" + message.CurrHp + ", max=" + message.MaxHp);
						}
					}
				}
				catch (Exception ex)
				{
					_ledger.Issue("HP 事件不完整: " + ex.GetType().Name);
				}
			};
		}
		if (!_hpAttached)
		{
			_hp.AddListener(_hpListener);
			_hpAttached = true;
		}
	}

	private void DetachHp()
	{
		_generation++;
		Signal<HeroHpChangeS2C, bool> hp = _hp;
		Action<HeroHpChangeS2C, bool> hpListener = _hpListener;
		_hp = null;
		_hpListener = null;
		_hpAttached = false;
		if (hp != null && hpListener != null)
		{
			try
			{
				hp.RemoveListener(hpListener);
			}
			catch (Exception ex)
			{
				_ledger.Issue("移除 HP 监听失败: " + ex.GetType().Name);
			}
		}
	}

	private void ResetObservation()
	{
		_settled = false;
		_finished = 0;
		DetachHealing();
		_nextHealingSync = 0;
		_healingSlot = 0;
		_healingConfirmed.Clear();
		_healingRefresh.Clear();
		_healingQueued.Clear();
		_healingLastValues.Clear();
		_goldSeen.Clear();
		_skillTransferSeen.Clear();
		_skillTransferSeq = 0;
		_synergy.Clear(null, false);
		_synergyAttrSeen.Clear();
		_generation++;
		DetachHp();
		MovementBridge.Reset();
		TransferBridge.Reset();
		_battle = null;
		_ledger.Clear(null);
		_healingSources.Clear(null);
		_live.Clear();
		_nextBind = 0f;
	}

	// Invoked at the verified game protocol handlers; never sends or changes a message.
	public static void ObserveGold(HeroGoldChangeS2C message)
	{
		try
		{
			var instance = Instance;
			if (message == null || instance == null || !instance._enabled || instance._settled || !HasActiveBattleContext) return;
			// Protobuf messages compare their values; two equal gold awards are still two events.
			foreach (var seen in instance._goldSeen) if (ReferenceEquals(seen, message)) return;
			instance._goldSeen.Enqueue(message);
			if (instance._goldSeen.Count > 128) instance._goldSeen.Dequeue();
			MatchLedger.Row row;
			if (instance._ledger.Rows.TryGetValue(message.PlayerId, out row) && message.ChangeGold > 0) row.Coins += message.ChangeGold;
		}
		catch (Exception ex) { Debug.LogWarning("[XingShu Stats] Gold: " + ex.GetType().Name); }
	}

	public static void ObserveSettlement(GameFinishS2C message)
	{
		try
		{
			// Capture history even when the optional live statistics widget is disabled.
			if (message != null) XingShu.Runtime.XingShuRuntimeHost.LogLifecycle(
				"[Stats] Official settlement observed; achievements=" + message.NewAchieve.Count +
				"; replayIdentity=" + !string.IsNullOrEmpty(message.ReplayId));
			XingShu.Runtime.GameLibraryExporter.ObserveSettlement(message);
			AssistBallGUI.MatchEnded(message);
			var instance = Instance;
			if (message == null || instance == null || !instance._enabled || instance._settled ||
				!Context(out var room, out var battle, out var key, true)) return;
			if (room.Id != message.RoomId) return;
			if (instance._ledger.Key != key || instance._battle != battle)
			{
				instance.ResetObservation(); instance._battle = battle; instance._ledger.Clear(key);
			}
			instance.ReadRoster(room);
			foreach (var row in instance._ledger.Rows.Values)
			{
				PlayerFinishAchieve achieve;
				if (!message.NewAchieve.TryGetValue(row.Id, out achieve)) { row.MetricsReady = false; continue; }
				instance._ledger.Settlement(row.Id, achieve.KillCount, achieve.TotalDie, achieve.TotalDamage,
					achieve.TotalInjured, achieve.TreatmentScore, achieve.TotalGold, achieve.PveTransferGold, achieve.MovePoint);
				XingShu.Runtime.XingShuRuntimeHost.LogLifecycle("[Stats] Settlement metrics: slot=" + (row.Slot + 1) +
					", kills=" + achieve.KillCount + ", deaths=" + achieve.TotalDie + ", damage=" + achieve.TotalDamage +
					", taken=" + achieve.TotalInjured + ", healing=" + achieve.TreatmentScore + ", coins=" + achieve.TotalGold +
					", transfer=" + achieve.PveTransferGold + ", movement=" + achieve.MovePoint + ", turns=" + room.Round);
			}
			instance._settled = true;
			instance._finished = message.FinishTime;
			instance._state = "服务器结算 · 星枢评分 v3";
			instance.DetachHealing();
			// A replay is not the last match somebody has played.
			if (!IsReplay) instance._lastSettlement.Capture(CurrentAccountId(), key,
				StatsWidgetPresenter.Build(instance._ledger, instance._live, instance._enabled, instance._observedSince, instance.WidgetDetails()));
			XingShu.Runtime.XingShuRuntimeHost.LogLifecycle("[Stats] Official settlement applied to widget");
			instance._nextRefresh = 0f;
		}
		catch (Exception ex) { Debug.LogWarning("[XingShu Stats] Settlement: " + ex.GetType().Name); }
	}

	private static bool IsReplay => SimpleSingletonProvider<GameLogicManager>.inst.replay?.Session?.IsReplay == true;

	private void SetObserving(bool value)
	{
		if (_enabled != value)
		{
			_enabled = value;
			// By now more has happened than is in there.
			_looked = SimpleSingletonProvider<GameLogicManager>.hasInstance ? SimpleSingletonProvider<GameLogicManager>.inst?.room?.curRoomInfo?.info : null;
			if (!value) _lastSettlement.Clear();
			ResetObservation();
			_nextRefresh = 0f;
			XingShuConfigService.SetBool(XingShuConfigKeys.MatchObserveEnabled, value);
			XingShuConfigService.Save();
			_state = (value ? "等待有效对局；重新开启从零观察" : "已关闭监听并清空本次观察");
		}
	}

	private void OnDisable()
	{
		ResetObservation();
		PutAway();
	}

	private void OnDestroy()
	{
		ResetObservation();
		PutAway();
		if (Instance == this)
		{
			Instance = null;
			AssistBall.Unregister("battle_stats");
		}
	}
}
