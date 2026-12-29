"""Check how the adapter keeps the plugin working when the new game program no longer has everything it uses.

The small game is built in many versions, each without some interfaces, and the results are loaded and run by .NET.

XINGSHU_ADAPT_MATERIAL may name a folder outside the repository with programs taken from the game's own packages, as for
test_runtime_adapter.py: published/*.dll from a published XingShu package, games/<resource version>/*.dll from official packages.
XINGSHU_ADAPT_METADATA may name a global-metadata.dat, to look up the engine programs that are not in those folders.
"""
import json
import os
from pathlib import Path
import shutil
import struct
import subprocess
import tempfile
import unittest

ROOT = Path(__file__).resolve().parents[1]
TOOLS = ROOT / 'tools'
CECIL = TOOLS / 'vendor/mono-cecil'
FRAMEWORK = Path(os.environ['WINDIR']) / 'Microsoft.NET/Framework64/v4.0.30319'
CSC = FRAMEWORK / 'csc.exe'
MATERIAL = os.environ.get('XINGSHU_ADAPT_MATERIAL')
METADATA = os.environ.get('XINGSHU_ADAPT_METADATA')
GAME, PLUGIN = 'AstralParty.Runtime', 'XingShu.Runtime'

ENGINE_SOURCE = '''namespace UnityEngine {
 public struct Vector2 { public float x, y; }
#if !NO_COLOR
 public struct Color { public float r; }
#endif
 public class Object { public static void Destroy(object o) { } }
 public static class Screen {
#if !NO_DPI
  public static int GetDpi() { return 96; }
#endif
  public static int Width { get { return 800; } }
 } }'''
TASK_SOURCE = '''namespace Cysharp.Threading.Tasks { public struct UniTask { object _waiting; public UniTask(object waiting) { _waiting = waiting; } public bool IsCompleted { get { return _waiting == null; } } } }'''
# Has no file next to the game program, like most of the engine.
WIDGETS_SOURCE = 'namespace UnityEngine.UI { public class Text { public string text { get; set; } public void Fade(float to) { } } }'

GAME_SOURCE = '''using System; using System.Collections.Generic; using Cysharp.Threading.Tasks; using UnityEngine;
public static class Log { public static string Text = ""; public static void Add(string t) { Text += t + ";"; } }
#if RENUMBER
public enum CardKind { None, Attack, Fresh = 7 }
#elif NO_OLD
public enum CardKind { None, Attack }
#else
public enum CardKind { None, Attack, Old = 7 }
#endif
namespace party.protocol {
 public class RoundS2C { public int Round { get; set; }
#if !NO_PLAYER
  public long PlayerId { get { return 11; } }
#endif
#if !NO_NOTES
  public List<string> Notes = new List<string> { "a", "b" };
#endif
 }
#if !NO_PLANT
 public class BuyPlantS2C { public int Gold { get; set; } }
#endif
 public class PingC2S { public int Value { get; set; } }
}
namespace Core.Net {
 using party.protocol;
 public class RPCAsyncResult { }
 public class RoundS2CRPC {
#if WIDE
  public delegate UniTask OnRoundDelegate(RoundS2C m, int error, bool x, int more);
#else
  public delegate UniTask OnRoundDelegate(RoundS2C m, int error, bool x);
#endif
  public OnRoundDelegate OnRound; }
#if !NO_PLANT
 public class BuyPlantS2CRPC { public delegate UniTask OnPlantDelegate(BuyPlantS2C m, int error, bool x); public OnPlantDelegate OnPlant; }
#endif
 public class RPCMsgManager { public RoundS2CRPC Round = new RoundS2CRPC();
#if !NO_PLANT
  public BuyPlantS2CRPC BuyPlant = new BuyPlantS2CRPC();
#endif
  public RPCAsyncResult PingC2SCall(PingC2S m) { Log.Add("sent" + m.Value); return new RPCAsyncResult(); } }
 public static class Net {
  public static RPCMsgManager Rpc = new RPCMsgManager();
  static Net() {
#if WIDE
   Rpc.Round.OnRound = (m, e, x, more) => { Log.Add("round" + m.Round); return new UniTask(); };
#else
   Rpc.Round.OnRound = (m, e, x) => { Log.Add("round" + m.Round); return new UniTask(); };
#endif
  }
  public static bool Receive(int round) { var m = new RoundS2C { Round = round };
#if WIDE
   return Rpc.Round.OnRound(m, 0, true, 1).IsCompleted;
#else
   return Rpc.Round.OnRound(m, 0, true).IsCompleted;
#endif
  }
 }
}
namespace GameLogic {
 using FairyGUI;
 public class Unit { public string Id = "unit";
#if MOVED
  public int Level = 4; public string Rank() { return "gold"; }
#endif
 }
 public class Player : Unit { public static Player Self = new Player(); public string Name { get { return "me"; } }
#if !NO_GOLD
  public int Gold = 50;
#endif
#if !NO_TARGET
  public int Target { get { return 9; } }
#endif
#if !MOVED
  public int Level = 4; public string Rank() { return "gold"; }
#endif
#if NARROW
  public GButton Head = new GButton(); public GButton GetFrame() { return Head; }
#else
  public GObject Head = new GButton(); public GObject GetFrame() { return Head; }
#endif
#if WIDER
  public GObject Badge = new GButton();
#else
  public GButton Badge = new GButton();
#endif
#if !NO_SETTER
  public void SetTitle(string title) { Log.Add("title " + title); }
#endif
#if !NO_LIST
  public List<int> Cards = new List<int> { 1, 2, 3 };
#endif
#if !NO_SECRET
  private int secret = 5;
#endif
#if !NO_HIDDEN
  private int hidden = 6;
#endif
 }
 public static class Account {
#if !NO_ACCOUNT
  public static int Id() { return 1; }
#endif
 }
#if !NO_KIT
 public class Kit : Unit, IComparable { public enum Size { Small = 2, Large = 5 } public struct Spot { public int X; } public delegate int Handler(Kit kit, ref int more); public interface ITool { int Use(); }
  public class Part<T> { public T Item; public T Get() { return Item; } }
  public Kit(Size size) { Wide = size; } public Size Wide; public Spot Place; public static Kit Main { get { return new Kit(Size.Large); } } public Handler Changed; public event Action Closed;
  public void Close() { if (Closed != null) Closed(); } public Part<int> First() { return new Part<int>(); } public int CompareTo(object other) { return 0; } public T Same<T>(T one) { return one; } }
#endif
}
namespace FairyGUI {
 public class GObject { public string Name = "object"; } public class GComponent : GObject { } public class GButton : GComponent { public int Clicks = 3; }
 public class Window : GComponent { public bool IsShowing() { return true; } }
 public abstract class Shape { public abstract int Draw();
#if NEW_DRAW
  public abstract int Outline(int width);
#endif
 }
#if SEALED
 public sealed class Frame { }
#else
 public class Frame { }
#endif
#if !NO_ICON
 public interface IIcon { string Show(); }
#endif
 public class GRoot {
#if !NO_ROOT
  public static GRoot Inst = new GRoot();
#endif
  public string Name = "root"; }
}
namespace UI { using FairyGUI;
#if !NO_WINDOW
 public class ShopPart : GObject { public int Count = 2; }
 public class ShopWindow : Window { public ShopPart Part = new ShopPart(); public static ShopWindow Open; }
#endif
 public static class Screens { public static GObject Top = new GObject(); }
}
namespace Tools {
 public class Box<T> { public T Item;
#if !NO_BOX
  public T Get() { return Item; }
#endif
 }
 public struct Pair { public int Left;
#if !NO_RIGHT
  public int Right;
#endif
 }
}
#if PUBLISHED
public static class Changed { public static int Scale(int n) { return XingShuRuntime.Parts.Hooked.Scale(n) + XingShuRuntime.Shared.GameLibraryReplies.ObserveCareer(); } }
#endif
'''

# Module, its type and what it uses. The names of the types and modules that several parts share are the plugin's own,
# because RuntimeAdapterCompat.cs has a table of them.
PLUGIN_SOURCE = '''using System; using System.Collections.Generic; using System.Linq; using System.Reflection; using System.Runtime.CompilerServices;
using Cysharp.Threading.Tasks; using Core.Net; using GameLogic; using FairyGUI; using UI; using party.protocol;
namespace XingShuRuntime.Core {
 public static class LauncherModuleCatalog { public static readonly string[][] Modules = {
  new[] { "gold-panel", "GoldPanel" }, new[] { "gold-chart", "GoldChart" }, new[] { "level-panel", "LevelPanel" }, new[] { "sender", "Sender" }, new[] { "watcher", "Watcher" },
  new[] { "stepper", "Stepper" }, new[] { "guard", "Guard" }, new[] { "looker", "Looker" }, new[] { "peeker", "Peeker" }, new[] { "painter", "Painter" }, new[] { "kinds", "Kinds" },
  new[] { "engine", "Engine" }, new[] { "widgets", "Widgets" }, new[] { "kit", "KitUser" }, new[] { "shop-tracker", "ShopTracker" }, new[] { "chip-tracker", "ChipTracker" },
  new[] { "values", "Values" }, new[] { "hooked", "Hooked" }, new[] { "titles", "Titles" }, new[] { "cards", "Cards", "CardList" } }; }
 public static class LauncherModules {
  static readonly string[] Always = { "UtilityRuntime", "XingShuUICenter", "MatchProtocolObserver" };
  public static string Install(string on) { var enabled = on.Split(' '); var done = new List<string>();
   foreach (var row in LauncherModuleCatalog.Modules) if (enabled.Contains(row[0])) { foreach (var name in row.Skip(1)) Type.GetType("XingShuRuntime.Parts." + name).GetMethod("Install").Invoke(null, null); done.Add(row[0]); }
   return string.Join(" ", done); }
  public static string Everything { get { return string.Join(" ", LauncherModuleCatalog.Modules.Select(m => m[0].Replace(".paused", ""))); } } }
}
namespace XingShuRuntime.Shared {
 public static class UtilityRuntime { public static void Install() { } }
 public static class Purse { public static int Read(Player p) { return p.Gold; } public static int Id() { return Account.Id(); } }
 public static class GameLibraryReplies { public static int ObserveCareer() { return Own(); } static int Own() { return Player.Self.Cards.Count; } }
 public static class XingShuUICenter { public static string Open() { return GRoot.Inst.Name; } }
 public static class MatchProtocolObserver { static RoundS2CRPC.OnRoundDelegate _round; static BuyPlantS2CRPC.OnPlantDelegate _plant;
  public static void EnsureHooks() { var rpc = Net.Rpc;
   if (rpc.Round != null) { _round = rpc.Round.OnRound; rpc.Round.OnRound = (m, e, x) => { Log.Add("seen"); return _round(m, e, x); }; }
   if (rpc.BuyPlant != null) { _plant = rpc.BuyPlant.OnPlant; rpc.BuyPlant.OnPlant = (m, e, x) => { Log.Add("plant" + m.Gold); return _plant(m, e, x); }; } } }
}
namespace XingShuRuntime.Parts { using XingShuRuntime.Shared;
 public static class GoldPanel { public static void Install() { Purse.Id(); } public static string Show() { var p = Player.Self; return p.Name + p.Gold; } }
 public static class GoldChart { public static void Install() { Purse.Id(); } public static string Show() { return "chart" + Purse.Read(Player.Self); } }
 public static class LevelPanel { public static void Install() { Purse.Id(); }
  public static string Show() { var p = Player.Self; return p.Level + p.Rank() + p.Head.Name + p.GetFrame().Name; } public static int Badge() { return Player.Self.Badge.Clicks; } }
 public static class Sender { public static void Install() { Purse.Id(); }
  public static void Greet() { if (Player.Self.Target != 5) Net.Rpc.PingC2SCall(new PingC2S { Value = 1 }); }
  public static void Aim() { int target = Player.Self.Target; if (target == 0) return; Net.Rpc.PingC2SCall(new PingC2S { Value = target }); }
  public static void Always() { Net.Rpc.PingC2SCall(new PingC2S { Value = 3 }); } }
 public static class Watcher { static RoundS2CRPC.OnRoundDelegate _before; public static long Seen; public static void Install() { Purse.Id(); }
  public static void Attach() { if (Net.Rpc.Round.OnRound == null) return; _before = Net.Rpc.Round.OnRound; Net.Rpc.Round.OnRound = OnRound; }
  static UniTask OnRound(RoundS2C m, int error, bool x) { Seen += m.PlayerId; Log.Add("notes" + m.Notes.Count); return _before(m, error, x); } }
 public static class Stepper { public static void Install() { Purse.Id(); }
  public static UniTask Run(int more) { var steps = new Run_Steps(); steps.More = more; steps.MoveNext(); return steps.Task; }
  struct Run_Steps : IAsyncStateMachine { public int More; public UniTask Task;
   public void MoveNext() { Task = new UniTask("waiting"); if (Player.Self.Target != 5) Net.Rpc.PingC2SCall(new PingC2S { Value = More }); Task = new UniTask(); }
   public void SetStateMachine(IAsyncStateMachine machine) { } } }
 public static class Guard { public static void Install() { Purse.Id(); }
  public static string Busy() { var open = ShopWindow.Open; if (open != null && open.IsShowing()) return "busy" + open.Part.Count; return Screens.Top is ShopWindow ? "shop" : "free"; } }
 public static class Looker { public static void Install() { Purse.Id(); }
  public static string Read() { var field = typeof(Player).GetField("secret", BindingFlags.Instance | BindingFlags.NonPublic); return field == null ? "none" : field.GetValue(Player.Self).ToString(); } }
 public static class Peeker { public static void Install() { Purse.Id(); }
  public static string Read() { return typeof(Player).GetField("hidden", BindingFlags.Instance | BindingFlags.NonPublic).GetValue(Player.Self).ToString(); } }
 public class Stroke : Shape { public override int Draw() { return 1; } } public class Border : Frame { }
 public static class Painter { public static void Install() { Purse.Id(); } public static int Draw() { Shape s = new Stroke(); return s.Draw() + (new Border() == null ? 1 : 0); } }
 public class Icon : IIcon { public string Show() { return "icon"; } }
 public static class Kinds { public static void Install() { Purse.Id(); } public static bool IsOld(CardKind k) { return k == CardKind.Old; } }
 public static class Engine { public static void Install() { Purse.Id(); } public static UnityEngine.Color Ink; public static string Size() { return "w" + UnityEngine.Screen.Width + "d" + UnityEngine.Screen.GetDpi(); }
  public static string Checked() { if (UnityEngine.Screen.GetDpi() > 500) throw new InvalidOperationException("too large"); return "fine"; } }
 public static class Widgets { public static void Install() { Purse.Id(); } public static void Fade(UnityEngine.UI.Text t) { t.Fade(0); } }
 public static class KitUser { public static void Install() { Purse.Id(); }
  static int Add(Kit kit, ref int more) { more++; return more * 2; } class Tool : IComparable { public int CompareTo(object o) { return 1; } }
  public static string Make() { var spot = new Kit.Spot(); Kit.Handler handler = Add; int n = 3; int twice = handler(null, ref n); return spot.X + "," + n + "," + twice + "," + (int)Kit.Size.Large; }
  class Holder { public readonly Kit Kit = new Kit(Kit.Size.Small); } public static string Hold() { return new Holder().Kit.Id; } public static bool Build() { return new Kit(Kit.Size.Small) != null; }
  public static string Use() { var kit = Kit.Main; if (kit == null) return "no kit"; kit.Closed += () => Log.Add("closed"); kit.Close(); kit.Place.X = 2; return kit.Wide + "" + kit.First().Get() + kit.Same("s") + kit.CompareTo(null) + (kit.Changed == null); }
  public static bool IsTool(object o) { return o is Kit.ITool; } }
 public static class ShopTracker { public static void Install() { MatchProtocolObserver.EnsureHooks(); Purse.Id(); } }
 public static class ChipTracker { public static void Install() { MatchProtocolObserver.EnsureHooks(); Purse.Id(); } }
 public static class Values { public static void Install() { } public static int Sum() { var p = new Tools.Pair { Left = 1, Right = 2 }; var b = new Tools.Box<int> { Item = 3 }; return p.Left + p.Right + b.Get(); } }
 public static class Hooked { public static void Install() { } public static int Scale(int n) { Player.Self.SetTitle("scaled"); return n * 2; } public static int Outer(int n) { return Scale(n); } }
 public static class Titles { public static void Install() { } public static void Rename() { Log.Add("before"); Player.Self.SetTitle("new"); } }
 public static class CardList { public static void Install() { } public static int Count() { return Player.Self.Cards.Count; } public static string Safe() { try { return "cards" + Count(); } catch (Exception) { return "no cards"; } } }
 public static class Cards { public static void Install() { } public static string Show() { return "own"; } }
}
'''

HARNESS = '''using System; using System.Collections.Generic; using System.Diagnostics; using System.IO; using System.Linq; using System.Reflection; using System.Text; using System.Web.Script.Serialization; using Mono.Cecil; using Mono.Cecil.Cil;
static class Harness {
 static AssemblyDefinition Read(string file, string references) { return AssemblyDefinition.ReadAssembly(new MemoryStream(File.ReadAllBytes(file)), new ReaderParameters { AssemblyResolver = new BundleResolver(references) }); }
 static byte[] Bytes(AssemblyDefinition program) { return (byte[])typeof(RuntimeAdapter).GetMethod("Write", BindingFlags.NonPublic | BindingFlags.Static).Invoke(null, new object[] { program }); }
 static Dictionary<string, string> Bodies(ModuleDefinition module) { var bodies = new Dictionary<string, string>(); foreach (var m in module.GetTypes().SelectMany(t => t.Methods).Where(m => m.HasBody))
   bodies[m.FullName] = m.Body.ExceptionHandlers.Count + string.Join("|", m.Body.Instructions.Select(i => i.OpCode.Name + " " + (i.Operand is Instruction ? "" + ((Instruction)i.Operand).Offset : Convert.ToString(i.Operand)))); return bodies; }
 static void Main(string[] a) { Console.OutputEncoding = new UTF8Encoding(false); object answer = null;
  if (a[0] == "adapt") answer = Adapt(a[1], a[2], a[3], a[4], a[5], a[6] == "-" ? null : a[6], 0, 0);
  else if (a[0] == "drop") answer = Enumerable.Range(0, int.Parse(a[7])).Select(seed => Adapt(a[1], a[2], a[3], a[4], null, null, seed + 1, int.Parse(a[6]))).ToArray();
  // Turns the hand-written steps into what the compiler makes of an async method.
  else if (a[0] == "async") { var m = Read(a[1], a[2]); foreach (var t in m.MainModule.GetTypes().Where(t => t.Name.EndsWith("_Steps"))) t.Name = "<" + t.Name.Replace("_Steps", "") + ">d__1"; File.WriteAllBytes(a[1], Bytes(m)); }
  else if (a[0] == "pause") { var m = Read(a[1], a[2]); try { foreach (string ids in a.Skip(4)) RuntimeAdapterCompat.PauseModules(m, ids.Split(' ')); } catch (RefusedException ex) { answer = ex.Message; } File.WriteAllBytes(a[3], Bytes(m)); }
  else if (a[0] == "unresolved") answer = RuntimeAdapterCompat.Unresolved(Read(a[1], a[3]).MainModule, Read(a[2], a[3]).MainModule);
  Console.Write(new JavaScriptSerializer { MaxJsonLength = int.MaxValue }.Serialize(answer)); }
 static object Adapt(string pluginFile, string gameFile, string baseFile, string references, string output, string metadata, int seed, int many) {
  AssemblyDefinition plugin = Read(pluginFile, references), game = Read(gameFile, references), old = Read(baseFile, Path.GetDirectoryName(baseFile)); var before = Bodies(plugin.MainModule);
  if (seed > 0) Drop(plugin.MainModule, game.MainModule, new Random(seed), many);
  var watch = Stopwatch.StartNew(); var outcome = RuntimeAdapterCompat.Apply(plugin, game, old, references, metadata);
  RuntimeAdapterCompat.AddStandIns(game, outcome); long took = watch.ElapsedMilliseconds;
  List<string> left = null, self = null; string[] changed = null; bool same = true;
  if (!outcome.CoreBroken) { byte[] g = Bytes(game), p = Bytes(plugin); if (output != null) { Directory.CreateDirectory(output); File.WriteAllBytes(Path.Combine(output, "AstralParty.Runtime.dll"), g); File.WriteAllBytes(Path.Combine(output, "XingShu.Runtime.dll"), p); }
   var resolver = new BundleResolver(references); ModuleDefinition nextGame = resolver.Read(g).MainModule, nextPlugin = resolver.Read(p).MainModule;
   left = RuntimeAdapterCompat.Unresolved(nextPlugin, nextGame); self = RuntimeAdapterCompat.Unresolved(nextGame, nextGame); var after = Bodies(nextPlugin);
   changed = after.Where(b => !before.ContainsKey(b.Key) || before[b.Key] != b.Value).Select(b => b.Key).OrderBy(n => n, StringComparer.Ordinal).ToArray(); }
  return new { core = outcome.CoreBroken, detail = outcome.Detail, paused = outcome.PausedModules, missing = outcome.Missing, neutralized = outcome.Neutralized, warnings = outcome.Warnings,
   @unsafe = outcome.Unsafe.OrderBy(n => n, StringComparer.Ordinal), unresolved = left, own = self, changed, took }; }
 // A new name does to the plugin what removing would, and leaves the game program whole.
 static void Drop(ModuleDefinition plugin, ModuleDefinition game, Random random, int many) {
  var names = plugin.GetMemberReferences().Where(m => m.DeclaringType.GetElementType().Scope.Name == game.Assembly.Name.Name).Select(m => m.DeclaringType.GetElementType().FullName + "::" + m.Name).ToArray();
  for (int i = 0; i < many; i++) { var name = names[random.Next(names.Length)].Split(new[] { "::" }, StringSplitOptions.None); var type = game.GetTypes().FirstOrDefault(t => t.FullName == name[0]); if (type == null || name[1] == ".ctor" || name[1] == "Invoke") continue;
   foreach (var m in type.Methods.Where(m => m.Name == name[1])) m.Name += "_Old"; foreach (var f in type.Fields.Where(f => f.Name == name[1])) f.Name += "_Old"; } } }'''

HOST = '''using System; using System.Collections.Generic; using System.IO; using System.Linq; using System.Reflection; using System.Runtime.CompilerServices; using System.Text;
static class Host { static readonly Dictionary<string, Assembly> Loaded = new Dictionary<string, Assembly>(); static string[] Folders;
 static Assembly Find(string name) { Assembly found; if (Loaded.TryGetValue(name, out found)) return found; var file = Folders.Select(f => Path.Combine(f, name + ".dll")).FirstOrDefault(File.Exists); return Loaded[name] = file == null || name == "mscorlib" || name == "System" || name == "System.Core" ? null : Assembly.Load(File.ReadAllBytes(file)); }
 static MemberInfo[] Members(Type type) { try { return type.GetMembers(BindingFlags.DeclaredOnly | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static | BindingFlags.Instance); } catch (Exception ex) { Console.WriteLine("members of " + type.FullName + " " + ex.GetType().Name); return new MemberInfo[0]; } }
 static object Call(string method) { var parts = method.Split('('); int dot = parts[0].LastIndexOf('.'); var type = Loaded.Values.Where(a => a != null).Select(a => a.GetType(parts[0].Substring(0, dot))).First(t => t != null);
  var given = parts.Length < 2 ? null : parts[1].TrimEnd(')'); var target = type.GetMethod(parts[0].Substring(dot + 1), BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic); if (target == null) return type.GetField(parts[0].Substring(dot + 1)).GetValue(null);
  int number; try { return target.Invoke(null, string.IsNullOrEmpty(given) ? null : new object[] { int.TryParse(given, out number) ? number : (object)given }); } catch (TargetInvocationException ex) { return "failed " + ex.InnerException.GetType().Name; } }
 static void Main(string[] a) { Console.OutputEncoding = new UTF8Encoding(false); Folders = a[1].Split('|'); AppDomain.CurrentDomain.AssemblyResolve += (s, e) => Find(new AssemblyName(e.Name).Name); var programs = new[] { Find("AstralParty.Runtime"), Find("XingShu.Runtime") };
  if (a[0] == "run") { foreach (var call in a.Skip(2)) { var result = Call(call); if (result != null && result.GetType().Name == "UniTask") result = result.GetType().GetProperty("IsCompleted").GetValue(result, null); Console.WriteLine(result ?? ""); } return; }
  foreach (var program in programs) { Type[] types; bool all = a[0] == "types" || program == programs[1]; try { types = program.GetTypes(); } catch (ReflectionTypeLoadException ex) { types = ex.Types.Where(t => t != null).ToArray(); foreach (var problem in ex.LoaderExceptions) Console.WriteLine("type " + problem.Message); }
   if (all) foreach (var m in types.SelectMany(Members).OfType<MethodBase>().Where(m => !m.IsAbstract && !m.ContainsGenericParameters && (m.GetMethodImplementationFlags() & MethodImplAttributes.Runtime) == 0))
    try { RuntimeHelpers.PrepareMethod(m.MethodHandle); } catch (Exception ex) { if (!ex.Message.Contains("ECall")) Console.WriteLine("method " + m.DeclaringType + "::" + m.Name + " " + ex.GetType().Name + " " + ex.Message); } } } }'''


def run(*command, **options):
    done = subprocess.run([str(c) for c in command], capture_output=True, **options)
    if done.returncode:
        raise AssertionError((done.stdout + done.stderr).decode('utf8', 'replace'))
    return done.stdout.decode('utf8')


def build(folder, output, sources, references=(), defines='', target='library'):
    """References are looked up in the folder; sources are C# texts or existing files."""
    files = []
    (folder / output).parent.mkdir(parents=True, exist_ok=True)
    for index, source in enumerate(sources):
        if not isinstance(source, Path):
            path = (folder / output).with_name(f'{Path(output).stem}{index}.cs')
            path.write_text(source, encoding='utf8', newline='\n')
            source = path
        files.append(source)
    run(CSC, '/nologo', '/codepage:65001', '/utf8output', '/optimize+', '/nowarn:0067,0169,0414,0649,1701,1702', '/target:' + target, '/define:' + (defines or 'NONE'),
        f'/out:{output}', *(f'/reference:{r}' for r in references), *files, cwd=folder)
    return folder / output


def build_tools(folder):
    cecil = [CECIL / 'Mono.Cecil.dll', CECIL / 'Mono.Cecil.Rocks.dll']
    for library in cecil:
        shutil.copy2(library, folder)
    sources = [HARNESS.replace('static class Harness', '#line 1 "harness"\nstatic class Harness'), *sorted(TOOLS.glob('RuntimeAdapter*.cs'))]
    path = folder / 'Harness.cs'
    path.write_text(sources[0], encoding='utf8', newline='\n')
    run(CSC, '/nologo', '/codepage:65001', '/utf8output', '/optimize+', '/nowarn:0649,1701,1702', '/target:exe', '/main:Harness', '/out:Harness.exe', '/reference:System.Web.Extensions.dll',
        '/reference:netstandard.dll', *(f'/reference:{c}' for c in cecil), path, *sources[1:], cwd=folder)
    build(folder, 'Host.exe', [HOST], target='exe')
    return folder / 'Harness.exe', folder / 'Host.exe'


def metadata(types, version=31):
    """A global-metadata.dat with these types and no more: {name: [(method, number of parameters)]}."""
    size = 36 if version == 31 else 32
    strings, methods, rows = bytearray(b'\0'), b'', b''

    def text(value):
        strings.extend(value.encode() + b'\0')
        return len(strings) - len(value.encode()) - 1
    count = 0
    for name, members in types.items():
        space, _, short = name.rpartition('.')
        row = bytearray(88)
        struct.pack_into('<ii', row, 0, text(short), text(space))
        struct.pack_into('<i', row, 36, count)
        struct.pack_into('<H', row, 64, len(members))
        rows += row
        for member, parameters in members:
            line = bytearray(size)
            struct.pack_into('<i', line, 0, text(member))
            struct.pack_into('<H', line, size - 2, parameters)
            methods += line
            count += 1
    head, body = bytearray(8 + 31 * 8), b''
    struct.pack_into('<Ii', head, 0, 0xFAB11BAF, version)
    for section, data in ((2, bytes(strings)), (5, methods), (11, b''), (15, b''), (19, rows)):
        struct.pack_into('<ii', head, 8 + section * 8, len(head) + len(body), len(data))
        body += data
    return bytes(head) + body


def users(outcome):
    return {name.split(' ', 1)[1].split('(')[0].rpartition('.')[2] for name in outcome['unsafe']}


class SmallPrograms(unittest.TestCase):
    maxDiff = None

    @classmethod
    def setUpClass(cls):
        cls.temp = tempfile.TemporaryDirectory(prefix='xingshu-compat-tests-')
        cls.root = Path(cls.temp.name)
        (cls.root / 'tools').mkdir()
        cls.harness, cls.host = build_tools(cls.root / 'tools')
        cls.parts = cls.root / 'parts'
        cls.parts.mkdir()
        build(cls.parts, 'UniTask.dll', [TASK_SOURCE])
        cls.engine = cls.build_engine('engine')
        build(cls.parts, 'UnityEngine.UI.dll', [WIDGETS_SOURCE])
        old = cls.build_game('old')
        plugin = build(cls.parts, f'plugin/{PLUGIN}.dll', [PLUGIN_SOURCE], [old, 'UniTask.dll', cls.engine / 'UnityEngine.CoreModule.dll', 'UnityEngine.UI.dll'])
        run(cls.harness, 'async', plugin, cls.engine)
        cls.plugin = plugin
        cls.base = cls.build_game('base', 'PUBLISHED', [plugin])

    @classmethod
    def tearDownClass(cls):
        cls.temp.cleanup()

    @classmethod
    def build_engine(cls, folder, defines=''):
        build(cls.parts, f'{folder}/UnityEngine.CoreModule.dll', [ENGINE_SOURCE], defines=defines)
        shutil.copy2(cls.parts / 'UniTask.dll', cls.parts / folder)
        for name in ('mscorlib', 'System', 'System.Core'):
            shutil.copy2(FRAMEWORK / f'{name}.dll', cls.parts / folder)
        return cls.parts / folder

    @classmethod
    def build_game(cls, folder, defines='', references=()):
        game = build(cls.parts, f'{folder}/{GAME}.dll', [GAME_SOURCE], ['UniTask.dll', cls.parts / 'engine/UnityEngine.CoreModule.dll', *references], defines)
        shutil.copy2(cls.parts / 'UniTask.dll', cls.parts / folder)
        shutil.copy2(cls.parts / 'engine/UnityEngine.CoreModule.dll', cls.parts / folder)
        return game

    def adapt(self, defines='', engine=None, data=None):
        """Adapt the plugin to a game program that is built without something, and check what always has to hold."""
        name = f'{self._testMethodName}-{defines.replace(";", "-") or "same"}-{(engine or self.engine).name}'
        game = self.build_game(name, defines)
        self.out = self.root / 'out' / name
        shutil.rmtree(self.out, ignore_errors=True)
        outcome = json.loads(run(self.harness, 'adapt', self.plugin, game, self.base, engine or self.engine, self.out, data or '-'))
        self.assertEqual(self.out.exists(), not outcome['core'], outcome['detail'])
        if outcome['core']:
            self.assertTrue(outcome['detail'])
            return outcome
        self.assertEqual((outcome['unresolved'], outcome['own']), ([], []))
        self.folders = f'{self.out}|{engine or self.engine}|{self.parts}'
        self.assertEqual(run(self.host, 'types', self.folders), '')
        return outcome

    def play(self, *calls):
        """Run methods of the adapted programs in one go and return what each answered."""
        return run(self.host, 'run', self.folders, *(c if c.startswith(('Log', 'Core', 'Xing')) else 'XingShuRuntime.Parts.' + c for c in calls)).splitlines()

    def assertPauses(self, outcome, *modules):
        self.assertFalse(outcome['core'], outcome['detail'])
        self.assertEqual(outcome['paused'], list(modules), outcome['warnings'])

    def assertWarns(self, outcome, *words):
        self.assertTrue(any(all(w in line for w in words) for line in outcome['warnings']), (words, outcome['warnings']))

    def test_nothing_missing_changes_nothing(self):
        outcome = self.adapt()
        self.assertPauses(outcome)
        for key in ('missing', 'neutralized', 'warnings', 'unsafe', 'changed'):
            self.assertEqual(outcome[key], [], key)
        self.assertEqual(self.play('GoldPanel.Show', 'GoldChart.Show', 'LevelPanel.Show', 'Guard.Busy', 'KitUser.Make', 'KitUser.Hold', 'KitUser.Build', 'KitUser.Use'),
                         ['me50', 'chart50', '4goldobjectobject', 'free', '0,4,8,5', 'unit', 'True', 'Large0s0True'])

    def test_moved_and_narrowed_members_are_followed(self):
        outcome = self.adapt('MOVED;NARROW')
        self.assertPauses(outcome)
        self.assertEqual((outcome['missing'], outcome['neutralized'], outcome['unsafe']), ([], [], []))
        self.assertEqual([c for c in outcome['changed']], ['System.String XingShuRuntime.Parts.LevelPanel::Show()'])
        self.assertWarns(outcome, 'followed GameLogic.Player::Level', 'GameLogic.Unit::Level')
        self.assertWarns(outcome, 'followed GameLogic.Player::Head', 'FairyGUI.GButton')
        self.assertEqual(self.play('LevelPanel.Show'), ['4goldobjectobject'])

    def test_a_wider_type_is_not_followed_where_its_own_members_are_used(self):
        outcome = self.adapt('WIDER')
        self.assertPauses(outcome, 'level-panel')
        self.assertEqual(outcome['missing'], ['GameLogic.Player::Badge : FairyGUI.GButton'])
        self.assertEqual(self.play('LevelPanel.Badge', 'LevelPanel.Show'), ['failed NullReferenceException', '4goldobjectobject'])

    def test_a_missing_member_pauses_only_the_modules_that_use_it(self):
        outcome = self.adapt('NO_GOLD')
        self.assertPauses(outcome, 'gold-panel', 'gold-chart')
        self.assertEqual(outcome['missing'], ['GameLogic.Player::Gold : System.Int32'])
        # Reading keeps its code. Only the table of the modules is written anew.
        self.assertEqual((outcome['neutralized'], outcome['changed']), ([], ['System.Void XingShuRuntime.Core.LauncherModuleCatalog::.cctor()']))
        self.assertEqual(users(outcome), {'GoldPanel::Show', 'GoldChart::Show', 'Purse::Read'})
        everything = self.play('XingShuRuntime.Core.LauncherModules.get_Everything')[0].split()
        installed = self.play('XingShuRuntime.Core.LauncherModules.Install(' + ' '.join(everything) + ')')[0].split()
        self.assertEqual(set(everything) - set(installed), {'gold-panel', 'gold-chart'})
        self.assertEqual(self.play('GoldPanel.Show'), ['me0'])

    def test_a_caught_failure_still_counts_against_its_module(self):
        outcome = self.adapt('NO_LIST')
        self.assertPauses(outcome, 'cards')
        self.assertEqual(outcome['neutralized'], [])
        # No module needs the shared part, but the game would get its exception.
        self.assertWarns(outcome, 'GameLibraryReplies works without')
        self.assertEqual(users(outcome), {'CardList::Count', 'CardList::Safe', 'GameLibraryReplies::ObserveCareer'})
        self.assertEqual(self.play('CardList.Safe', 'Cards.Show'), ['no cards', 'own'])

    def test_methods_that_change_something_are_emptied(self):
        outcome = self.adapt('NO_SETTER')
        self.assertPauses(outcome, 'hooked', 'titles')
        # The game asks Scale for a number, so it keeps answering. Only the call that is gone does nothing.
        self.assertEqual(outcome['neutralized'], ['System.Void XingShuRuntime.Parts.Titles::Rename()'])
        self.assertEqual(users(outcome), {'Hooked::Scale', 'Hooked::Outer', 'Titles::Rename'})
        self.assertEqual(self.play('Hooked.Scale(4)', 'Titles.Rename', 'Log.Text'), ['8', '', ''])

    def test_requests_that_depend_on_something_missing_are_not_sent(self):
        outcome = self.adapt('NO_TARGET')
        self.assertPauses(outcome, 'sender', 'stepper')
        # Aim stops by itself: without a target it returns before it sends.
        self.assertEqual(outcome['neutralized'], ['Cysharp.Threading.Tasks.UniTask XingShuRuntime.Parts.Stepper::Run(System.Int32)', 'System.Void XingShuRuntime.Parts.Sender::Greet()'])
        self.assertEqual(self.play('Sender.Greet', 'Sender.Aim', 'Sender.Always', 'Log.Text'), ['', '', '', 'sent3;'])

    def test_whoever_waits_for_an_emptied_method_goes_on(self):
        self.assertPauses(self.adapt())
        self.assertEqual(self.play('Stepper.Run(8)', 'Log.Text'), ['True', 'sent8;'])
        outcome = self.adapt('NO_TARGET')
        self.assertFalse([c for c in outcome['changed'] if 'MoveNext' in c])
        self.assertEqual(self.play('Stepper.Run(8)', 'Log.Text'), ['True', ''])

    def test_the_game_still_gets_its_own_messages(self):
        for defines, text in (('', 'notes2;round6;'), ('NO_PLAYER', 'notes2;round6;'), ('NO_NOTES', 'notes0;round6;'), ('NO_PLAYER;NO_NOTES', 'notes0;round6;'), ('WIDE', 'round6;')):
            with self.subTest(defines=defines):
                outcome = self.adapt(defines)
                self.assertEqual(outcome['neutralized'], [])
                self.assertEqual('watcher' in outcome['paused'], defines != '')
                self.assertEqual(self.play('Watcher.Attach', 'Core.Net.Net.Receive(6)', 'Log.Text'), ['', 'True', text])

    def test_a_shared_observer_loses_only_one_kind_of_message(self):
        outcome = self.adapt('NO_PLANT')
        self.assertPauses(outcome, 'shop-tracker')
        self.assertEqual(outcome['neutralized'], [])
        self.assertEqual(self.play('ChipTracker.Install', 'Core.Net.Net.Receive(6)', 'Log.Text'), ['', 'True', 'seen;round6;'])

    def test_missing_types_come_back_in_the_same_shape(self):
        outcome = self.adapt('NO_KIT')
        self.assertPauses(outcome, 'kit')
        # Making something new for the game stops, except in constructors, which other code relies on.
        self.assertEqual(outcome['neutralized'], ['System.Boolean XingShuRuntime.Parts.KitUser::Build()'])
        # Values, enums, callbacks and the base type work as before. The game has nothing to give out any more.
        self.assertEqual(self.play('KitUser.Make', 'KitUser.Hold', 'KitUser.Build', 'KitUser.Use', 'KitUser.IsTool(text)'), ['0,4,8,5', 'unit', 'False', 'no kit', 'False'])

    def test_a_window_that_is_gone_is_never_open(self):
        outcome = self.adapt('NO_WINDOW')
        self.assertPauses(outcome)
        self.assertWarns(outcome, 'UI.ShopWindow is gone', 'never opens', 'guard')
        self.assertEqual((outcome['neutralized'], outcome['unsafe'], outcome['changed']), ([], [], []))
        self.assertEqual(self.play('Guard.Busy'), ['free'])

    def test_names_asked_for_by_reflection(self):
        outcome = self.adapt('NO_SECRET')
        self.assertPauses(outcome)
        self.assertWarns(outcome, 'Player::secret', 'allows for', 'looker')
        self.assertEqual(self.play('Looker.Read'), ['none'])
        outcome = self.adapt('NO_HIDDEN')
        self.assertPauses(outcome, 'peeker')
        self.assertIn('Peeker::Read', users(outcome))

    def test_entries_of_enums(self):
        outcome = self.adapt('NO_OLD')
        self.assertPauses(outcome)
        self.assertWarns(outcome, 'CardKind.Old is gone', 'nothing else has its number')
        self.assertPauses(self.adapt('RENUMBER'), 'kinds')

    def test_new_duties_of_a_base_type(self):
        outcome = self.adapt('NEW_DRAW')
        self.assertPauses(outcome)
        self.assertWarns(outcome, 'XingShuRuntime.Parts.Stroke', 'Outline')
        self.assertEqual(self.play('Painter.Draw'), ['1'])
        self.assertIn('sealed', self.adapt('SEALED')['detail'])

    def test_what_no_stand_in_can_replace_is_refused(self):
        for defines, words in (('NO_RIGHT', 'Tools.Pair::Right'), ('NO_BOX', 'Tools.Box`1::Get'), ('NO_ICON', 'FairyGUI.IIcon'), ('NO_ROOT', 'XingShuUICenter needs FairyGUI.GRoot::Inst')):
            with self.subTest(defines=defines):
                outcome = self.adapt(defines)
                self.assertTrue(outcome['core'])
                self.assertIn(words, outcome['detail'])

    def test_more_than_half_of_the_modules_is_too_much(self):
        outcome = self.adapt('NO_ACCOUNT')
        self.assertTrue(outcome['core'])
        self.assertIn('16 of 20 modules', outcome['detail'])

    def test_the_engine_cannot_be_added_to(self):
        engine = self.build_engine('engine-no-dpi', 'NO_DPI')
        outcome = self.adapt(engine=engine)
        self.assertPauses(outcome, 'engine')
        self.assertEqual(outcome['missing'], ['UnityEngine.Screen::GetDpi() : System.Int32 static'])
        # A check without its number must not let everything through.
        self.assertEqual(self.play('Engine.Size', 'Engine.Checked'), ['w800d0', 'failed NullReferenceException'])
        outcome = self.adapt(engine=self.build_engine('engine-no-color', 'NO_COLOR'))
        self.assertIn('the engine lost UnityEngine.Color', outcome['detail'])

    def test_engine_programs_without_a_file(self):
        core = {'System.String': [('Concat', 2)], 'UnityEngine.Object': [('Destroy', 1)]}
        path = self.parts / 'global-metadata.dat'
        for version in (29, 31):
            path.write_bytes(metadata({**core, 'UnityEngine.UI.Text': [('Fade', 1), ('set_text', 1)]}, version))
            outcome = self.adapt(data=path)
            self.assertPauses(outcome)
            self.assertEqual((outcome['missing'], outcome['warnings']), ([], []))
        # The same name with another number of parameters is another method.
        path.write_bytes(metadata({**core, 'UnityEngine.UI.Text': [('Fade', 2)]}))
        outcome = self.adapt(data=path)
        self.assertPauses(outcome, 'widgets')
        self.assertEqual(outcome['missing'], ['UnityEngine.UI.Text::Fade(System.Single) : System.Void'])
        path.write_bytes(metadata(core))
        self.assertTrue(self.adapt(data=path)['core'])
        for content in (metadata(core, 99), b'', b'\0' * 5000, metadata(core)[:400]):
            path.write_bytes(content)
            outcome = self.adapt(data=path)
            self.assertPauses(outcome)
            self.assertWarns(outcome, 'engine names not checked')
            self.assertEqual(outcome['changed'], [])

    def test_modules_can_be_paused_from_outside(self):
        out = self.root / 'out/paused'
        out.mkdir(parents=True)
        run(self.harness, 'pause', self.plugin, self.engine, out / f'{PLUGIN}.dll', 'sender', 'sender kinds')
        shutil.copy2(self.parts / f'old/{GAME}.dll', out)
        self.folders = f'{out}|{self.engine}|{self.parts}'
        self.assertEqual(self.play('XingShuRuntime.Core.LauncherModules.Install(sender kinds stepper sender.paused.paused)'), ['stepper'])
        # Nobody may think that a module is paused when it is not.
        self.assertIn('no module to pause named unknown', run(self.harness, 'pause', self.plugin, self.engine, out / f'{PLUGIN}.dll', 'sender unknown'))

    def test_a_member_of_a_base_type_is_not_found_under_the_other_name(self):
        game = self.build_game('strict', 'MOVED;NO_GOLD')
        left = json.loads(run(self.harness, 'unresolved', self.plugin, game, self.engine))
        self.assertEqual(left, ['GameLogic.Player::Gold : System.Int32', 'GameLogic.Player::Level : System.Int32', 'GameLogic.Player::Rank() : System.String'])


@unittest.skipUnless(MATERIAL, 'XINGSHU_ADAPT_MATERIAL is not set')
class RealPackages(unittest.TestCase):
    @classmethod
    def setUpClass(cls):
        cls.temp = tempfile.TemporaryDirectory(prefix='xingshu-compat-real-')
        cls.root = Path(cls.temp.name)
        cls.published, cls.games = Path(MATERIAL) / 'published', Path(MATERIAL) / 'games'
        (cls.root / 'tools').mkdir()
        cls.harness, cls.host = build_tools(cls.root / 'tools')
        cls.usual = set(cls.problems(cls.published))

    @classmethod
    def tearDownClass(cls):
        cls.temp.cleanup()

    @classmethod
    def problems(cls, folder):
        # Most of the engine is not at hand, which stops some types and methods of the published programs as well.
        return run(cls.host, 'plugin', f'{folder}|{cls.published}').splitlines()

    def adapt(self, version):
        out = self.root / version
        outcome = json.loads(run(self.harness, 'adapt', self.published / f'{PLUGIN}.dll', self.games / f'{version}/{GAME}.dll', self.published / f'{GAME}.dll',
                                 self.games / version, out, METADATA or '-'))
        self.assertFalse(outcome['core'], outcome['detail'])
        self.assertEqual((outcome['unresolved'], outcome['own']), ([], []))
        self.assertLess(outcome['took'], 8000)
        return outcome, [p for p in self.problems(out) if p not in self.usual]

    def test_the_plugin_loads_with_every_game_version(self):
        for folder in sorted(self.games.iterdir()):
            with self.subTest(version=folder.name):
                outcome, problems = self.adapt(folder.name)
                # Another module may need another part of the engine that is not at hand.
                self.assertEqual([p for p in problems if p.startswith('type') or 'FileNotFoundException' not in p], [])
                if not outcome['missing']:
                    self.assertEqual((outcome['paused'], outcome['neutralized'], outcome['unsafe']), ([], [], []))

    def test_the_version_it_was_made_for_needs_nothing(self):
        outcome, problems = self.adapt('232')
        self.assertEqual((outcome['missing'], outcome['warnings'], outcome['changed'], problems), ([], [], [], []))

    def test_any_few_missing_members_can_be_handled(self):
        published = self.published / f'{PLUGIN}.dll', self.games / f'232/{GAME}.dll', self.published / f'{GAME}.dll', self.games / '232'
        for many, seeds in ((1, 3), (12, 2)):
            for outcome in json.loads(run(self.harness, 'drop', *published, '-', many, seeds)):
                if not outcome['core']:
                    self.assertEqual((outcome['unresolved'], outcome['own']), ([], []))


if __name__ == '__main__':
    unittest.main()
