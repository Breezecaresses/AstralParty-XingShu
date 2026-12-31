"""Check the runtime adapter against small programs built here, and against real packages when they are at hand.

XINGSHU_ADAPT_MATERIAL may name a folder outside the repository with programs taken from the game's own packages:
published/*.dll from a published XingShu package, games/<resource version>/*.dll from official packages.
"""
import hashlib
import json
import os
from pathlib import Path
import re
import shutil
import subprocess
import tempfile
import unittest

ROOT = Path(__file__).resolve().parents[1]
TOOLS = ROOT / 'tools'
CECIL = TOOLS / 'vendor/mono-cecil'
CSC = Path(os.environ['WINDIR']) / 'Microsoft.NET/Framework64/v4.0.30319/csc.exe'
MATERIAL = os.environ.get('XINGSHU_ADAPT_MATERIAL')
GAME, PLUGIN = 'AstralParty.Runtime', 'XingShu.Runtime'
PROFILE = {
    'platformId': 'TAPTAP', 'gameVersion': '3.4.0', 'resourceVersion': '7', 'bundleId': '0123456789abcdef' * 2,
    'bundleRelativePath': '吉星派对_Data/new/__data', 'gameRuntimeDllSha256': 'ab' * 32, 'containerSha256': 'cd' * 32,
}

ENGINE = 'namespace UnityEngine { public class GameObject { } public struct Vector3 { public float x; } }'
# The engine programs outside the bundle, which the adapter never gets to see.
TEXT = 'namespace UnityEngine { public enum TextAnchor : byte { Left, Middle = 4 } }'
TIMER = '''using System; using UnityEngine;
namespace UnityTimer { public class Timer {
 public float To; public Action Complete, Cancelled; public Action<float> Update; public bool Stopped; public static Timer Last;
 public static Timer Register(float from, float to, Action complete, Action a, Action cancelled, Action b, Action c,
  Action<float> update, Action d, bool loop, float delay, bool real, GameObject owner)
 { return Last = new Timer { To = to, Complete = complete, Cancelled = cancelled, Update = update }; }
 public void Cancel() { Stopped = true; }
} }'''

GAME_SOURCE = '''using System; using System.Collections.Generic; using UnityEngine; using UnityTimer;
public static class Log { public static string Text = ""; public static void Add(string t) { Text += t + ";"; } }
public static class StaticGlobalData {
 public static int SELECT_ROLE_TIMELIMIT { get { return 30; } }
 public static int SELECT_ROLESKIN_TIMELIMIT { get { return 20; } }
}
namespace party.protocol {
 public class HeroGoldChangeS2C { } public class GameFinishS2C { } public class GetHeroInfoS2C { } public class UpdateHeroAttrS2C { }
 public class UseEffectCardS2C { } public class RoundStartS2C { } public class ActionStartNotifyS2C { }
 public class GetShowPlayerS2C { } public class GetPlayerFightRecordS2C { }
}
namespace Core {
 public class GameManager {
#if NO_START
  public void GameBegin() { Log.Add("start"); }
#else
  public void GameStart() { Log.Add("start"); }
#endif
 }
 public class Effect { public string effectPoolKey = "mark"; public float effectSpeed { get { return 2f; } } }
 public class Director { public double duration { get { return 4; } } }
 public class GameEffect : Effect { public float duration = 3f, Played; public Director director = new Director();
  public void Play(string name, Action done) { Played = duration; }
  public void PlayTimeline() { Played = (float)director.duration; } }
 public class GameCycleEffect : Effect { public float LoopDuration = 6f, Played;
#if BROKEN
  public void PlayLoopEffect() { Played = LoopDuration; }
#else
  public void PlayLoopEffect() { Played = LoopDuration / effectSpeed; }
#endif
 }
}
namespace Core.Unit { public class BattleProperty { public void OnGoldChanged(
#if BROKEN
 int amount,
#endif
 party.protocol.HeroGoldChangeS2C m) { Log.Add("gold"); } } }
namespace Core.Camera { public class CameraManager {
 public void ControlFreeCamera(Vector3 v) { Log.Add("free"); }
 public void MoveCameraToPlayer(object who) { ControlFreeCamera(new Vector3()); } } }
namespace FairyGUI {
 public class NTexture { public string Name; }
 public class GLoader { public string url { get { return "mod"; } } }
}
namespace GameLogic {
 using party.protocol;
 public class BattleResultLogic { public void OnGameFinishS2CServerCallBack(GameFinishS2C m, int error, bool x) { Log.Add("finish"); } }
 public class ActionLogic { public void OnUpdateHeroAttrS2CServerCallBack(UpdateHeroAttrS2C m, int error, bool x) { Log.Add("attr"); } }
#if BROKEN
 public class CardLogic { public void OnUseEffectCardS2CServerCallBack(UseEffectCardS2C m, bool x) { Log.Add("use"); } }
#else
 public class CardLogic { public void OnUseEffectCardS2CServerCallBack(UseEffectCardS2C m, int error, bool x) { Log.Add("use"); } }
#endif
 public class BattleLogic {
  public void OnGetHeroInfoS2CServerCallBackAsync(GetHeroInfoS2C m, int error, bool x) { Log.Add("info"); }
  public void OnRoundStartS2CServerCallBack(RoundStartS2C m, int error, bool x) { while (error-- > 0) Log.Add("retry"); Log.Add("round"); }
  public void OnActionStartNotifyS2CServerCallBack(ActionStartNotifyS2C m, int error, bool x) { Log.Add("action"); } }
 public class AccountLogic {
  public void OnGetShowPlayerS2CServerCallBack(GetShowPlayerS2C m, int error, bool x) { Log.Add("career"); }
  public void OnGetPlayerFightRecordS2CServerCallBack(GetPlayerFightRecordS2C m, int error, bool x) { Log.Add("detail"); } }
 public class BattleLandMessage { public Core.Camera.CameraManager Camera = new Core.Camera.CameraManager();
  public void ShowAddressInfo() { if (Camera != null) Camera.ControlFreeCamera(new Vector3()); } }
 public class BattlePlayerMarkMessage { public Core.Camera.CameraManager Camera = new Core.Camera.CameraManager();
  public void ShowAddressInfo() { Camera.ControlFreeCamera(new Vector3()); } }
 public class OperationTimer {
  public static float operationTime; public static UI.OperateTimeWindow Window = new UI.OperateTimeWindow();
  static void TryShowTimerToPlayer(bool show, int seconds) { Log.Add("show" + show + seconds); }
  public static Timer ActionDownTime(Action onComplete, Action onCancel, bool operateCard, bool showTimerToPlayer) {
   string head = "h";
   operationTime = 0f;
   if (operateCard) operationTime = 5; else operationTime = 10;
   TryShowTimerToPlayer(showTimerToPlayer, (int)operationTime);
   return Timer.Register(0f, operationTime,
    () => { onComplete(); Window.UpdateOperationProgress(0, 0f, head, showTimerToPlayer); }, null,
    () => { onCancel(); Window.UpdateOperationProgress(0, 1f, head, showTimerToPlayer); }, null, null,
    t => Window.UpdateOperationProgress((int)operationTime, t, head, showTimerToPlayer), null, false, -1f, false, null);
  }
  public static void Dispose() { Log.Add("dispose"); }
 }
}
namespace UI {
 using FairyGUI;
 public class TextureLoader : GLoader {
  void OnLoadCompleted(NTexture t) { Log.Add("texture " + t.Name); }
#if BROKEN
  public void LoadExternal(int size) { Log.Add("own texture"); }
#else
  public void LoadExternal() { Log.Add("own texture"); }
#endif
 }
 public class OperateTimeWindow {
  public void UpdateOperationProgress(int total, float elapsed, string head, bool warning) { Log.Add("progress" + total + "," + elapsed); }
#if BROKEN
  public bool UpdateShowProgress(int total, float elapsed, string head) { Log.Add("remote"); return true; } }
#else
  public void UpdateShowProgress(int total, float elapsed, string head) { Log.Add("remote"); } }
#endif
 public class RoomHeroPanel {
#if OLD_HERO
  public void Refresh() {
#else
  public void Refresh() { }
  public void RefreshChoiceHero() {
#endif
   Timer.Register(0f, StaticGlobalData.SELECT_ROLE_TIMELIMIT, () => Log.Add("hero"), null, null, null, null, null, null, false, -1f, false, null); }
  public void RefreshSelectSkin() {
#if !BROKEN
   Timer.Register(0f, StaticGlobalData.SELECT_ROLESKIN_TIMELIMIT, () => Log.Add("skin"), null, null, null, null, null, null, false, -1f, false, null);
#endif
  } }
 public class UIExpression_Com_ChatItem { public void RefreshInfo() {
  Timer.Register(0f, 3f, () => Log.Add("chat"), null, null, null, null, null, null, false, -1f, false, null); } }
 public class UIExpression_Com_ExpressionItem { public void RefreshInfo() {
#if !BROKEN
  Timer.Register(0f, 3f, () => Log.Add("expression"), null, null, null, null, null, null, false, -1f, false, null);
#endif
 } }
 public class BattleInfoPanel { public Core.Camera.CameraManager Camera = new Core.Camera.CameraManager();
  public void OnClickMiniMap(object e) { Camera.ControlFreeCamera(new Vector3()); } }
 public class UIBattleInfo_Com_Player { public Core.Camera.CameraManager Camera = new Core.Camera.CameraManager();
  public void OnClickPlayer(object e) { Camera.ControlFreeCamera(new Vector3());
#if BROKEN
   Camera.ControlFreeCamera(new Vector3());
#endif
  } }
}
public static class Defaults { public static string Of(TextAnchor anchor = TextAnchor.Middle, TextAnchor? other = TextAnchor.Middle) { return anchor + "," + other; } }
#if BASE
namespace XingShu { public static class XingShuUpdatedBootstrap {
 static int state;
 static void Note(string stage) { try { AppDomain.CurrentDomain.SetData("boot", AppDomain.CurrentDomain.GetData("boot") + stage + ";"); } catch { } }
 public static void InstallOnce() {
  if (System.Threading.Interlocked.CompareExchange(ref state, 1, 0) != 0) return;
  string target = null;
  try {
   foreach (string stage in new List<string> { "ENTER", "FOUND" }) { Note(stage); if (stage.Length == 5) target = stage; }
   switch (target.Length) { case 3: Note("3"); break; case 4: Note("4"); break; case 5: Note("5"); break; default: throw new Exception(); }
   long big = 5000000000; double part = 0.5; Note((big * part).ToString());
  } catch (Exception ex) { Note("CORE_FAILED:" + ex.GetType().FullName); } finally { Note("FINAL"); }
 }
} }
#endif
#if FOREIGN
public static class Foreign { public static object Find() { return Type.GetType("APXRuntime.Utilities.HandCard, APX.hooks"); } }
#endif
namespace UI { public class ShopWindow { public int Opened; public void Open() { Opened++;
#if FRESH
 XingShuRuntime.Utilities.FreshFeature.Poke();
#endif
 } } }
#if FRESH
namespace UI { public class NewWindow { public void Open() { XingShuRuntime.Utilities.FreshFeature.Poke(); XingShuRuntime.Utilities.Helper.Poke(); } } }
#endif
'''

# What the author writes into the game program. Some tests leave a part out or change it.
HOOKS = {
    'start': [('GameStart() { ', 'GameStart() { XingShu.XingShuUpdatedBootstrap.InstallOnce(); ')],
    'limits': [('return 30;', 'return ThinkingTime.ScaleSeconds(30);'), ('return 20;', 'return ThinkingTime.ScaleSeconds(20);')],
    'turn': [('operationTime = 0f;', 'operationTime = ThinkingTime.ScaleSeconds(0f);'), ('operationTime = 5;', 'operationTime = ThinkingTime.ScaleSeconds(5f);'),
             ('operationTime = 10;', 'operationTime = ThinkingTime.ScaleSeconds(10f);')],
    'decision': [('Timer.Register(0f, StaticGlobalData.SELECT_ROLE_', 'XingShuDecisionTimer.Register0(0f, StaticGlobalData.SELECT_ROLE_'),
                 ('Timer.Register(0f, StaticGlobalData.SELECT_ROLESKIN_', 'XingShuDecisionTimer.Register1(0f, StaticGlobalData.SELECT_ROLESKIN_'),
                 ('Timer.Register(0f, operationTime', 'XingShuDecisionTimer.Register2(0f, operationTime')],
    'gold': [('Log.Add("gold");', 'BattleStatsOverlay.ObserveGold(m); Log.Add("gold");')],
    'replies': [(f'Log.Add("{name}");', f'{"".join(f"if (error == 0) {call}(m); " for call in calls)}Log.Add("{name}");') for name, calls in {
        'finish': ['BattleStatsOverlay.ObserveSettlement'], 'info': ['MonsterCooldownRuntime.ObserveHeroInfo', 'BattleStatsOverlay.ObserveHeroInfo'],
        'attr': ['MonsterCooldownRuntime.ObserveAttributes', 'BattleStatsOverlay.ObserveHealingSources'], 'use': ['MonsterCooldownRuntime.ObserveUse'],
        'action': ['MonsterCooldownRuntime.ObserveAction'], 'career': ['XingShu.Runtime.GameLibraryReplies.ObserveCareer'],
        'detail': ['XingShu.Runtime.GameLibraryReplies.ObserveDetail']}.items()] +
        [('while (error-- > 0)', 'if (error == 0) MonsterCooldownRuntime.ObserveRound(m); while (error-- > 0)')],
    'progress': [('TryShowTimerToPlayer(showTimerToPlayer,', 'ThinkingTime.BeginProgress(null, operationTime); TryShowTimerToPlayer(showTimerToPlayer,'),
                 ('Window.UpdateOperationProgress(0, 0f, head, showTimerToPlayer)', 'ThinkingTime.UpdateProgress(Window, 0, 0f, head, showTimerToPlayer, null)'),
                 ('Window.UpdateOperationProgress(0, 1f, head, showTimerToPlayer)', 'ThinkingTime.UpdateProgress(Window, 0, 1f, head, showTimerToPlayer, null)'),
                 ('Window.UpdateOperationProgress((int)operationTime, t, head, showTimerToPlayer)', 'ThinkingTime.UpdateProgress(Window, (int)operationTime, t, head, showTimerToPlayer, null)'),
                 ('{ Log.Add("remote"); } }', '{ if (ThinkingTime.AllowRemoteProgress()) Log.Add("remote"); } }')],
    'clear': [('Log.Add("dispose");', 'ThinkingTime.ClearProgress(); Log.Add("dispose");')],
    'pings': [('Timer.Register(0f, 3f, () => Log.Add("chat")', 'XingShuPingTimer.Register0(0f, 3f, () => Log.Add("chat")'),
              ('Timer.Register(0f, 3f, () => Log.Add("expression")', 'XingShuPingTimer.Register1(0f, 3f, () => Log.Add("expression")')],
    'marks': [(f'Played = {length};', f'Played = PingDisplayTiming.ResolveEffectDuration({length}, effectPoolKey);')
              for length in ('duration', '(float)director.duration', 'LoopDuration / effectSpeed')],
    'camera': [(' Camera.ControlFreeCamera(new Vector3()); }', ' MapCameraGUI.JumpToFreeCameraTarget(Camera, new Vector3()); }'),
               ('Camera.ControlFreeCamera(new Vector3());\n#if', 'MapCameraGUI.JumpToFreeCameraTarget(Camera, new Vector3());\n#if'),
               ('{ ControlFreeCamera(new Vector3()); }', '{ MapCameraGUI.JumpToFreeCameraTarget(this, new Vector3()); }')],
    'textures': [('LoadExternal() { ', 'LoadExternal() { var found = ModImgTextureLoader.TryResolveForLoader(this, url); if (found != null) { OnLoadCompleted(found); return; } ')],
}
# Nested, generic and async types, an interface, a property, an event and a type of the game, under another name.
START = '''namespace Loader { static class Starter {
  interface IStage { string Name { get; } event Action Done; void Finish(); }
  static int runs; static int Runs { get { return runs; } set { runs = value; } }
  enum Kind { First, Second = 7 }
  struct Pair { public int A, B; }
  sealed class Stage<T> : IStage, IComparable<Stage<T>> where T : class {
   readonly T value; public Stage(T v) { value = v; } string IStage.Name { get { return value.ToString(); } }
   public event Action Done; public void Finish() { if (Done != null) Done(); } public int CompareTo(Stage<T> other) { return 0; } }
  static T Pick<T>(IEnumerable<T> all, Func<T, bool> match) where T : class { foreach (T one in all) if (match(one)) return one; return null; }
  static IEnumerable<string> Names(string first) { yield return first; yield return Kind.Second.ToString(); }
  static async void Later(string text) { await System.Threading.Tasks.Task.FromResult(0); Log.Add(text); }
  internal static void Begin() {
   if (Runs++ > 0) return;
   string wanted = "Second"; IStage stage = new Stage<string>(Pick(Names("a"), n => n == wanted));
   stage.Done += () => Log.Add(stage.Name + " done"); stage.Finish();
   Log.Add(new Core.GameEffect().duration.ToString());
   var pair = new Pair { A = 1, B = 2 }; string text = ""; foreach (int number in new List<int> { pair.A, pair.B }) text += number + ","; Log.Add(text);
   Later("later"); Log.Add(XingShu.XingShuNote.Left(3).ToString());
  } } }
namespace XingShu { static class XingShuNote { internal static bool Left(int n) { return n == 0 || Loader.XingShuBack.Again(n - 1); } } }
namespace Loader { static class XingShuBack { internal static bool Again(int n) { return n == 0 || XingShu.XingShuNote.Left(n - 1); } } }
'''
LOST_HOOK = 'namespace UI { class NewWindow { void Open() { FreshFeature.Poke(); } } }'
HELPERS = {hook: f'''static class {name} {{ {' '.join(f"""internal static Timer Register{number}(float from, float to, Action complete, Action a, Action cancelled, Action b, Action c,
  Action<float> update, Action d, bool loop, float delay, bool real, GameObject owner) {{ {first} var state = new {clock}(from, to, complete, cancelled, update);
  var timer = Timer.Register(from, float.MaxValue, null, a, state.Cancelled, b, c, state.Tick, d, loop, delay, real, owner); state.AttachStop(timer.Cancel); return timer; }}""" for number in range(count))} }}'''
    for hook, name, clock, count, first in (
        ('decision', 'XingShuDecisionTimer', 'ThinkingClock', 3, 'if (!ThinkingTime.UseRealClock()) return Timer.Register(from, to, complete, a, cancelled, b, c, update, d, loop, delay, real, owner);'),
        ('pings', 'XingShuPingTimer', 'PingClockState', 2, 'PingDisplayTiming.EnsureInitialized();'))}


def published(*without, source=GAME_SOURCE):
    """The program the author publishes, without some of the hooks."""
    for old, new in (pair for name, pairs in HOOKS.items() if name not in without for pair in pairs):
        assert old in source, old
        source = source.replace(old, new)
    return source.replace('using UnityTimer;', 'using UnityTimer; using XingShuRuntime.Utilities;', 1) + '\n'.join(text for name, text in HELPERS.items() if name not in without)


PLUGIN_SOURCE = '''using System; using UnityEngine; using party.protocol;
namespace XingShuRuntime.Core { internal static class LauncherModuleCatalog {
 internal static readonly string[][] Modules = {
  new[] { "game-speed", "GameSpeedControllerGUI", "ThinkingTime" }, new[] { "battle-stats", "BattleStatsOverlay" },
  new[] { "monster-status", "MonsterCooldownRuntime" }, new[] { "player-combat-hud", "PlayerCombatStatusHud" },
  new[] { "free-camera", "MapCameraGUI" }, new[] { "static-portraits", "StaticPortraitGUI" }, new[] { "fresh-feature", "FreshFeature" }@@SPARE ROWS@@ }; } }
@@SPARE TYPES@@
namespace XingShu.Platform { public static class PlatformProfilesGenerated {
 public const string CANONICAL_PROFILES_JSON = @"@@PROFILES@@"; }
 public static class PlatformProfile { public static string Default() { return PlatformProfilesGenerated.CANONICAL_PROFILES_JSON; } } }
namespace XingShuRuntime.Utilities {
 public static class ThinkingTime {
  public static int ScaleSeconds(int s) { return s * 2; } public static float ScaleSeconds(float s) { return s * 2; }
  public static bool Real = true; public static bool UseRealClock() { return Real; }
  public static void BeginProgress(object owner, float duration) { Log.Add("begin" + duration); } public static void ClearProgress() { Log.Add("clear"); }
  public static bool Allow; public static bool AllowRemoteProgress() { return Allow; }
  public static void UpdateProgress(UI.OperateTimeWindow window, int total, float elapsed, string head, bool warning, object owner) {
   Log.Add("guard" + (owner != null)); window.UpdateOperationProgress(total, elapsed, head, warning); } }
 public class ClockState { }
 public sealed class ThinkingClock { public readonly Action Cancelled; public readonly Action<float> Tick; Action _stop;
  public ThinkingClock(float from, float to, Action complete, Action cancelled, Action<float> update) {
   Cancelled = cancelled; Tick = t => { if (update != null) update(t); if (t >= to) { _stop(); complete(); } }; }
  public void AttachStop(Action stop) { _stop = stop; } }
 public sealed class PingClockState { public readonly Action Cancelled; public readonly Action<float> Tick; Action _stop;
  public PingClockState(float from, float to, Action complete, Action cancelled, Action<float> update) {
   Cancelled = cancelled; Tick = t => { if (t >= to + 5) { _stop(); complete(); } }; }
  public void AttachStop(Action stop) { _stop = stop; } }
 public static class PingDisplayTiming { public static void EnsureInitialized() { }
  public static float ResolveEffectDuration(float seconds, string key) { return key == "mark" ? seconds + 100 : seconds; } }
 public static class BattleStatsOverlay {
  public static void ObserveGold(HeroGoldChangeS2C m) { Log.Add("s-gold"); } public static void ObserveSettlement(GameFinishS2C m) { Log.Add("s-finish"); }
  public static void ObserveHeroInfo(GetHeroInfoS2C m) { Log.Add("s-info"); } public static void ObserveHealingSources(UpdateHeroAttrS2C m) { Log.Add("s-attr"); } }
 public static class MonsterCooldownRuntime {
  public static void ObserveHeroInfo(GetHeroInfoS2C m) { Log.Add("m-info"); } public static void ObserveAttributes(UpdateHeroAttrS2C m) { Log.Add("m-attr"); }
  public static void ObserveUse(UseEffectCardS2C m) { Log.Add("m-use"); } public static void ObserveRound(RoundStartS2C m) { Log.Add("m-round"); }
  public static void ObserveAction(ActionStartNotifyS2C m) { Log.Add("m-action"); } }
 public static class MapCameraGUI { public static void JumpToFreeCameraTarget(global::Core.Camera.CameraManager m, Vector3 v) { Log.Add("jump"); } }
 public static class ModImgTextureLoader { public static bool Has = true;
  public static FairyGUI.NTexture TryResolve(string name) { return null; }
  public static FairyGUI.NTexture TryResolveForLoader(FairyGUI.GLoader loader, string name) { return Has ? new FairyGUI.NTexture { Name = name } : null; } }
 public static class FreshFeature { public static void Poke() { } } public static class Helper { public static void Poke() { } }
 public static class Alignment { public static void Set(TextAnchor anchor = TextAnchor.Middle) { } }
}
namespace XingShu.Runtime { public static class GameLibraryReplies {
 public static void ObserveCareer(GetShowPlayerS2C m) { Log.Add("l-career"); } public static void ObserveDetail(GetPlayerFightRecordS2C m) { Log.Add("l-detail"); } } }
'''

# A table that is much shorter than the real one is not trusted.
PLUGIN_SOURCE = PLUGIN_SOURCE.replace('@@SPARE ROWS@@', ''.join(f',\n  new[] {{ "spare-{n}", "Spare{n}" }}' for n in range(15))).replace(
    '@@SPARE TYPES@@', ' '.join(f'internal static class Spare{n} {{ }}' for n in range(15)))

# Runs the adapted game program. What it prints is what the game would have done.
RUNNER = '''using System; using UnityTimer; using XingShuRuntime.Utilities;
static class Runner {
 static void Show(string name) { Console.WriteLine(name + ": " + Log.Text); Log.Text = ""; }
 static void Drive(string name, float to) { var t = Timer.Last; bool endless = t.To == float.MaxValue; t.Update(to); Show(name + " endless " + endless + " stopped " + t.Stopped); }
 static void Main() {
  new Core.GameManager().GameStart(); new Core.GameManager().GameStart(); Show("start " + AppDomain.CurrentDomain.GetData("boot"));
  Show("limits " + StaticGlobalData.SELECT_ROLE_TIMELIMIT + " " + StaticGlobalData.SELECT_ROLESKIN_TIMELIMIT);
  new UI.RoomHeroPanel().RefreshChoiceHero(); Drive("hero", 60); new UI.RoomHeroPanel().RefreshSelectSkin(); Drive("skin", 40);
  GameLogic.OperationTimer.ActionDownTime(() => Log.Add("done"), () => Log.Add("cancel"), true, true); Show("turn " + GameLogic.OperationTimer.operationTime);
  Drive("tick", 1); Timer.Last.Cancelled(); Show("cancel"); Drive("turn end", 10);
  ThinkingTime.Real = false; GameLogic.OperationTimer.ActionDownTime(() => Log.Add("done"), null, false, false); Show("game clock " + Timer.Last.To); ThinkingTime.Real = true;
  new UI.UIExpression_Com_ChatItem().RefreshInfo(); Drive("chat", 8); new UI.UIExpression_Com_ExpressionItem().RefreshInfo(); Drive("expression", 7);
  new Core.Unit.BattleProperty().OnGoldChanged(null); new GameLogic.BattleResultLogic().OnGameFinishS2CServerCallBack(null, 0, false);
  new GameLogic.BattleLogic().OnGetHeroInfoS2CServerCallBackAsync(null, 0, false); new GameLogic.ActionLogic().OnUpdateHeroAttrS2CServerCallBack(null, 0, false);
  new GameLogic.CardLogic().OnUseEffectCardS2CServerCallBack(null, 0, false); new GameLogic.BattleLogic().OnRoundStartS2CServerCallBack(null, 0, false);
  new GameLogic.BattleLogic().OnActionStartNotifyS2CServerCallBack(null, 0, false); new GameLogic.AccountLogic().OnGetShowPlayerS2CServerCallBack(null, 0, false);
  new GameLogic.AccountLogic().OnGetPlayerFightRecordS2CServerCallBack(null, 0, false); Show("replies");
  new GameLogic.BattleLogic().OnRoundStartS2CServerCallBack(null, 2, false); Show("failed reply");
  GameLogic.OperationTimer.Dispose(); Show("dispose"); GameLogic.OperationTimer.Window.UpdateShowProgress(1, 1, ""); Show("remote blocked");
  ThinkingTime.Allow = true; GameLogic.OperationTimer.Window.UpdateShowProgress(1, 1, ""); Show("remote");
  var e = new Core.GameEffect(); e.Play("", null); Console.Write(e.Played + " "); e.PlayTimeline(); Console.Write(e.Played + " ");
  var c = new Core.GameCycleEffect(); c.PlayLoopEffect(); Console.WriteLine(c.Played); c.effectPoolKey = ""; c.PlayLoopEffect(); Console.WriteLine(c.Played);
  new GameLogic.BattleLandMessage().ShowAddressInfo(); new GameLogic.BattlePlayerMarkMessage().ShowAddressInfo(); new UI.BattleInfoPanel().OnClickMiniMap(null);
  new Core.Camera.CameraManager().MoveCameraToPlayer(null); new UI.UIBattleInfo_Com_Player().OnClickPlayer(null); Show("camera");
  new UI.TextureLoader().LoadExternal(); ModImgTextureLoader.Has = false; new UI.TextureLoader().LoadExternal(); Show("textures");
  Console.WriteLine(Defaults.Of());
 }
}'''
RUNNER_OUTPUT = '''start ENTER;FOUND;5;2500000000;FINAL;: start;start;
limits 60 40: 
hero endless True stopped True: hero;
skin endless True stopped True: skin;
turn 10: begin10;showTrue10;
tick endless True stopped False: guardTrue;progress10,1;
cancel: cancel;guardTrue;progress0,1;
turn end endless True stopped True: guardTrue;progress10,10;done;guardTrue;progress0,0;
game clock 20: begin20;showFalse20;
chat endless True stopped True: chat;
expression endless True stopped False: 
replies: s-gold;gold;s-finish;finish;m-info;s-info;info;m-attr;s-attr;attr;m-use;use;m-round;round;m-action;action;l-career;career;l-detail;detail;
failed reply: retry;retry;round;
dispose: clear;dispose;
remote blocked: 
remote: remote;
103 104 103
3
camera: jump;jump;jump;jump;jump;
textures: texture mod;own texture;
Middle,Middle
'''

# Stands in for RuntimeAdapterCompat.cs, so that these tests only cover RuntimeAdapter.cs.
FAKE_COMPAT = '''using System; using System.Collections.Generic; using System.Linq; using Mono.Cecil; using Mono.Cecil.Cil;
internal static class RuntimeAdapterCompat {
 internal sealed class Outcome { public bool CoreBroken; public string Detail; public List<string> PausedModules = new List<string>(),
  Missing = new List<string>(), Neutralized = new List<string>(), Warnings = new List<string>(); public HashSet<string> Unsafe = new HashSet<string>(); }
 internal static Outcome Apply(AssemblyDefinition plugin, AssemblyDefinition game, AssemblyDefinition baseGame, string referencesDir, string metadataPath) {
  var outcome = new Outcome();
  string order = Environment.GetEnvironmentVariable("FAKE_COMPAT") ?? "";
  if (order == "core") { outcome.CoreBroken = true; outcome.Detail = "fixture"; }
  if (order.StartsWith("empty ")) foreach (var method in plugin.MainModule.Types.SelectMany(t => t.Methods).Where(m => m.Name == order.Substring(6))) {
   method.Body = new MethodBody(method); var il = method.Body.GetILProcessor();
   if (method.ReturnType.FullName == "System.Single") il.Emit(OpCodes.Ldc_R4, 0f); else if (method.ReturnType.FullName != "System.Void") il.Emit(OpCodes.Ldc_I4_0);
   il.Emit(OpCodes.Ret); outcome.Neutralized.Add(method.FullName); outcome.Unsafe.Add(method.FullName); outcome.PausedModules = new List<string> { "battle-stats" }; }
  return outcome; }
 internal static void PauseModules(AssemblyDefinition plugin, IEnumerable<string> ids) {
  var setup = plugin.MainModule.Types.Single(t => t.Name == "LauncherModuleCatalog").Methods.Single(m => m.Name == ".cctor");
  foreach (var i in setup.Body.Instructions.Where(i => i.OpCode.Code == Code.Ldstr && ids.Contains((string)i.Operand))) i.Operand = "paused-" + i.Operand; }
 internal static void CheckPaused(ModuleDefinition plugin, IEnumerable<string> ids) { }
 internal static string[] Losing(Outcome outcome, string[] members, string[] listed) { return listed ?? members.Where(m => m.Contains("FreshFeature")).Select(m => "fresh-feature").ToArray(); }
 internal static List<string> EngineGaps(Outcome outcome, ModuleDefinition game, IEnumerable<MemberReference> used) { return new List<string>(); }
 internal static void AddStandIns(AssemblyDefinition game, Outcome outcome) { }
 internal static List<string> Unresolved(ModuleDefinition module, ModuleDefinition target) { return new List<string>(); }
}'''

INSPECTOR = '''using System; using System.Collections; using System.Collections.Generic; using System.IO; using System.Linq; using System.Text; using System.Web.Script.Serialization;
using Mono.Cecil; using Mono.Cecil.Cil;
static class Inspector {
 static Dictionary<Instruction, int> places;
 static string Operand(object o) {
  var one = o as Instruction; if (one != null) return "@" + places[one];
  var many = o as Instruction[]; if (many != null) return string.Join(",", many.Select(i => "@" + places[i]));
  var variable = o as VariableDefinition; if (variable != null) return "V" + variable.Index;
  var parameter = o as ParameterDefinition; if (parameter != null) return "A" + parameter.Index;
  return Convert.ToString(o, System.Globalization.CultureInfo.InvariantCulture); }
 static string At(Instruction i) { return i == null ? "end" : places[i].ToString(); }
 static string Text(MethodDefinition m) {
  string head = m.Attributes + "|" + m.ImplAttributes + "|" + string.Join(",", m.Parameters.Select(p => p.Name + p.Attributes + (p.HasConstant ? "=" + p.Constant + (p.Constant == null ? "" : p.Constant.GetType().Name) : "")))
   + "|" + string.Join(",", m.CustomAttributes.Select(a => a.Constructor.FullName + Convert.ToBase64String(a.GetBlob())));
  if (!m.HasBody) return head;
  places = m.Body.Instructions.Select((i, n) => new { i, n }).ToDictionary(p => p.i, p => p.n);
  return head + "|" + m.Body.InitLocals + "|" + string.Join(",", m.Body.Variables.Select(v => v.VariableType.FullName)) + "\\n"
   + string.Join("\\n", m.Body.Instructions.Select(i => i.OpCode.Name + " " + Operand(i.Operand))) + "\\n"
   + string.Join("\\n", m.Body.ExceptionHandlers.Select(h => h.HandlerType + " " + At(h.TryStart) + " " + At(h.TryEnd) + " " + At(h.HandlerStart) + " " + At(h.HandlerEnd) + " " + (h.CatchType == null ? "" : h.CatchType.FullName))); }
 static string Scope(MemberReference r) { var t = r as TypeReference ?? r.DeclaringType; return t == null || t is GenericParameter ? "" : t.GetElementType().Scope.Name; }
 static void Main(string[] a) {
  var module = ModuleDefinition.ReadModule(a[0]);
  var methods = new Dictionary<string, object>();
  foreach (var m in module.GetTypes().SelectMany(t => t.Methods))
   methods[m.FullName] = new { text = Text(m), uses = !m.HasBody ? new string[0] : m.Body.Instructions.Select(i => i.Operand as MemberReference)
    .Where(r => r != null && Scope(r) == "XingShu.Runtime").Select(r => r.FullName).ToArray() };
  var result = new { methods, types = module.GetTypes().ToDictionary(t => t.FullName, t => t.Attributes + "|" + t.BaseType + "|" + string.Join(",", t.Interfaces.Select(i => i.InterfaceType.FullName)) + "|" +
    string.Join(",", t.Fields.Select(f => f.FullName + f.Attributes + (f.HasConstant ? "=" + f.Constant : ""))) + "|" + string.Join(",", t.Properties.Select(p => p.FullName)) + "|" +
    string.Join(",", t.CustomAttributes.Select(c => c.Constructor.FullName + Convert.ToBase64String(c.GetBlob())))),
   references = module.AssemblyReferences.Select(r => r.Name).ToArray(), debug = module.GetDebugHeader().Entries.Select(e => e.Directory.Type.ToString()).ToArray(),
   strings = module.GetTypes().SelectMany(t => t.Methods).Where(m => m.HasBody && module.Assembly.Name.Name == "XingShu.Runtime").SelectMany(m => m.Body.Instructions)
    .Where(i => i.OpCode.Code == Code.Ldstr).Select(i => (string)i.Operand).Distinct().ToArray(),
   profiles = module.GetTypes().SelectMany(t => t.Fields).Where(f => f.Name == "CANONICAL_PROFILES_JSON").Select(f => (string)f.Constant).FirstOrDefault() };
  File.WriteAllText(a[1], new JavaScriptSerializer { MaxJsonLength = int.MaxValue }.Serialize(result), new UTF8Encoding(false)); } }'''


def run(*command, **options):
    done = subprocess.run([str(c) for c in command], capture_output=True, **options)
    if done.returncode:
        raise AssertionError((done.stdout + done.stderr).decode('utf8', 'replace'))
    return done.stdout


def build(folder, output, sources, references=(), defines='', target='library', options=()):
    """References are looked up in the folder; sources are C# texts or existing files."""
    files = []
    for index, source in enumerate(sources):
        if not isinstance(source, Path):
            path = folder / f'{Path(output).stem}{index}.cs'
            path.write_text(source, encoding='utf8', newline='\n')
            source = path
        files.append(source)
    run(CSC, '/nologo', '/codepage:65001', '/utf8output', '/optimize+', '/nowarn:0649,1701,1702', '/target:' + target, '/define:' + (defines or 'NONE'),
        f'/out:{output}', *(f'/reference:{r}' for r in references), *options, *files, cwd=folder)
    return folder / output


class Adapter:
    """The compiled adapter and inspector, shared by both groups of tests."""
    def __init__(self, folder):
        self.folder = folder
        cecil = [CECIL / 'Mono.Cecil.dll', CECIL / 'Mono.Cecil.Rocks.dll']
        embed = [f'/resource:{path},{path.name}' for path in cecil]
        references = ['System.Web.Extensions.dll', 'netstandard.dll', *cecil]
        main = [TOOLS / 'RuntimeAdapter.cs', TOOLS / 'RuntimeAdapterHooks.cs']
        # Warnings about constant fields of a placeholder are not a reason to fail.
        self.real = build(folder, 'XingShuRuntimeAdapter.exe', [*main, TOOLS / 'RuntimeAdapterCompat.cs', TOOLS / 'RuntimeAdapterEnums.cs'], references, target='exe', options=embed)
        self.fixture = build(folder, 'FixtureAdapter.exe', [*main, FAKE_COMPAT], references, target='exe', options=embed)
        shutil.copy2(cecil[0], folder)
        self.inspector = build(folder, 'Inspector.exe', [INSPECTOR], references, target='exe')

    def adapt(self, work, new, base, game=None, exe=None, order='', profile=PROFILE):
        """Return result.json. The two programs, if any, are in work/out."""
        shutil.rmtree(work, ignore_errors=True)
        work.mkdir(parents=True)
        shutil.copytree(new, work / 'new')
        shutil.copytree(base, work / 'base')
        if game is not None:
            shutil.copy2(game, work / f'new/{GAME}.dll')
        (work / 'job.json').write_text(json.dumps({
            'formatVersion': 1, 'game': f'new/{GAME}.dll', 'references': 'new', 'baseGame': f'base/{GAME}.dll', 'plugin': f'base/{PLUGIN}.dll',
            'profile': profile, 'outGame': f'out/{GAME}.dll', 'outPlugin': f'out/{PLUGIN}.dll'}, ensure_ascii=False), encoding='utf8')
        run(exe or self.real, work, env={**os.environ, 'FAKE_COMPAT': order})
        return json.loads((work / 'result.json').read_text('utf8'))

    def inspect(self, path):
        output = self.folder / 'inspected.json'
        run(self.inspector, path, output)
        return json.loads(output.read_text('utf8'))


def changed_methods(before, after):
    names = before['methods'].keys() | after['methods'].keys()
    return {n for n in names if before['methods'].get(n) != after['methods'].get(n)}


def plugin_uses(program):
    return {name: sorted(m['uses']) for name, m in program['methods'].items() if m['uses']}


def channels(text):
    return {entry['platformId']: entry for entry in json.loads(text)}


class SmallPrograms(unittest.TestCase):
    maxDiff = None

    @classmethod
    def setUpClass(cls):
        cls.temp = tempfile.TemporaryDirectory(prefix='xingshu-adapter-tests-')
        cls.root = Path(cls.temp.name)
        (cls.root / 'tools').mkdir()
        cls.adapter = Adapter(cls.root / 'tools')
        parts = cls.root / 'parts'
        parts.mkdir()
        cls.parts = parts
        build(parts, 'UnityEngine.CoreModule.dll', [ENGINE])
        build(parts, 'UnityEngine.TextRenderingModule.dll', [TEXT])
        build(parts, 'Unity Timer.dll', [TIMER], ['UnityEngine.CoreModule.dll'])
        # Keep the shape of the real table, including its line breaks and the entry without a resource version.
        cls.profiles = (json.dumps([
            {'platformId': 'STEAM_GLOBAL', 'gameVersion': '3.3.0', 'hookSignatures': ['a', 'b}']},
            {'platformId': 'TAPTAP', 'gameVersion': '3.3.0', 'gameBuild': '3.3.0', 'processExecutable': '吉星派对.exe', 'gameRuntimeDllSha256': 'OLD',
             'bundleRelativePath': '吉星派对_Data\\old\\__data', 'bundleId': 'old', 'containerSha256': 'OLD', 'containerHash': 'OLD',
             'hookTextAssetPathId': 99992000, 'hookSignatures': ['x', ']"'], 'lastVerifiedAt': None}], ensure_ascii=False, indent=2))
        cls.game = cls.build_game('plain')
        cls.new = cls.root / 'new'
        cls.new.mkdir()
        for name in ('UnityEngine.CoreModule.dll', 'Unity Timer.dll'):
            shutil.copy2(parts / name, cls.new)
        shutil.copy2(cls.game, cls.new)
        cls.base = cls.publish('base')

    @classmethod
    def tearDownClass(cls):
        cls.temp.cleanup()

    @classmethod
    def build_game(cls, folder, defines='', references=(), source=GAME_SOURCE):
        (cls.parts / folder).mkdir()
        return build(cls.parts, f'{folder}/{GAME}.dll', [source], ['UnityEngine.CoreModule.dll', 'UnityEngine.TextRenderingModule.dll', 'Unity Timer.dll', *references],
                     defines, options=['/debug:pdbonly'])

    @classmethod
    def publish(cls, name, source=None, plugin=PLUGIN_SOURCE, defines='BASE'):
        """A folder with the two programs of a package by the author."""
        folder = cls.root / name
        folder.mkdir()
        library = build(cls.parts, f'{PLUGIN}.dll', [plugin.replace('@@PROFILES@@', cls.profiles.replace('"', '""'))],
                        [cls.game, 'UnityEngine.CoreModule.dll', 'UnityEngine.TextRenderingModule.dll'], options=['/debug:pdbonly'])
        shutil.copy2(library, folder)
        shutil.copy2(cls.build_game(f'{name}-game', defines, [library], source or published()), folder)
        return folder

    def adapt(self, name, game=None, base=None, **options):
        result = self.adapter.adapt(self.root / name, self.new, base or self.base, game, exe=self.adapter.fixture, **options)
        self.assertEqual(result['formatVersion'], 1)
        self.assertEqual((self.root / name / f'out/{GAME}.dll').exists(), result['ok'], result)
        self.assertEqual((self.root / name / f'out/{PLUGIN}.dll').exists(), result['ok'], result)
        return result

    def test_adapted_game_runs_with_every_change(self):
        result = self.adapt('run')
        self.assertEqual(result, {'formatVersion': 1, 'ok': True, 'reason': None, 'detail': None, 'pausedModules': [],
                                  'skippedPatches': [], 'missing': [], 'neutralized': [], 'warnings': []})
        out = self.root / 'run/out'
        for name in ('UnityEngine.CoreModule.dll', 'UnityEngine.TextRenderingModule.dll', 'Unity Timer.dll'):
            shutil.copy2(self.parts / name, out)
        runner = build(out, 'Runner.exe', [RUNNER], [f'{GAME}.dll', f'{PLUGIN}.dll', 'UnityEngine.CoreModule.dll', 'UnityEngine.TextRenderingModule.dll', 'Unity Timer.dll'], target='exe')
        self.assertEqual(run(runner).decode('utf8').replace('\r\n', '\n'), RUNNER_OUTPUT)

    def test_programs_carry_no_local_paths_and_do_not_change_between_runs(self):
        hashes = set()
        for name in ('first', 'second'):
            self.adapt(name)
            data = [(self.root / name / f'out/{n}.dll').read_bytes() for n in (GAME, PLUGIN)]
            hashes.add(tuple(hashlib.sha256(d).hexdigest() for d in data))
            for program in data:
                self.assertNotIn(b'.pdb', program)
                for path in (str(self.root), str(self.root).replace('\\', '/'), self.root.name):
                    self.assertNotIn(path.encode('utf8'), program)
                    self.assertNotIn(path.encode('utf-16le'), program)
        self.assertIn(b'.pdb', self.game.read_bytes())
        self.assertEqual(len(hashes), 1)

    def test_only_the_selected_channel_changes(self):
        self.adapt('profile')
        plugin = self.adapter.inspect(self.root / f'profile/out/{PLUGIN}.dll')
        self.assertIn(plugin['profiles'], plugin['strings'])
        self.assertNotIn(self.profiles, plugin['strings'])
        before, after = channels(self.profiles), channels(plugin['profiles'])
        self.assertEqual(after['STEAM_GLOBAL'], before['STEAM_GLOBAL'])
        self.assertEqual(after['TAPTAP'], {**before['TAPTAP'], 'gameVersion': '3.4.0', 'gameBuild': '3.4.0', 'gameRuntimeDllSha256': 'AB' * 32,
                                           'bundleRelativePath': '吉星派对_Data\\new\\__data', 'bundleId': PROFILE['bundleId'],
                                           'containerSha256': 'CD' * 32, 'resourceVersion': '7'})
        old, new = self.profiles.splitlines(), plugin['profiles'].splitlines()
        self.assertEqual([line for line in old if line not in new and not any(k in line for k in ('gameVersion', 'gameBuild', 'Sha256', 'bundle', 'lastVerifiedAt'))], [])

    def test_empty_values_become_null_and_an_unknown_channel_is_reported(self):
        self.adapt('cache', profile={**PROFILE, 'bundleRelativePath': None, 'resourceVersion': ''})
        entry = channels(self.adapter.inspect(self.root / f'cache/out/{PLUGIN}.dll')['profiles'])['TAPTAP']
        self.assertIsNone(entry['bundleRelativePath'])
        self.assertIsNone(entry['resourceVersion'])
        result = self.adapt('unknown', profile={**PROFILE, 'platformId': 'WEGAME'})
        self.assertEqual([s['id'] for s in result['skippedPatches']], ['platform-profile'])
        self.assertTrue(any('channel WEGAME' in warning for warning in result['warnings']), result)
        self.assertEqual(self.adapter.inspect(self.root / f'unknown/out/{PLUGIN}.dll')['profiles'], self.profiles)

    def test_a_failed_change_leaves_its_methods_alone_and_pauses_its_modules(self):
        broken = self.build_game('broken', 'BROKEN')
        result = self.adapt('broken', broken)
        self.assertTrue(result['ok'])
        self.assertEqual({s['id'] for s in result['skippedPatches']},
                         {'decision-clock', 'stats-gold', 'cooldown-use', 'turn-progress', 'ping-timers', 'mark-effects', 'camera-jumps'})
        self.assertTrue(all(s['detail'] for s in result['skippedPatches']))
        self.assertEqual(set(result['pausedModules']), {'game-speed', 'battle-stats', 'monster-status', 'player-combat-hud', 'mutator-aid', 'free-camera'})
        plugin = self.adapter.inspect(self.root / f'broken/out/{PLUGIN}.dll')
        self.assertIn('paused-game-speed', plugin['strings'])
        self.assertNotIn('game-speed', plugin['strings'])
        self.assertIn('fresh-feature', plugin['strings'])
        changed = changed_methods(self.adapter.inspect(broken), self.adapter.inspect(self.root / f'broken/out/{GAME}.dll'))
        # Where the list of changes gives up, each method that still fits gets the author's own version.
        self.assertEqual({n.split(' ', 1)[1].split('(')[0] for n in changed if 'XingShu' not in n and '<' not in n}, {
            'Core.GameManager::GameStart', 'StaticGlobalData::get_SELECT_ROLE_TIMELIMIT', 'StaticGlobalData::get_SELECT_ROLESKIN_TIMELIMIT',
            'GameLogic.OperationTimer::ActionDownTime', 'GameLogic.BattleResultLogic::OnGameFinishS2CServerCallBack',
            'GameLogic.BattleLogic::OnGetHeroInfoS2CServerCallBackAsync', 'GameLogic.ActionLogic::OnUpdateHeroAttrS2CServerCallBack',
            'GameLogic.BattleLogic::OnRoundStartS2CServerCallBack', 'GameLogic.BattleLogic::OnActionStartNotifyS2CServerCallBack',
            'GameLogic.AccountLogic::OnGetShowPlayerS2CServerCallBack', 'GameLogic.AccountLogic::OnGetPlayerFightRecordS2CServerCallBack',
            'GameLogic.OperationTimer::Dispose', 'GameLogic.BattleLandMessage::ShowAddressInfo', 'GameLogic.BattlePlayerMarkMessage::ShowAddressInfo',
            'UI.RoomHeroPanel::RefreshChoiceHero', 'UI.UIExpression_Com_ChatItem::RefreshInfo', 'Core.Camera.CameraManager::MoveCameraToPlayer', 'Core.GameEffect::Play', 'Core.GameEffect::PlayTimeline', 'UI.BattleInfoPanel::OnClickMiniMap', 'UI.TextureLoader::LoadExternal'})

    def test_an_emptied_hook_is_not_called(self):
        result = self.adapt('emptied', order='empty ScaleSeconds')
        self.assertEqual([s['id'] for s in result['skippedPatches']], ['thinking-time'])
        self.assertEqual(result['pausedModules'], ['battle-stats', 'game-speed'])
        uses = plugin_uses(self.adapter.inspect(self.root / f'emptied/out/{GAME}.dll'))
        self.assertFalse(any('ScaleSeconds' in member for members in uses.values() for member in members))
        # Observers return nothing, but one that fails would keep a reply from the game.
        self.assertEqual([s['id'] for s in self.adapt('observer', order='empty ObserveGold')['skippedPatches']], ['stats-gold'])

    def test_hooks_added_later_are_carried_over_or_reported(self):
        result = self.adapt('fresh', base=self.publish('fresh-base', defines='BASE;FRESH'))
        self.assertEqual([(s['id'], s['detail'].split(': ')[0]) for s in result['skippedPatches']], [
            ('unknown-hook', 'System.Void UI.NewWindow::Open() -> XingShuRuntime.Utilities.FreshFeature::Poke'),
            ('unknown-hook', 'System.Void UI.NewWindow::Open() -> XingShuRuntime.Utilities.Helper::Poke')])
        self.assertEqual(result['pausedModules'], ['fresh-feature'])
        self.assertEqual([w.split(': ')[:2] for w in result['warnings']], [['no module is known to need this', result['skippedPatches'][1]['detail'].split(': ')[0]]])
        uses = plugin_uses(self.adapter.inspect(self.root / f'fresh/out/{GAME}.dll'))
        self.assertEqual(uses['System.Void UI.ShopWindow::Open()'], ['System.Void XingShuRuntime.Utilities.FreshFeature::Poke()'])

    def test_a_published_package_with_a_renamed_method_is_complete(self):
        self.adapt('old-hero', self.build_game('old-hero-game', 'OLD_HERO'))
        base = self.root / 'old-hero-base'
        shutil.copytree(self.root / 'old-hero/out', base)
        self.assertEqual(self.adapt('renamed', base=base)['skippedPatches'], [])
        self.assertEqual((self.root / f'renamed/out/{GAME}.dll').read_bytes(), self.adapted('plain-again'))

    def adapted(self, name):
        self.adapt(name)
        return (self.root / name / f'out/{GAME}.dll').read_bytes()

    # ---- What the author may do differently in a later version. These use the whole adapter.

    def adapt_real(self, name, base, new=None, **options):
        result = self.adapter.adapt(self.root / name, new or self.new, base, **options)
        self.assertEqual((self.root / name / f'out/{GAME}.dll').exists(), result['ok'], result)
        return result

    def uses(self, name):
        """Plugin member -> the methods of the adapted game that use it, both without namespaces and signatures."""
        found = {}
        for method, members in plugin_uses(self.adapter.inspect(self.root / name / f'out/{GAME}.dll')).items():
            for member in members:
                found.setdefault(member.split('(')[0].split('.')[-1], set()).add(method.split('(')[0].split('.')[-1])
        return found

    def strings(self, name):
        return self.adapter.inspect(self.root / name / f'out/{PLUGIN}.dll')['strings']

    def test_whole_adapter_has_nothing_to_say_about_the_same_game_version(self):
        result = self.adapt_real('whole', self.base)
        self.assertEqual({k: v for k, v in result.items() if v}, {'formatVersion': 1, 'ok': True})

    def test_a_hook_the_author_gave_up_stays_out(self):
        result = self.adapt_real('given-up', self.publish('given-up-base', published('gold')))
        self.assertEqual((result['pausedModules'], result['skippedPatches']), ([], []))
        self.assertTrue(any(w.startswith('stats-gold') for w in result['warnings']), result)
        self.assertNotIn('BattleStatsOverlay::ObserveGold', self.uses('given-up'))

    def test_a_hook_with_another_name_pauses_nothing(self):
        base = self.publish('new-name-base', published().replace('ObserveGold', 'ObserveCoins').replace('ThinkingTime', 'TurnTime'),
                            PLUGIN_SOURCE.replace('ObserveGold', 'ObserveCoins').replace('ThinkingTime', 'TurnTime'))
        result = self.adapt_real('new-name', base)
        self.assertEqual((result['pausedModules'], result['skippedPatches']), ([], []))
        uses = self.uses('new-name')
        self.assertEqual(uses['BattleStatsOverlay::ObserveCoins'], {'BattleProperty::OnGoldChanged'})
        self.assertEqual(uses['TurnTime::ClearProgress'], {'OperationTimer::Dispose'})

    def test_a_hook_the_author_moved_is_only_in_its_new_place(self):
        source = published('gold').replace('Log.Add("dispose");', 'BattleStatsOverlay.ObserveGold(null); Log.Add("dispose");')
        result = self.adapt_real('moved', self.publish('moved-base', source))
        self.assertEqual((result['pausedModules'], result['skippedPatches']), ([], []))
        self.assertEqual(self.uses('moved')['BattleStatsOverlay::ObserveGold'], {'OperationTimer::Dispose'})

    def test_a_change_the_author_only_makes_in_part_is_not_made_in_full(self):
        result = self.adapt_real('part', self.publish('part-base', published('clear', 'decision')))
        self.assertEqual((result['pausedModules'], result['skippedPatches']), ([], []))
        uses = self.uses('part')
        self.assertNotIn('ThinkingTime::ClearProgress', uses)
        self.assertEqual(uses['ThinkingTime::BeginProgress'], {'OperationTimer::ActionDownTime'})
        self.assertEqual(uses['ThinkingTime::AllowRemoteProgress'], {'OperateTimeWindow::UpdateShowProgress'})

    def test_the_author_may_use_another_of_two_hooks(self):
        result = self.adapt_real('other-hook', self.publish('other-hook-base', published().replace('TryResolveForLoader(this, url)', 'TryResolve(url)')))
        self.assertEqual((result['pausedModules'], result['skippedPatches']), ([], []))
        uses = self.uses('other-hook')
        self.assertEqual(uses['ModImgTextureLoader::TryResolve'], {'TextureLoader::LoadExternal'})
        self.assertNotIn('ModImgTextureLoader::TryResolveForLoader', uses)

    def test_what_the_author_does_not_do_is_mentioned(self):
        # Without his own call at the start, the adapter still knows the usual name.
        result = self.adapt_real('extra', self.publish('extra-base', published('start')))
        self.assertTrue(result['ok'], result)
        self.assertEqual(result['warnings'], ['the published game program does not use XingShu.XingShuUpdatedBootstrap in System.Void Core.GameManager::GameStart()'])

    def test_the_table_of_modules_can_be_built_in_another_way(self):
        start = PLUGIN_SOURCE.index('internal static readonly string[][] Modules')
        end = PLUGIN_SOURCE.index('; } }', start)
        rows = PLUGIN_SOURCE[start:end].split('Modules = ')[1].replace('new[] {', 'Row(').replace('" }', '")')
        table = 'internal static readonly string[][] Modules = Build(); static string[] Row(params string[] row) { return row; } static string[][] Build() { return new[] ' + rows + '; }'
        base = self.publish('other-table-base', published() + LOST_HOOK, PLUGIN_SOURCE[:start] + table + PLUGIN_SOURCE[end + 1:])
        self.assertEqual(self.adapt_real('other-table', base)['pausedModules'], ['fresh-feature'])
        self.assertIn('fresh-feature.paused', self.strings('other-table'))
        self.assertNotIn('fresh-feature', self.strings('other-table'))

    def test_an_unknown_table_of_modules_only_matters_when_something_is_paused(self):
        for name, plugin in {'type': PLUGIN_SOURCE.replace('LauncherModuleCatalog', 'LauncherModuleList'), 'twice': PLUGIN_SOURCE.replace('"spare-1"', '"spare-2"'),
                             'short': re.sub(r',\n  new\[\] { "spare-\d+", "Spare\d+" }', '', PLUGIN_SOURCE),
                             'strange': PLUGIN_SOURCE.replace('"Spare', '"Other')}.items():
            with self.subTest(name):
                result = self.adapt_real('no-table', self.publish(name + '-table', plugin=plugin))
                self.assertEqual((result['ok'], result['pausedModules']), (True, []), result)
                self.assertTrue(any('table of modules' in w for w in result['warnings']), result)
                result = self.adapt_real('no-table', self.publish(name + '-table-lost', published() + LOST_HOOK, plugin))
                self.assertEqual((result['ok'], result['reason']), (False, 'core-broken'), result)
                self.assertIn('table of modules', result['detail'])

    def test_modules_are_found_by_what_they_use(self):
        lost = published() + LOST_HOOK.replace('FreshFeature', 'Helper')
        plugin = PLUGIN_SOURCE.replace('class FreshFeature { ', 'class FreshFeature { public static void Run() { Helper.Read(); } ').replace(
            'class Helper { ', 'class Helper { static int count; public static int Read() { return count; } ')
        result = self.adapt_real('used', self.publish('used-base', lost, plugin))
        self.assertEqual((result['pausedModules'], [s['id'] for s in result['skippedPatches']]), (['fresh-feature'], ['unknown-hook']))
        # A module of the list of changes that has another name by now.
        broken = PLUGIN_SOURCE.replace('"game-speed"', '"speed"')
        result = self.adapt_real('renamed-module', self.publish('renamed-module-base', plugin=broken), game=self.build_game('broken-again', 'BROKEN'))
        self.assertIn('speed', result['pausedModules'])
        self.assertIn('speed.paused', self.strings('renamed-module'))

    def test_the_start_of_the_plugin_may_use_the_whole_language(self):
        base = self.publish('start-base', self.with_start(START, 'Loader.Starter.Begin'))
        result = self.adapt_real('start', base)
        self.assertTrue(result['ok'], result)
        out = self.root / 'start/out'
        for name in ('UnityEngine.CoreModule.dll', 'Unity Timer.dll'):
            shutil.copy2(self.parts / name, out)
        runner = build(out, 'Runner.exe', ['static class Runner { static void Main() { new Core.GameManager().GameStart(); new Core.GameManager().GameStart(); System.Console.Write(Log.Text); } }'],
                       [f'{GAME}.dll'], target='exe')
        self.assertEqual(run(runner).decode('utf8'), 'Second done;3;1,2,;later;True;start;start;')

    @staticmethod
    def with_start(start, call='XingShu.XingShuUpdatedBootstrap.InstallOnce'):
        source = published().replace('XingShu.XingShuUpdatedBootstrap.InstallOnce', call)
        begin = source.index('namespace XingShu { public static class XingShuUpdatedBootstrap')
        return source[:begin] + start + '\n' + source[source.index('#endif', begin):]

    def test_a_start_that_does_not_fit_is_refused_with_the_reason(self):
        source = self.with_start('namespace XingShu { static class XingShuUpdatedBootstrap { internal static void InstallOnce() { Next(); } static void Next() { new Core.Extra(); } } } namespace Core { class Extra { } }')
        result = self.adapt_real('unfit', self.publish('unfit-base', source))
        self.assertEqual((result['ok'], result['reason']), (False, 'core-broken'))
        self.assertIn('XingShuUpdatedBootstrap::Next', result['detail'])
        self.assertIn('Core.Extra', result['detail'])

    def test_a_start_that_needs_what_the_engine_lost_is_refused(self):
        build(self.parts, 'UnityEngine.CoreModule.dll', [ENGINE.replace('class GameObject {', 'class GameObject { public static bool Ready() { return true; }')])
        try:
            base = self.publish('less-engine-base', self.with_start(
                'namespace XingShu { static class XingShuUpdatedBootstrap { internal static void InstallOnce() { Action next = () => AppDomain.CurrentDomain.SetData("ready", GameObject.Ready()); next(); } } }'))
        finally:
            build(self.parts, 'UnityEngine.CoreModule.dll', [ENGINE])
        result = self.adapt_real('no-ready', base)
        self.assertEqual((result['ok'], result['reason']), (False, 'core-broken'))
        self.assertIn('UnityEngine.GameObject::Ready', result['detail'])

    def test_a_change_that_needs_what_the_engine_lost_is_left_out(self):
        new = self.root / 'less-engine'
        shutil.copytree(self.new, new)
        # The timers of the plugin are the only ones that are cancelled.
        build(new, 'Unity Timer.dll', [TIMER.replace('public void Cancel()', 'public void End()')], ['UnityEngine.CoreModule.dll'])
        result = self.adapt_real('no-cancel', self.base, new)
        self.assertEqual([s['id'] for s in result['skippedPatches']], ['decision-clock', 'ping-timers'])
        self.assertTrue(all('UnityTimer.Timer::Cancel' in s['detail'] for s in result['skippedPatches']), result)
        self.assertEqual(result['pausedModules'], ['game-speed'])
        self.assertNotIn('ThinkingTime::UseRealClock', self.uses('no-cancel'))
        # The game itself starts timers, so that is no reason to do without them.
        build(new, 'Unity Timer.dll', [TIMER.replace('Timer Register(', 'Timer Begin(')], ['UnityEngine.CoreModule.dll'])
        self.assertEqual(self.adapt_real('no-register', self.base, new)['pausedModules'], [])

    def test_what_cannot_be_adapted_is_refused(self):
        self.adapt('twice')
        result = self.adapt('twice-more', self.root / f'twice/out/{GAME}.dll')
        self.assertEqual((result['ok'], result['reason']), (False, 'already-modified'))
        # Another plugin that only looks its types up by name, and one that lies next to an untouched game program.
        result = self.adapt('foreign', self.build_game('foreign-game', 'FOREIGN'))
        self.assertEqual((result['reason'], result['detail']), ('already-modified', 'text APXRuntime.Utilities.HandCard, APX.hooks'))
        with tempfile.TemporaryDirectory(dir=self.root) as new:
            shutil.copytree(self.new, new, dirs_exist_ok=True)
            shutil.copy2(self.parts / 'UnityEngine.CoreModule.dll', Path(new) / 'APX.hooks.dll')
            self.assertEqual(self.adapter.adapt(self.root / 'beside', Path(new), self.base, exe=self.adapter.fixture)['reason'], 'already-modified')
        self.assertEqual(self.adapt('no-start', self.build_game('no-start-game', 'NO_START'))['reason'], 'entry-missing')
        damaged = self.root / 'damaged.dll'
        damaged.write_bytes(self.game.read_bytes()[:3000])
        self.assertEqual(self.adapt('damaged-game', damaged)['reason'], 'unreadable')
        self.assertEqual(self.adapt('core', order='core')['reason'], 'core-broken')
        base = self.root / 'base-without-entry'
        shutil.copytree(self.base, base)
        shutil.copy2(self.game, base)
        self.assertEqual(self.adapt('no-bootstrap', base=base)['reason'], 'core-broken')

    def test_a_broken_job_fails_without_an_answer(self):
        work = self.root / 'job'
        work.mkdir()
        (work / 'job.json').write_text('{"formatVersion": 2}', encoding='utf8')
        done = subprocess.run([str(self.adapter.fixture), str(work)], capture_output=True)
        self.assertNotEqual(done.returncode, 0)
        self.assertIn(b'Unknown job format', done.stderr)
        self.assertFalse((work / 'result.json').exists())


@unittest.skipUnless(MATERIAL, 'XINGSHU_ADAPT_MATERIAL is not set')
class RealPackages(unittest.TestCase):
    @classmethod
    def setUpClass(cls):
        cls.temp = tempfile.TemporaryDirectory(prefix='xingshu-adapter-real-')
        cls.root = Path(cls.temp.name)
        cls.material = Path(MATERIAL)
        (cls.root / 'tools').mkdir()
        cls.adapter = Adapter(cls.root / 'tools')
        cls.published = cls.adapter.inspect(cls.material / f'published/{GAME}.dll')

    @classmethod
    def tearDownClass(cls):
        cls.temp.cleanup()

    def adapt(self, version):
        work = self.root / version
        result = self.adapter.adapt(work, self.material / 'games' / version, self.material / 'published')
        self.assertTrue(result['ok'], result)
        return result, self.adapter.inspect(work / f'out/{GAME}.dll')

    def test_same_game_version_matches_the_published_program(self):
        result, game = self.adapt('232')
        self.assertEqual((result['pausedModules'], result['skippedPatches']), ([], []))
        self.assertEqual(plugin_uses(game), plugin_uses(self.published))
        self.assertEqual(changed_methods(game, self.published), set())
        self.assertEqual(game['types'], self.published['types'])
        self.assertEqual(sorted(game['references']), sorted(self.published['references']))
        self.assertNotIn('CodeView', game['debug'])

    def check_only_known_changes(self, version, result, game):
        original = self.adapter.inspect(self.material / f'games/{version}/{GAME}.dll')
        wrappers = ('XingShuDecisionTimer', 'XingShuPingTimer')
        own = {n for n in game['methods'] if any(name in n.split('(')[0] for name in (*wrappers, 'XingShu.XingShuUpdatedBootstrap'))}
        routed = {n for n, m in game['methods'].items() if any(f'{name}::Register' in m['text'] for name in wrappers)}
        changed = changed_methods(original, game)
        if result['missing']:
            # Empty versions of what the plugin needs and the game no longer has.
            changed &= original['methods'].keys() | own | plugin_uses(game).keys()
        self.assertEqual(changed, plugin_uses(game).keys() | routed | own | {'System.Void Core.GameManager::GameStart()'})
        filled = {name.split('::')[0] for name in result['missing']}
        self.assertEqual({k: v for k, v in game['types'].items() if k in original['types'] and k not in filled},
                         {k: v for k, v in original['types'].items() if k not in filled})

    def test_other_versions_get_every_hook(self):
        # 026 also lacks interfaces of the plugin, so some modules are paused there.
        for version in ('026', '150', '152', '160'):
            with self.subTest(version=version):
                result, game = self.adapt(version)
                self.assertEqual(result['skippedPatches'], [])
                self.assertEqual(result['pausedModules'], ['battle-stats', 'shop-tracker', 'skill-choice-showcase'] if version == '026' else [])
                hooks = [sorted(member for members in plugin_uses(program).values() for member in members) for program in (game, self.published)]
                self.assertEqual(*hooks)
                self.check_only_known_changes(version, result, game)

    def test_previous_game_version_keeps_what_still_fits(self):
        if not (self.material / 'games/3.2.0').is_dir():
            self.skipTest('No programs of 3.2.0')
        result, game = self.adapt('3.2.0')
        self.assertEqual([s['id'] for s in result['skippedPatches']], ['ping-timers'])
        # Chat bubbles that go away sooner are no reason to leave out the speed.
        self.assertNotIn('game-speed', result['pausedModules'])
        self.assertLess(len(result['pausedModules']), 12)
        self.check_only_known_changes('3.2.0', result, game)


if __name__ == '__main__':
    unittest.main()
