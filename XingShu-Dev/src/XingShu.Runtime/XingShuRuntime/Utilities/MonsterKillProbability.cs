using System;
using System.Collections.Generic;
using System.Text;
using Core.Scene;
using Core.Unit;
using FairyGUI;
using GameLogic;
using Tools;
using UI;
using UnityEngine;
using party.model;
using XingShuRuntime.Core;
using XingShuRuntime.Engine;

namespace XingShuRuntime.Utilities;

public sealed class MonsterKillProbability : MonoBehaviour
{
	private sealed class NameState
	{
		public string Original;

		public string Applied;

		public bool OriginalUbb;
	}

	private sealed class Prediction
	{
		public long Id;

		public string Name;

		public string Prefix;
		public string Percent;

		public string Detail;

		public float Probability;

		// What changes the odds of this monster, and with which point it always dodges.
		public string Note;
		public int Dodge;

		// Only in a fight. Before: without the card that is being played, and below 0 when there is none.
		public float Before = -1f;
		public bool Rolled;
	}

	private const string ActionId = "xingshu.match.monster-kill";

	private const int PanelSortingOrder = 10000;

	private int _fightFontSize = XingShuConfigKeys.MatchKillFightSizeDefault;

	private float _fightX = XingShuConfigKeys.MatchKillFightXDefault;

	private float _fightY = XingShuConfigKeys.MatchKillFightYDefault;

	private bool _autoColor = XingShuConfigKeys.MatchKillAutoColorDefault;

	private bool _rainbow100 = XingShuConfigKeys.MatchKillRainbow100Default;

	private string _probColorHex = XingShuConfigKeys.MatchKillProbabilityColorDefault;

	private string _targetColorHex = XingShuConfigKeys.MatchKillTargetColorDefault;

	private Color _probColor = new Color(1f, 0.847f, 0.353f, 1f);

	private Color _targetColor = new Color(0.957f, 0.969f, 1f, 1f);

	private GTextField _fightStyleSummary;

	private GButton _fontSmaller;

	private GButton _fontLarger;

	private GButton _fightReset;

	private GButton _fightLeft;

	private GButton _fightRight;

	private GButton _fightUp;

	private GButton _fightDown;

	private readonly Dictionary<GTextField, NameState> _names = new Dictionary<GTextField, NameState>();

	private readonly Dictionary<long, Prediction> _predictions = new Dictionary<long, Prediction>();


	private readonly List<long> _targetOrder = new List<long>();

	private readonly List<GTextField> _remove = new List<GTextField>();

	private readonly List<UIButton_MonsterItem> _items = new List<UIButton_MonsterItem>();

	private readonly Stack<GComponent> _walk = new Stack<GComponent>();

	private readonly HashSet<GTextField> _seen = new HashSet<GTextField>();

	private bool _enabled = true;

	private bool _previewCards = true;

	private float _nextTick;

	private float _nextScan;

	private float _nextError;

	private object _room;

	private long _battleId;

	private long _attackerId;

	private long _defenderId;

	private string _status = "等待进入对局";

	private string _lastError = "";

	// What has been handed to the display in a fight last.
	private FightOdds _odds;

	// The card that is being played, what it is drawn on, and how long to wait for it to count.
	private HandCardData _pending;
	private UIHandCard_Button_Card _pendingButton;
	private float _pendingUntil;

	private Window _panel;

	private GGraph _dragArea;

	private bool _panelPlaced;

	private bool _togglePanelRequested;

	private GComponent _pane;

	private GTextField _heading;

	private GTextField _detail;

	private GButton _toggle;

	private GButton _previewToggle;

	private GButton _previous;

	private GButton _next;

	private GButton _details;

	private GButton _close;

	private int _detailPage;

	private int _page;

	internal static bool UseModernView { get; set; } = true;

	public static MonsterKillProbability Instance { get; private set; }

	internal static bool IsEnabled
	{
		get => Instance != null ? Instance._enabled : XingShuConfigService.GetBool(XingShuConfigKeys.MatchKillEnabled, XingShuConfigKeys.MatchKillEnabledDefault);
		set
		{
			if (Instance != null)
			{
				Instance.SetEnabled(value);
			}
			else
			{
				XingShuConfigService.SetBool(XingShuConfigKeys.MatchKillEnabled, value);
				XingShuConfigService.Save();
			}
		}
	}

	internal static bool PreviewCards
	{
		get => Instance != null && Instance._previewCards;
		set
		{
			if (Instance != null)
			{
				Instance._previewCards = value;
				if (Instance.IsPanelOpen())
				{
					Instance.RefreshPanel();
				}
			}
		}
	}

	internal static int FightFontSize => Instance != null ? Instance._fightFontSize : XingShuConfigService.GetInt(XingShuConfigKeys.MatchKillFightSize, XingShuConfigKeys.MatchKillFightSizeDefault);
	// As a share of what is usual.
	internal static float FightSize => (float)FightFontSize / XingShuConfigKeys.MatchKillFightSizeDefault;
	internal static float FightX => Instance != null ? Instance._fightX : XingShuConfigService.GetFloat(XingShuConfigKeys.MatchKillFightX, XingShuConfigKeys.MatchKillFightXDefault, XingShuConfigKeys.MatchKillFightXMin, XingShuConfigKeys.MatchKillFightXMax);
	internal static float FightY => Instance != null ? Instance._fightY : XingShuConfigService.GetFloat(XingShuConfigKeys.MatchKillFightY, XingShuConfigKeys.MatchKillFightYDefault, XingShuConfigKeys.MatchKillFightYMin, XingShuConfigKeys.MatchKillFightYMax);

	public static bool TryParseHexColor(string input, out Color color, out string canonicalHex)
	{
		color = Color.white;
		canonicalHex = null;
		if (string.IsNullOrEmpty(input))
		{
			return false;
		}
		string text = input.Trim();
		if (text.StartsWith("#"))
		{
			text = text.Substring(1);
		}
		if (text.Length != 6)
		{
			return false;
		}
		for (int i = 0; i < 6; i++)
		{
			char c = text[i];
			if (!((c >= '0' && c <= '9') || (c >= 'a' && c <= 'f') || (c >= 'A' && c <= 'F')))
			{
				return false;
			}
		}
		try
		{
			byte r = byte.Parse(text.Substring(0, 2), System.Globalization.NumberStyles.HexNumber);
			byte g = byte.Parse(text.Substring(2, 2), System.Globalization.NumberStyles.HexNumber);
			byte b = byte.Parse(text.Substring(4, 2), System.Globalization.NumberStyles.HexNumber);
			color = new Color((float)(int)r / 255f, (float)(int)g / 255f, (float)(int)b / 255f, 1f);
			canonicalHex = "#" + text.ToUpperInvariant();
			return true;
		}
		catch
		{
			return false;
		}
	}

	private static Color ParseColorOrFallback(string hex, string fallbackHex)
	{
		if (TryParseHexColor(hex, out Color color, out _))
		{
			return color;
		}
		if (TryParseHexColor(fallbackHex, out Color color2, out _))
		{
			return color2;
		}
		return Color.white;
	}

	internal static bool AutoColorEnabled
	{
		get => (Instance != null) ? Instance._autoColor : XingShuConfigService.GetBool(XingShuConfigKeys.MatchKillAutoColor, XingShuConfigKeys.MatchKillAutoColorDefault);
		set
		{
			if (Instance != null)
			{
				Instance._autoColor = value;
				Instance._nextTick = 0f;
			}
			XingShuConfigService.SetBool(XingShuConfigKeys.MatchKillAutoColor, value);
			XingShuConfigService.Save();
		}
	}

	internal static bool Rainbow100Enabled
	{
		get => (Instance != null) ? Instance._rainbow100 : XingShuConfigService.GetBool(XingShuConfigKeys.MatchKillRainbow100, XingShuConfigKeys.MatchKillRainbow100Default);
		set
		{
			if (Instance != null)
			{
				Instance._rainbow100 = value;
				Instance._nextTick = 0f;
			}
			XingShuConfigService.SetBool(XingShuConfigKeys.MatchKillRainbow100, value);
			XingShuConfigService.Save();
		}
	}

	public static string GetAutoThresholdColorHex(float prob)
	{
		if (prob < 0.25f) return "#FF5A5A";
		if (prob < 0.50f) return "#FF9F43";
		if (prob < 0.75f) return "#FFD85A";
		if (prob < 0.999f) return "#67E480";
		return "#49F2C2";
	}

	public static string GetRainbowColorHex()
	{
		float hue = Mathf.Repeat(Time.unscaledTime / 3.0f, 1f);
		Color c = Color.HSVToRGB(hue, 0.75f, 1.0f);
		return $"#{Mathf.RoundToInt(c.r * 255f):X2}{Mathf.RoundToInt(c.g * 255f):X2}{Mathf.RoundToInt(c.b * 255f):X2}";
	}

	public static string GetEffectiveProbabilityColorHex(float prob)
	{
		bool autoColor = AutoColorEnabled;
		if (!autoColor)
		{
			return ProbabilityColorHex;
		}

		bool is100 = prob >= 0.999f;
		if (is100 && Rainbow100Enabled)
		{
			return GetRainbowColorHex();
		}

		return GetAutoThresholdColorHex(prob);
	}

	public static string GetPreviewProbabilityColorHex(float prob)
	{
		bool autoColor = AutoColorEnabled;
		bool is100 = prob >= 0.999f;
		if (is100 && Rainbow100Enabled)
		{
			return GetRainbowColorHex();
		}
		if (!autoColor)
		{
			return ProbabilityColorHex;
		}
		return GetAutoThresholdColorHex(prob);
	}

	internal static string ProbabilityColorHex => (Instance != null) ? Instance._probColorHex : XingShuConfigService.GetString(XingShuConfigKeys.MatchKillProbabilityColor, XingShuConfigKeys.MatchKillProbabilityColorDefault);

	internal static string TargetColorHex => (Instance != null) ? Instance._targetColorHex : XingShuConfigService.GetString(XingShuConfigKeys.MatchKillTargetColor, XingShuConfigKeys.MatchKillTargetColorDefault);

	internal static Color ProbabilityColor => (Instance != null) ? Instance._probColor : ParseColorOrFallback(XingShuConfigService.GetString(XingShuConfigKeys.MatchKillProbabilityColor, XingShuConfigKeys.MatchKillProbabilityColorDefault), XingShuConfigKeys.MatchKillProbabilityColorDefault);

	internal static Color TargetColor => (Instance != null) ? Instance._targetColor : ParseColorOrFallback(XingShuConfigService.GetString(XingShuConfigKeys.MatchKillTargetColor, XingShuConfigKeys.MatchKillTargetColorDefault), XingShuConfigKeys.MatchKillTargetColorDefault);

	internal static bool SetProbabilityColor(string hex)
	{
		if (!TryParseHexColor(hex, out Color color, out string canonicalHex))
		{
			return false;
		}
		if (Instance != null)
		{
			Instance._probColorHex = canonicalHex;
			Instance._probColor = color;
			Instance._nextTick = 0f;
		}
		XingShuConfigService.SetString(XingShuConfigKeys.MatchKillProbabilityColor, canonicalHex);
		XingShuConfigService.Save();
		return true;
	}

	internal static bool SetTargetColor(string hex)
	{
		if (!TryParseHexColor(hex, out Color color, out string canonicalHex))
		{
			return false;
		}
		if (Instance != null)
		{
			Instance._targetColorHex = canonicalHex;
			Instance._targetColor = color;
		}
		XingShuConfigService.SetString(XingShuConfigKeys.MatchKillTargetColor, canonicalHex);
		XingShuConfigService.Save();
		return true;
	}

	internal static string StatusText => Instance != null ? Instance._status : "等待初始化";
	internal static string LastErrorText => Instance != null ? Instance._lastError : "";

	internal static int TargetCount => Instance != null ? Instance._targetOrder.Count : 0;
	internal static int CurrentPage => Instance != null ? Instance._page : 0;
	internal static int CurrentDetailPage => Instance != null ? Instance._detailPage : 0;

	internal static void AdjustStyle(int fontDelta, float dx, float dy, bool reset = false)
	{
		if (Instance != null)
		{
			Instance.AdjustFightStyle(fontDelta, dx, dy, reset);
			if (Instance.IsPanelOpen())
			{
				Instance.RefreshPanel();
			}
		}
	}

	internal static void NextTarget()
	{
		if (Instance != null)
		{
			Instance._page++;
			Instance._detailPage = 0;
			if (Instance.IsPanelOpen())
			{
				Instance.RefreshPanel();
			}
		}
	}

	internal static void PreviousTarget()
	{
		if (Instance != null)
		{
			Instance._page--;
			Instance._detailPage = 0;
			if (Instance.IsPanelOpen())
			{
				Instance.RefreshPanel();
			}
		}
	}

	internal static void NextDetail()
	{
		if (Instance != null)
		{
			Instance._detailPage++;
			if (Instance.IsPanelOpen())
			{
				Instance.RefreshPanel();
			}
		}
	}

	internal static string GetCurrentTargetSummary()
	{
		if (Instance == null || Instance._targetOrder.Count == 0)
		{
			return "当前无交战或可见怪物目标";
		}
		int count = Instance._targetOrder.Count;
		int page = ((count != 0) ? ((Instance._page % count + count) % count) : 0);
		long id = Instance._targetOrder[page];
		if (Instance._predictions.TryGetValue(id, out var pred))
		{
			return $"[{page + 1}/{count}] {pred.Prefix}{pred.Name}\n{pred.Detail}";
		}
		return $"[{page + 1}/{count}] 目标 ID: {id}";
	}

	public static void Install(GameObject host)
	{
		if (host != null && host.GetComponent<MonsterKillProbability>() == null)
		{
			host.AddComponent<MonsterKillProbability>();
		}
	}

	private void OnEnable()
	{
		Instance = this;
		_enabled = XingShuConfigService.GetBool(XingShuConfigKeys.MatchKillEnabled, XingShuConfigKeys.MatchKillEnabledDefault);
		MonsterHeadBadgeHost.RegisterBuiltIn("xingshu.knockback-preview", 10, ProvideMonsterHeadBadge);
		_fightFontSize = Mathf.Clamp(XingShuConfigService.GetInt(XingShuConfigKeys.MatchKillFightSize, XingShuConfigKeys.MatchKillFightSizeDefault), XingShuConfigKeys.MatchKillFightSizeMin, XingShuConfigKeys.MatchKillFightSizeMax);
		_fightX = XingShuConfigService.GetFloat(XingShuConfigKeys.MatchKillFightX, XingShuConfigKeys.MatchKillFightXDefault, XingShuConfigKeys.MatchKillFightXMin, XingShuConfigKeys.MatchKillFightXMax);
		_fightY = XingShuConfigService.GetFloat(XingShuConfigKeys.MatchKillFightY, XingShuConfigKeys.MatchKillFightYDefault, XingShuConfigKeys.MatchKillFightYMin, XingShuConfigKeys.MatchKillFightYMax);
		_autoColor = XingShuConfigService.GetBool(XingShuConfigKeys.MatchKillAutoColor, XingShuConfigKeys.MatchKillAutoColorDefault);
		_rainbow100 = XingShuConfigService.GetBool(XingShuConfigKeys.MatchKillRainbow100, XingShuConfigKeys.MatchKillRainbow100Default);
		string probColorStr = XingShuConfigService.GetString(XingShuConfigKeys.MatchKillProbabilityColor, XingShuConfigKeys.MatchKillProbabilityColorDefault);
		if (TryParseHexColor(probColorStr, out Color pc, out string pCanonical))
		{
			_probColorHex = pCanonical;
			_probColor = pc;
		}
		else
		{
			_probColorHex = XingShuConfigKeys.MatchKillProbabilityColorDefault;
			TryParseHexColor(_probColorHex, out _probColor, out _);
		}
		string targetColorStr = XingShuConfigService.GetString(XingShuConfigKeys.MatchKillTargetColor, XingShuConfigKeys.MatchKillTargetColorDefault);
		if (TryParseHexColor(targetColorStr, out Color tc, out string tCanonical))
		{
			_targetColorHex = tCanonical;
			_targetColor = tc;
		}
		else
		{
			_targetColorHex = XingShuConfigKeys.MatchKillTargetColorDefault;
			TryParseHexColor(_targetColorHex, out _targetColor, out _);
		}
		AssistBall.RegisterAction("xingshu.match.monster-kill", "对局增强 · 击飞概率", RequestTogglePanel, 145, "点击打开/关闭窗口；拖动标题栏移动，窗口内独立启停概率", "◇", IsFeatureEnabled);
	}

	private void OnDisable()
	{
		MonsterHeadBadgeHost.UnregisterProvider("xingshu.knockback-preview");
		if (Instance == this)
		{
			Instance = null;
		}
		AssistBall.Unregister("xingshu.match.monster-kill");
		ClearSession();
		_togglePanelRequested = false;
		DisposePanel();
	}

	private void ProvideMonsterHeadBadge(BattlePlayerData monster, ref MonsterBadgeModel badge)
	{
		if (!_enabled || monster?.player == null) return;
		if (!_predictions.TryGetValue(monster.player.Id, out Prediction pred) || pred == null) return;
		badge.Knockback = pred.Percent;
		badge.KnockbackColor = GetEffectiveProbabilityColorHex(pred.Probability);
		badge.OddsNote = pred.Note;
		badge.Dodge = pred.Dodge;
	}

	private void Update()
	{
		if (_togglePanelRequested)
		{
			_togglePanelRequested = false;
			try
			{
				TogglePanel();
			}
			catch (Exception ex)
			{
				PanelFailed(ex);
			}
		}
		if (Time.unscaledTime < _nextTick)
		{
			return;
		}
		_nextTick = Time.unscaledTime + 0.1f;
		try
		{
			Tick();
		}
		catch (Exception ex2)
		{
			RestoreNames();
			if (_odds != null) LeaveOdds(null, false);
			_predictions.Clear();
			_targetOrder.Clear();
			_status = "本帧数据不可用，已撤下旧概率";
			Report(ex2);
		}
		if (!IsPanelOpen())
		{
			return;
		}
		try
		{
			RefreshPanel();
		}
		catch (Exception ex3)
		{
			PanelFailed(ex3);
		}
	}

	private void Report(Exception ex)
	{
		_lastError = ex.GetType().Name + ": " + ex.Message;
		if (Time.unscaledTime < _nextError) return;
		_nextError = Time.unscaledTime + 10f;
		XingShu.Runtime.XingShuRuntimeHost.LogLifecycle("[XingShu KillProbability] " + _lastError);
	}

	private static FightWindow ActiveFightWindow()
	{
		return SimpleSingletonProvider<UIManager>.hasInstance ? ShownNativeWindows.Find<FightWindow>(SimpleSingletonProvider<UIManager>.inst) : null;
	}

	private void Tick()
	{
		if (!SimpleSingletonProvider<GameLogicManager>.hasInstance || !SimpleSingletonProvider<SceneManager>.hasInstance)
		{
			ClearSession();
			_status = "等待进入对局";
			return;
		}
		GameLogicManager inst = SimpleSingletonProvider<GameLogicManager>.inst;
		RoomInfo roomInfo = ((inst.room == null) ? null : inst.room.curRoomInfo);
		if (_room != roomInfo)
		{
			ClearSession();
			_room = roomInfo;
		}
		if (!_enabled)
		{
			_status = "功能已停用，原始名称已恢复";
			return;
		}
		if (roomInfo == null || SimpleSingletonProvider<SceneManager>.inst.currentType == null || SimpleSingletonProvider<SceneManager>.inst.currentType.Value != SceneType.Battle || inst.battle == null || inst.battle.PlayerDatas == null)
		{
			ClearSession();
			_status = "等待进入对局";
			return;
		}
		WatchMonsters(inst);
		long playerID = inst.account.GetPlayerID();
		BattlePlayerData battlePlayerData = FindPlayer(inst.battle.PlayerDatas, playerID);
		BattleFightData battleFightData = ((inst.fight == null) ? null : inst.fight.battleFightData);
		bool flag = battlePlayerData != null && battlePlayerData.Property != null && battlePlayerData.characterType == CharacterType.Hero && battlePlayerData.Property.HP.Value > 0 && (battleFightData?.isEnd ?? true);
		BattlePlayerData attacker;
		BattlePlayerData defender;
		bool flag2 = TryGetCombatants(battleFightData, inst.battle.PlayerDatas, out attacker, out defender) && ActiveFightWindow() != null;
		long num = (flag2 ? battleFightData.battleId : 0);
		long num2 = (flag2 ? attacker.player.Id : 0);
		long num3 = (flag2 ? defender.player.Id : 0);
		if (_battleId != num || _attackerId != num2 || _defenderId != num3)
		{
			_battleId = num;
			_attackerId = num2;
			_defenderId = num3;
			_pending = null;
			_page = 0;
			_detailPage = 0;
		}
		_predictions.Clear();
		_targetOrder.Clear();
		_seen.Clear();
		if (flag2)
		{
			Prediction prediction = Build(attacker, defender, battleFightData);
			_predictions[prediction.Id] = prediction;
			_targetOrder.Add(prediction.Id);
		}
		foreach (BattlePlayerData playerData in inst.battle.PlayerDatas)
		{
			if (playerData == null || playerData.player == null || playerData.characterType != CharacterType.Monster ||
				playerData.player.Hero?.MonsterType == Hero.Types.MonsterType.PveAllyMonster ||
				playerData.Property == null || playerData.Property.HP.Value <= 0)
			{
				continue;
			}
			if (!_predictions.TryGetValue(playerData.player.Id, out var value))
			{
				if (flag)
				{
					value = Build(battlePlayerData, playerData, null);
					_targetOrder.Add(value.Id);
					_predictions[value.Id] = value;
				}
			}
		}
		if (Time.unscaledTime >= _nextScan)
		{
			_nextScan = Time.unscaledTime + 0.25f;
			_items.Clear();
			_walk.Clear();
			_walk.Push(GRoot.inst);
			int num4 = 6000;
			while (_walk.Count > 0 && num4-- > 0)
			{
				GComponent gComponent = _walk.Pop();
				if (gComponent.isDisposed || !gComponent.visible || gComponent == _pane)
				{
					continue;
				}
				if (gComponent is UIButton_MonsterItem item)
				{
					_items.Add(item);
				}
				for (int i = 0; i < gComponent.numChildren; i++)
				{
					if (gComponent.GetChildAt(i) is GComponent item2)
					{
						_walk.Push(item2);
					}
				}
			}
			_walk.Clear();
		}
		foreach (UIButton_MonsterItem item3 in _items)
		{
			if (!item3.isDisposed && item3.parent != null && item3.data != null && long.TryParse(item3.data.ToString(), out var result) && _predictions.TryGetValue(result, out var value2))
			{
				Decorate(item3.txt_Name, value2);
			}
		}
		LeaveOdds(flag2 && _predictions.TryGetValue(battleFightData.defenderInfo.PlayerId, out var value3) ? value3 : null, num2 == playerID);
		_remove.Clear();
		foreach (KeyValuePair<GTextField, NameState> name in _names)
		{
			if (name.Key.isDisposed || !_seen.Contains(name.Key))
			{
				_remove.Add(name.Key);
			}
		}
		foreach (GTextField item4 in _remove)
		{
			Restore(item4, _names[item4]);
			_names.Remove(item4);
		}
		_status = "目标 " + _targetOrder.Count + "  ·  " + (flag2 ? "当前战斗（全部攻防双方）" : (flag ? "本人战前估算" : "等待可见战斗数据")) + "  ·  0.1秒更新";
	}

	private static BattlePlayerData FindPlayer(List<BattlePlayerData> players, long id)
	{
		if (id == 0L)
		{
			return null;
		}
		foreach (BattlePlayerData player in players)
		{
			if (player != null && player.player != null && player.player.Id == id)
			{
				return player;
			}
		}
		return null;
	}

	private static bool TryGetCombatants(BattleFightData fight, List<BattlePlayerData> players, out BattlePlayerData attacker, out BattlePlayerData defender)
	{
		attacker = null;
		defender = null;
		if (fight == null || fight.isEnd || players == null || fight.attackerInfo == null || fight.defenderInfo == null || fight.attackerInfo.PlayerId == fight.defenderInfo.PlayerId)
		{
			return false;
		}
		BattlePlayerData battlePlayerData = FindPlayer(players, fight.attackerInfo.PlayerId);
		BattlePlayerData battlePlayerData2 = FindPlayer(players, fight.defenderInfo.PlayerId);
		if (battlePlayerData == null || battlePlayerData2 == null || battlePlayerData.Property == null || battlePlayerData2.Property == null || battlePlayerData2.Property.HP.Value <= 0)
		{
			return false;
		}
		if ((battlePlayerData.characterType != CharacterType.Hero && battlePlayerData.characterType != CharacterType.Monster) || (battlePlayerData2.characterType != CharacterType.Hero && battlePlayerData2.characterType != CharacterType.Monster))
		{
			return false;
		}
		attacker = battlePlayerData;
		defender = battlePlayerData2;
		return true;
	}

	private static string CombatName(BattlePlayerData player)
	{
		if (player.characterType == CharacterType.Hero)
		{
			string nick = player.player.GetNick();
			if (!string.IsNullOrEmpty(nick))
			{
				return nick;
			}
		}
		return CharacterHandle.GetCharacterName(player.player.characterConfig.Id, player.player.characterConfig.CharacterType);
	}

	private static string ProbabilityPrefix(bool playerDefender, KillProbabilityMath.Result probability)
	{
		if (probability == null)
		{
			return "";
		}
		return "[击飞 " + probability.Text + "] ";
	}

	// who: whose cards they are. The game keeps what it knows about each of them until the match is over. It works without the
	// odds: the advice needs it too.
	internal static KillProbabilityMath.Distribution RoleDistribution(BattleRole role, bool attack, BattlePlayerData who, out string note)
	{
		int min = (attack ? role.MinAtk : role.MinDef);
		int max = (attack ? role.MaxAtk : role.MaxDef);
		if (min == max)
		{
			note = "服务器单值";
			return KillProbabilityMath.Fixed(min);
		}
		Dictionary<int, HandCardData> cards = who?.cardContainer?._HandCardData;
		var played = new List<BattleCardRange>(role.UseCards.Count);
		foreach (int useCard in role.UseCards)
		{
			CardInfoConfigure card = cards != null && cards.TryGetValue(useCard, out var value) ? value?.Config : null;
			played.Add(card != null ? BattleCardPointsMath.PlayedRange(card.Id, card.Params, attack, (int)card.EffectType) : default);
		}
		var revealed = new List<BattleCardBonusEntry>();
		if (role.CardCombatBonus != null)
		{
			foreach (var bonus in role.CardCombatBonus)
			{
				revealed.Add(new BattleCardBonusEntry { CardId = bonus.CardId, Bonus = bonus.CardBonus });
			}
		}
		return BattleCardPointsMath.Points(attack ? role.InitAtk : role.InitDef, min, max, played, revealed, out note);
	}

	// Null stands for a fair die. other: whom he fights with.
	internal static KillProbabilityMath.Distribution DieOf(BattlePlayerData who, bool attack, BattlePlayerData other)
	{
		if (who == null) return null;
		int monster = who.characterType == CharacterType.Monster ? who.player?.Hero?.HeroId ?? 0 : 0;
		DieLimits limits = LimitsOf(who);
		limits.Nothing = Has(who, CombatDetailHudPolicy.BuffMoxiFlawPve) && other?.player?.Hero?.HeroId == CombatDetailHudPolicy.HeroMoxi;
		limits.UpToThree = Has(who, CombatDetailHudPolicy.BuffMoxiFlawPvp);
		limits.Minded = (other?.Property?.UniqueNum?.property?.Value ?? 0) > 0;
		return MonsterDice.Thrown(monster, attack, limits);
	}

	internal static KillProbabilityMath.Distribution DodgeDieOf(BattlePlayerData who) => who == null ? null : MonsterDice.Dodge(LimitsOf(who), Layers(who, CombatDetailHudPolicy.BuffMoxiPrecision));

	private static DieLimits LimitsOf(BattlePlayerData who)
	{
		const int oneOrSix = 50057;
		List<int> chips = who.characterType == CharacterType.Monster ? null : who.GetRelicIds();
		return new DieLimits { OneOrSix = chips != null && chips.Contains(oneOrSix), Six = chips != null && chips.Contains(CombatDetailHudPolicy.RelicTwinKoi) };
	}

	private static bool Has(BattlePlayerData who, int buffId)
	{
		var buffs = who.buffContainer?._buffDict?.Values ?? who.player?.Hero?.Buffs?.Values;
		if (buffs != null)
			foreach (var buff in buffs)
				if (buff != null && buff.BuffId == buffId) return true;
		return false;
	}

	// What an attack card adds to the attack of whoever holds it, and to all of it in percent.
	internal static void Adds(CardInfoConfigure card, BattlePlayerData who, out int least, out int most, out int more)
	{
		least = card.Params[0];
		most = card.Params[1];
		more = BattleCardPointsMath.RaisesBy(card.Id, card.Params);
		if (BattleCardPointsMath.GrowsWithLayers(card.Id, card.Params, out int layersOf, out int highest)) least = most = Math.Min(highest, Layers(who, layersOf) + 1);
	}

	// What happens to a hit on the defender, whoever he is. The advice on defending asks the same.
	internal static MonsterHitRules ReadMonsterRules(BattlePlayerData attacker, BattlePlayerData defender, bool inFight)
	{
		var rules = new MonsterHitRules();
		if (defender == null) return rules;
		if (IsPveAttack(attacker, defender)) ReadEntry(ref rules, attacker, defender, inFight);
		else if (defender.characterType == CharacterType.Hero && defender.Property?.MarkCount?.property?.Value > 0) rules.OnMark();
		bool bySykes = attacker?.characterType == CharacterType.Hero && attacker.player?.Hero?.HeroId == MonsterHitRules.Sykes;
		var dict = defender.buffContainer?._buffDict;
		if (dict != null)
		{
			foreach (var kv in dict)
			{
				var buff = kv.Value;
				if (buff != null) rules.Observe(buff.BuffId, buff.Progress, bySykes);
			}
		}
		else
		{
			var heroBuffs = defender.player?.Hero?.Buffs;
			if (heroBuffs != null)
			{
				foreach (var kv in heroBuffs)
				{
					var buff = kv.Value;
					if (buff != null) rules.Observe(buff.BuffId, buff.Progress, bySykes);
				}
			}
		}
		return rules;
	}

	// What only monsters do when they are challenged.
	private static void ReadEntry(ref MonsterHitRules rules, BattlePlayerData attacker, BattlePlayerData defender, bool inFight)
	{
		int monster = defender.player?.Hero?.HeroId ?? 0;
		bool tagged = false, passive = false;
		if (!inFight && (monster == MonsterHitRules.SwordSpirit || monster == MonsterHitRules.MandarinDuck))
		{
			var monsters = StaticConfigure.Monster?.InfoDict;
			if (monsters != null && monsters.TryGetValue(monster, out var info) && info != null)
				passive = info.GetBattlePassiveSkills()?.Contains(monster == MonsterHitRules.SwordSpirit ? 104111 : 104711) == true;
			if (monster == MonsterHitRules.MandarinDuck)
			{
				var markDict = attacker.buffContainer?._buffDict;
				if (markDict != null)
				{
					foreach (var kv in markDict)
						if (kv.Value?.BuffId == MonsterHitRules.PairDebuff) { tagged = true; break; }
				}
				else
				{
					var heroMarks = attacker.player?.Hero?.Buffs;
					if (heroMarks != null)
						foreach (var kv in heroMarks)
							if (kv.Value?.BuffId == MonsterHitRules.PairDebuff) { tagged = true; break; }
				}
			}
		}
		rules.OnChallenge(monster, inFight, passive, tagged);
		ReadLock(ref rules, monster, defender);
		if (!inFight) rules.OnLayers(LayersAgainst(monster, attacker, defender));
	}

	private static void ReadLock(ref MonsterHitRules rules, int monster, BattlePlayerData defender)
	{
		int skill = monster == 1018 ? 101813 : monster == 1019 ? 101913 : 0;
		if (skill == 0 || defender.Property?.HP == null) return;
		var values = PassiveParams(monster, skill);
		if (values == null || values.Count < 3) return;
		var logic = SimpleSingletonProvider<GameLogicManager>.hasInstance ? SimpleSingletonProvider<GameLogicManager>.inst : null;
		if (logic?.room?.curRoomInfo == null) return;
		WatchMonsters(logic);
		rules.OnLock(values, defender.Property.HP.Value, defender.Property.maxHP, logic.room.curRoomInfo.Round, _met.Contains(values[2]), CarriesPassive(defender, skill), _metFrom <= 1);
	}

	// The numbers of a passive skill, if the monster has it at this difficulty. Null otherwise.
	internal static IReadOnlyList<int> PassiveParams(int monster, int skill)
	{
		var monsters = StaticConfigure.Monster?.InfoDict;
		if (monsters == null || !monsters.TryGetValue(monster, out var info) || info?.GetBattlePassiveSkills()?.Contains(skill) != true) return null;
		SkillInfoConfigure config = null;
		StaticConfigure.Skill?.InfoDict?.TryGetValue(skill, out config);
		return config?.Params;
	}

	// Whether it has the states that come with the skill. They go when it loses the skill.
	private static bool CarriesPassive(BattlePlayerData who, int skill)
	{
		SkillInfoConfigure config = null;
		StaticConfigure.Skill?.InfoDict?.TryGetValue(skill, out config);
		var states = who.buffContainer?._buffDict;
		if (states == null || config?.BuffId == null || config.BuffId.Count == 0) return false;
		for (int i = 0; i < config.BuffId.Count; i++)
		{
			bool there = false;
			foreach (var kv in states)
				if (kv.Value?.BuffId == config.BuffId[i]) { there = true; break; }
			if (!there) return false;
		}
		return true;
	}

	// Which monsters have been in this match, and from which round on somebody has kept track of them.
	private static readonly HashSet<int> _met = new HashSet<int>();
	private static long _metRoom, _metStart;
	private static int _metFrom, _metRound;

	internal static void WatchMonsters(GameLogicManager logic)
	{
		var room = logic?.room?.curRoomInfo;
		if (room?.info == null || logic.battle?.PlayerDatas == null) return;
		if (_metRoom != room.info.Id || _metStart != room.info.StartTime)
		{
			_metRoom = room.info.Id;
			_metStart = room.info.StartTime;
			_metFrom = _metRound = room.Round;
			_met.Clear();
		}
		// A replay can be moved to another round, and rounds are missed while the connection is lost.
		if (room.Round < _metRound) _met.Clear();
		if (room.Round < _metRound || room.Round > _metRound + 1) _metFrom = room.Round;
		_metRound = room.Round;
		foreach (BattlePlayerData each in logic.battle.PlayerDatas)
			if (each?.characterType == CharacterType.Monster && each.player?.Hero != null) _met.Add(each.player.Hero.HeroId);
	}

	// Every layer of these gives the attacker two more ATK in a fight against that monster.
	private static int LayersAgainst(int monster, BattlePlayerData attacker, BattlePlayerData defender)
	{
		const int techGiant = 1065, trustInSilicon = 106512, peacock = 1046, plumage = 10460101;
		if (monster == peacock) return Layers(attacker, plumage) - Layers(defender, plumage);
		if (monster != techGiant) return 0;
		var monsters = StaticConfigure.Monster?.InfoDict;
		if (monsters == null || !monsters.TryGetValue(monster, out var info) || info?.GetBattlePassiveSkills()?.Contains(trustInSilicon) != true) return 0;
		return attacker.Property?.UniqueNum?.property?.Value ?? 0;
	}

	internal static int Layers(BattlePlayerData who, int buffId)
	{
		var buffs = who.buffContainer?._buffDict?.Values ?? who.player?.Hero?.Buffs?.Values;
		int layers = 0;
		if (buffs != null)
			foreach (var buff in buffs)
				if (buff != null && buff.BuffId == buffId) layers += Math.Max(0, buff.Progress);
		return layers;
	}

	private Prediction Build(BattlePlayerData attacker, BattlePlayerData defender, BattleFightData fight)
	{
		int num = attacker.Property.ATK.Value;
		int num2 = num;
		int num3 = defender.Property.DEF.Value;
		int maxDef = num3;
		int value = defender.Property.HP.Value;
		int num4 = 0;
		bool estimated = false;
		KillProbabilityMath.Distribution distribution = KillProbabilityMath.Fixed(num);
		KillProbabilityMath.Distribution distribution2 = KillProbabilityMath.Fixed(num3);
		string text = "战前估算：Property.ATK / DEF（已生效属性，不重复叠加buff/芯片）";
		string note = "当前生效攻击";
		string note2 = "当前生效防御";
		int damageBonus = SyncedPveMarkDamage(attacker, defender);
		string text2 = ((fight == null) ? "未启用PVE筹码入战补算" : "战中不再触发筹码、不再增加入战攻击；标记只读当前同步层数");
		long num5 = ((fight == null) ? PveTurnContext.CurrentPlayerId() : 0);
		bool beforeOwnTurn = fight == null && PveEntryMath.ShouldForecastTurn(attacker.player.Id, num5);
		if (TryProjectPveEntry(attacker, defender, fight, out var entry, beforeOwnTurn))
		{
			distribution = entry.Attack;
			num = distribution.Min;
			num2 = distribution.Max;
			damageBonus = entry.DamageBonus;
			estimated = entry.IsEstimated;
			text += (entry.TurnForecast ? "；本人下次回合开始后预测（假设期间其他状态不变）" : "；当前状态PVE入战预测");
			if (num5 == 0L)
			{
				text += "；回合信息未知，不提前回血";
			}
			note = "当前ATK + 新满血固定加攻 + 美工刀治愈加攻" + (entry.EagleScope ? " + 鹰眼标记加攻" : "") + (entry.HammerActive ? " + 星币锤加攻" : "");
			text2 = "满血=" + entry.FullHealth + "；治愈=" + entry.Cure + "；美工刀=" + entry.Knives + "把，治愈ATK+" + entry.KnifeBonus + "；新满血固定ATK+" + entry.FixedKnifeBonus + "（已生效的固定+2/+4不重复）；普通瞄具=" + entry.OrdinaryScope + "（固定+2已在面板）；鹰眼=" + entry.EagleScope + "；目标标记=" + entry.MarkBefore + "→" + entry.MarkAfter + "（仅预测，不修改）；攻击方HP=" + entry.HpBefore + "→" + entry.HpAfter + (entry.TurnForecast ? "（下次本人回合治愈回血，不再次减半）" : "（当前状态，不重复回血）");
			if (entry.Hammer)
			{
				text2 = text2 + "；星币锤：星币=" + entry.GoldBefore + "，严格>20=" + entry.HammerActive + "，ATK+" + entry.HammerBonus + "，攻击后星币预测=" + entry.GoldAfter + "（先按扣费前余额计算，后扣6；不把5星光当成5星币，不预支轮次奖励）";
			}
			if (entry.HammerRoundingEstimated)
			{
				note += "；星币锤30%非整数，服务端取整未确认，按向下取整假设";
			}
			if (entry.EagleScope)
			{
				note += (entry.OrdinaryScope ? "（两把瞄具先后各施加1层，再按标记层数×2）" : "（先施加1层，再按标记层数×2）");
			}
		}
		string text3 = "估";
		KillProbabilityMath.Distribution without = null;
		int withoutMin = 0;
		int withoutMax = 0;
		bool pending = false;
		// What is added to the whole attack in percent, after the die. The numbers of the fight never have it in them.
		int more = 0;
		int withoutMore = 0;
		if (fight != null)
		{
			BattleRole attackerInfo = fight.attackerInfo;
			BattleRole defenderInfo = fight.defenderInfo;
			num = attackerInfo.MinAtk;
			num2 = attackerInfo.MaxAtk;
			more = withoutMore = Math.Max(0, attackerInfo.AttackBonus);
			num3 = defenderInfo.MinDef;
			maxDef = defenderInfo.MaxDef;
			distribution = RoleDistribution(attackerInfo, attack: true, attacker, out note);
			distribution2 = RoleDistribution(defenderInfo, attack: false, defender, out note2);
			if (distribution != null)
			{
				num = distribution.Min;
				num2 = distribution.Max;
			}
			if (distribution2 != null)
			{
				num3 = distribution2.Min;
				maxDef = distribution2.Max;
			}
			estimated = distribution == null || distribution2 == null;
			num4 = ((attackerInfo.Point >= 1 && attackerInfo.Point <= 6) ? attackerInfo.Point : 0);
			BattleSceneController inst = BattleSceneController.inst;
			UIFight_PlayerInfo uIFight_PlayerInfo = ((inst == null || inst.directorManager == null || inst.directorManager.attacker == null) ? null : inst.directorManager.attacker._UI);
			UIFightWindow activeFightPane = ActiveFightWindow()?.contentPane as UIFightWindow;
			if (activeFightPane is UIFightWindow uIFightWindow && (uIFightWindow.step.selectedIndex == 4 || uIFightWindow.step.selectedIndex == 5) && num4 == 0 && uIFight_PlayerInfo != null && !uIFight_PlayerInfo.isDisposed && uIFight_PlayerInfo.com_Attack.showPoint.selectedIndex > 0 && int.TryParse(uIFight_PlayerInfo.com_Attack.com_Point.txt_Point.text, out var result) && result >= 1 && result <= 6)
			{
				num4 = result;
			}
			text = "战斗：BattleRole.MinAtk/MaxAtk、MinDef/MaxDef（与战斗属性界面同源）";
			text3 = "";
			if (_previewCards && num4 == 0 && attackerInfo.PlayerId == SimpleSingletonProvider<GameLogicManager>.inst.account.GetPlayerID())
			{
				checked
				{
					try
					{
						CardInfoConfigure card = PendingCard(attacker, attackerInfo, activeFightPane);
						if (card != null)
						{
							Adds(card, attacker, out int least, out int most, out int raises);
							KillProbabilityMath.Distribution distribution3 = KillProbabilityMath.Uniform(least, most);
							KillProbabilityMath.Distribution distribution4 = KillProbabilityMath.Add(distribution ?? KillProbabilityMath.Uniform(num, num2), distribution3);
							int num6 = num + distribution3.Min;
							int num7 = num2 + distribution3.Max;
							without = distribution;
							withoutMin = num;
							withoutMax = num2;
							pending = true;
							distribution = distribution4;
							num = num6;
							num2 = num7;
							more = Math.Max(more, raises);
							text3 = "预览估";
							text = text + "；拖动待出卡 #" + card.Id + "（未发送请求）";
							note += "；待出卡特殊增幅待服务器确认";
						}
					}
					catch (Exception ex)
					{
						note += "；待出卡预览范围不支持";
						Report(ex);
					}
				}
			}
		}
		string text4 = CombatName(defender);
		var rules = ReadMonsterRules(attacker, defender, fight != null);
		KillProbabilityMath.Distribution attackDie = DieOf(attacker, true, defender);
		KillProbabilityMath.Distribution defenseDie = DieOf(defender, false, attacker);
		KillProbabilityMath.Result result2 = rules.Evaluate(num, num2, num3, maxDef, value, distribution, distribution2, num4, estimated, damageBonus, attackDie, defenseDie, more);
		if (result2 == null)
		{
			return new Prediction
			{
				Id = defender.player.Id, Name = text4, Prefix = "", Percent = null,
				Detail = (rules.Note.Length > 0 ? rules.Note + "。" : "") + "暂时无法计算击飞率。"
			};
		}
		KillProbabilityMath.Result before = pending ? rules.Evaluate(withoutMin, withoutMax, num3, maxDef, value, without, distribution2, num4, estimated, damageBonus, attackDie, defenseDie, withoutMore) : null;
		StringBuilder stringBuilder = new StringBuilder();
		stringBuilder.AppendLine("攻击方：" + CombatName(attacker) + " [" + attacker.player.Id + "] → 防御方：" + text4 + " [" + defender.player.Id + "]");
		stringBuilder.AppendLine("状态：" + ((text3 == "") ? "战斗数据" : ((text3 == "估") ? "战前估算" : "待出卡预览估算")));
		stringBuilder.AppendLine(text);
		stringBuilder.AppendLine("攻击 " + (num + rules.EntryAttack) + "–" + (num2 + rules.EntryAttack) + " / 防御方DEF " + (num3 + rules.EntryDefense) + "–" + (maxDef + rules.EntryDefense) + " / HP " + value + (more > 0 ? " / 最终攻击 +" + more + "%" : ""));
		if (!string.IsNullOrEmpty(rules.Note)) stringBuilder.AppendLine((defender.characterType == CharacterType.Monster ? "怪物效果　" : "状态效果　") + rules.Note);
		string thrown = "攻击骰 " + ((num4 == 0) ? "1–6 未揭示" : num4.ToString());
		if (rules.Dodge == 0) stringBuilder.AppendLine(thrown + " / 防御骰 1–6 / " + ((num4 == 0) ? "36种骰组合" : "6种防御骰结果") + " / 防御击飞 " + result2.Text);
		else stringBuilder.AppendLine(thrown + (rules.Dodge == MonsterHitRules.AnyPoint ? " / 总是闪避，闪避骰 1–6" : " / 总是闪避，闪避点数固定为 " + rules.Dodge) + " / 闪避击飞 " + result2.Text);
		stringBuilder.AppendLine("概率口径：" + (result2.IsEstimated ? "期望估计（具体假设见下；未知卡牌权重按范围内整数等概率，不代表真实隐藏权重）" : "已知分布加权期望"));
		stringBuilder.AppendLine("骰子：六个点数机会相同；怪物按统计比例，另有状态或筹码限制的按限制算" + Shares("攻", attackDie) + Shares("守", defenseDie));
		stringBuilder.AppendLine("攻击分布：" + note);
		stringBuilder.AppendLine("防御分布：" + note2);
		stringBuilder.AppendLine("筹码补算：" + text2);
		stringBuilder.AppendLine("标记伤害修正：+" + damageBonus + "（本次普通防御结算，最低1点伤害之后；不是每层+1）");
		stringBuilder.AppendLine("攻击方基础Attack=" + attacker.player.Hero.Attack + "；当前有效ATK=" + attacker.Property.ATK.Value);
		stringBuilder.Append("属性来源 ");
		foreach (KeyValuePair<long, AdditionAttribute> additionAttr in attacker.player.Hero.AdditionAttrs)
		{
			stringBuilder.Append(additionAttr.Key + ":ATK" + additionAttr.Value.Attack + " ");
		}
		stringBuilder.AppendLine();
		stringBuilder.Append("buff(ID:Progress) ");
		int num8 = 0;
		if (attacker.buffContainer != null && attacker.buffContainer._buffDict != null)
		{
			foreach (KeyValuePair<long, Buff> item in attacker.buffContainer._buffDict)
			{
				if (num8++ >= 12)
				{
					stringBuilder.Append("…");
					break;
				}
				stringBuilder.Append(item.Value.BuffId + ":" + item.Value.Progress + " ");
			}
		}
		stringBuilder.AppendLine();
		stringBuilder.Append("芯片ID ");
		List<int> relicIds = attacker.GetRelicIds();
		if (relicIds != null)
		{
			foreach (int item2 in relicIds)
			{
				stringBuilder.Append(item2 + " ");
			}
		}
		stringBuilder.AppendLine();
		stringBuilder.Append("支持上述PVE筹码与标记修正，已计入增减受到伤害的状态；未计安全气囊、复活及其他追加伤害、连击。回合预测只模拟一次治愈回血，其他属性/星币/目标标记假设不变，不预支奖励或再次减半；不是最终胜率保证。");
		Prediction prediction = new Prediction
		{
			Id = defender.player.Id,
			Name = text4,
			Prefix = ProbabilityPrefix(defender.characterType == CharacterType.Hero, result2),
			Percent = result2.Text,
			Note = rules.Note,
			Dodge = rules.Dodge,
			Detail = stringBuilder.ToString(),
			Probability = (float)result2.Expected,
			Before = before == null ? -1f : (float)before.Expected,
			Rolled = num4 != 0
		};
		return prediction;
	}

	// There are only a few dice, and each of them is always the same object.
	private static readonly Dictionary<KillProbabilityMath.Distribution, string> _shares = new Dictionary<KillProbabilityMath.Distribution, string>();

	private static string Shares(string side, KillProbabilityMath.Distribution die)
	{
		if (die == null)
		{
			return "";
		}
		if (!_shares.TryGetValue(die, out string text))
		{
			text = "方 1–6 点：";
			for (int i = 1; i <= 6; i++)
			{
				text += (i > 1 ? " / " : "") + KillProbabilityMath.Percent(i >= die.Min && i <= die.Max ? die.Weights[i - die.Min] : 0.0);
			}
			_shares[die] = text;
		}
		return "；" + side + text;
	}

	// The attack card that is about to count while the numbers of the fight do not have it yet: it is dragged, or it has been
	// let go over the table. The game waits for half a second then before it asks the server, and is told the numbers last.
	private CardInfoConfigure PendingCard(BattlePlayerData attacker, BattleRole role, UIFightWindow view)
	{
		if (view == null || view.step.selectedIndex != 3)
		{
			_pending = null;
			return null;
		}
		// When time runs out the game takes the card from the pointer without ending the drag. It goes on with nobody holding
		// anything, even after the same button has become another card. One that is held is above all others, in order 100.
		UIHandCard_Button_Card dragged = Stage.inst.touchCount > 0 ? GObject.draggingObject as UIHandCard_Button_Card : null;
		if (dragged != null && dragged.sortingOrder == 100 && CanBePlayed(dragged, attacker, role))
		{
			_pending = dragged.CardData;
			_pendingButton = dragged;
			_pendingUntil = 0f;
		}
		else if (_pending != null)
		{
			// Back among the others it can be dragged again. A card that is played stays until the server has answered, and the
			// numbers follow a moment later.
			if (_pendingButton.CardData != _pending || _pendingButton.draggable || role.UseCards.Contains(_pending.Guid)) _pending = null;
			else if (_pendingButton.onStage) _pendingUntil = Time.unscaledTime + 3f;
			else if (Time.unscaledTime >= _pendingUntil) _pending = null;
		}
		return _pending?.Config;
	}

	private static bool CanBePlayed(UIHandCard_Button_Card card, BattlePlayerData attacker, BattleRole role)
	{
		HandCardData data = card.CardData;
		if (data == null || card.IsRelease || !card.onStage || !card.touchable || attacker.cardContainer == null || !attacker.cardContainer._HandCards.Contains(data) || role.UseCards.Contains(data.Guid)) return false;
		CardInfoConfigure config = data.Config;
		return config.EffectType == EffectType.Attack && config.Params.Count >= 2 && config.Params[0] <= config.Params[1] &&
			SimpleSingletonProvider<GameLogicManager>.inst.card.cardActions.TryGetValue(config.Id, out var action) && action.GetCostValue(attacker.player.Id, data) <= role.Cost;
	}

	private string StatusMarkup(Prediction p, bool includeCooldown = false)
	{
		return string.IsNullOrEmpty(p.Prefix) ? "" :
			$"[color={GetEffectiveProbabilityColorHex(p.Probability)}]{p.Prefix.Trim().Trim('[', ']')}[/color]";
	}

	private static bool IsPveAttack(BattlePlayerData attacker, BattlePlayerData defender)
	{
		if (attacker != null && defender != null && attacker.Property != null && defender.Property != null && attacker.characterType == CharacterType.Hero)
		{
			return defender.characterType == CharacterType.Monster;
		}
		return false;
	}

	internal static int SyncedPveMarkDamage(BattlePlayerData attacker, BattlePlayerData defender)
	{
		if (!IsPveAttack(attacker, defender) || defender.Property.MarkCount.property.Value <= 0)
		{
			return 0;
		}
		return 1;
	}

	private static bool TryProjectPveEntry(BattlePlayerData attacker, BattlePlayerData defender, BattleFightData fight, out PveEntryMath.Projection entry, bool beforeOwnTurn = false)
	{
		entry = null;
		if (fight != null || !IsPveAttack(attacker, defender))
		{
			return false;
		}
		entry = PveEntryMath.Project(attacker.Property.ATK.Value, attacker.Property.HealthState == HealthState.Full, attacker.Property.CureCount.property.Value, defender.Property.MarkCount.property.Value, attacker.GetRelicIds(), attacker.Property.gold.Value, beforeOwnTurn, attacker.Property.HP.Value, attacker.Property.maxHP);
		return true;
	}

	private void Decorate(GTextField label, Prediction p)
	{
		if (label == null || label.isDisposed)
		{
			return;
		}
		if (string.IsNullOrEmpty(p.Prefix))
		{
			if (_names.TryGetValue(label, out var value))
			{
				Restore(label, value);
				_names.Remove(label);
			}
			return;
		}
		_seen.Add(label);
		if (!_names.TryGetValue(label, out var value2))
		{
			value2 = new NameState
			{
				Original = label.text,
				OriginalUbb = label.UBBEnabled
			};
			_names[label] = value2;
		}
		else if (label.text != value2.Applied)
		{
			value2.Original = label.text;
		}
		value2.Applied = StatusMarkup(p, false) + "  " + value2.Original;
		label.UBBEnabled = true;
		if (label.text != value2.Applied)
		{
			label.text = value2.Applied;
		}
	}

	private static void Restore(GTextField label, NameState state)
	{
		if (!label.isDisposed && label.text == state.Applied)
		{
			label.text = state.Original;
		}
		if (!label.isDisposed) label.UBBEnabled = state.OriginalUbb;
	}

	private void RestoreNames()
	{
		foreach (KeyValuePair<GTextField, NameState> name in _names)
		{
			Restore(name.Key, name.Value);
		}
		_names.Clear();
	}

	// How likely the defender is knocked out in the fight that is on, or null. The names in the lists and the signs above the
	// monsters must not suffer when something goes wrong with it.
	private void LeaveOdds(Prediction p, bool mine)
	{
		try
		{
			_odds = OddsOf(p, mine);
			FightHudRuntime.LeaveOdds(_odds, FightSize);
		}
		catch (Exception ex)
		{
			Report(ex);
		}
	}

	// The very same object for as long as nothing changes: for another one the display is drawn anew.
	private FightOdds OddsOf(Prediction p, bool mine)
	{
		if (p?.Percent == null) return null;
		// What was before is only told in whole numbers, and must not have been rounded twice then.
		double percent = InPercent(p.Probability), before = p.Before < 0f || InPercent(p.Before) == percent ? -1.0 : 100.0 * p.Before;
		Color32 own = _probColor;
		int ink = _autoColor ? -1 : own.r << 16 | own.g << 8 | own.b;
		bool rainbow = _autoColor && _rainbow100;
		FightOdds last = _odds;
		if (last != null && last.Percent == percent && last.Before == before && last.Rolled == p.Rolled && last.Wished == mine && last.Ink == ink && last.Rainbow == rainbow) return last;
		return new FightOdds { Percent = percent, Before = before, Rolled = p.Rolled, Wished = mine, Ink = ink, Rainbow = rainbow };
	}

	// With one digit behind the point. Only what is certain is 0 or 100.
	private static double InPercent(float share) => share >= 1f ? 100.0 : share <= 0f ? 0.0 : Math.Max(.1, Math.Min(99.9, FightHudDraw.Tenths(share * 100.0) / 10.0));

	private void AdjustFightStyle(int fontDelta, float dx, float dy, bool reset = false)
	{
		_fightFontSize = (reset ? XingShuConfigKeys.MatchKillFightSizeDefault : Mathf.Clamp(_fightFontSize + fontDelta, XingShuConfigKeys.MatchKillFightSizeMin, XingShuConfigKeys.MatchKillFightSizeMax));
		_fightX = (reset ? XingShuConfigKeys.MatchKillFightXDefault : Mathf.Clamp(_fightX + dx, XingShuConfigKeys.MatchKillFightXMin, XingShuConfigKeys.MatchKillFightXMax));
		_fightY = (reset ? XingShuConfigKeys.MatchKillFightYDefault : Mathf.Clamp(_fightY + dy, XingShuConfigKeys.MatchKillFightYMin, XingShuConfigKeys.MatchKillFightYMax));
		if (reset)
		{
			_autoColor = XingShuConfigKeys.MatchKillAutoColorDefault;
			_rainbow100 = XingShuConfigKeys.MatchKillRainbow100Default;
			_probColorHex = XingShuConfigKeys.MatchKillProbabilityColorDefault;
			TryParseHexColor(_probColorHex, out _probColor, out _);
			_targetColorHex = XingShuConfigKeys.MatchKillTargetColorDefault;
			TryParseHexColor(_targetColorHex, out _targetColor, out _);
			XingShuConfigService.SetBool(XingShuConfigKeys.MatchKillAutoColor, _autoColor);
			XingShuConfigService.SetBool(XingShuConfigKeys.MatchKillRainbow100, _rainbow100);
			XingShuConfigService.SetString(XingShuConfigKeys.MatchKillProbabilityColor, _probColorHex);
			XingShuConfigService.SetString(XingShuConfigKeys.MatchKillTargetColor, _targetColorHex);
		}
		XingShuConfigService.SetInt(XingShuConfigKeys.MatchKillFightSize, _fightFontSize);
		XingShuConfigService.SetFloat(XingShuConfigKeys.MatchKillFightX, _fightX);
		XingShuConfigService.SetFloat(XingShuConfigKeys.MatchKillFightY, _fightY);
		XingShuConfigService.Save();
		_nextTick = 0f;
	}

	private void ClearSession()
	{
		RestoreNames();
		if (_odds != null) LeaveOdds(null, false);
		_pending = null;
		_predictions.Clear();
		_targetOrder.Clear();
		_items.Clear();
		_seen.Clear();
		_walk.Clear();
		_remove.Clear();
		_battleId = 0L;
		_attackerId = 0L;
		_defenderId = 0L;
		_nextScan = 0f;
	}

	private void SetEnabled(bool value)
	{
		if (_enabled == value)
		{
			return;
		}
		_enabled = value;
		XingShuConfigService.SetBool(XingShuConfigKeys.MatchKillEnabled, value);
		XingShuConfigService.Save();
		if (!value)
		{
			ClearSession();
		}
		_nextTick = 0f;
	}

	private static GTextField Label(GComponent parent, int size, Color color)
	{
		GTextField gTextField = new GTextField();
		gTextField.touchable = false;
		TextFormat textFormat = gTextField.textFormat;
		textFormat.size = size;
		textFormat.color = color;
		gTextField.textFormat = textFormat;
		gTextField.autoSize = AutoSizeType.None;
		parent.AddChild(gTextField);
		return gTextField;
	}

	private static GButton Button(GComponent parent, string title, EventCallback0 action)
	{
		GButton gButton = new GButton();
		gButton.opaque = true;
		gButton.touchable = true;
		gButton.SetSize(120f, 40f);
		parent.AddChild(gButton);
		GGraph gGraph = new GGraph();
		gGraph.SetSize(120f, 40f);
		gGraph.DrawRect(gGraph.width, gGraph.height, 1, new Color(0.35f, 0.42f, 0.5f), new Color(0.12f, 0.16f, 0.22f));
		gGraph.touchable = false;
		gButton.AddChild(gGraph);
		gGraph.AddRelation(gButton, FairyGUI.RelationType.Size);
		gButton.rootContainer.hitArea = new ShapeHitTest(gGraph.displayObject);
		GTextField label = Label(gButton, 16, Color.white);
		label.name = "caption";
		label.SetSize(120f, 40f);
		label.align = AlignType.Center;
		label.verticalAlign = VertAlignType.Middle;
		label.text = title;
		label.AddRelation(gButton, FairyGUI.RelationType.Size);
		gButton.onClick.Add((EventCallback0)delegate
		{
			Debug.Log("[XingShu KillProbability UI v2] click: " + label.text);
			action();
		});
		return gButton;
	}

	private static void Caption(GButton button, string text)
	{
		((GTextField)button.GetChild("caption")).text = text;
	}

	private bool IsFeatureEnabled()
	{
		return _enabled;
	}

	private bool IsPanelOpen()
	{
		if (_panel != null && !_panel.isDisposed)
		{
			return _panel.isShowing;
		}
		return false;
	}

	private void RequestTogglePanel()
	{
		if (UseModernView)
		{
			try
			{
				AssistBallGUI assistBall = UnityEngine.Object.FindObjectOfType<AssistBallGUI>();
				if (assistBall != null)
				{
					assistBall.SetMenuOpen(false);
				}
			}
			catch { }
			XingShuRuntime.UI.XingShuUICenter.OpenKnockbackPage();
			return;
		}
		_togglePanelRequested = true;
	}

	private void TogglePanel()
	{
		if (IsPanelOpen())
		{
			ClosePanel();
		}
		else
		{
			OpenPanel();
		}
	}

	private void ClosePanel()
	{
		if (_panel != null && !_panel.isDisposed)
		{
			_panel.StopDrag();
			_panel.HideImmediately();
		}
		Debug.Log("[XingShu KillProbability UI] panel closed");
	}

	private void DisposePanel()
	{
		if (_panel != null && !_panel.isDisposed)
		{
			_panel.StopDrag();
			_panel.Dispose();
		}
		_panel = null;
		_pane = null;
		_dragArea = null;
		_panelPlaced = false;
	}

	private void PanelFailed(Exception ex)
	{
		_lastError = "窗口异常：" + ex.GetType().Name + ": " + ex.Message;
		Debug.LogWarning("[XingShu KillProbability UI] " + ex);
		DisposePanel();
	}

	private void OpenPanel()
	{
		if (_panel == null || _panel.isDisposed)
		{
			_panel = new Window();
			_panel.modal = false;
			_panel.opaque = true;
			XingShuOverlayInput.Protect(_panel);
			_panel.name = "XINGSHU_KillProbability_Settings";
			_panel.sortingOrder = 10000;
			_panel.touchable = true;
			_panel.onTouchBegin.Add((EventCallback0)delegate
			{
				Debug.Log("[XingShu KillProbability UI v2] panel pointer down");
			});
			_pane = new GComponent();
			_pane.opaque = true;
			_pane.SetSize(620f, 560f);
			GGraph gGraph = new GGraph();
			gGraph.SetSize(620f, 560f);
			gGraph.DrawRect(gGraph.width, gGraph.height, 1, new Color(0.3f, 0.38f, 0.45f), new Color(0.065f, 0.085f, 0.12f, 0.98f));
			gGraph.touchable = false;
			_pane.AddChild(gGraph);
			gGraph.AddRelation(_pane, FairyGUI.RelationType.Size);
			_dragArea = new GGraph();
			_dragArea.name = "XINGSHU_KillPanel_DragArea";
			_dragArea.SetSize(620f, 44f);
			_dragArea.touchable = true;
			_pane.AddChild(_dragArea);
			_heading = Label(_pane, 20, Color.white);
			_detail = Label(_pane, 15, new Color(0.78f, 0.85f, 0.9f));
			_detail.singleLine = false;
			_toggle = Button(_pane, "", delegate
			{
				SetEnabled(!_enabled);
				RefreshPanel();
			});
			_previewToggle = Button(_pane, "", delegate
			{
				_previewCards = !_previewCards;
				RefreshPanel();
			});
			_previous = Button(_pane, "上个目标", delegate
			{
				_page--;
				_detailPage = 0;
				RefreshPanel();
			});
			_next = Button(_pane, "下个目标", delegate
			{
				_page++;
				_detailPage = 0;
				RefreshPanel();
			});
			_details = Button(_pane, "详情翻页", delegate
			{
				_detailPage++;
				RefreshPanel();
			});
			_close = Button(_pane, "关闭", ClosePanel);
			_fightStyleSummary = Label(_pane, 16, new Color(1f, 0.91f, 0.55f));
			_fontSmaller = Button(_pane, "字号 −", delegate
			{
				AdjustFightStyle(-2, 0f, 0f);
			});
			_fontLarger = Button(_pane, "字号 +", delegate
			{
				AdjustFightStyle(2, 0f, 0f);
			});
			_fightReset = Button(_pane, "恢复默认", delegate
			{
				AdjustFightStyle(0, 0f, 0f, reset: true);
			});
			_fightLeft = Button(_pane, "左移", delegate
			{
				AdjustFightStyle(0, -10f, 0f);
			});
			_fightRight = Button(_pane, "右移", delegate
			{
				AdjustFightStyle(0, 10f, 0f);
			});
			_fightUp = Button(_pane, "上移", delegate
			{
				AdjustFightStyle(0, 0f, -10f);
			});
			_fightDown = Button(_pane, "下移", delegate
			{
				AdjustFightStyle(0, 0f, 10f);
			});
			_panel.contentPane = _pane;
			_panel.dragArea = _dragArea;
			_panel.onDragMove.Add((EventCallback0)delegate
			{
				LayoutPanel(center: false);
			});
			_panel.onDragEnd.Add((EventCallback0)delegate
			{
				LayoutPanel(center: false);
			});
		}
		_panel.Show();
		LayoutPanel(!_panelPlaced);
		RefreshPanel();
		Debug.Log("[XingShu KillProbability UI v2] panel opened; order=" + _panel.sortingOrder + "; rootTouchable=" + GRoot.inst.touchable + "; panelTouchable=" + _panel.touchable);
	}

	private void LayoutPanel(bool center)
	{
		if (_panel != null && !_panel.isDisposed)
		{
			Rect safeScreenRect = XingShuMobileUIHelper.SafeScreenRect;
			float num = GRoot.inst.width / (float)Mathf.Max(1, Screen.width);
			float num2 = GRoot.inst.height / (float)Mathf.Max(1, Screen.height);
			Rect bounds = new Rect(safeScreenRect.x * num + 6f, ((float)Screen.height - safeScreenRect.yMax) * num2 + 6f, Mathf.Max(1f, safeScreenRect.width * num - 12f), Mathf.Max(1f, safeScreenRect.height * num2 - 12f));
			float num3 = Mathf.Min(620f, bounds.width);
			float num4 = Mathf.Min(560f, bounds.height);
			if (_panel.width != num3 || _panel.height != num4)
			{
				_panel.SetSize(num3, num4);
			}
			Rect value = new Rect(_panel.x, _panel.y, num3, num4);
			if (center)
			{
				value.x = bounds.x + (bounds.width - num3) / 2f;
				value.y = bounds.y + (bounds.height - num4) / 2f;
			}
			Rect rect = XingShuMobileUIHelper.FitRect(value, bounds);
			if (_panel.x != rect.x || _panel.y != rect.y)
			{
				_panel.SetXY(rect.x, rect.y);
			}
			_dragArea.SetSize(num3, 44f);
			_panelPlaced = true;
		}
	}

	private void RefreshPanel()
	{
		LayoutPanel(center: false);
		float width = _panel.width;
		float height = _panel.height;
		_heading.SetXY(18f, 14f);
		_heading.SetSize(width - 36f, 28f);
		_heading.text = "对局增强 · 击飞概率 [UI v2]（拖动标题移动）";
		float num = (width - 44f) / 2f;
		_toggle.SetXY(16f, 52f);
		_toggle.SetSize(num, 40f);
		_previewToggle.SetXY(28f + num, 52f);
		_previewToggle.SetSize(num, 40f);
		Caption(_toggle, _enabled ? "已启用 · 点击停用" : "已停用 · 点击启用");
		Caption(_previewToggle, _previewCards ? "拖动卡预览：开" : "拖动卡预览：关");
		_fightStyleSummary.SetXY(18f, 102f);
		_fightStyleSummary.SetSize(width - 36f, 24f);
		_fightStyleSummary.text = "战斗文字  字号:" + _fightFontSize + "  X:" + _fightX + "  Y:" + _fightY + "  模式:" + (_autoColor ? "自动分段" : "手动") + (_rainbow100 ? "+炫彩" : "") + "  目标:" + _targetColorHex;
		float num2 = (width - 56f) / 3f;
		_fontSmaller.SetXY(16f, 130f);
		_fontSmaller.SetSize(num2, 40f);
		_fontLarger.SetXY(28f + num2, 130f);
		_fontLarger.SetSize(num2, 40f);
		_fightReset.SetXY(40f + num2 * 2f, 130f);
		_fightReset.SetSize(num2, 40f);
		float num3 = (width - 68f) / 4f;
		_fightLeft.SetXY(16f, 176f);
		_fightLeft.SetSize(num3, 40f);
		_fightRight.SetXY(28f + num3, 176f);
		_fightRight.SetSize(num3, 40f);
		_fightUp.SetXY(40f + num3 * 2f, 176f);
		_fightUp.SetSize(num3, 40f);
		_fightDown.SetXY(52f + num3 * 3f, 176f);
		_fightDown.SetSize(num3, 40f);
		_detail.SetXY(18f, 228f);
		_detail.SetSize(width - 36f, Mathf.Max(1f, height - 292f));
		int count = _targetOrder.Count;
		_page = ((count != 0) ? ((_page % count + count) % count) : 0);
		string text = _status + "\n计算方式：攻击一次就击飞对方的概率，双方各掷一枚骰子。对方按防御计算，总是闪避的怪物按闪避计算。\n";
		if (count > 0)
		{
			Prediction prediction = _predictions[_targetOrder[_page]];
			text = text + "\n" + (_page + 1) + "/" + count + "  " + prediction.Prefix + prediction.Name + "\n" + prediction.Detail;
		}
		else
		{
			text += "\n显示当前战斗防御方（玩家/怪物）的风险，以及本人对其他怪物的战前估算。\n关闭面板不会停用功能。";
		}
		if (_lastError.Length > 0)
		{
			text = text + "\n最近异常：" + _lastError;
		}
		List<string> list = new List<string>();
		int num4 = Mathf.Max(8, (int)((width - 36f) / 15f));
		string[] array = text.Split('\n');
		foreach (string text2 in array)
		{
			if (text2.Length == 0)
			{
				list.Add("");
			}
			for (int j = 0; j < text2.Length; j += num4)
			{
				list.Add(text2.Substring(j, Math.Min(num4, text2.Length - j)));
			}
		}
		int num5 = Mathf.Max(1, (int)(_detail.height / 22f) - 1);
		int num6 = Math.Max(1, (list.Count + num5 - 1) / num5);
		_detailPage %= num6;
		int num7 = _detailPage * num5;
		_detail.text = "详情 " + (_detailPage + 1) + "/" + num6 + "\n" + string.Join("\n", list.GetRange(num7, Math.Min(num5, list.Count - num7)).ToArray());
		float yv = height - 52f;
		float num8 = (width - 68f) / 4f;
		_previous.SetXY(16f, yv);
		_previous.SetSize(num8, 40f);
		_next.SetXY(28f + num8, yv);
		_next.SetSize(num8, 40f);
		_details.SetXY(40f + num8 * 2f, yv);
		_details.SetSize(num8, 40f);
		_close.SetXY(52f + num8 * 3f, yv);
		_close.SetSize(num8, 40f);
	}
}
