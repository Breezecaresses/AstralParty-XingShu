"""Check how changes in the published game program are carried over to another version of the game.

Small programs built here run for real. XINGSHU_ADAPT_MATERIAL may name a folder outside the repository with programs
taken from the game's own packages: published/*.dll from a published XingShu package and games/<resource version>/*.dll
from official packages.
"""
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
CECIL = [TOOLS / 'vendor/mono-cecil/Mono.Cecil.dll', TOOLS / 'vendor/mono-cecil/Mono.Cecil.Rocks.dll']
CSC = Path(os.environ['WINDIR']) / 'Microsoft.NET/Framework64/v4.0.30319/csc.exe'
MATERIAL = os.environ.get('XINGSHU_ADAPT_MATERIAL')
GAME, PLUGIN = 'AstralParty.Runtime', 'XingShu.Runtime'

LIBRARY = '''using System;
namespace Lib {
 public class Clock { public float Length; public Action Done; public static Clock Last; public bool Stopped;
  public static Clock Start(float length, Action done, bool loop) { return Last = new Clock { Length = length, Done = done }; }
  public void Stop() { Stopped = true; } }
 public struct Later<T> { public T Value; }
 public static class Later { public static Later<T> Of<T>(T value) { return new Later<T> { Value = value }; } }
}'''

# SHIFT: other methods come first, so everything the compiler numbers gets another number.
# FAR: changed, but not next to the plugin's code. NEAR: changed right there. MOVED: blocks in another order.
# AGAIN: a second place like the one the plugin uses. BLOCK: the protected block no longer covers it. PARENT: a field is inherited now.
GAME_SOURCE = '''using System; using System.Collections.Generic; using System.Runtime.CompilerServices; using System.Threading.Tasks; using Lib;
public static class Log { public static string Text = ""; public static void Add(object t) { Text += t + ";"; }
#if !OLD
 public static void Extra(object t) { Text += "[" + t + "];"; }
#endif
}
namespace Game {
 public class Message { public int Value; public Message(int value) { Value = value; } public int Code { get { return Value; } } }
 public struct Ticks { public int Count; public Ticks(int count) { Count = count; } }
#if PARENT
 public class Thing { public string Name = "main"; } public class Camera : Thing {
#else
 public class Camera { public string Name = "main";
#endif
  public void Move(int x) { Log.Add(Name + " moves " + x); } public void Zoom(int x) { Log.Add(Name + " zooms " + x); } }

 public class Replies {
  public void OnGold(Message m) { Log.Add("gold" + m.Value); }
  public int OnRound(Message m, int error, bool last) {
#if FAR || NEAR
   if (last) Log.Extra("last round");
#endif
   while (error-- > 0) Log.Add("retry");
   Log.Add("round" + m.Value); return m.Value; }
 }
 public static class Speeds { public static int Level;
  public static float Role { get { if (Level == 1) return 1f; if (Level == 2) return 2.5f;
#if FAR || NEAR
   if (Level == 3) { Log.Extra("fast"); return 4f; }
#endif
   return 1.5f; } }
  public static string Title(int x) { if (x > 1) { Log.Add("many"); return "many"; } return x == 1 ? "one" : "none"; }
  public static long Big() { return 5000000000; }
  public static Ticks Pause(int x) { return new Ticks(x); }
 }
 public class Delays {
#if SHIFT
  public Action Other(int x) { return () => Log.Extra("other" + x); }
#endif
  public Action Delay(int ms, Action next) { Log.Add("wait" + ms); return () => { Log.Add("after" + ms); next(); }; }
  public Action Delay(Ticks time, Action next) { Log.Add("wait" + time.Count); return () => { Log.Add("after" + time.Count); next(); }; }
 }
 public static class Turn { public static float Time; public static int Mode;
  public static void Begin(bool card, int extra) {
#if FAR
   if (extra > 100) { Log.Extra("too much"); extra = 100; }
#endif
   Log.Add("begin"); Mode = extra;
   Log.Add("mode" + Mode);
#if NEAR
   Time = card ? 5f : 11f;
#else
   Time = card ? 5f : 10f;
#endif
   Log.Add("time" + Time); Log.Add("extra" + extra);
#if AGAIN
   Log.Extra("again"); if (extra > 7) Time = extra; Log.Extra("done");
#endif
#if FAR
   Log.Extra("begun");
#endif
  }
 }
 public class Panel { public Camera Camera = new Camera(); public int Clicks; public int Last;
  public void OnClick(int x) {
#if FAR
   Log.Extra("click");
#endif
#if MOVED
   Log.Add("x" + x);
   Clicks++; Last = x;
#else
   Clicks++; Last = x;
   Log.Add("x" + x);
#endif
#if NEAR
   Camera.Zoom(x + 1);
#else
   Camera.Move(x + 1);
#endif
   Log.Add("clicks" + Clicks); if (Clicks > 3) Clicks = 0;
#if AGAIN
   Camera.Move(0);
#endif
  }
#if SHIFT
  public Action Warn() { return () => Log.Extra("warn" + Clicks); }
#endif
  public Action<float> Show(string head) { int total = Clicks;
   return t => {
#if FAR
    Log.Extra("shows"); Log.Extra("twice");
#endif
    Log.Add("tick"); Write(total, t, head); }; }
  public void Write(int total, float t, string head) { Log.Add(head + total + "," + t); }
  public void Status(int total) { if (total > 9) { Log.Add("busy"); return; } Log.Add("status" + total); }
 }
 public class Movie { public string Playing;
  public Later<string> Play(string name, Action<string, bool> finish, bool loop) {
#if FAR || NEAR
   if (loop) Log.Extra("loop");
#endif
   Playing = name; finish(name, true); Log.Add("plays " + name); return Later.Of(name + "!"); }
  public bool Hide(int reason) { try { if (reason < 0) throw new ArgumentException("reason"); Log.Add("hide" + reason); }
#if FAR
   catch (InvalidOperationException) { Log.Extra("never"); }
#endif
   catch (ArgumentException e) { Log.Add("caught " + e.Message); return false; } finally { Log.Add("finally"); }
   return true; }
  public void Close() { Log.Add("close");
#if BLOCK
   Log.Add("inside"); Playing = null; Log.Add("cleared"); try { Log.Add("still inside"); } finally { Log.Add("closed"); } }
#else
   try { Log.Add("inside"); Playing = null; Log.Add("cleared"); Log.Add("still inside"); } finally { Log.Add("closed"); } }
#endif
 }
 public class Timers { public Clock Current;
  public void Hero() { Log.Add("hero"); Current = Clock.Start(30f, () => Log.Add("hero done"), false); Log.Add("started"); }
  public void Skin() { Log.Add("skin"); Current = Clock.Start(20f, () => Log.Add("skin done"), true); Log.Add("started"); }
 }
 public class Box<T> { public T Item; public Box(T item) { Item = item; }
  public T Swap<U>(T next, U tag) { Log.Add("swap" + tag);
   T old = Item; Item = next; return old; } }
 public class Loads {
#if SHIFT
  public async Task<int> Before(int x) { await Task.Yield(); return x; }
#endif
  public async Task<int> Load(int x) { Log.Add("load" + x); await Task.Yield(); Log.Add("middle" + x); Log.Add("next"); await Task.Yield(); Log.Add("loaded" + x); return x + 1; }
  public async Task<int> Load(string x) { Log.Add("load" + x); await Task.Yield(); Log.Add("middle" + x); Log.Add("next"); await Task.Yield(); Log.Add("loaded" + x); return x.Length; }
 }
 public class Routes {
  public string Go(int way) { string result = "";
#if FAR
   int added = way * 2; if (added > 1000) { added = 0; Log.Extra("far"); }
#endif
   switch (way) { case 0: result = "a"; break; case 1: result = "b"; break; case 2: result = "c"; break; case 3: result = "d"; break; }
   Log.Add("way" + result); Log.Add("end"); Log.Add("of route"); return result; }
  public void Dropped(bool first) { Log.Add("one");
#if !NEAR
   Turn.Time = 3f;
#endif
   Log.Add("two"); }
  public int Grown(int a
#if FAR || NEAR
   , int b = 0
#endif
   ) { Log.Add("grown" + a); return a; }
 }
}'''

PLUGIN_SOURCE = '''using System; using Game;
namespace XingShuRuntime.Utilities {
 public static class Hooks { public static bool Skip, Busy;
#if OTHER
  public static void SeeGold(Message m, int more) { }
#else
  public static void SeeGold(Message m) { Log.Add("<gold" + m.Code + ">"); }
  public static bool IsBusy() { return Busy; }
#endif
  public static void SeeRound(Message m) { Log.Add("<round" + m.Code + ">"); }
  public static void SeeRoundToo(Message m) { Log.Add("<round again>"); } public static void Note() { Log.Add("<note>"); }
  public static float Scale(float x) { return x * 10; } public static string Scale(string x) { return "<" + x + ">"; } public static int Scale(int x) { return x * 2; }
  public static long Scale(long x) { return x + 1; } public static Ticks Scale(Ticks x) { return new Ticks(x.Count * 3); }
  public static float ScaleBy(float x, string name) { return x + name.Length; }
  public static bool ShouldSkip() { return Skip; }
  public static void Jump(Camera camera, int x) { if (Skip) Log.Add("<jump" + x + ">"); else camera.Move(x); }
  public static void Write(Panel panel, int total, float t, string head, object owner) { Log.Add("<" + (owner != null) + ">"); panel.Write(total, t * 2, head); }
  public static Message Find(object where, string name) { return Skip ? new Message(name.Length) : null; }
  public static T Wrap<T>(T value) { Log.Add("<wrap " + typeof(T).Name + ">"); return value; } }
 public sealed class Replacement { public readonly Action Tick; Action _stop; public Replacement(float length, Action done) { Tick = () => { Log.Add("<tick" + length + ">"); done(); _stop(); }; }
  public void Attach(Action stop) { _stop = stop; } }
}'''

RUNNER = '''using System; using System.Threading; using System.Threading.Tasks; using Game; using Lib; using XingShuRuntime.Utilities;
static class Runner {
 static void Show(string name) { Console.WriteLine(name + ": " + Log.Text); Log.Text = ""; }
 static int Wait(Task<int> t) { return t.GetAwaiter().GetResult(); }
 static void Main() {
  System.Globalization.CultureInfo.DefaultThreadCurrentCulture = Thread.CurrentThread.CurrentCulture = System.Globalization.CultureInfo.InvariantCulture;
  foreach (bool skip in new[] { false, true }) { Hooks.Skip = skip; Hooks.Busy = skip; Console.WriteLine("-- " + skip);
   var r = new Replies(); r.OnGold(new Message(7)); r.OnRound(new Message(1), 0, false); r.OnRound(new Message(2), 2, true); Show("replies");
   for (Speeds.Level = 0; Speeds.Level < 4; Speeds.Level++) Log.Add(Speeds.Role); Log.Add(Speeds.Title(0) + Speeds.Title(1) + Speeds.Title(2)); Log.Add(Speeds.Big()); Log.Add(Speeds.Pause(5).Count); Show("speeds");
   var d = new Delays(); d.Delay(100, () => Log.Add("next"))(); d.Delay(new Ticks(4), () => Log.Add("next"))(); Show("delays");
   Turn.Begin(true, 1); Turn.Begin(false, 200); Show("turn");
   var p = new Panel(); p.OnClick(4); p.OnClick(5); p.Show("h")(1.5f); p.Status(3); p.Status(12); Show("panel");
   var m = new Movie(); Log.Add(m.Play("intro", (n, ok) => Log.Add("finish " + n + ok), true).Value ?? "null"); Log.Add(m.Hide(1)); Log.Add(m.Hide(-1)); m.Playing = "x"; m.Close(); Log.Add(m.Playing ?? "null"); Show("movie");
   var t = new Timers(); t.Hero(); Log.Add(t.Current.Length); Clock.Last.Done(); Log.Add(t.Current.Stopped); t.Skin(); Log.Add(t.Current.Length); Clock.Last.Done(); Log.Add(t.Current.Stopped); Show("timers");
   Log.Add(new Box<string>("old").Swap("new", 5)); Log.Add(new Box<int>(3).Swap(4, "t")); Show("box");
   Log.Add(Wait(new Loads().Load(1))); Log.Add(Wait(new Loads().Load("ab"))); Show("loads");
   var g = new Routes(); for (int i = 0; i < 6; i++) Log.Add(g.Go(i)); Log.Add(g.Go(600)); g.Dropped(true); Log.Add(Turn.Time); g.Grown(3); Show("routes"); } }
}'''

HARNESS = '''using System; using System.Collections.Generic; using System.Diagnostics; using System.IO; using System.Linq; using System.Text; using System.Web.Script.Serialization;
using Mono.Cecil; using Mono.Cecil.Cil; using Mono.Cecil.Rocks;
sealed class Folder : IAssemblyResolver {
 readonly string _path; readonly bool _system; readonly Dictionary<string, AssemblyDefinition> _read = new Dictionary<string, AssemblyDefinition>();
 // Only the small programs run on the .NET Framework of this PC.
 public Folder(string path) { _path = path; _system = !File.Exists(Path.Combine(path, "mscorlib.dll")); }
 public AssemblyDefinition Resolve(AssemblyNameReference name) { return Resolve(name, null); }
 public AssemblyDefinition Resolve(AssemblyNameReference name, ReaderParameters parameters) {
  AssemblyDefinition found; if (_read.TryGetValue(name.Name, out found)) return found;
  string path = Path.Combine(_path, name.Name + ".dll");
  if (!File.Exists(path) && _system) path = Path.Combine(System.Runtime.InteropServices.RuntimeEnvironment.GetRuntimeDirectory(), name.Name + ".dll");
  if (!File.Exists(path)) throw new AssemblyResolutionException(name);
  return Read(path); }
 public AssemblyDefinition Read(string path) { var a = AssemblyDefinition.ReadAssembly(new MemoryStream(File.ReadAllBytes(path)), new ReaderParameters { AssemblyResolver = this }); return _read[a.Name.Name] = a; }
 // The engine is not at hand. Writing a default value of one of its enums needs the enum's number type.
 public void Stub(ModuleDefinition module) {
  var constants = module.GetTypes().SelectMany(t => t.Fields.Where(f => f.HasConstant).Select(f => Tuple.Create(f.FieldType, f.Constant))
   .Concat(t.Methods.SelectMany(m => m.Parameters).Where(p => p.HasConstant).Select(p => Tuple.Create(p.ParameterType, p.Constant))));
  foreach (var c in constants.ToArray()) { var type = c.Item1; var g = type as GenericInstanceType; if (g != null) type = g.GenericArguments[0];
   if (c.Item2 == null || c.Item2 is string || type.IsPrimitive || type is TypeSpecification || !(type.Scope is AssemblyNameReference)) continue;
   AssemblyDefinition a; try { a = Resolve((AssemblyNameReference)type.Scope); }
   catch (AssemblyResolutionException) { a = _read[type.Scope.Name] = AssemblyDefinition.CreateAssembly(new AssemblyNameDefinition(type.Scope.Name, new Version(0, 0)), type.Scope.Name, ModuleKind.Dll); }
   if (a.MainModule.GetType(type.FullName) != null) continue; if (type.IsNested || a.MainModule.TypeSystem.CoreLibrary == null) { Nest(a.MainModule, type, c.Item2); continue; }
   a.MainModule.Types.Add(Enum(a.MainModule, type, c.Item2)); } }
 static TypeDefinition Enum(ModuleDefinition m, TypeReference type, object value) {
  var e = new TypeDefinition(type.Namespace, type.Name, type.IsNested ? TypeAttributes.NestedPublic : TypeAttributes.Public, new TypeReference("System", "Enum", m, m.TypeSystem.CoreLibrary, false));
  e.Fields.Add(new FieldDefinition("value__", FieldAttributes.Public | FieldAttributes.SpecialName | FieldAttributes.RTSpecialName, m.ImportReference(value.GetType()))); return e; }
 static void Nest(ModuleDefinition m, TypeReference type, object value) {
  var outer = m.GetType(type.DeclaringType.FullName); if (outer == null) { outer = new TypeDefinition(type.DeclaringType.Namespace, type.DeclaringType.Name, TypeAttributes.Public, m.TypeSystem.Object); m.Types.Add(outer); }
  outer.NestedTypes.Add(Enum(m, type, value)); }
 public void Dispose() { } }

static class Harness {
 static readonly JavaScriptSerializer Json = new JavaScriptSerializer { MaxJsonLength = int.MaxValue };
 static void Main(string[] a) {
  Console.OutputEncoding = new UTF8Encoding(false);
  switch (a[0]) { case "carry": Carry(a); break; case "compare": Compare(a[1], a[2]); break; case "sample": Sample(a); break; case "skip": Skip(a); break; case "rename": Rename(a[1]); break; } }

 static void Save(AssemblyDefinition a, string path) { ((Folder)a.MainModule.AssemblyResolver).Stub(a.MainModule); Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(path))); using (var s = new MemoryStream()) { a.Write(s); File.WriteAllBytes(path, s.ToArray()); } }

 static bool Ours(MemberReference m, string plugin) { if (m == null) return false; var t = m as TypeReference ?? m.DeclaringType; if (t == null || t is GenericParameter) return false; t = t.GetElementType();
  if (t.Scope != null && t.Scope.Name == plugin) return true; while (t.DeclaringType != null) t = t.DeclaringType; return t is TypeDefinition && t.Name.StartsWith("XingShu"); }

 // game, published game, plugin, folder with the programs of the new version, output, unsafe plugin methods, methods or nothing for all
 static void Carry(string[] a) {
  var folder = new Folder(a[4]); var game = folder.Read(a[1]); var published = new Folder(Path.GetDirectoryName(a[2])).Read(a[2]); var plugin = folder.Read(a[3]);
  var names = a.Skip(7).ToArray();
  if (names.Length == 0) names = published.MainModule.GetTypes().Where(t => !t.FullName.StartsWith("XingShu")).SelectMany(t => t.Methods)
   .Where(m => m.HasBody && m.FullName != "System.Void Core.GameManager::GameStart()" && m.Body.Instructions.Any(i => Ours(i.Operand as MemberReference, plugin.Name.Name))).Select(m => m.FullName).ToArray();
  var broken = new HashSet<string>(a[6].Split('|')); int references = game.MainModule.AssemblyReferences.Count;
  var clock = Stopwatch.StartNew(); var result = RuntimeAdapterHooks.Carry(game.MainModule, published.MainModule, plugin.MainModule, names, broken.Contains); clock.Stop();
  Save(game, a[5]);
  Console.Write(Json.Serialize(new { asked = names, installed = result.Installed, failed = result.Failed, changed = result.Changed, milliseconds = clock.ElapsedMilliseconds,
   references = game.MainModule.AssemblyReferences.Skip(references).Select(r => r.Name).ToArray() })); }

 // ---- What differs between two programs. Calls are shown by name, not by the program they come from.
 static readonly Dictionary<MemberReference, string> _names = new Dictionary<MemberReference, string>();
 static string Operand(object o, Dictionary<Instruction, int> at) { var i = o as Instruction; if (i != null) return "@" + at[i]; var many = o as Instruction[]; if (many != null) return string.Join(",", many.Select(x => "@" + at[x]));
  var v = o as VariableDefinition; if (v != null) return "V" + v.Index; var p = o as ParameterDefinition; if (p != null) return "A" + p.Index;
  var m = o as MemberReference; if (m != null) { string name; if (!_names.TryGetValue(m, out name)) { var r = m as MethodReference; _names[m] = name = (r != null && !r.HasThis ? "static " : "") + m.FullName; } return name; }
  return Convert.ToString(o, System.Globalization.CultureInfo.InvariantCulture); }
 static string Text(MethodDefinition m) { string head = (int)m.Attributes + "|" + (int)m.ImplAttributes + "|" + string.Join(",", m.Parameters.Select(p => p.Name)); if (!m.HasBody) return head;
  var at = new Dictionary<Instruction, int>(); foreach (var i in m.Body.Instructions) at[i] = at.Count; Func<Instruction, string> place = i => i == null ? "end" : at[i].ToString();
  var text = new StringBuilder(head).Append("|").Append(m.Body.InitLocals).Append("|").Append(string.Join(",", m.Body.Variables.Select(v => Operand(v.VariableType, at)))).Append("\\n");
  foreach (var i in m.Body.Instructions) text.Append(i.OpCode.Name).Append(' ').Append(Operand(i.Operand, at)).Append('\\n');
  foreach (var h in m.Body.ExceptionHandlers) text.Append(h.HandlerType + " " + place(h.TryStart) + " " + place(h.TryEnd) + " " + place(h.HandlerStart) + " " + place(h.HandlerEnd) + " " + place(h.FilterStart) + " " + h.CatchType + "\\n");
  return text.ToString(); }
 // Nearly all of the 1.5 million instructions are the same, so look at them where they are before writing anything out.
 static bool Alike(object a, object b) { var i = a as Instruction; if (i != null) return b is Instruction && i.Offset == ((Instruction)b).Offset; return !(a is Instruction[]) && Operand(a, null) == Operand(b, null); }
 static bool Alike(MethodDefinition a, MethodDefinition b) { if (!a.HasBody || !b.HasBody || a.Body.HasExceptionHandlers || b.Body.HasExceptionHandlers || a.Body.CodeSize != b.Body.CodeSize || a.Body.InitLocals != b.Body.InitLocals) return false;
  if (a.Attributes != b.Attributes || a.ImplAttributes != b.ImplAttributes || !a.Parameters.Select(p => p.Name).SequenceEqual(b.Parameters.Select(p => p.Name)) || !a.Body.Variables.Select(v => Operand(v.VariableType, null)).SequenceEqual(b.Body.Variables.Select(v => Operand(v.VariableType, null)))) return false;
  var x = a.Body.Instructions; var y = b.Body.Instructions; if (x.Count != y.Count) return false; for (int n = 0; n < x.Count; n++) if (x[n].OpCode != y[n].OpCode || !Alike(x[n].Operand, y[n].Operand)) return false; return true; }
 static bool Same(MethodDefinition a, MethodDefinition b) { return Alike(a, b) || Text(a) == Text(b); }
 static Dictionary<string, MethodDefinition> Methods(ModuleDefinition m) { var r = new Dictionary<string, MethodDefinition>(); foreach (var x in m.GetTypes().SelectMany(t => t.Methods)) r[x.FullName + "`" + x.GenericParameters.Count] = x; return r; }
 static string Shape(TypeDefinition t) { return (int)t.Attributes + "|" + t.BaseType + "|" + string.Join(",", t.Interfaces.Select(i => i.InterfaceType.FullName)) + "|" + string.Join(",", t.Fields.Select(f => f.FullName + (int)f.Attributes + f.Constant)) + "|" + string.Join(",", t.Methods.Select(m => m.FullName)); }
 static void Compare(string first, string second) {
  var x = ModuleDefinition.ReadModule(new MemoryStream(File.ReadAllBytes(first))); var y = ModuleDefinition.ReadModule(new MemoryStream(File.ReadAllBytes(second))); var a = Methods(x); var b = Methods(y);
  var changed = new List<string>(); var forms = new List<string>(); var stack = new List<string>();
  foreach (var pair in a) { MethodDefinition other; if (!b.TryGetValue(pair.Key, out other)) continue; if (Same(pair.Value, other)) { if (pair.Value.HasBody && pair.Value.Body.MaxStackSize != other.Body.MaxStackSize) stack.Add(pair.Value.FullName); continue; }
   if (pair.Value.HasBody && other.HasBody) { pair.Value.Body.SimplifyMacros(); other.Body.SimplifyMacros(); if (Text(pair.Value) == Text(other)) { forms.Add(pair.Value.FullName); continue; } } changed.Add(pair.Value.FullName); }
  var s = x.GetTypes().ToDictionary(t => t.FullName, Shape); var u = y.GetTypes().ToDictionary(t => t.FullName, Shape);
  Console.Write(Json.Serialize(new { changed, forms, stack, first = a.Keys.Where(k => !b.ContainsKey(k)).Select(k => a[k].FullName).ToArray(), second = b.Keys.Where(k => !a.ContainsKey(k)).Select(k => b[k].FullName).ToArray(),
   types = s.Keys.Union(u.Keys).Where(k => !s.ContainsKey(k) || !u.ContainsKey(k) || s[k] != u[k]).ToArray() })); }

 // ---- The way the author's scripts change the game program
 static ModuleDefinition game, plugin; static TypeDefinition hooks;
 static MethodDefinition M(string type, string name, Func<MethodDefinition, bool> which = null) { return game.GetTypes().Single(t => t.FullName == type).Methods.Single(m => m.Name == name && (which == null || which(m))); }
 static MethodReference H(string name, string parameter = null) { return game.ImportReference(hooks.Methods.Single(m => m.Name == name && (parameter == null || m.Parameters[0].ParameterType.FullName == parameter))); }
 static void Retarget(MethodDefinition m, Instruction from, Instruction to) { foreach (var i in m.Body.Instructions) { if (ReferenceEquals(i.Operand, from)) i.Operand = to; var many = i.Operand as Instruction[]; if (many != null) i.Operand = many.Select(t => t == from ? to : t).ToArray(); } }
 static void Before(MethodDefinition m, Func<Instruction, bool> where, bool retarget, Func<Instruction, Instruction[]> make) { m.Body.SimplifyMacros(); var il = m.Body.GetILProcessor(); var places = m.Body.Instructions.Where(where).ToArray(); if (places.Length == 0) throw new Exception("No place in " + m.FullName);
  foreach (var place in places) { var added = make(place); if (retarget) Retarget(m, place, added[0]); foreach (var i in added) il.InsertBefore(place, i); } m.Body.OptimizeMacros(); }
 static void Start(MethodDefinition m, Func<Instruction, Instruction[]> make) { var first = m.Body.Instructions[0]; Before(m, i => i == first, false, make); }
 static Instruction I(OpCode o) { return Instruction.Create(o); } static Instruction I(OpCode o, Instruction t) { return Instruction.Create(o, t); } static Instruction I(OpCode o, MethodReference m) { return Instruction.Create(o, m); }
 static Instruction A(MethodDefinition m, int i) { return Instruction.Create(OpCodes.Ldarg, i < 0 ? m.Body.ThisParameter : m.Parameters[i]); }
 static void Observe(MethodDefinition m, string hook, bool checkError) { Start(m, first => (checkError ? new[] { A(m, 1), I(OpCodes.Brtrue, first) } : new Instruction[0]).Concat(new[] { A(m, 0), I(OpCodes.Call, H(hook)) }).ToArray()); }
 static void Returns(MethodDefinition m, MethodReference hook) { Before(m, i => i.OpCode.Code == Code.Ret, true, ret => new[] { I(OpCodes.Call, hook) }); }
 static void Argument(MethodDefinition m, MethodReference hook) { Start(m, first => new[] { A(m, 0), I(OpCodes.Call, hook), Instruction.Create(OpCodes.Starg, m.Parameters[0]) }); }
 static void Guard(MethodDefinition m, MethodReference hook) { Start(m, first => new[] { I(OpCodes.Call, hook), I(OpCodes.Brfalse, first), I(OpCodes.Ret) }); }
 static bool Calls(Instruction i, string name) { var r = i.Operand as MethodReference; return r != null && r.Name == name; }
 static void Set(Instruction i, OpCode o, object operand) { i.OpCode = o; i.Operand = operand; }

 static void Sample(string[] a) { var folder = new Folder(a[3]); var program = folder.Read(a[1]); game = program.MainModule; plugin = folder.Read(a[2]).MainModule; hooks = plugin.GetType("XingShuRuntime.Utilities.Hooks"); var left = new HashSet<string>(a.Skip(5));
  Action<string, Action> patch = (id, apply) => { if (!left.Contains(id)) apply(); };
  patch("gold", () => Observe(M("Game.Replies", "OnGold"), "SeeGold", false));
  patch("round", () => { Observe(M("Game.Replies", "OnRound"), "SeeRound", true); Observe(M("Game.Replies", "OnRound"), "SeeRoundToo", true); });
  patch("role", () => Returns(M("Game.Speeds", "get_Role"), H("Scale", "System.Single")));
  patch("speeds", () => { Returns(M("Game.Speeds", "Title"), H("Scale", "System.String")); Returns(M("Game.Speeds", "Big"), H("Scale", "System.Int64")); Returns(M("Game.Speeds", "Pause"), H("Scale", "Game.Ticks")); });
  patch("delays", () => { Argument(M("Game.Delays", "Delay", m => m.Parameters[0].ParameterType.FullName == "System.Int32"), H("Scale", "System.Int32")); Argument(M("Game.Delays", "Delay", m => m.Parameters[0].ParameterType.FullName == "Game.Ticks"), H("Scale", "Game.Ticks")); });
  // Two closures with the same names: only the one that belongs to the second overload is changed.
  patch("closure", () => { var c = M("Game.Delays", "Delay", m => m.Parameters[0].ParameterType.FullName == "Game.Ticks"); var made = c.Body.Instructions.Select(i => i.Operand as MethodReference).First(r => r != null && r.DeclaringType.IsNested).DeclaringType.Resolve();
   Start(made.Methods.Single(m => m.Name.Contains(">b__")), first => new[] { I(OpCodes.Call, H("Note")) }); });
  patch("turn", () => Before(M("Game.Turn", "Begin"), i => i.OpCode.Code == Code.Stsfld && ((FieldReference)i.Operand).Name == "Time", true, i => new[] { I(OpCodes.Call, H("Scale", "System.Single")) }));
  patch("click", () => { var i = M("Game.Panel", "OnClick").Body.Instructions.Single(x => Calls(x, "Move") || Calls(x, "Zoom")); Set(i, OpCodes.Call, H("Jump")); });
  patch("write", () => { var c = M("Game.Panel", "Show").Body.Instructions.Select(i => i.Operand as MethodReference).First(r => r != null && r.DeclaringType.IsNested).DeclaringType.Resolve().Methods.Single(m => m.Name.Contains(">b__"));
   Before(c, i => Calls(i, "Write"), true, i => new[] { A(c, -1) }); Set(c.Body.Instructions.Single(i => Calls(i, "Write")), OpCodes.Call, H("Write")); });
  patch("status", () => Guard(M("Game.Panel", "Status"), H("IsBusy")));
  patch("movie", () => { var m = M("Game.Movie", "Play"); var done = m.Parameters[1].ParameterType; var invoke = new MethodReference("Invoke", game.TypeSystem.Void, done) { HasThis = true };
   foreach (var p in ((GenericInstanceType)done).ElementType.Resolve().Methods.Single(x => x.Name == "Invoke").Parameters) invoke.Parameters.Add(new ParameterDefinition(p.ParameterType));
   var of = new GenericInstanceMethod(game.ImportReference(((GenericInstanceType)m.ReturnType).ElementType.Resolve().Module.GetType("Lib.Later").Methods.Single(x => x.Name == "Of"))); of.GenericArguments.Add(game.TypeSystem.String);
   Start(m, first => { var none = I(OpCodes.Ldnull); return new[] { I(OpCodes.Call, H("ShouldSkip")), I(OpCodes.Brfalse, first), A(m, 1), I(OpCodes.Brfalse, none), A(m, 1), I(OpCodes.Ldnull), I(OpCodes.Ldc_I4_0), I(OpCodes.Callvirt, invoke), none, I(OpCodes.Call, of), I(OpCodes.Ret) }; }); });
  patch("hide", () => { var m = M("Game.Movie", "Hide"); Argument(m, H("Scale", "System.Int32")); Returns(m, Wrap(game.TypeSystem.Boolean)); });
  patch("close", () => { var m = M("Game.Movie", "Close"); Before(m, i => i.OpCode.Code == Code.Stfld, false, i => new[] { I(OpCodes.Call, H("Note")) }); });
  patch("found", () => { var m = M("Game.Panel", "OnClick"); var found = new VariableDefinition(game.ImportReference(plugin.GetType("XingShuRuntime.Utilities.Hooks").Methods.Single(x => x.Name == "Find").ReturnType.Resolve())); m.Body.Variables.Add(found); m.Body.InitLocals = true;
   Start(m, first => new[] { A(m, -1), A(m, -1), Instruction.Create(OpCodes.Ldfld, game.GetType("Game.Panel").Fields.Single(f => f.Name == "Camera")), Instruction.Create(OpCodes.Ldfld, game.GetType("Game.Camera").Fields.Single(f => f.Name == "Name")), I(OpCodes.Call, H("Find")), Instruction.Create(OpCodes.Stloc, found),
    Instruction.Create(OpCodes.Ldloc, found), I(OpCodes.Brfalse, first), Instruction.Create(OpCodes.Ldloc, found), I(OpCodes.Call, H("SeeGold")) }); });
  patch("timers", () => { int n = 0; foreach (string name in new[] { "Hero", "Skin" }.Where(x => !left.Contains(x))) { var call = M("Game.Timers", name).Body.Instructions.Single(i => Calls(i, "Start")); call.Operand = Wrapper(n++, name.Length + name[0], (MethodReference)call.Operand); } });
  patch("counter", () => { var m = M("Game.Timers", "Skin"); Start(m, first => new[] { I(OpCodes.Call, Counter()) }); });
  patch("box", () => { var m = M("Game.Box`1", "Swap"); Returns(m, Wrap(game.GetType("Game.Box`1").GenericParameters[0])); Start(m, first => new[] { A(m, 1), I(OpCodes.Call, Wrap(m.GenericParameters[0])), I(OpCodes.Pop) }); });
  patch("loads", () => { var m = M("Game.Loads", "Load", x => x.Parameters[0].ParameterType.FullName == "System.String"); var state = m.Body.Variables.Select(v => v.VariableType).OfType<TypeDefinition>().First(t => t.Name.Contains(">d__"));
   var move = state.Methods.Single(x => x.Name == "MoveNext"); var next = move.Body.Instructions.Single(i => (i.Operand as string) == "next"); Before(move, i => i == next, true, i => new[] { I(OpCodes.Call, H("Note")) }); });
  patch("routes", () => { var m = M("Game.Routes", "Go"); var way = m.Body.Instructions.Single(i => (i.Operand as string) == "way"); Before(m, i => i == way, true, i => new[] { I(OpCodes.Call, H("Note")) });
   });
  patch("dropped", () => { Before(M("Game.Routes", "Dropped"), i => i.OpCode.Code == Code.Stsfld, true, i => new[] { I(OpCodes.Call, H("Scale", "System.Single")) }); });
  patch("grown", () => Argument(M("Game.Routes", "Grown"), H("Scale", "System.Int32")));
  Save(program, a[4]); }
 static MethodReference Wrap(TypeReference type) { var r = new GenericInstanceMethod(H("Wrap")); r.GenericArguments.Add(type); return r; }
 static MethodDefinition Wrapper(int n, float length, MethodReference start) { var owner = game.GetType("XingShuSampleTimer"); if (owner == null) { owner = new TypeDefinition("", "XingShuSampleTimer", TypeAttributes.NotPublic | TypeAttributes.Abstract | TypeAttributes.Sealed, game.TypeSystem.Object); game.Types.Add(owner); }
  var state = plugin.GetType("XingShuRuntime.Utilities.Replacement"); var w = new MethodDefinition("Register" + n, MethodAttributes.Static | MethodAttributes.Assembly, game.ImportReference(start.ReturnType)); foreach (var p in start.Parameters) w.Parameters.Add(new ParameterDefinition(p.Name, ParameterAttributes.None, p.ParameterType)); owner.Methods.Add(w);
  var mine = new VariableDefinition(game.ImportReference(state)); var clock = new VariableDefinition(w.ReturnType); w.Body.InitLocals = true; w.Body.Variables.Add(mine); w.Body.Variables.Add(clock); var il = w.Body.GetILProcessor(); var original = il.Create(OpCodes.Nop);
  il.Emit(OpCodes.Call, H("ShouldSkip")); il.Emit(OpCodes.Brfalse, original); il.Emit(OpCodes.Ldarg, w.Parameters[0]); il.Emit(OpCodes.Ldarg, w.Parameters[1]); il.Emit(OpCodes.Newobj, game.ImportReference(state.Methods.Single(m => m.IsConstructor))); il.Emit(OpCodes.Stloc, mine);
  il.Emit(OpCodes.Ldc_R4, length); il.Emit(OpCodes.Ldloc, mine); il.Emit(OpCodes.Ldfld, game.ImportReference(state.Fields.Single(f => f.Name == "Tick"))); il.Emit(OpCodes.Ldarg, w.Parameters[2]); il.Emit(OpCodes.Call, start); il.Emit(OpCodes.Stloc, clock);
  var action = new MethodReference(".ctor", game.TypeSystem.Void, w.Parameters[1].ParameterType) { HasThis = true }; action.Parameters.Add(new ParameterDefinition(game.TypeSystem.Object)); action.Parameters.Add(new ParameterDefinition(game.TypeSystem.IntPtr));
  il.Emit(OpCodes.Ldloc, mine); il.Emit(OpCodes.Ldloc, clock); il.Emit(OpCodes.Ldftn, new MethodReference("Stop", game.TypeSystem.Void, w.ReturnType) { HasThis = true }); il.Emit(OpCodes.Newobj, action); il.Emit(OpCodes.Callvirt, game.ImportReference(state.Methods.Single(m => m.Name == "Attach"))); il.Emit(OpCodes.Ldloc, clock); il.Emit(OpCodes.Ret);
  il.Append(original); foreach (var p in w.Parameters) il.Emit(OpCodes.Ldarg, p); il.Emit(OpCodes.Call, start); il.Emit(OpCodes.Ret); return w; }
 // A helper type that remembers something, with a protected block.
 static MethodDefinition Counter() { var t = new TypeDefinition("XingShuSamples", "Counter", TypeAttributes.NotPublic | TypeAttributes.Abstract | TypeAttributes.Sealed, game.TypeSystem.Object); game.Types.Add(t); var f = new FieldDefinition("_calls", FieldAttributes.Private | FieldAttributes.Static, game.TypeSystem.Int32); t.Fields.Add(f);
  var c = new MethodDefinition(".cctor", MethodAttributes.Private | MethodAttributes.Static | MethodAttributes.HideBySig | MethodAttributes.SpecialName | MethodAttributes.RTSpecialName, game.TypeSystem.Void); t.Methods.Add(c); var il = c.Body.GetILProcessor(); il.Emit(OpCodes.Ldc_I4, 40); il.Emit(OpCodes.Stsfld, f); il.Emit(OpCodes.Ret);
  var m = new MethodDefinition("Count", MethodAttributes.Static | MethodAttributes.Assembly, game.TypeSystem.Void); t.Methods.Add(m); il = m.Body.GetILProcessor(); var end = il.Create(OpCodes.Ret); var add = game.GetType("Log").Methods.Single(x => x.Name == "Add");
  var start = il.Create(OpCodes.Ldsfld, f); il.Append(start); il.Emit(OpCodes.Ldc_I4_1); il.Emit(OpCodes.Add); il.Emit(OpCodes.Stsfld, f); il.Emit(OpCodes.Ldsfld, f); il.Emit(OpCodes.Box, game.TypeSystem.Int32); il.Emit(OpCodes.Call, add); il.Emit(OpCodes.Leave, end); var handler = il.Create(OpCodes.Pop); il.Append(handler); il.Emit(OpCodes.Leave, end); il.Append(end);
  m.Body.ExceptionHandlers.Add(new ExceptionHandler(ExceptionHandlerType.Catch) { CatchType = game.TypeSystem.Object, TryStart = start, TryEnd = handler, HandlerStart = handler, HandlerEnd = end }); return m; }

 // The compiler of the real game writes a second number after that of a closure, and counts lambdas and awaits within it.
 static void Rename(string path) { var a = new Folder(Path.GetDirectoryName(Path.GetFullPath(path))).Read(path); foreach (var t in a.MainModule.GetTypes().Where(t => t.Name.StartsWith("<>c__DisplayClass") && !t.Name.Contains("__DisplayClass_"))) {
   t.Name += "_0"; int n = 0; foreach (var m in t.Methods.Where(m => m.Name.Contains(">b__"))) m.Name = m.Name.Substring(0, m.Name.IndexOf(">b__") + 4) + n++; }
  foreach (var t in a.MainModule.GetTypes().Where(t => t.Name.Contains(">d__"))) { int n = 1; foreach (var f in t.Fields.Where(f => f.Name.StartsWith("<>u__"))) f.Name = "<>u__" + n++; } Save(a, path); }

 // The ten changes the author's script made for the animation switch, on a program of the real game.
 static void Skip(string[] a) { var folder = new Folder(a[3]); var program = folder.Read(a[1]); game = program.MainModule; plugin = folder.Read(a[2]).MainModule; hooks = plugin.GetType("XingShuRuntime.Utilities.SkipAnimationRuntime");
  foreach (var pair in new[] { "get_RoleAnimatorSpeed ResolveRoleSpeed", "get_DiceAnimatorSpeed ResolveDiceSpeed", "get_EffectSpeed ResolveEffectSpeed", "get_OtherSpeed ResolvePerformSpeed" }.Select(p => p.Split(' '))) Returns(M("GameLogic.BattleConfig", pair[0]), H(pair[1]));
  Argument(M("Core.DelaySignalManager", "Delay", m => m.Parameters.Count == 2 && m.Parameters[0].ParameterType.FullName == "System.Int32"), H("ResolveDelayMs"));
  Argument(M("Core.DelaySignalManager", "Delay", m => m.Parameters.Count == 2 && m.Parameters[0].ParameterType.FullName == "System.TimeSpan"), H("ResolveDelayTimeSpan"));
  var play = M("UI.BattleVideoWindow", "PlayVideo", m => m.Parameters.Count == 6); var done = (GenericInstanceType)play.Parameters[2].ParameterType; var invoke = new MethodReference("Invoke", game.TypeSystem.Void, done) { HasThis = true };
  foreach (var p in done.ElementType.Resolve().Methods.Single(x => x.Name == "Invoke").Parameters) invoke.Parameters.Add(new ParameterDefinition(p.ParameterType));
  var result = (GenericInstanceType)play.ReturnType; var from = new GenericInstanceMethod(game.ImportReference(result.ElementType.Resolve().Module.Types.Single(t => t.FullName == "Cysharp.Threading.Tasks.UniTask").Methods.Single(m => m.Name == "FromResult" && m.HasGenericParameters && m.Parameters.Count == 1))); from.GenericArguments.Add(result.GenericArguments[0]);
  Start(play, first => { var none = I(OpCodes.Ldnull); return new[] { I(OpCodes.Call, H("ShouldSkipFullScreenVideo")), I(OpCodes.Brfalse, first), A(play, 2), I(OpCodes.Brfalse, none), A(play, 2), I(OpCodes.Ldnull), I(OpCodes.Ldc_I4_0), I(OpCodes.Callvirt, invoke), none, I(OpCodes.Call, from), I(OpCodes.Ret) }; });
  Guard(M("UI.FightWindow", "ShowFightVideo"), H("ShouldSkipBattleVideo")); Guard(M("Core.Unit.PlayBGVideoBehaviour", "OnBehaviourPlay"), H("ShouldSkipBattleVideo")); Guard(M("Core.Unit.BattleActor", "PlayStopped"), H("ShouldSkipBattleHitStop"));
  Save(program, a[4]); }
}'''


def run(*command):
    done = subprocess.run([str(c) for c in command], capture_output=True)
    if done.returncode:
        raise AssertionError((done.stdout + done.stderr).decode('utf8', 'replace'))
    return done.stdout.decode('utf8').replace('\r\n', '\n')


def build(folder, output, sources, references=(), defines='', target='library', options=()):
    files = []
    for index, source in enumerate(sources):
        if not isinstance(source, Path):
            path = folder / f'{Path(output).stem}{index}.cs'
            path.write_text(source, encoding='utf8', newline='\n')
            source = path
        files.append(source)
    (folder / output).parent.mkdir(parents=True, exist_ok=True)
    run(CSC, '/nologo', '/codepage:65001', '/utf8output', '/optimize+', '/nowarn:0649,0162,0414,1701,1702,1998', '/target:' + target, '/define:' + (defines or 'NONE'),
        f'/out:{folder / output}', *(f'/reference:{r}' for r in references), *options, *files)
    return folder / output


SKIP_PLUGIN = '''using System; namespace XingShuRuntime.Utilities { public static class SkipAnimationRuntime { public static bool On;
 public static float ResolveRoleSpeed(float speed) { return speed * 4; } public static float ResolveDiceSpeed(float speed) { return speed * 4; }
 public static float ResolveEffectSpeed(float speed) { return speed * 4; } public static float ResolvePerformSpeed(float speed) { return speed * 4; }
 public static int ResolveDelayMs(int time) { return On ? 0 : time; } public static TimeSpan ResolveDelayTimeSpan(TimeSpan time) { return On ? TimeSpan.Zero : time; }
 public static bool ShouldSkipFullScreenVideo() { return On; } public static bool ShouldSkipBattleVideo() { return On; } public static bool ShouldSkipBattleHitStop() { return On; } } }'''


# The author's own types can be of any kind, and refer to each other in a circle.
SHELF_SOURCE = '''using System; using System.Collections.Generic; using System.Linq; using System.Threading.Tasks;
namespace Game { public class Shop { public string Name = "shop"; public void Open(int count) {
#if PUBLISHED
 XingShuShelf.Fill(this, count);
#endif
 Console.Write(Name + " opens;"); } } }
#if PUBLISHED
static class XingShuShelf {
 interface IBox { string Text { get; } event Action Opened; void Open(); }
 enum Size : byte { Small, Large = 9 }
 struct Place { public int Row, Column; }
 abstract class Base { protected abstract string Kind(); public override string ToString() { return Kind(); } }
 sealed class Box<T> : Base, IBox, IEquatable<Box<T>> where T : class, new() {
  readonly List<T> all = new List<T> { new T() }; public event Action Opened; string IBox.Text { get { return Kind() + all.Count; } }
  public void Open() { if (Opened != null) Opened(); } protected override string Kind() { return typeof(T).Name; } public bool Equals(Box<T> other) { return other == this; } }
 static T Last<T>(IEnumerable<T> all) where T : IComparable<T> { return all.Max(); }
 static IEnumerable<int> Rows(int count) { for (int i = 0; i < count; i++) yield return i * 3; }
 static async Task<string> Name(Game.Shop shop) { await Task.FromResult(0); return shop.Name; }
 internal static void Fill(Game.Shop shop, int count) {
  var place = new Place { Row = Last(Rows(count)), Column = 1 }; IBox box = new Box<Shelves>(); string name = null;
  box.Opened += () => name = Name(shop).Result + box.Text; box.Open();
  XingShuRuntime.Utilities.Shelf.Note(name + " " + place.Row + place.Column + Size.Large + XingShuEven.Is(count) + ";"); }
 sealed class Shelves { }
}
static class XingShuEven { internal static bool Is(int n) { return n == 0 || XingShuOdd.Is(n - 1); } }
static class XingShuOdd { internal static bool Is(int n) { return n != 0 && XingShuEven.Is(n - 1); } }
#endif
'''


def build_harness(folder):
    for library in CECIL:
        shutil.copy2(library, folder)
    return build(folder, 'Harness.exe', [TOOLS / 'RuntimeAdapterHooks.cs', HARNESS], ['System.Web.Extensions.dll', 'netstandard.dll', *CECIL], target='exe')


def short(names):
    """Type::Method without parameters; closures and state machines without their number."""
    return sorted(re.sub(r'(d__|DisplayClass)\d+(_0)?', r'\1', n.split(' ', 1)[-1].split('(')[0]) for n in names)


class SmallPrograms(unittest.TestCase):
    maxDiff = None

    @classmethod
    def setUpClass(cls):
        cls.temp = tempfile.TemporaryDirectory(prefix='xingshu-hooks-tests-')
        cls.root = Path(cls.temp.name)
        cls.harness = build_harness(cls.root)
        cls.library = build(cls.root, 'Lib.dll', [LIBRARY])
        cls.old = cls.build_game('old', 'OLD')
        cls.plugin = build(cls.root, f'old/{PLUGIN}.dll', [PLUGIN_SOURCE], [cls.old, cls.library])
        cls.published = cls.patch(cls.old, 'published')

    @classmethod
    def tearDownClass(cls):
        cls.temp.cleanup()

    @classmethod
    def build_game(cls, name, defines='', source=GAME_SOURCE):
        game = build(cls.root, f'{name}/{GAME}.dll', [source], [cls.library], defines)
        shutil.copy2(cls.library, game.parent)
        run(cls.harness, 'rename', game)
        return game

    @classmethod
    def patch(cls, game, name, *left_out):
        """What the author would publish for this version."""
        output = cls.root / name / f'{GAME}.dll'
        run(cls.harness, 'sample', game, cls.root / f'old/{PLUGIN}.dll', cls.root, output, *left_out)
        shutil.copy2(cls.library, output.parent)
        return output

    def carry(self, game, name, *methods, published=None, plugin=None, unsafe=(), programs=None):
        output = self.root / name / f'{GAME}.dll'
        result = json.loads(run(self.harness, 'carry', game, published or self.published, plugin or self.plugin, programs or self.root, output, '|'.join(unsafe), *methods))
        self.assertEqual(sorted(result['installed'] + list(result['failed'])), sorted(set(result['asked'])))
        return result, output

    def compare(self, first, second):
        return json.loads(run(self.harness, 'compare', first, second))

    def assertSame(self, first, second):
        difference = self.compare(first, second)
        self.assertEqual({k: v for k, v in difference.items() if v and k != 'forms'}, {})

    def play(self, game):
        for file in (self.library, self.plugin):
            if file.parent != game.parent:
                shutil.copy2(file, game.parent)
        runner = build(game.parent, 'Runner.exe', [RUNNER], [game, game.parent / f'{PLUGIN}.dll', self.library], target='exe')
        return run(runner)

    def test_the_same_game(self):
        result, output = self.carry(self.old, 'same')
        self.assertEqual(result['failed'], {})
        self.assertEqual(result['changed'], {})
        self.assertEqual(result['references'], [PLUGIN])
        self.assertSame(output, self.published)
        self.assertEqual(self.play(output), self.play(self.published))
        self.assertNotEqual(self.play(output), self.play(self.old))

    def check(self, name, defines, *left_out, failed=()):
        """All that fits is what the author would have published for that version, the rest is as the game had it."""
        game = self.build_game(name, defines)
        expected = self.patch(game, name + '-expected', *left_out)
        result, output = self.carry(game, name + '-carried')
        self.assertEqual(short(result['failed']), sorted(failed), result['failed'])
        self.assertSame(output, expected)
        played = self.play(output)
        self.assertEqual(played, self.play(expected))
        self.assertIn('<', played)
        return result

    def test_other_numbers_for_closures_and_async_methods(self):
        self.assertEqual(self.check('shift', 'SHIFT')['changed'], {})

    def test_changes_far_away(self):
        result = self.check('far', 'SHIFT;FAR')
        self.assertEqual(short(result['changed']), ['Game.Movie::Hide', 'Game.Movie::Play', 'Game.Panel/<>c__DisplayClass::<Show>b__0', 'Game.Panel::OnClick', 'Game.Replies::OnRound',
                                                    'Game.Routes::Go', 'Game.Routes::Grown', 'Game.Speeds::get_Role', 'Game.Turn::Begin'])

    def test_blocks_in_another_order(self):
        self.assertEqual(short(self.check('moved', 'MOVED')['changed']), ['Game.Panel::OnClick'])

    def test_changes_right_there(self):
        # What goes in front of everything or in front of every return needs no surroundings.
        result = self.check('near', 'SHIFT;NEAR', 'turn', 'click', 'found', 'dropped', failed=['Game.Panel::OnClick', 'Game.Routes::Dropped', 'Game.Turn::Begin'])
        self.assertEqual(short(result['changed']), ['Game.Movie::Play', 'Game.Replies::OnRound', 'Game.Routes::Grown', 'Game.Speeds::get_Role'])
        reasons = {short([k])[0]: v for k, v in result['failed'].items()}
        self.assertIn('Game.Camera::System.Void Move', reasons['Game.Panel::OnClick'])
        self.assertIn('dropped', reasons['Game.Routes::Dropped'])
        self.assertIn('just before', reasons['Game.Turn::Begin'])

    def test_another_place_of_the_same_kind(self):
        result = self.check('again', 'AGAIN', 'turn', 'click', 'found', failed=['Game.Panel::OnClick', 'Game.Turn::Begin'])
        self.assertTrue(all('another place' in reason for reason in result['failed'].values()), result['failed'])

    def test_another_protected_block(self):
        result = self.check('block', 'BLOCK', 'close', failed=['Game.Movie::Close'])
        self.assertIn('protected blocks', *result['failed'].values())

    def test_an_inherited_field_is_another_one(self):
        result = self.check('parent', 'PARENT', 'click', 'found', failed=['Game.Panel::OnClick'])
        self.assertIn('no longer has', *result['failed'].values())

    def test_plugin_methods_that_do_not_work_or_do_not_exist(self):
        hooks = 'XingShuRuntime.Utilities.Hooks::'
        # Any of them would fail in the middle of the game's own code, even one that is only told something.
        result, output = self.carry(self.old, 'unsafe', unsafe=[f'System.Single {hooks}Scale(System.Single)', f'System.Void {hooks}SeeRound(Game.Message)',
                                                                f'System.Void {hooks}Jump(Game.Camera,System.Int32)', 'System.Void XingShuRuntime.Utilities.Replacement::.ctor(System.Single,System.Action)'])
        self.assertEqual(short(result['failed']), ['Game.Panel::OnClick', 'Game.Replies::OnRound', 'Game.Routes::Dropped', 'Game.Speeds::get_Role', 'Game.Timers::Hero',
                                                   'Game.Timers::Skin', 'Game.Turn::Begin'])
        self.assertTrue(all('no longer works' in reason for reason in result['failed'].values()))
        self.assertSame(output, self.patch(self.old, 'unsafe-expected', 'click', 'found', 'round', 'dropped', 'turn', 'timers', 'counter', 'role'))

        plugin = build(self.root, f'other/{PLUGIN}.dll', [PLUGIN_SOURCE], [self.old, self.library], 'OTHER')
        result, output = self.carry(self.old, 'other-carried', plugin=plugin)
        self.assertEqual(short(result['failed']), ['Game.Panel::OnClick', 'Game.Panel::Status', 'Game.Replies::OnGold'])
        self.assertTrue(all('The plugin has no' in reason for reason in result['failed'].values()), result['failed'])
        self.assertSame(output, self.patch(self.old, 'other-expected', 'click', 'found', 'status', 'gold'))

    def test_members_of_other_programs(self):
        # The engine is compiled into the game and cannot be looked at: only what the game already uses is certain.
        nothing = self.root / 'nothing'
        nothing.mkdir()
        result, output = self.carry(self.old, 'unknown', programs=nothing)
        self.assertEqual(short(result['failed']), ['Game.Timers::Hero', 'Game.Timers::Skin'])
        self.assertTrue(all('Cannot tell' in reason and 'Stop' in reason for reason in result['failed'].values()), result['failed'])
        expected = self.patch(self.old, 'unknown-expected', 'timers', 'counter')
        self.assertSame(output, expected)
        build(self.root, 'changed/Lib.dll', [LIBRARY.replace('void Stop()', 'void Halt()')])
        result, output = self.carry(self.old, 'changed-carried', programs=self.root / 'changed')
        self.assertEqual(short(result['failed']), ['Game.Timers::Hero', 'Game.Timers::Skin'])
        self.assertTrue(all('Lib no longer has' in reason for reason in result['failed'].values()), result['failed'])
        self.assertSame(output, expected)

    def test_carrying_twice_changes_nothing(self):
        first = self.carry(self.old, 'once')[1]
        result, second = self.carry(first, 'twice')
        self.assertEqual((result['failed'], result['changed'], result['references']), ({}, {}, []))
        self.assertSame(first, second)
        # With the game changed as well.
        first = self.carry(self.build_game('far-again', 'SHIFT;FAR'), 'far-once')[1]
        result, second = self.carry(first, 'far-twice')
        # The game now returns in more places than the author knew. Not recognised, but nothing is added a second time.
        self.assertEqual((short(result['failed']), result['changed']), (['Game.Speeds::get_Role'], {}))
        self.assertIn('already has other code of the plugin', *result['failed'].values())
        self.assertSame(first, second)

    def test_helpers_that_are_there_already(self):
        # One of two was added before, and got the first number.
        partly = self.patch(self.old, 'partly', 'Hero')
        result, output = self.carry(partly, 'partly-carried')
        self.assertEqual(result['failed'], {})
        self.assertEqual(self.play(output), self.play(self.published))
        difference = self.compare(partly, output)
        self.assertEqual((short(difference['changed']), short(difference['second'])), (['Game.Timers::Hero'], ['XingShuSampleTimer::Register1']))

    def test_helpers_of_any_kind(self):
        folder = self.root / 'shelf'
        plugin = build(folder.parent, f'shelf/{PLUGIN}.dll', ['namespace XingShuRuntime.Utilities { public static class Shelf { public static void Note(string text) { System.Console.Write(text); } } }'])
        game = build(self.root, f'shelf/{GAME}.dll', [SHELF_SOURCE])
        published = build(self.root, f'shelf-published/{GAME}.dll', [SHELF_SOURCE], [plugin], 'PUBLISHED')
        result, output = self.carry(game, 'shelf-carried', published=published, plugin=plugin)
        self.assertEqual(result['failed'], {})
        shutil.copy2(plugin, output.parent)
        runner = build(output.parent, 'Runner.exe', ['static class Runner { static void Main() { new Game.Shop().Open(4); } }'], [output], target='exe')
        self.assertEqual(run(runner), 'shopShelves1 91LargeTrue;shop opens;')
        # It is recognised the next time.
        result, again = self.carry(output, 'shelf-twice', published=published, plugin=plugin)
        self.assertEqual((result['failed'], result['changed']), ({}, {}))
        self.assertSame(output, again)
        # The reason says which part of it does not fit.
        plugin = build(self.root, f'shelf-other/{PLUGIN}.dll', ['namespace XingShuRuntime.Utilities { public static class Shelf { } }'])
        result, output = self.carry(game, 'shelf-unfit', published=published, plugin=plugin)
        self.assertIn('XingShuShelf::Fill', *result['failed'].values())
        self.assertIn('Shelf::Note', *result['failed'].values())
        self.assertSame(output, game)

    def test_unknown_and_unrelated_methods(self):
        result, output = self.carry(self.old, 'unknown-names', 'System.Void Game.Nothing::Here()', 'System.Void Game.Camera::Move(System.Int32)', 'System.Void Game.Replies::OnGold(Game.Message)')
        self.assertEqual(short(result['failed']), ['Game.Camera::Move', 'Game.Nothing::Here'])
        self.assertEqual(short(self.compare(self.old, output)['changed']), ['Game.Replies::OnGold'])


@unittest.skipUnless(MATERIAL, 'XINGSHU_ADAPT_MATERIAL is not set')
class RealPackages(unittest.TestCase):
    maxDiff = None
    TIMER = 'UI.RoomHeroPanel::RefreshChoiceHero'
    EXPRESSION = 'UI.UIExpression_Com_ExpressionItem::RefreshInfo'

    @classmethod
    def setUpClass(cls):
        cls.temp = tempfile.TemporaryDirectory(prefix='xingshu-hooks-real-')
        cls.root = Path(cls.temp.name)
        cls.material = Path(MATERIAL)
        cls.harness = build_harness(cls.root)

    @classmethod
    def tearDownClass(cls):
        cls.temp.cleanup()

    def carry(self, version, published, name):
        folder, output = self.material / 'games' / version, self.root / name / version / f'{GAME}.dll'
        result = json.loads(run(self.harness, 'carry', folder / f'{GAME}.dll', published / f'{GAME}.dll', published / f'{PLUGIN}.dll', folder, output, ''))
        self.assertEqual(sorted(result['installed'] + list(result['failed'])), sorted(result['asked']))
        return result, output

    def compare(self, first, second):
        return json.loads(run(self.harness, 'compare', first, second))

    def test_the_same_version_is_what_the_author_published(self):
        published = self.material / 'published'
        result, output = self.carry('232', published, 'same')
        self.assertEqual((result['failed'], result['changed']), ({}, {}))
        # r9.02 changes 30 methods, later packages more.
        self.assertGreaterEqual(len(result['installed']), 30)
        difference = self.compare(output, published / f'{GAME}.dll')
        # The entry is installed by RuntimeAdapter.cs.
        self.assertEqual((short(difference['changed']), difference['stack'], difference['first'], difference['types']), (['Core.GameManager::GameStart'], [], [], ['XingShu.XingShuUpdatedBootstrap']))
        self.assertLess(result['milliseconds'], 2000)

    def test_other_versions(self):
        for version, missing in (('160', []), ('152', []), ('150', []), ('026', [self.TIMER]), ('3.2.0', [self.TIMER, self.EXPRESSION])):
            with self.subTest(version=version):
                if not (self.material / 'games' / version).is_dir():
                    self.skipTest('No programs of ' + version)
                result, output = self.carry(version, self.material / 'published', 'other')
                self.assertEqual(short(result['failed']), missing, result['failed'])
                self.assertLess(result['milliseconds'], 2000)
                # Nothing but the named methods is touched, and those that failed are not.
                difference = self.compare(self.material / 'games' / version / f'{GAME}.dll', output)
                self.assertEqual(short(difference['changed']), short(result['installed']))
                self.assertEqual((difference['forms'], difference['first'], difference['types']), ([], [], ['XingShuPingTimer', 'XingShuDecisionTimer']))

    def test_changes_the_author_added_later(self):
        """Ten changes no list here knows, made on one version by the author's own rules and carried to the others."""
        plugin = build(self.root, f'skip/{PLUGIN}.dll', [SKIP_PLUGIN])
        def patch(version):
            folder, output = self.material / 'games' / version, self.root / 'skip' / version / f'{GAME}.dll'
            run(self.harness, 'skip', folder / f'{GAME}.dll', plugin, folder, output)
            shutil.copy2(plugin, output.parent)
            return output
        published = patch('232').parent
        for library in (self.material / 'games/232').glob('*.dll'):
            if library.name != f'{GAME}.dll':
                shutil.copy2(library, published)
        for version in ('232', '160', '150', '3.2.0'):
            with self.subTest(version=version):
                if not (self.material / 'games' / version).is_dir():
                    self.skipTest('No programs of ' + version)
                result, output = self.carry(version, published, 'skipped')
                self.assertEqual((len(result['installed']), result['failed']), (10, {}))
                difference = self.compare(output, patch(version))
                self.assertEqual({k: v for k, v in difference.items() if v}, {})


if __name__ == '__main__':
    unittest.main()
