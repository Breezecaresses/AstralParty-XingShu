using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using Core.Scene;
using Core.Unit;
using FairyGUI;
using GameLogic;
using Tools;
using UI;
using UnityEngine;
using XingShuRuntime.Utilities;

namespace XingShuRuntime.VoiceSubtitle;

internal sealed class ScreenReader
{
	private const int Top = 2000;

	private const int Lowest = 11;

	private const int MaxNodes = 400;

	private const float Again = 0.5f;

	public readonly ScreenFacts Facts = new ScreenFacts();

	public GObject Mine;

	private readonly List<GComponent> _open = new List<GComponent>();

	private readonly List<GObject> _bars = new List<GObject>();

	private readonly List<GObject> _tips = new List<GObject>();

	private GComponent _board;

	private BaseWindow _opening;

	private float _openingAt;

	private long _sign;

	private float _at = -9f;

	private float _raisedAt = -9f;

	private float _columnAt = -9f;

	private int _left;

	private int _talkers = -2;

	private bool _quiet;

	private bool _handsFound;

	private int _times;

	private double _total;

	private double _worst;

	public bool Read(float now, bool fresh)
	{
		GRoot inst = GRoot.inst;
		ScreenFacts facts = Facts;
		facts.W = inst.width;
		facts.H = inst.height;
		if (fresh)
		{
			_columnAt = -9f;
		}
		long num = Windows(inst, facts, now);
		if (fresh && Opening(inst, now))
		{
			facts.AnyWindow = true;
		}
		if (!fresh && num == _sign && now - _at < 0.5f)
		{
			facts.Silent |= _quiet;
			return false;
		}
		_sign = num;
		_at = now;
		Stopwatch stopwatch = Stopwatch.StartNew();
		_quiet = KeepQuiet();
		facts.Silent |= _quiet;
		Gather(facts);
		double totalMilliseconds = stopwatch.Elapsed.TotalMilliseconds;
		_times++;
		_total += totalMilliseconds;
		_worst = Math.Max(_worst, totalMilliseconds);
		return true;
	}

	public string Cost()
	{
		string result = "看画面 " + _times + " 次，平均 " + ((_times == 0) ? 0.0 : (_total / (double)_times)).ToString("0.0", CultureInfo.InvariantCulture) + " 毫秒，最长 " + _worst.ToString("0.0", CultureInfo.InvariantCulture) + " 毫秒" + (_handsFound ? "" : "，没有见过展开的手牌");
		_times = 0;
		_total = (_worst = 0.0);
		return result;
	}

	private long Windows(GRoot root, ScreenFacts s, float now)
	{
		_open.Clear();
		_bars.Clear();
		_tips.Clear();
		_board = null;
		s.Board = null;
		s.Raised.Clear();
		s.Settled.Clear();
		s.Fight = (s.Big = (s.AnyWindow = (s.Clash = (s.Silent = false))));
		s.FightStep = 0;
		s.SideLow = (s.HasBand = false);
		s.SideEdge = s.W / 2f + 270f;
		GList gList = null;
		bool flag = false;
		bool flag2 = false;
		int num = 0;
		long num2 = (long)s.W * 4099 + (long)s.H;
		bool hasAnyPopup = root.hasAnyPopup;
		for (int num3 = root.numChildren - 1; num3 >= 0; num3--)
		{
			if (!(root.GetChildAt(num3) is GComponent { sortingOrder: var sortingOrder } gComponent))
			{
				continue;
			}
			if (sortingOrder < 11 && !hasAnyPopup)
			{
				break;
			}
			if (gComponent == Mine || !Seen(gComponent))
			{
				continue;
			}
			BaseWindow baseWindow = gComponent as BaseWindow;
			if (baseWindow != null && sortingOrder < 11)
			{
				continue;
			}
			if (baseWindow is TutorialWindow || baseWindow is GuideWindow || baseWindow is StoryWindow || baseWindow is LoadingWindow)
			{
				s.Silent = true;
			}
			if (sortingOrder >= 2000)
			{
				continue;
			}
			if (baseWindow == null)
			{
				if (gComponent is UIHandCardPanel uIHandCardPanel)
				{
					if (!(uIHandCardPanel.scaleX < 0.01f))
					{
						if (Raise(uIHandCardPanel.container_Card, s))
						{
							num = sortingOrder;
						}
						num2 = Bar(uIHandCardPanel, "XINGSHU_HandOrganizerToolbar", num2);
						num2 = Bar(uIHandCardPanel, "XINGSHU_HandPanelTouch", num2);
					}
				}
				else if (gComponent.name == "XINGSHU_SelectionShowcase")
				{
					flag2 = true;
					_board = gComponent.GetChild("XINGSHU_SelectionShowcase_Group") as GComponent;
					if (_board == null || !Seen(_board))
					{
						_board = null;
						continue;
					}
					s.Board = On(_board, 0f, 0f, _board.width, _board.height);
					num2 = (((num2 * 31 + (long)s.Board.L) * 31 + (long)s.Board.T) * 31 + (long)s.Board.R) * 31 + (long)s.Board.B;
				}
				else if (gComponent.name == "XINGSHU_EventSpawnBannerRoot")
				{
					_bars.Add(gComponent);
					num2 = num2 * 31 + gComponent.GetHashCode();
				}
				else if (hasAnyPopup && (gComponent is UICom_Card || gComponent is UICom_BuffInfo || gComponent is UIHandCard_Com_CardTip || gComponent is UIBattleInfo_Com_RoundAwardTip))
				{
					UICom_BuffInfo uICom_BuffInfo = gComponent as UICom_BuffInfo;
					_tips.Add((uICom_BuffInfo != null && uICom_BuffInfo.list_Buff != null) ? uICom_BuffInfo.list_Buff : gComponent);
					num2 = num2 * 31 + gComponent.GetHashCode();
				}
				else if (sortingOrder == 300)
				{
					s.AnyWindow = true;
					_open.Add(gComponent);
					num2 = num2 * 31 + gComponent.GetHashCode();
				}
				continue;
			}
			GComponent contentPane = baseWindow.contentPane;
			if (contentPane == null)
			{
				continue;
			}
			if (baseWindow is ExpressionListWindow)
			{
				if (contentPane is UIExpressionListWindow uIExpressionListWindow && baseWindow.initialized)
				{
					gList = uIExpressionListWindow.list_Plaform;
				}
				continue;
			}
			Controller controller = contentPane.GetController("Hide");
			bool flag3 = controller != null && controller.selectedIndex == 1;
			if (controller == null)
			{
				controller = contentPane.GetController("HideUI");
				flag3 = controller != null && controller.selectedIndex == 0;
			}
			if (!flag3)
			{
				if (sortingOrder > 1000)
				{
					flag2 = true;
				}
				if (baseWindow is SkillWindow || baseWindow is LandShopWindow || baseWindow is RelicWindow || baseWindow is LandRelicWindow || baseWindow is LandVendorWindow || baseWindow is LandBuildShopWindow || baseWindow is StoryWindow)
				{
					flag = true;
				}
				if (baseWindow is LandShopWindow)
				{
					s.SideLow = true;
					s.SideEdge = s.W / 2f + 410f;
				}
				if (!(baseWindow is LandFillingStationWindow) && !(baseWindow is BattleLandTipWindow))
				{
					s.AnyWindow = true;
				}
			}
			num2 = num2 * 31 + gComponent.GetHashCode();
			if (controller != null)
			{
				num2 = num2 * 31 + controller.selectedIndex;
			}
			if (contentPane is UIFightWindow uIFightWindow)
			{
				s.FightStep = ((uIFightWindow.step != null) ? uIFightWindow.step.selectedIndex : 0);
				s.Fight = s.FightStep >= 2;
				num2 = num2 * 31 + (s.Fight ? 2 : s.FightStep);
				if (s.Fight)
				{
					s.SideLow = (s.HasBand = true);
					s.BandTop = s.H / 2f + 120f;
					s.BandBottom = s.H / 2f + 320f;
					s.Clash = Clash(s.FightStep);
					Raise(uIFightWindow.com_Card, s);
					continue;
				}
			}
			if (contentPane is UICardWindow { showContent: not null } uICardWindow)
			{
				int selectedIndex = uICardWindow.showContent.selectedIndex;
				num2 = num2 * 31 + selectedIndex;
				s.Big = selectedIndex == 2;
				if (s.Big)
				{
					Targets(uICardWindow.com_CardResult, s);
				}
			}
			_open.Add(contentPane);
		}
		if (num > 0)
		{
			s.Layer = ((flag2 || s.Fight) ? 2000 : (num - 1));
			_raisedAt = now;
		}
		else if (s.Fight || now - _raisedAt >= 0.25f)
		{
			s.Layer = 2000;
		}
		int num4 = ((gList == null || flag) ? (-1) : gList.numChildren);
		if (num4 != _talkers || now - _columnAt >= 0.1f)
		{
			_talkers = num4;
			_columnAt = now;
			s.Talks.Clear();
			Column(gList, flag, s);
		}
		num2 = num2 * 31 + s.Talks.Count;
		if (s.Fight)
		{
			_board = null;
			s.Board = null;
			// It lies where a line would go. The raised cards have to stay the first ones, as they are looked up by number.
			// Once it has been moved up from there, it is in nobody's way.
			if (FightHudRuntime.TryGetShelf(out PanelBox shelf) && shelf.Bottom > s.H * .5f + 60f)
			{
				s.Settled.Add(new Box(shelf.X, shelf.Y, shelf.Right, shelf.Bottom));
				num2 = num2 * 31 + (long)shelf.Y;
			}
		}
		UIBattleInfoPanel uIBattleInfoPanel = Board();
		s.BigWords = uIBattleInfoPanel != null && (Shown(uIBattleInfoPanel.com_LandTip) || Shown(uIBattleInfoPanel.txt_DicePoint));
		return num2;
	}

	private bool Opening(GRoot root, float now)
	{
		BaseWindow baseWindow = null;
		int num = root.numChildren - 1;
		while (num >= 0 && baseWindow == null)
		{
			if (root.GetChildAt(num) is BaseWindow { initialized: false, config: not null } baseWindow2 && !(baseWindow2 is ExpressionListWindow) && !(baseWindow2 is LandFillingStationWindow) && !(baseWindow2 is BattleLandTipWindow))
			{
				int layer = baseWindow2.config.Layer;
				if (layer >= 11 && layer < 2000)
				{
					baseWindow = baseWindow2;
				}
			}
			num--;
		}
		if (baseWindow != _opening)
		{
			_opening = baseWindow;
			_openingAt = now;
		}
		if (baseWindow != null)
		{
			return now - _openingAt < 3f;
		}
		return false;
	}

	private long Bar(GComponent owner, string name, long sign)
	{
		GObject child = owner.GetChild(name);
		if (child == null || !Seen(child))
		{
			return sign;
		}
		_bars.Add(child);
		return sign * 31 + child.GetHashCode();
	}

	private static bool Raise(GComponent cards, ScreenFacts s)
	{
		bool result = false;
		if (cards == null || cards.isDisposed)
		{
			return false;
		}
		for (int num = cards.numChildren - 1; num >= 0; num--)
		{
			GObject childAt = cards.GetChildAt(num);
			if (childAt.sortingOrder < 100)
			{
				break;
			}
			if (childAt is UIHandCard_Button_Card { visible: not false, com_Card: not null } uIHandCard_Button_Card && uIHandCard_Button_Card.com_Card.visible)
			{
				GObject com_Card = uIHandCard_Button_Card.com_Card;
				Box box = On(com_Card, 0f, 0f, com_Card.width, com_Card.height);
				float t = s.H - uIHandCard_Button_Card.height * 0.7f * uIHandCard_Button_Card.scaleX - com_Card.height * com_Card.scaleY * 0.5f;
				s.Raised.Add(box);
				s.Settled.Add(new Box(box.L, t, box.R, s.H));
				result = true;
			}
		}
		return result;
	}

	private static bool Clash(int step)
	{
		if (step == 6)
		{
			return true;
		}
		BattleSceneController inst = BattleSceneController.inst;
		if (inst == null || inst.directorManager == null)
		{
			return false;
		}
		BattleActor attacker = inst.directorManager.attacker;
		if (attacker == null || attacker._UI == null || attacker._UI.com_Attack == null)
		{
			return false;
		}
		Controller showPoint = attacker._UI.com_Attack.showPoint;
		if (showPoint != null)
		{
			return showPoint.selectedIndex == 2;
		}
		return false;
	}

	private static void Targets(UICardWin_Com_CardResult result, ScreenFacts s)
	{
		if (result != null && result.targetState != null && result.targetState.selectedIndex == 1 && result.list_Traget != null)
		{
			GList list_Traget = result.list_Traget;
			list_Traget.EnsureBoundsCorrect();
			if (list_Traget.numChildren != 0)
			{
				s.SideLow = (s.HasBand = true);
				s.BandTop = list_Traget.GetChildAt(0).LocalToRoot(new Vector2(0f, -26f), GRoot.inst).y;
				s.BandBottom = list_Traget.GetChildAt(list_Traget.numChildren - 1).LocalToRoot(new Vector2(0f, 130f), GRoot.inst).y;
			}
		}
	}

	private static void Column(GList list, bool covered, ScreenFacts s)
	{
		if (list == null || list.isDisposed)
		{
			float num = Mathf.Ceil(Screen.safeArea.width / GRoot.contentScaleFactor);
			s.SideRight = (s.W + num) * 0.5f - (Application.isMobilePlatform ? 124f : 80.6f);
			s.SideBottom = s.H * 0.5f + 298f;
			return;
		}
		Vector2 vector = list.LocalToRoot(new Vector2(0f, list.height), GRoot.inst);
		s.SideRight = vector.x;
		s.SideBottom = vector.y;
		if (covered)
		{
			return;
		}
		bool flag = false;
		for (int num2 = list.numChildren - 1; num2 >= 0; num2--)
		{
			GObject childAt = list.GetChildAt(num2);
			if (childAt.visible)
			{
				if (!flag)
				{
					list.EnsureBoundsCorrect();
					flag = true;
				}
				Box box = On(childAt, 0f, 0f, childAt.width, childAt.height);
				box.R = Math.Max(box.R, vector.x);
				GComponent gComponent = childAt as GComponent;
				for (int num3 = ((gComponent == null) ? (-1) : (gComponent.numChildren - 1)); num3 >= 0; num3--)
				{
					GObject childAt2 = gComponent.GetChildAt(num3);
					if (childAt2.displayObject != null && Seen(childAt2))
					{
						box.L = Math.Min(box.L, On(childAt2, 0f, 0f, childAt2.width, childAt2.height).L);
					}
				}
				s.Talks.Add(box);
			}
		}
	}

	private void Gather(ScreenFacts s)
	{
		s.Boxes.Clear();
		s.Keep.Clear();
		s.HandTop = s.H;
		_left = 400;
		for (int i = 0; i < _open.Count; i++)
		{
			int count = s.Boxes.Count;
			Walk(_open[i], s);
			if (s.Board == null || !(_open[i] is UICardWindow))
			{
				continue;
			}
			for (int num = s.Boxes.Count - 1; num >= count; num--)
			{
				float num2 = (s.Boxes[num].L + s.Boxes[num].R) / 2f;
				float num3 = (s.Boxes[num].T + s.Boxes[num].B) / 2f;
				if (s.Board.Hits(num2, num3, num2, num3))
				{
					s.Boxes.RemoveAt(num);
				}
			}
		}
		if (_board != null)
		{
			Showcase(_board, s);
		}
		for (int j = 0; j < _tips.Count; j++)
		{
			Add(s, On(_tips[j], 0f, 0f, _tips[j].width, _tips[j].height));
		}
		for (int k = 0; k < _bars.Count; k++)
		{
			GObject gObject = _bars[k];
			Box box = On(gObject, 0f, 0f, gObject.width, gObject.height);
			if (!(box.R - box.L < 1f))
			{
				if (gObject.name.StartsWith("XINGSHU_Hand", StringComparison.Ordinal) && box.B > s.H - 345f)
				{
					box.B = s.H;
					s.HandTop = Math.Min(s.HandTop, box.T);
				}
				Add(s, box);
			}
		}
		UIBattleInfoPanel uIBattleInfoPanel = Board();
		if (uIBattleInfoPanel == null)
		{
			return;
		}
		if (uIBattleInfoPanel.com_MapInfo != null && uIBattleInfoPanel.com_MapInfo.showMap != null && uIBattleInfoPanel.com_MapInfo.showMap.selectedIndex == 1 && uIBattleInfoPanel.com_MapInfo.com_Minimap != null)
		{
			GObject com_Minimap = uIBattleInfoPanel.com_MapInfo.com_Minimap;
			if (Seen(com_Minimap))
			{
				Add(s, On(com_Minimap, 0f, 0f, com_Minimap.width, com_Minimap.height));
			}
		}
		GComponent com_GameModeComponent = uIBattleInfoPanel.com_GameModeComponent;
		for (int num4 = ((com_GameModeComponent == null) ? (-1) : (com_GameModeComponent.numChildren - 1)); num4 >= 0; num4--)
		{
			if (com_GameModeComponent.GetChildAt(num4) is UIBattleInfo_Com_PVEProgress { showTaskInfo: not null } uIBattleInfo_Com_PVEProgress && uIBattleInfo_Com_PVEProgress.showTaskInfo.selectedIndex == 1 && uIBattleInfo_Com_PVEProgress.list_Task != null && Seen(uIBattleInfo_Com_PVEProgress.list_Task))
			{
				Add(s, On(uIBattleInfo_Com_PVEProgress.list_Task, 0f, 0f, uIBattleInfo_Com_PVEProgress.list_Task.width, uIBattleInfo_Com_PVEProgress.list_Task.height));
			}
		}
		GObject stages = uIBattleInfoPanel.GetChild(BonnieView.LayerName);
		if (stages != null && Seen(stages))
		{
			Add(s, On(stages, 0f, 0f, stages.width, stages.height));
		}
		Players(uIBattleInfoPanel, s);
	}

	private void Walk(GComponent parent, ScreenFacts s)
	{
		int i = 0;
		for (int numChildren = parent.numChildren; i < numChildren; i++)
		{
			if (_left <= 0)
			{
				break;
			}
			GObject childAt = parent.GetChildAt(i);
			_left--;
			if (childAt.displayObject == null || !Seen(childAt))
			{
				continue;
			}
			if (childAt is GButton { touchable: not false } gButton && gButton.width * gButton.height < 0.45f * s.W * s.H)
			{
				Add(s, On(childAt, 8f, 8f, childAt.width - 16f, childAt.height - 16f));
			}
			else if (childAt is GTextField gTextField)
			{
				if (!string.IsNullOrEmpty(gTextField.text))
				{
					Add(s, Words(gTextField));
				}
			}
			else if (childAt is GComponent gComponent)
			{
				if (gComponent.scrollPane == null)
				{
					Walk(gComponent, s);
				}
				else if (gComponent.numChildren > 0)
				{
					Add(s, On(gComponent, 0f, 0f, gComponent.width, gComponent.height));
				}
			}
		}
	}

	private void Showcase(GComponent parent, ScreenFacts s)
	{
		int i = 0;
		for (int numChildren = parent.numChildren; i < numChildren; i++)
		{
			if (_left <= 0)
			{
				break;
			}
			GObject childAt = parent.GetChildAt(i);
			_left--;
			if (childAt.displayObject == null || !Seen(childAt))
			{
				continue;
			}
			if (childAt is GTextField gTextField)
			{
				if (!string.IsNullOrEmpty(gTextField.text))
				{
					Add(s, Words(gTextField));
				}
			}
			else if (childAt is UICom_Card { txt_Name: not null, txt_Content: not null } uICom_Card)
			{
				Box box = On(uICom_Card.txt_Name, 0f, 0f, uICom_Card.txt_Name.width, uICom_Card.txt_Name.height);
				Box box2 = On(uICom_Card.txt_Content, 0f, 0f, uICom_Card.txt_Content.width, uICom_Card.txt_Content.height);
				Add(s, new Box(Math.Min(box.L, box2.L), box.T, Math.Max(box.R, box2.R), box2.B));
			}
			else if (childAt is GComponent gComponent)
			{
				if (gComponent.touchable && gComponent.opaque)
				{
					Add(s, On(gComponent, 0f, 0f, gComponent.width, gComponent.height));
				}
				else
				{
					Showcase(gComponent, s);
				}
			}
		}
	}

	private static Box Words(GTextField t)
	{
		float num = Math.Min(t.width, t.textWidth);
		float num2 = Math.Min(t.height, t.textHeight);
		float x = ((t.align == AlignType.Center) ? ((t.width - num) / 2f) : ((t.align == AlignType.Right) ? (t.width - num) : 0f));
		float y = ((t.verticalAlign == VertAlignType.Middle) ? ((t.height - num2) / 2f) : ((t.verticalAlign == VertAlignType.Bottom) ? (t.height - num2) : 0f));
		return On(t, x, y, num, num2);
	}

	private static void Add(ScreenFacts s, Box box)
	{
		if (box.R - box.L < 2f || box.B - box.T < 2f || box.R < 0f || box.L > s.W || box.B < 0f || box.T > s.H)
		{
			return;
		}
		for (int i = 0; i < s.Boxes.Count; i++)
		{
			if (s.Boxes[i].Holds(box))
			{
				return;
			}
		}
		s.Boxes.Add(box);
	}

	private void Players(UIBattleInfoPanel board, ScreenFacts s)
	{
		if (board.com_BattlePlayer != null && Shown(board.com_BattlePlayer) && board.com_BattlePlayer.com_Container != null)
		{
			UIBattleInfo_Com_PlayerContainer com_Container = board.com_BattlePlayer.com_Container;
			if (Shown(com_Container))
			{
				Player(com_Container.com_Player_1, s);
				Player(com_Container.com_Player_2, s);
				Player(com_Container.com_Player_3, s);
				Player(com_Container.com_Player_4, s);
				Hands(board, s);
				Hands(board.com_BattlePlayer, s);
				Hands(com_Container, s);
			}
		}
	}

	private void Player(GComponent card, ScreenFacts s)
	{
		if (card == null || !Shown(card))
		{
			return;
		}
		Box box = On(card, -60f, -2f, 457f, 170f);
		if (box.R - box.L < 1f)
		{
			return;
		}
		s.Keep.Add(box);
		GComponent gComponent = card.GetChild("XINGSHU_PanelTray") as GComponent;
		for (int num = ((gComponent == null) ? (-1) : (gComponent.numChildren - 1)); num >= 0; num--)
		{
			if (gComponent.GetChildAt(num) is GComponent { visible: not false, numChildren: not 0 } gComponent2 && !(gComponent2.GetChildAt(0).name != "XINGSHU_PanelCards"))
			{
				Keep(gComponent2, s);
			}
		}
	}

	private void Hands(GComponent parent, ScreenFacts s)
	{
		for (int num = parent.numChildren - 1; num >= 0; num--)
		{
			if (parent.GetChildAt(num) is GComponent gComponent && !(gComponent.name != "__xingshu_roster_hand") && Seen(gComponent))
			{
				GObject child = gComponent.GetChild("IndividualCards");
				if (child != null && child.visible)
				{
					Keep(child, s);
				}
			}
		}
	}

	private void Keep(GObject cards, ScreenFacts s)
	{
		Box box = On(cards, 0f, 0f, cards.width, cards.height);
		if (!(box.R - box.L < 2f))
		{
			_handsFound = true;
			s.Keep.Add(box);
		}
	}

	private static bool KeepQuiet()
	{
		if (!InBattle() || !SimpleSingletonProvider<UIManager>.hasInstance)
		{
			return true;
		}
		GameLogicManager inst = SimpleSingletonProvider<GameLogicManager>.inst;
		if (inst.room == null || inst.room.curRoomInfo == null)
		{
			return true;
		}
		if (!BattleConfig.IsNovice(inst.room.curRoomInfo.MapType))
		{
			return SimpleSingletonProvider<UIManager>.inst.IsShowTutorial();
		}
		return true;
	}

	public static bool InBattle()
	{
		if (SimpleSingletonProvider<GameLogicManager>.hasInstance && SimpleSingletonProvider<SceneManager>.hasInstance && SimpleSingletonProvider<SceneManager>.inst.currentType != null)
		{
			return SimpleSingletonProvider<SceneManager>.inst.currentType.Value == SceneType.Battle;
		}
		return false;
	}

	public static UIBattleInfoPanel Board()
	{
		if (!SimpleSingletonProvider<GameLogicManager>.hasInstance)
		{
			return null;
		}
		BattleLogic battle = SimpleSingletonProvider<GameLogicManager>.inst.battle;
		if (battle == null || battle.battleInfo == null)
		{
			return null;
		}
		UIBattleInfoPanel uIObject = battle.battleInfo.UIObject;
		if (uIObject != null && !uIObject.isDisposed && Shown(uIObject))
		{
			return uIObject;
		}
		return null;
	}

	private static bool Shown(GObject o)
	{
		if (o != null && !o.isDisposed && o.visible)
		{
			return o.displayObject != null;
		}
		return false;
	}

	private static bool Seen(GObject o)
	{
		if (!o.isDisposed && o.inContainer && o.displayObject.visible)
		{
			return o.alpha > 0.05f;
		}
		return false;
	}

	public static Box On(GObject o, float x, float y, float w, float h)
	{
		Rect rect = o.displayObject.TransformRect(new Rect(x, y, w, h), GRoot.inst.displayObject);
		return new Box(rect.xMin, rect.yMin, rect.xMax, rect.yMax);
	}
}
