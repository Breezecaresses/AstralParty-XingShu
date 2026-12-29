"""Check that the enum numbers compiled into the plugin follow the game.

The small programs are built twice, against an old and a new version of the same enums. The old build is corrected and
has to do exactly what the new build does. The rest needs real programs, which stay outside the repository:

XINGSHU_ADAPT_MATERIAL  published/{AstralParty.Runtime,XingShu.Runtime}.dll from a published XingShu package and
                        games/<resource version>/AstralParty.Runtime.dll from official packages, as for test_runtime_adapter.py.
XINGSHU_ENUM_LIST       every place in the plugin's source that names an entry of a game enum, for that same plugin. One
                        line per entry: kind, enum, entry, number, count, places (Type::Method@File.cs:line, by spaces).

There is no hand-made list of places inside the adapter: all of the 541 places of r9.02 and those of r9.04 are found from
the instructions alone. To check a later plugin, compile its source with Roslyn twice, against the game program it was made
for and against the one test_every_listed_place_follows_a_shift writes (shift() below), then correct the first build and
compare the instructions with the second. The list comes from the same source: walk all identifiers with the semantic model
and keep the constant fields whose containing type is an enum of AstralParty.Runtime. A place that is missed there would have
to be added to RuntimeAdapterEnums.cs by method, enum, entry and old number.
"""
import collections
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
ENUM_LIST = os.environ.get('XINGSHU_ENUM_LIST')
GAME, PLUGIN = 'AstralParty.Runtime', 'XingShu.Runtime'

# NEW puts entries in between, reorders Mode and takes entries away. The names used by the plugin's Cases all stay.
GAME_SOURCE = '''using System; using System.Collections.Generic;
#if NEW
public enum Kind { New0, None, Attack, NewA, Defend, Reply, Magic = 300, Trap, NewB, Luck, Curse, NewC }
public enum Near { None, NewA, One, Two, Three, Four }
public enum Mode { Solo = 3, Team = 0, None = 1, Duel = 2, Raid = 9, Boss = 4, Event = 40, Free = 41 }
public enum Small : byte { None, New, Low, Mid, High = 250 }
public enum Big : long { None, New, One, Two }
[Flags] public enum Bits { None, New = 1, A = 2, B = 4, C = 8, D = 16 }
public enum Width : byte { A = 1, B = 2 }
public enum Alias { A = 1, B = 2 }
public enum Zero { B, A }
#else
public enum Kind { None, Attack, Defend, Reply, Magic, Trap, Luck, Curse, Gone = 50 }
public enum Near { None, One, Two, Three, Four }
public enum Mode { None, Solo, Team, Duel, Raid, Boss, Event, Free }
public enum Small : byte { None, Low, Mid, High }
public enum Big : long { None, One, Two }
[Flags] public enum Bits { None, A = 1, B = 2, C = 4, D = 8 }
public enum Width { A = 1, B = 2 }
public enum Alias { A = 1, B = 1 }
public enum Zero { A, B }
#endif
public enum Still { None, One, Two, Three }
namespace UI { public enum UIStringType {
#if NEW
 New,
#endif
 None, Card, Skill
#if !NEW
 , Old
#endif
 } }
public class Card { public Kind kind; public Near near; public Mode mode; public Small small; public Big big; public Bits bits; public Zero zero; public int count; public Card next;
 public Kind Type { get { return kind; } } public int Count { get { return count; } } public Kind? Maybe { get { return next == null ? (Kind?)null : next.kind; } } }
public static class Game { public static string Text(UI.UIStringType table, int id) { return table + "#" + id; } public static string Show(Kind a, int n = 1, Kind b = Kind.Defend) { return a + "," + n + "," + b; }
 public static T Pick<T>(bool first, T a, T b) { return first ? a : b; } }
'''

# Every case gets a card for each entry and must answer the same as when it is compiled for the new game.
PLUGIN_SOURCE = '''using System; using System.Collections; using System.Collections.Generic; using System.Linq;
internal sealed class Note { internal Kind Kind = Kind.Reply; internal int Raw, Count; internal Kind[] All = { Kind.Attack, Kind.Magic }; internal Note() { } internal Note(int raw) { Raw = raw; } internal int Number { get; set; } }
public static class Cases {
 static readonly Dictionary<Kind, string> Names = new Dictionary<Kind, string> { { Kind.Attack, "attack" }, { Kind.Defend, "defend" }, { Kind.Curse, "curse" } };
 static readonly Kind[] Fight = { Kind.Attack, Kind.Defend, Kind.Reply, Kind.Trap };
 static readonly int[] SameBytes = { 1, 2, 3, 5 };
 static readonly Small[] Smalls = { Small.High, Small.Low, Small.Mid, Small.None, Small.Low };
 static readonly Kind First = Kind.Trap;
 static bool Is(Kind a, Kind b) { return a == b; }
 static Kind Next(Card c) { if (c.kind == Kind.Attack) return Kind.Defend; return c.count > 1 ? Kind.Luck : Kind.None; }
 static IEnumerable<Kind> Walk(Card c) { yield return Kind.Magic; if (c.kind == Kind.Trap) yield return Kind.Curse; }
 static void Fill(ref Kind k) { k = Kind.Reply; }
 public static object Parameter(Card c) { return Is(c.kind, Kind.Defend) + Game.Show(Kind.Magic) + Game.Show(c.kind, 2, Kind.Attack) + Game.Text(UI.UIStringType.Card, 1) + Game.Text(UI.UIStringType.Skill, 2); }
 public static object Generics(Card c) { string name; var list = new List<Kind> { Kind.Attack, Kind.Curse }; return Names.TryGetValue(c.kind, out name) + name + Names[Kind.Defend] + list.Contains(c.kind) + list.IndexOf(Kind.Curse)
  + new KeyValuePair<int, Kind>(1, Kind.Trap) + Game.Pick(c.count == 1, Kind.Magic, c.kind) + new Func<Kind, bool>(k => k == Kind.Luck)(Kind.Luck) + EqualityComparer<Kind>.Default.Equals(c.kind, Kind.Trap); }
 public static object Boxes(Card c) { return c.kind.Equals(Kind.Reply) + string.Format("{0}{1}", Kind.Magic, 1) + object.Equals(c.kind, Kind.Trap) + ((Enum)Kind.Luck) + Kind.Defend.ToString(); }
 public static object Fields(Card c) { var note = new Note(); string before = note.Kind + ""; note.Kind = Kind.Trap; note.Count = 5; First.ToString(); c.next = new Card { kind = Kind.Curse, count = 7 }; return before + note.Kind + note.Count + note.All[1] + First + c.next.kind + c.next.count; }
 public static object Arrays(Card c) { var few = new[] { Kind.Reply, c.kind }; few[1] = Kind.Magic; return string.Join(",", Fight) + string.Join(",", SameBytes) + string.Join(",", Smalls) + few[0] + few[1] + (few[0] == Kind.Reply) + Array.IndexOf(Fight, c.kind); }
 public static object Returns(Card c) { return Next(c) + "" + Next(new Card { count = 2 }); }
 public static object Compares(Card c) { return (c.kind == Kind.Attack) + "" + (Kind.Defend == c.Type) + (c.kind != Kind.Trap) + (c.kind == Kind.None) + (c.kind != Kind.None) + (c.zero == Zero.A) + (c.zero != Zero.B); }
 public static object Branches(Card c) { string s = ""; if (c.kind == Kind.None) s += "a"; if (c.kind != Kind.None) s += "b"; if (c.kind == Kind.Luck || c.kind == Kind.Curse) s += "c"; if (c.kind != Kind.Defend && c.count == 1) s += "d"; while (c.kind == Kind.Trap && s.Length < 9) s += "e"; return s; }
 public static object Orders(Card c) { return (c.kind >= Kind.Reply) + "" + (c.kind < Kind.Magic) + (c.kind > Kind.None) + (Kind.Luck <= c.kind) + (c.mode == Mode.Team); }
 public static object Missing(Card c) { return (c.Maybe == Kind.Attack) + "" + (c.Maybe == Kind.None) + (c.Maybe ?? Kind.Trap) + c.Maybe.HasValue; }
 public static object Choices(Card c) { var k = c.count == 1 ? c.kind : Kind.Reply; return k + "" + (k == Kind.Reply) + (c == null ? Kind.Attack : c.next == null ? Kind.Curse : c.next.kind); }
 public static object Dense(Card c) { switch (c.kind) { case Kind.Attack: return "a"; case Kind.Defend: return "d"; case Kind.Reply: return "r"; case Kind.Magic: return "m"; case Kind.Trap: case Kind.Luck: return "t"; default: return "?"; } }
 public static object Whole(Card c) { switch (c.kind) { case Kind.None: return "n"; case Kind.Attack: return "a"; case Kind.Defend: return "d"; case Kind.Reply: return "r"; case Kind.Magic: return "m"; } return "?"; }
 public static object Moved(Card c) { switch (c.near) { case Near.One: return "1"; case Near.Two: return "2"; case Near.Three: return "3"; case Near.Four: return "4"; default: return "?"; } }
 public static object Shuffled(Card c) { switch (c.mode) { case Mode.Solo: return "s"; case Mode.Team: return "t"; case Mode.Duel: return "d"; case Mode.Raid: return "r"; case Mode.Boss: return "b"; default: return "?"; } }
 public static object Loops(Card c) { int found = 0; foreach (var k in Walk(c)) found += k == Kind.Magic ? 1 : k == Kind.Curse ? 10 : 100; return found + string.Join(",", Walk(c)); }
 public static object Lambdas(Card c) { var wanted = Kind.Magic; Func<Kind, bool> test = k => k == wanted || k == Kind.Defend; wanted = Kind.Curse; return test(c.kind) + "" + new[] { Kind.Trap, Kind.Curse }.Count(test); }
 public static object Addresses(Card c) { Kind k = Kind.Trap; Fill(ref k); var two = new[] { Kind.None, Kind.None }; Fill(ref two[1]); two[0] = Kind.Luck; return k + "" + two[0] + two[1]; }
 public static object Protects(Card c) { int k = 0; try { k = (int)c.kind; if (k == (int)Kind.Curse) throw new Exception(); k = (int)Kind.Attack; } catch (Exception) { return k == (int)Kind.Curse; } finally { c.count = k == (int)Kind.Attack ? 3 : 4; } return (Kind)k; }
 public static object Bytes(Card c) { c.next = new Card { small = Small.High }; return (c.small == Small.Mid) + "" + c.next.small + (c.small >= Small.High) + (c.small == Small.None); }
 public static object Longs(Card c) { c.next = new Card { big = Big.Two }; return (c.big == Big.One) + "" + c.next.big + (c.big == Big.None); }
 public static object Combined(Card c) { c.bits |= Bits.B; var b = c.bits & (Bits.A | Bits.B); var without = c.bits & ~Bits.B; return b + "|" + ((c.bits & Bits.C) != 0) + ((c.bits & Bits.D) == Bits.D) + (b == Bits.None) + without + (Bits.A | Bits.C) + c.bits.HasFlag(Bits.B); }
 public static object AsNumber(Card c) { int k = (int)c.kind; return (Kind)(k == (int)Kind.Trap ? (int)Kind.Magic : k) + "" + (k == (int)Kind.None); }
 public static object Plain(Card c) { int two = c.Count + 1; return (two == 2) + "" + (c.count == 1) + (two > 1 ? 1 : 2) + Math.Max(3, c.count) + new[] { 1, 2, 3, 5 }[2] + (Still.Two + "") + (Still)c.count + (two == 0) + (c.kind == Kind.Attack && c.count == 1); }
 public static object Far(Card c) { string s = ""; for (int i = 0; i < 3; i++) { if (c.kind == Kind.Magic) { s += Game.Show(Kind.Magic) + Game.Show(Kind.Trap) + Game.Show(Kind.Magic, 4, Kind.Trap) + Game.Show(Kind.Curse, 5, Kind.Luck) + Game.Show(Kind.Magic) + Game.Show(Kind.Trap); if (i == 1) continue; s += Game.Show(Kind.Luck); } s += i; } return s; }
}
// The author typed the numbers, so a build for the new game would still have the old ones.
public static class Typed {
 static string Name(int kind) { switch (kind) { case 1: return "Attack"; case 2: return "Defend"; case 3: return "Reply"; case 4: return "Magic"; } return "?"; }
 static bool IsTrap(int kind) { return kind == 5; }
 static int Number(Card c) { return c == null ? 0 : (int)c.kind; }
 static bool Mixed(int number) { return number == 2; }
 static int Any(Card c) { return c.count > 0 ? (int)c.near : c.count; }
 public static string Of(Card c) { var note = new Note((int)c.kind) { Number = (int)c.kind }; return Name((int)c.kind) + "," + (IsTrap(Number(c)) ? "Trap" : "") + "," + (note.Raw == 7 ? "Curse" : "") + (note.Number == 6 ? "Luck" : ""); }
 public static string Unclear(Card c) { return Mixed((int)c.near) + "" + Mixed(c.count) + (Any(c) == 2); }
}
public static class Lost {
 public static bool Gone(Card c) { return c.kind == Kind.Gone; }
 public static bool Resized(Width w) { return w == Width.B; }
 public static bool Split(Alias a) { return a == Alias.B; }
 public static bool Absent(Card c) { return (c.next == null ? (Zero?)null : c.next.zero) == Zero.B; }
 public static string OldText() { return Game.Text(UI.UIStringType.Old, 1); }
 public static bool Fine(Card c) { return c.near == Near.None; }
}
#if SHAPES
public static class Shapes { }
#endif
'''

RUNNER = '''using System; using System.Linq; using System.Reflection;
static class Runner {
 static object Entry(Type type, string name) { return Enum.GetNames(type).Contains(name) ? Enum.Parse(type, name) : Enum.ToObject(type, 77); }
 static void Main(string[] a) {
  var plugin = Assembly.LoadFrom(a[0]);
  foreach (var type in a.Skip(1).Select(plugin.GetType)) foreach (var method in type.GetMethods(BindingFlags.Public | BindingFlags.Static).OrderBy(m => m.Name, StringComparer.Ordinal)) {
   Console.Write(type.Name + "." + method.Name + ":");
   if (method.GetParameters().Length == 0) { Console.WriteLine(" " + method.Invoke(null, null)); continue; }
   for (int i = 0; i < 9; i++) {
    var card = new Card { kind = (Kind)Entry(typeof(Kind), new[] { "None", "Attack", "Defend", "Reply", "Magic", "Trap", "Luck", "Curse", "Unknown" }[i]), near = (Near)Entry(typeof(Near), new[] { "None", "One", "Two", "Three", "Four" }[i % 5]),
     mode = (Mode)Entry(typeof(Mode), new[] { "None", "Solo", "Team", "Duel", "Raid", "Boss", "Event", "Free", "Unknown" }[i]), small = (Small)Entry(typeof(Small), new[] { "None", "Low", "Mid", "High" }[i % 4]),
     big = (Big)Entry(typeof(Big), new[] { "None", "One", "Two" }[i % 3]), zero = (Zero)Entry(typeof(Zero), new[] { "A", "B" }[i % 2]), count = i % 3 };
    foreach (string bit in new[] { "A", "B", "C", "D" }.Where((b, n) => (i >> n & 1) != 0)) card.bits |= (Bits)Entry(typeof(Bits), bit);
    if (i % 2 == 0) card.next = new Card { kind = card.kind };
    var parameter = method.GetParameters()[0].ParameterType;
    Console.Write(" " + method.Invoke(null, new[] { parameter == typeof(Card) ? card : parameter == typeof(Kind) ? card.kind : parameter == typeof(Near) ? card.near : parameter == typeof(Mode) ? (object)card.mode : card.Maybe })); }
   Console.WriteLine(); } } }'''

# shapes: what only newer compilers write, and what none does. shift: every enum of a list with one entry more in front.
TOOL = '''using System; using System.Collections.Generic; using System.Diagnostics; using System.IO; using System.Linq; using System.Text; using System.Web.Script.Serialization; using Mono.Cecil; using Mono.Cecil.Cil; using Mono.Cecil.Rocks;
internal static class RuntimeAdapter { internal static IEnumerable<TypeDefinition> AllTypes(IEnumerable<TypeDefinition> types) { foreach (var t in types) { yield return t; foreach (var n in AllTypes(t.NestedTypes)) yield return n; } } }
static class Tool {
 // Engine programs outside the bundle: only the number type of an enum is ever asked for.
 sealed class Resolver : DefaultAssemblyResolver { public override AssemblyDefinition Resolve(AssemblyNameReference name, ReaderParameters p) { try { return base.Resolve(name, p); } catch (AssemblyResolutionException) { return Stub(name); } }
  internal static ModuleDefinition Asking; AssemblyDefinition Stub(AssemblyNameReference name) { var made = AssemblyDefinition.CreateAssembly(new AssemblyNameDefinition(name.Name, name.Version), name.Name, ModuleKind.Dll);
   foreach (var t in Asking.GetTypeReferences().Where(t => t.Scope.Name == name.Name)) Add(made.MainModule, t); return made; }
  static TypeDefinition Add(ModuleDefinition module, TypeReference wanted) { var outer = wanted.IsNested ? Add(module, wanted.DeclaringType) : null; var known = outer == null ? module.Types : outer.NestedTypes;
   var type = known.FirstOrDefault(t => t.Name == wanted.Name && t.Namespace == wanted.Namespace); if (type != null) return type;
   type = new TypeDefinition(wanted.Namespace, wanted.Name, outer == null ? TypeAttributes.Public : TypeAttributes.NestedPublic, new TypeReference("System", "Enum", module, module.TypeSystem.CoreLibrary));
   type.Fields.Add(new FieldDefinition("value__", FieldAttributes.Public | FieldAttributes.SpecialName | FieldAttributes.RTSpecialName, module.TypeSystem.Int32)); known.Add(type); return type; } }
 static AssemblyDefinition Load(string path, params string[] more) { var resolver = new Resolver(); foreach (string d in more.Concat(new[] { path }).Select(p => Path.GetDirectoryName(Path.GetFullPath(p)))) resolver.AddSearchDirectory(d);
  return AssemblyDefinition.ReadAssembly(new MemoryStream(File.ReadAllBytes(path)), new ReaderParameters { AssemblyResolver = resolver }); }
 static void Save(AssemblyDefinition assembly, string path) { Resolver.Asking = assembly.MainModule; assembly.Write(path); }
 static void Main(string[] a) { if (a[0] == "apply") Apply(a); else if (a[0] == "shapes") Shapes(a); else if (a[0] == "shift") Shift(a); else Dump(a); }
 static void Apply(string[] a) {
  var game = Load(a[2]); var plugin = Load(a[1], a[2]); var old = Load(a[3]);
  var watch = Stopwatch.StartNew(); var result = RuntimeAdapterEnums.Apply(plugin, game, old); long time = watch.ElapsedMilliseconds;
  Save(plugin, a[4]); File.WriteAllText(a[5], new JavaScriptSerializer { MaxJsonLength = int.MaxValue }.Serialize(new { broken = result.Broken, rewritten = result.Rewritten, warnings = result.Warnings, milliseconds = time }), new UTF8Encoding(false)); }
 static void Shapes(string[] a) {
  var plugin = Load(a[1]); var module = plugin.MainModule; var type = module.GetType("Shapes"); var kind = module.GetTypeReferences().Single(t => t.FullName == "Kind"); var near = module.GetTypeReferences().Single(t => t.FullName == "Near"); var mode = module.GetTypeReferences().Single(t => t.FullName == "Mode");
  var types = module.TypeSystem; var card = module.GetTypeReferences().Single(t => t.FullName == "Card");
  Action<string, TypeReference, TypeReference, Action<ILProcessor>> add = (name, result, parameter, write) => { var m = new MethodDefinition(name, (name == "Shared" || name.StartsWith("Odd") ? MethodAttributes.Assembly : MethodAttributes.Public) | MethodAttributes.Static, result); m.Parameters.Add(new ParameterDefinition(parameter)); type.Methods.Add(m); write(m.Body.GetILProcessor()); };
  Action<ILProcessor, OpCode, int, int> range = (il, branch, from, count) => { var yes = il.Create(OpCodes.Ldc_I4_1); il.Emit(OpCodes.Ldarg_0); il.Emit(OpCodes.Ldc_I4, from); il.Emit(OpCodes.Sub); il.Emit(OpCodes.Ldc_I4, count); il.Emit(branch, yes); il.Emit(OpCodes.Ldc_I4_0); il.Emit(OpCodes.Ret); il.Append(yes); il.Emit(OpCodes.Ret); };
  add("IsNot", types.Boolean, kind, il => { il.Emit(OpCodes.Ldarg_0); il.Emit(OpCodes.Ldc_I4_0); il.Emit(OpCodes.Cgt_Un); il.Emit(OpCodes.Ret); });
  add("Together", types.Boolean, near, il => range(il, OpCodes.Ble_Un_S, 2, 1));
  add("Apart", types.Boolean, kind, il => range(il, OpCodes.Ble_Un_S, 1, 1));
  add("Outside", types.Boolean, mode, il => range(il, OpCodes.Bgt_Un, 2, 2));
  add("Value", types.Boolean, kind, il => { il.Emit(OpCodes.Ldarg_0); il.Emit(OpCodes.Ldc_I4_4); il.Emit(OpCodes.Sub); il.Emit(OpCodes.Ldc_I4_2); il.Emit(OpCodes.Cgt_Un); il.Emit(OpCodes.Ldc_I4_0); il.Emit(OpCodes.Ceq); il.Emit(OpCodes.Ret); });
  add("Halves", types.Boolean, mode, il => { var low = il.Create(OpCodes.Ldarg_0); il.Emit(OpCodes.Ldarg_0); il.Emit(OpCodes.Ldc_I4_3); il.Emit(OpCodes.Ble_S, low); il.Emit(OpCodes.Ldarg_0); il.Emit(OpCodes.Ldc_I4_5); il.Emit(OpCodes.Ceq); il.Emit(OpCodes.Ret); il.Append(low); il.Emit(OpCodes.Ldc_I4_1); il.Emit(OpCodes.Ceq); il.Emit(OpCodes.Ret); });
  // One number for an entry and for a count at once.
  add("Shared", types.Int32, kind, il => { var k = new FieldDefinition("k", FieldAttributes.Public | FieldAttributes.Static, kind); type.Fields.Add(k); il.Emit(OpCodes.Ldc_I4_1); il.Emit(OpCodes.Dup); il.Emit(OpCodes.Stsfld, k); il.Emit(OpCodes.Ret); });
  add("Odd", types.Int32, kind, il => { il.Emit(OpCodes.Pop); il.Emit(OpCodes.Ldarg_0); il.Emit(OpCodes.Ldc_I4_1); il.Emit(OpCodes.Ceq); il.Emit(OpCodes.Ret); });
  add("OddButFine", types.Int32, near, il => { il.Emit(OpCodes.Pop); il.Emit(OpCodes.Ldc_I4_0); il.Emit(OpCodes.Ret); });
  Save(plugin, a[2]); }
 static void Shift(string[] a) {
  var game = Load(a[1]); var names = new HashSet<string>(File.ReadAllLines(a[2])); int done = 0;
  foreach (var type in game.MainModule.GetTypes().Where(t => t.IsEnum && names.Contains(t.FullName.Replace('/', '.')))) {
   done++; if (type.CustomAttributes.Any(c => c.AttributeType.Name == "FlagsAttribute")) continue;
   var entries = type.Fields.Where(f => f.HasConstant).ToArray(); long first = entries.Min(f => Convert.ToInt64(f.Constant)); var added = new FieldDefinition("AddedByTest", entries[0].Attributes, entries[0].FieldType) { Constant = Convert.ChangeType(first, entries[0].Constant.GetType()) };
   foreach (var f in entries) f.Constant = Convert.ChangeType(Convert.ToInt64(f.Constant) + 1, f.Constant.GetType()); type.Fields.Add(added); }
  if (done != names.Count) throw new Exception("Not every enum is in this game: " + done); Save(game, a[3]); }
 static string Operand(MethodDefinition m, object o) { var one = o as Instruction; if (one != null) return "@"; if (o is Instruction[]) return "@" + ((Instruction[])o).Length; if (o is VariableDefinition) return "V" + ((VariableDefinition)o).Index; if (o is ParameterDefinition) return "A" + ((ParameterDefinition)o).Index;
  return Convert.ToString(o, System.Globalization.CultureInfo.InvariantCulture); }
 static string[] Lines(MethodDefinition m) { m.Body.SimplifyMacros(); return m.Body.Instructions.Select(i => (i.OpCode.Code == Code.Ldc_I4 || i.OpCode.Code == Code.Ldc_I8 ? "ldc" : i.OpCode.Name) + " " + Operand(m, i.Operand)).ToArray(); }
 static void Dump(string[] a) { var methods = Load(a[1]).MainModule.GetTypes().SelectMany(t => t.Methods).Where(m => m.HasBody).ToDictionary(m => m.FullName, Lines);
  File.WriteAllText(a[2], new JavaScriptSerializer { MaxJsonLength = int.MaxValue }.Serialize(methods), new UTF8Encoding(false)); } }'''


def run(*command, **options):
    done = subprocess.run([str(c) for c in command], capture_output=True, **options)
    if done.returncode:
        raise AssertionError((done.stdout + done.stderr).decode('utf8', 'replace'))
    return done.stdout.decode('utf8', 'replace').replace('\r\n', '\n')


def build(folder, output, sources, references=(), defines='NONE', target='library'):
    files = []
    for index, source in enumerate(sources):
        if not isinstance(source, Path):
            path = folder / f'{Path(output).stem}{index}.cs'
            path.write_text(source, encoding='utf8', newline='\n')
            source = path
        files.append(source)
    run(CSC, '/nologo', '/codepage:65001', '/utf8output', '/optimize+', '/nowarn:0169,0649,1701,1702', f'/target:{target}', f'/define:{defines}', f'/out:{output}',
        *(f'/reference:{r}' for r in references), *files, cwd=folder)
    return folder / output


class Tools:
    def __init__(self, folder):
        self.folder = folder
        for path in CECIL.glob('*.dll'):
            shutil.copy2(path, folder)
        self.exe = build(folder, 'EnumTool.exe', [TOOL, TOOLS / 'RuntimeAdapterEnums.cs'],
                         ['System.Web.Extensions.dll', 'netstandard.dll', 'Mono.Cecil.dll', 'Mono.Cecil.Rocks.dll'], target='exe')

    def apply(self, plugin, game, base, output):
        report = self.folder / 'report.json'
        run(self.exe, 'apply', plugin, game, base, output, report)
        return json.loads(report.read_text('utf8'))

    def dump(self, program):
        output = self.folder / 'dump.json'
        run(self.exe, 'dump', program, output)
        return json.loads(output.read_text('utf8'))


def short(report):
    """Broken methods and warnings without the types in front of every method."""
    return ({re.sub(r'^\S+ |\(.*', '', k): v for k, v in report['broken'].items()}, [re.sub(r': \S+ (\S+?)\(.*', r': \1', w) for w in report['warnings']])


class SmallPrograms(unittest.TestCase):
    maxDiff = None

    @classmethod
    def setUpClass(cls):
        cls.temp = tempfile.TemporaryDirectory(prefix='xingshu-enum-tests-')
        cls.root = Path(cls.temp.name)
        cls.tools = Tools(cls.root)
        for version, defines in (('old', 'NONE'), ('new', 'NEW')):
            folder = cls.root / version
            folder.mkdir()
            build(folder, f'{GAME}.dll', [GAME_SOURCE], defines=defines)
            # Only the names that still exist can be compiled for the new game.
            source = PLUGIN_SOURCE if version == 'old' else re.sub(r'public static class Lost \{.*?\n\}\n', '', PLUGIN_SOURCE, flags=re.S)
            build(folder, f'{PLUGIN}.dll', [source], [f'{GAME}.dll', 'System.Core.dll'], defines='SHAPES')
        cls.old, cls.new = cls.root / 'old', cls.root / 'new'
        cls.shaped = cls.root / f'shaped-{PLUGIN}.dll'
        run(cls.tools.exe, 'shapes', cls.old / f'{PLUGIN}.dll', cls.shaped)
        out = cls.root / 'out'
        out.mkdir()
        cls.out = out / f'{PLUGIN}.dll'
        cls.report = cls.tools.apply(cls.shaped, cls.new / f'{GAME}.dll', cls.old / f'{GAME}.dll', cls.out)
        shutil.copy2(cls.new / f'{GAME}.dll', out)
        for folder in (cls.new, out):
            build(folder, 'Runner.exe', [RUNNER], [f'{GAME}.dll', 'System.Core.dll'], target='exe')

    @classmethod
    def tearDownClass(cls):
        cls.temp.cleanup()

    def answers(self, folder, *types):
        return dict(line.split(':', 1) for line in run(folder / 'Runner.exe', folder / f'{PLUGIN}.dll', *types).splitlines())

    def test_every_use_works_like_a_plugin_built_for_the_new_game(self):
        expected, actual = self.answers(self.new, 'Cases'), self.answers(self.out.parent, 'Cases')
        self.assertGreater(len(expected), 20)
        self.assertEqual(actual, expected)
        # The test is worth nothing where the old build would have been right as well.
        stale = self.root / 'stale'
        shutil.copytree(self.out.parent, stale)
        shutil.copy2(self.old / f'{PLUGIN}.dll', stale)
        wrong = self.answers(stale, 'Cases')
        self.assertEqual({name for name in expected if wrong[name] == expected[name]}, set())

    def test_shapes_of_newer_compilers(self):
        order = 'None Attack Defend Reply Magic Trap Luck Curse Unknown'.split()
        near = 'None One Two Three Four'.split()
        mode = 'None Solo Team Duel Raid Boss Event Free Unknown'.split()
        actual = self.answers(self.out.parent, 'Shapes')

        def says(name, yes, names):
            self.assertEqual(actual[f'Shapes.{name}'].split(), [str(names[i % len(names)] in yes) for i in range(9)], name)
        says('IsNot', set(order) - {'None'}, order)
        says('Together', {'Two', 'Three'}, near)
        says('Apart', {'Attack', 'Defend'}, order)
        says('Outside', set(mode) - {'Team', 'Duel', 'Raid'}, mode)
        says('Value', {'Magic', 'Trap', 'Luck'}, order)
        says('Halves', {'Solo', 'Boss'}, mode)

    def test_numbers_the_author_typed_follow_as_well(self):
        actual = self.answers(self.out.parent, 'Typed')
        self.assertEqual(actual['Typed.Of'].split(), ['?,,', 'Attack,,', 'Defend,,', 'Reply,,', 'Magic,,', '?,Trap,', '?,,Luck', '?,,Curse', '?,,'])
        # These also get numbers from elsewhere, so they stay as they are and are only noted.
        before, after = self.tools.dump(self.shaped), self.tools.dump(self.out)
        for name in ('System.Boolean Typed::Mixed(System.Int32)', 'System.String Typed::Unclear(Card)'):
            self.assertEqual(before[name], after[name])

    def test_what_has_no_new_number_is_reported(self):
        broken, warnings = short(self.report)
        self.assertEqual(broken, {
            'Lost::Gone': 'Kind.Gone is gone', 'Lost::Resized': 'Width.B is now stored as System.Byte', 'Lost::Split': 'Alias.A/B has several new values',
            'Lost::Absent': 'Zero.B is 0 now, like a value that is missing', 'Shapes::Shared': 'Kind.Attack is also used as another number',
            'Shapes::Odd': 'Kind cannot be followed: Takes more from the stack than there is'})
        self.assertIn('UI.UIStringType.Old is gone: Lost::OldText', warnings)
        # The compiler leaves out an entry of 0 in an array and in a field, so there is no number to correct.
        self.assertIn('Kind: 0 has another meaning now, but what the plugin has not set yet is still 0', warnings)
        self.assertFalse([w for w in warnings if w.startswith('Near: 0')])
        self.assertIn('Near is passed on as a plain number: number of System.Boolean Typed::Mixed(System.Int32)', self.report['warnings'])

    def test_every_change_is_listed(self):
        before, after = self.tools.dump(self.shaped), self.tools.dump(self.out)
        changed = {name for name in before if before[name] != after[name]}
        listed = {line.split(': ', 1)[1] for line in self.report['rewritten']}
        # Data of arrays is not part of the instructions, only the name of the block is.
        self.assertEqual(changed, listed)
        self.assertEqual(set(after) - set(before), {'System.Int32 XingShu.Runtime.OldEnumNumbers::Kind(System.Int32)', 'System.Int32 XingShu.Runtime.OldEnumNumbers::Mode(System.Int32)'})
        self.assertIn('Kind.Attack 1 -> 2: System.Object Cases::Compares(Card)', self.report['rewritten'])

    def test_nothing_changes_for_the_same_game(self):
        plain, same = self.root / 'plain.dll', self.root / 'same.dll'
        report = self.tools.apply(self.shaped, self.old / f'{GAME}.dll', self.old / f'{GAME}.dll', same)
        self.assertEqual((report['broken'], report['rewritten'], report['warnings']), ({}, [], []))
        # The same without the pass: a game without any enum the plugin knows.
        empty = self.root / 'empty'
        empty.mkdir()
        build(empty, f'{GAME}.dll', ['class Nothing { }'])
        run(self.tools.exe, 'apply', self.shaped, empty / f'{GAME}.dll', empty / f'{GAME}.dll', plain, self.root / 'ignored.json')
        self.assertEqual(same.read_bytes(), plain.read_bytes())


def home(method):
    """The method in the source an iterator, a lambda or a local function was made from."""
    types, name = re.sub(r'\(.*$', '', method.split(' ', 1)[1]).rsplit('::', 1)
    kept = []
    for part in types.split('/'):
        made = re.search(r'<([\w.]*)>', part)
        if '<' in part:
            name = made[1] if made and made[1] else name
            break
        kept.append(part)
    inner = re.match(r'<([\w.]+)>', name)
    # A field that is set where it is declared has no method in the source.
    return '/'.join(kept) + '::' + (inner[1] if inner else name).replace('.cctor', '.ctor')


def differences(before, after):
    """(old number, new number) -> how often, and how many arrays got other data. Anything else that differs fails."""
    numbers, blocks, at = collections.Counter(), 0, 0
    for line in before:
        new = after[at:at + 3]
        at += 1
        if line == new[0]:
            continue
        if line.startswith('ldc ') and new[0].startswith('ldc '):
            numbers[line[4:], new[0][4:]] += 1
        elif new[0].startswith('ldc ') and (line, new[1]) in (('brfalse @', 'beq @'), ('brtrue @', 'bne.un @')):
            numbers['0', new[0][4:]] += 1
            at += 1
        elif line == 'cgt.un ' and new == ['ceq ', 'ldc 0', 'ceq ']:
            at += 2
        elif line.startswith('ldtoken ') and new[0].startswith('ldtoken '):
            blocks += 1
        else:
            raise AssertionError(f'{line} became {new}')
    assert at == len(after)
    return numbers, blocks


def listed_places():
    """(method, enum, entry) -> how many times the source names it there."""
    places = collections.Counter()
    for line in Path(ENUM_LIST).read_text('utf-8-sig').splitlines():
        _, enum, entry, _, _, where = line.split('\t')
        for place in where.split():
            places[place.split('@')[0].replace('.cctor', '.ctor'), enum, entry] += 1
    return places


@unittest.skipUnless(MATERIAL, 'XINGSHU_ADAPT_MATERIAL is not set')
class RealPrograms(unittest.TestCase):
    maxDiff = None

    @classmethod
    def setUpClass(cls):
        cls.temp = tempfile.TemporaryDirectory(prefix='xingshu-enum-real-')
        cls.root = Path(cls.temp.name)
        cls.tools = Tools(cls.root)
        cls.published = Path(MATERIAL) / 'published'
        cls.before = cls.tools.dump(cls.published / f'{PLUGIN}.dll')

    @classmethod
    def tearDownClass(cls):
        cls.temp.cleanup()

    def apply(self, game):
        output = self.root / 'plugin.dll'
        report = self.tools.apply(self.published / f'{PLUGIN}.dll', game, self.published / f'{GAME}.dll', output)
        self.assertLess(report['milliseconds'], 5000)
        after = self.tools.dump(output)
        changed = {name for name in self.before if self.before[name] != after[name]}
        self.assertEqual(changed, {line.split(': ', 1)[1] for line in report['rewritten']})
        return report, after

    def game(self, version):
        path = Path(MATERIAL) / 'games' / version / f'{GAME}.dll'
        if not path.exists():
            self.skipTest(f'{path} is missing')
        return path

    def test_versions_with_the_same_numbers_change_nothing(self):
        for version in ('026', '150', '152', '160', '232'):
            with self.subTest(version=version):
                report, after = self.apply(self.game(version))
                self.assertEqual(report['rewritten'], [])
                self.assertEqual(after, self.before)

    @unittest.skipUnless(ENUM_LIST, 'XINGSHU_ENUM_LIST is not set')
    def test_the_texts_of_the_previous_big_version(self):
        report, _ = self.apply(self.game('3.2.0'))
        found = collections.Counter()
        for line in report['rewritten']:
            enum, entry, old, new, method = re.fullmatch(r'(\S+)\.(\w+) (\d+) -> (\d+): (.*)', line).groups()
            self.assertEqual((enum, int(new)), ('UI.UIStringType', int(old) - 1))
            found[home(method), enum, entry] += 1
        # Buff comes before the added entry, Build is the added entry.
        expected = {k: n for k, n in listed_places().items() if k[1] == 'UI.UIStringType' and k[2] not in ('Buff', 'Build')}
        self.assertEqual(found, expected)
        self.assertEqual(len({entry for _, _, entry in found}), 16)

    def shifted(self, *enums):
        folder = Path(tempfile.mkdtemp(prefix='shifted-', dir=self.root))
        (folder / 'names.txt').write_text('\n'.join(sorted(enums)), encoding='utf8')
        run(self.tools.exe, 'shift', self.game('232'), folder / 'names.txt', folder / f'{GAME}.dll')
        report, after = self.apply(folder / f'{GAME}.dll')
        self.assertEqual(report['broken'], {})
        return report, after

    def followed_by(self, code, method, number, following):
        """How often the number is loaded in the method right before the other instruction."""
        lines = [code[name] for name in code if method in name]
        self.assertEqual(len(lines), 1, method)
        return sum(line == f'ldc {number}' and after.startswith(following) for line, after in zip(lines[0], lines[0][1:]))

    @unittest.skipUnless(ENUM_LIST, 'XINGSHU_ENUM_LIST is not set')
    def test_other_numbers_with_the_same_value_stay(self):
        _, after = self.shifted(*{enum for _, enum, _ in listed_places()})
        # An entry with this very number is corrected in each of these methods. These are places in an array and a count.
        for method, number, following in (('XingShuAutoThanks::SyncContext(', 3, 'ldstr /'), ('XingShuAutoThanks::SyncContext(', 4, 'ldloc '),
                                          ('::<SyncHealing>b__0(', 4, 'ldstr , authoritative='), ('DefensePointHint::CollectHandDefenseCards(', 2, 'blt ')):
            with self.subTest(method=method, number=number):
                name = next(name for name in self.before if method in name)
                self.assertNotEqual(self.before[name], after[name])
                self.assertEqual(self.followed_by(self.before, method, number, following), 1)
                self.assertEqual(self.followed_by(after, method, number, following), 1)

    def test_two_enums_with_the_same_numbers_are_kept_apart(self):
        # Compares a cause with 1 and then hands a 1 on for the source of a buff. Both only exist as int by then.
        method = 'SupportSynergyLedger::RecordAtkDefDelta('
        _, cause = self.shifted('party.protocol.CauseOrigin.Types.source')
        _, source = self.shifted('party.model.buff_source.Types.source')
        for code, compared, passed in ((self.before, 1, 1), (cause, 2, 1), (source, 1, 2)):
            self.assertEqual(self.followed_by(code, method, compared, 'bne.un '), 1)
            self.assertEqual(self.followed_by(code, method, passed, 'ldc 30302'), 1)

    @unittest.skipUnless(ENUM_LIST, 'XINGSHU_ENUM_LIST is not set')
    def test_every_listed_place_follows_a_shift(self):
        places = listed_places()
        report, after = self.shifted(*{enum for _, enum, _ in places})
        found, together = collections.Counter(), set()
        for line in report['rewritten']:
            single = re.fullmatch(r'(\S+)\.([\w/]+) (-?\d+) -> (-?\d+): (.*)', line)
            if single:
                enum, entry, old, new, method = single.groups()
                self.assertEqual(int(new), int(old) + 1, line)
                found[home(method), enum.replace('/', '.'), entry] += 1
            else:
                enum, old, new, method = re.fullmatch(r'(\S+) from (-?\d+) -> from (-?\d+): (.*)', line).groups()
                self.assertEqual(int(new), int(old) + 1, line)
                together.add((home(method), enum.replace('/', '.')))
        missed = {k: n - found[k] for k, n in places.items() if n > found[k] and k[:2] not in together}
        self.assertEqual(missed, {})
        # Nothing but the reported numbers is different.
        self.assertEqual(set(after), set(self.before))
        reported = collections.defaultdict(collections.Counter)
        for line in report['rewritten']:
            old, new, method = re.search(r'(-?\d+) -> (?:from )?(-?\d+): (.*)', line).groups()
            reported[method][old, new] += 1
        for name, code in self.before.items():
            if code == after[name]:
                continue
            numbers, blocks = differences(code, after[name])
            self.assertEqual(numbers - reported[name], collections.Counter(), name)
            # What is reported beyond that is in the data of an array.
            self.assertEqual(bool(reported[name] - numbers), blocks > 0, name)


if __name__ == '__main__':
    unittest.main()
