using System;
using GameLogic;
using party.protocol;
using Tools;
using UI;
using UnityEngine;
using XingShuRuntime.Core;
using XingShuRuntime.Engine;
using XingShuRuntime.UI;
using XingShuRuntime.UI.Ball;

namespace XingShuRuntime.Utilities;

/// <summary>
/// What the ball does on holidays and birthdays: each of them by itself once a day in the lobby, and again for quick clicks.
/// In the new year it is another one each day. On holidays there are fireworks for a match that was won, and a small thing
/// now and then, in a match as well.
/// </summary>
internal sealed partial class AssistBallGUI
{
	// The lobby has to be there undisturbed for a while, as the game opens its own windows first.
	private const double LobbyLookAgain = .25, LobbyCalm = 1.5;
	private const double ClickAgain = .45;
	private const int ClicksToGreet = 5;
	// How long until the next small thing, in the lobby and elsewhere.
	private const double TreatAgain = 180, TreatInMatch = 240;
	// How long to wait for what a show can do without, and for a show that somebody has clicked for.
	private const double WaitsInLobby = 6, WaitsForClicks = 2, WantedFor = 4;
	// The last day tells how much the player has won. The server mostly answers at once, but it can take ten seconds; if it
	// does not, it is asked again. It may not have counted a match yet that is just over, so it is not asked before WinsCounted.
	private const double WaitsForWins = 12, WinsCounted = 20, WinsAskAgain = 15;

	// Seconds of the real clock: the one of Unity runs faster while the game is sped up.
	private double _lobbyLooked = -1, _lobbySince = -1, _greetClickAt = -1, _treatFrom = -1, _wantedAt = -1, _todaySince, _winsAsked = -1, _matchOver = -1;

	private int _greetClicks, _greetDay, _birthdayDay, _today, _showDay;

	private bool _greetRead, _greetOn, _won;
	private int _treat = -1, _treatsLeft;
	private readonly BallOnlookers _onlookers = new BallOnlookers();
	private Vector3 _mouseWas;
	private BallAlbum _album;
	private BallShow _noted;

	private void TickGreeting()
	{
		double now = ThinkingClock.RealSeconds();
		Vector3 mouse = Input.mousePosition;
		_onlookers.Look(now, Application.isFocused, Input.anyKey || Input.touchCount > 0 || mouse != _mouseWas);
		_mouseWas = mouse;
		if (_lobbyLooked < 0 || Math.Abs(now - _lobbyLooked) >= LobbyLookAgain)
		{
			_lobbyLooked = now;
			if (!CanGreet()) _lobbySince = -1;
			else
			{
				if (_lobbySince < 0) _lobbySince = now;
				DateTime today = DateTime.Now;
				if (BallDays.NewYear(today) && today.Day == 7 && now >= WinsStand && WinsAreOld(now)) AskWins(now);
			}
		}
		BallShow show = _ballView.Greeting;
		bool calm = !BallOpen && !(_isDragging && _hasMoved);
		if (show != null)
		{
			double at = show.At(now * 1000.0);
			if (show != _noted && _onlookers.InFront && at >= (show.Small ? show.Length * BallOnlookers.Best : show.Told) && at < show.Length) SeenOnce(show);
			if (show.Small)
			{
				_onlookers.Watch(show, at);
				if (!calm || !_greetOn || MyTurnNow || at < 0 || at >= show.Length) EndGreeting(now);
				return;
			}
			// Whoever has seen that much has seen it for that day. Not if the game was away until it was over.
			if (at >= show.Told && at < show.Length) GreetedOnce(show);
			if (!calm || _lobbySince < 0 || at < 0 || at >= show.Length) EndGreeting(now);
			return;
		}
		if (!calm || _isDragging) return;
		DateTime day = DateTime.Now;
		if (_lobbySince >= 0)
		{
			if (_wantedAt >= 0)
			{
				double waited = now - _wantedAt;
				show = waited < 0 || waited > WantedFor ? null : Wanted(day, now, waited < WaitsForClicks);
				if (show != null || waited < 0 || waited > WantedFor) _wantedAt = -1;
				if (show != null) Greet(show);
				return;
			}
			// Not between the clicks of somebody who wants to see it again. The small things wait for this as well.
			if (now - _lobbySince < LobbyCalm || Math.Abs(now - _greetClickAt) <= ClickAgain) return;
			show = Due(day, now);
			// The game may have opened a window since it was last looked at.
			if (show != null)
			{
				if (CanGreet()) Greet(show);
				return;
			}
		}
		Treat(day, now);
	}

	private void EndGreeting(double now)
	{
		_onlookers.Ended(_ballView.Greeting);
		_ballView.Greeting = null;
		_treatFrom = now;
		// The next one waits as if the lobby had just been opened.
		if (_lobbySince >= 0) _lobbySince = now;
	}

	// From when on the server has counted the last match.
	private double WinsStand => _matchOver < 0 ? 0 : _matchOver + WinsCounted;

	// Not asked for yet, not since the last match was counted, or without an answer.
	private bool WinsAreOld(double now) =>
		_winsAsked < 0 || now < _winsAsked || _winsAsked < WinsStand || now - _winsAsked >= WinsAskAgain && Wins(out _) < 0;

	private void AskWins(double now)
	{
		try
		{
			if (XingShu.Runtime.GameLibraryExporter.AskOwnCareer()) _winsAsked = now;
		}
		catch (Exception)
		{
			// Then the last day goes without them.
		}
	}

	// What was not seen yet, or null.
	private BallShow Due(DateTime day, double now)
	{
		if (!BallDays.Party(day)) _won = false;
		if (_today != DayNumber(day))
		{
			_today = DayNumber(day);
			_todaySince = now;
		}
		if (_greetDay != _today)
		{
			double since = Math.Max(_lobbySince, _todaySince);
			BallShow show = Holiday(day, now, day.Day == 7 ? now - Math.Max(since, WinsStand) < WaitsForWins : now - since < WaitsInLobby);
			if (show != null) return show;
		}
		if (_birthdayDay != _today)
		{
			BallShow show = Birthday(day, now);
			if (show != null) return show;
		}
		if (!_won || BallFigures.Get(BallPlaylet.Cracker) == null) return null;
		_won = false;
		return new BallGreeting(now * 1000.0);
	}

	private BallShow Wanted(DateTime day, double now, bool waits) => Holiday(day, now, waits) ?? Birthday(day, now);

	private BallShow Holiday(DateTime day, double now, bool waits)
	{
		if (BallDays.Spring(day)) return BallFigures.Get(BallLion.Lion) != null ? new BallLion(now * 1000.0) : null;
		return BallDays.NewYear(day) ? NewYear(day.Day, now, waits) : null;
	}

	// Null until the game has loaded who is in it. waits: there is still time for the others and for the answer of the server.
	private BallShow NewYear(int day, double seconds, bool waits)
	{
		double now = seconds * 1000.0;
		BallFigure host = BallFigures.Get(day == 7 ? BallPlaylet.Triple : BallPlaylet.Cracker), me = BallFigures.Get(BallFigures.Now);
		if (host == null || me == null && waits) return null;
		me ??= host;
		int seed = Environment.TickCount & 0xFFFFF;
		switch (day)
		{
			case 1: return new BallYearCards(now, me, BallFigures.Get, seed);
			case 2: return new BallDiceThrow(now, me, BallFigures.Get, seed);
			case 3: return new BallCoinRain(now, me, BallFigures.Get, seed);
			case 4: return new BallDuckWalk(now, me, BallFigures.Get, seed);
			case 5: return new BallParachute(now, me, BallFigures.Get, seed);
			case 6:
				bool all = true;
				foreach (int monster in BallGiftBox.Monsters) all &= BallFigures.Get(monster) != null;
				return all || !waits ? new BallGiftBox(now, me, BallFigures.Get, seed) : null;
			default:
				int wins = Wins(out bool coming);
				coming |= WinsAreOld(seconds);
				return coming && waits ? null : new BallFinale(now, me, BallFigures.Get, seed, coming ? 0 : Math.Max(0, wins));
		}
	}

	// -1 if they are not known: then nothing is said about them.
	private static int Wins(out bool coming)
	{
		coming = false;
		try
		{
			coming = XingShu.Runtime.GameLibraryExporter.CareerIsComing;
			return XingShu.Runtime.GameLibraryExporter.OwnWins;
		}
		catch (Exception)
		{
			return -1;
		}
	}

	private static BallShow Birthday(DateTime day, double now)
	{
		int who = BallDays.Birthday(day);
		return who != 0 && BallFigures.Get(who) != null ? new BallBirthday(now * 1000.0, who) : null;
	}

	// The game does not forget whose turn it was when the match is over.
	private bool MyTurnNow => _lobbySince < 0 && StatsBoardSource.MyTurn;

	// A fight has a picture of its own, and that is where everybody looks.
	private static bool Fighting => BallGreetingGame.Fighting;

	// Never while it is put away or somebody is busy with it, and not in the turn of the player. A rare one waits for
	// somebody to look, and the others wait for it.
	private void Treat(DateTime day, double now)
	{
		if (!_greetOn || !BallDays.Party(day)) return;
		if (_treatFrom < 0 || now < _treatFrom)
		{
			_treatFrom = now;
			return;
		}
		if (now - _treatFrom < (_lobbySince >= 0 ? TreatAgain : TreatInMatch) || _isHoveringUGUI || BallAway || MyTurnNow) return;
		bool rare = _onlookers.NextIsRare(Guid.NewGuid().GetHashCode());
		if (rare && (!_onlookers.Looking(now) || Fighting)) return;
		int seed = Guid.NewGuid().GetHashCode();
		if (!_onlookers.Began()) _treat = BallTreat.Next(ref _treatsLeft, _treat, seed);
		_ballView.Greeting = rare ? BallTreat.GetRare(now * 1000.0, _treat) : BallTreat.Get(now * 1000.0, _treat, seed);
	}

	private static int DayNumber(DateTime day) => day.Year * 10000 + day.Month * 100 + day.Day;

	private bool CanGreet()
	{
		if (!_greetRead)
		{
			_greetOn = XingShuConfigService.GetBool(XingShuConfigKeys.AssistGreeting, XingShuConfigKeys.AssistGreetingDefault);
			_greetDay = XingShuConfigService.GetInt(XingShuConfigKeys.AssistGreetingDay, 0);
			_birthdayDay = XingShuConfigService.GetInt(XingShuConfigKeys.AssistBirthdayDay, 0);
			_greetRead = true;
		}
		if (!_greetOn || !BallDays.Any(DateTime.Now) || AndroidCoreUpdatePrompt.IsShowing || !AndroidCoreUpdatePrompt.IsLobbyPanelActive()) return false;
		return BallGreetingGame.LobbyQuiet();
	}

	private void Greet(BallShow show)
	{
		_ballView.Greeting = show;
		_showDay = DayNumber(DateTime.Now);
		// Nobody would guess that they can be clicked.
		if (show is BallBirthday) ShowToast("今天是" + BallFigures.Find(BallDays.Birthday(DateTime.Now))?.Name + "的生日，点悬浮球吹蜡烛", 5f);
		else if (show is BallLion) ShowToast("舞狮嘎呜来拜年，点悬浮球领红包", 5f);
		else if (show is BallYearCards) ShowToast("新年快乐，点悬浮球可以重新翻牌", 5f);
		else if (show is BallDiceThrow) ShowToast("掷出今日手气，点悬浮球可以再掷一次", 5f);
		else if (show is BallCoinRain) ShowToast("星币雨来了，点悬浮球再抛一把", 5f);
		else if (show is BallDuckWalk) ShowToast("鸭子列队经过，点悬浮球会惊动它们", 5f);
		else if (show is BallParachute) ShowToast("新年空降，点悬浮球刮一阵风", 5f);
		else if (show is BallGiftBox) ShowToast("收到一个礼盒，点悬浮球打开", 5f);
		else if (show is BallFinale) ShowToast("新年快乐，点悬浮球一起放烟花", 5f);
	}

	// It counts for the day it began on, as midnight may have passed since.
	private void GreetedOnce(BallShow show)
	{
		bool birthday = show is BallBirthday;
		if ((birthday ? _birthdayDay : _greetDay) == _showDay) return;
		if (birthday) _birthdayDay = _showDay;
		else _greetDay = _showDay;
		XingShuConfigService.SetInt(birthday ? XingShuConfigKeys.AssistBirthdayDay : XingShuConfigKeys.AssistGreetingDay, _showDay);
		XingShuConfigService.Save();
	}

	private BallAlbum Album => _album ??= new BallAlbum(XingShuConfigService.GetString(XingShuConfigKeys.AssistGreetingSeen, ""));

	private void SeenOnce(BallShow show)
	{
		_noted = show;
		if (!Album.Note(show, BallMoment.Of(DateTime.Now))) return;
		XingShuConfigService.SetString(XingShuConfigKeys.AssistGreetingSeen, Album.ToString());
		XingShuConfigService.Save();
	}

	/// <summary>The ball was clicked. Answers whether this click was one for the show, and opens nothing.</summary>
	private bool ClickGreets()
	{
		if (_ballView == null) return false;
		double now = ThinkingClock.RealSeconds();
		bool quick = _greetClickAt >= 0 && now - _greetClickAt <= ClickAgain;
		_greetClickAt = now;
		_greetClicks = quick ? _greetClicks + 1 : 1;
		BallShow show = _ballView.Greeting;
		if (show != null && show.Click(show.At(now * 1000.0))) return true;
		// Those who go on clicking do not end it, nor begin it again.
		if (quick && (show is BallBirthday || show is BallLion || show is BallPlaylet)) return true;
		if (_greetClicks < ClicksToGreet) return false;
		if (_lobbySince < 0) return false;
		DateTime day = DateTime.Now;
		if (!BallDays.Any(day)) return false;
		show = Wanted(day, now, true);
		if (show != null) Greet(show);
		// The game loads the figures only when they are asked for. It begins as soon as they are there.
		else _wantedAt = now;
		return true;
	}

	/// <summary>On a holiday a match that was won has its own fireworks, once the player is back in the lobby.</summary>
	internal static void MatchEnded(GameFinishS2C message)
	{
		if (Instance == null || !BallDays.Party(DateTime.Now)) return;
		Instance._matchOver = ThinkingClock.RealSeconds();
		try
		{
			Instance._won = BallGreetingGame.Won(message);
		}
		catch (Exception)
		{
			// Then there are no fireworks for it.
			Instance._won = false;
		}
	}
}

/// <summary>Game-state probes for holiday ball greetings, isolated from Core type <see cref="AssistBallGUI"/>.</summary>
internal static class BallGreetingGame
{
	internal static bool Fighting
	{
		get
		{
			try
			{
				return SimpleSingletonProvider<UIManager>.hasInstance && ShownNativeWindows.Find<FightWindow>(SimpleSingletonProvider<UIManager>.inst) != null;
			}
			catch (Exception)
			{
				return false;
			}
		}
	}

	internal static bool LobbyQuiet()
	{
		try
		{
			return SimpleSingletonProvider<UIManager>.hasInstance && !ShownNativeWindows.Any(SimpleSingletonProvider<UIManager>.inst);
		}
		catch (Exception)
		{
			return false;
		}
	}

	internal static bool Won(GameFinishS2C message)
	{
		if (XingShu.Spectator.SpectatorStateStore.IsInSpectatorSession()) return false;
		GameLogicManager logic = SimpleSingletonProvider<GameLogicManager>.hasInstance ? SimpleSingletonProvider<GameLogicManager>.inst : null;
		RoomInfo room = logic?.room?.curRoomInfo;
		if (message == null || room == null || room.Id != message.RoomId) return false;
		if (logic.replay?.Session?.IsReplay == true || logic.watch?.PlayerIsWatcher() == true) return false;
		if (room.IsPVE()) return message.Winer != 0;
		BattlePlayerData me = logic.battle?.GetPlayerDataById(logic.account.GetPlayerID());
		return me?.player != null && me.player.TeamId == message.Winer;
	}
}
