using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Text;
using System.Web.Script.Serialization;
using Mono.Cecil;
using Mono.Cecil.Cil;
using Mono.Cecil.Rocks;

// Moves the published plugin onto the game program that is installed right now.
// Written in C# 5: the launcher build and the tests both use the compiler that ships with Windows.
internal static class Program
{
    private static int Main(string[] args)
    {
        AppDomain.CurrentDomain.AssemblyResolve += LoadEmbedded;
        try
        {
            if (args.Length != 1) throw new ArgumentException("Usage: XingShuRuntimeAdapter.exe <work folder>");
            Run(Path.GetFullPath(args[0]));
            return 0;
        }
        catch (Exception ex)
        {
            // The launcher reads this as UTF-8, whatever the code page of the player's console is.
            using (var error = new StreamWriter(Console.OpenStandardError(), new UTF8Encoding(false))) error.WriteLine(ex);
            return 1;
        }
    }

    // Cecil has to be resolvable before the first method that mentions it is compiled.
    [MethodImpl(MethodImplOptions.NoInlining)]
    private static void Run(string folder) { RuntimeAdapter.Run(folder); }

    private static System.Reflection.Assembly LoadEmbedded(object sender, ResolveEventArgs args)
    {
        using (var stream = typeof(Program).Assembly.GetManifestResourceStream(new System.Reflection.AssemblyName(args.Name).Name + ".dll"))
        {
            if (stream == null) return null;
            var bytes = new byte[stream.Length];
            for (int read = 0; read < bytes.Length;)
            {
                int count = stream.Read(bytes, read, bytes.Length - read);
                if (count == 0) throw new EndOfStreamException(args.Name);
                read += count;
            }
            return System.Reflection.Assembly.Load(bytes);
        }
    }
}

// The answer is "cannot be done", as opposed to something going wrong in this program.
internal sealed class RefusedException : Exception
{
    internal readonly string Reason;
    internal RefusedException(string reason, string detail) : base(detail) { Reason = reason; }
}

// One change to the game program does not find what it expects.
internal sealed class AnchorException : Exception
{
    internal AnchorException(string message) : base(message) { }
}

// Looks only at what the bundle carries. Cecil's own resolver would fall back to the .NET Framework of this PC.
internal sealed class BundleResolver : IAssemblyResolver
{
    private readonly string _folder;
    private readonly Dictionary<string, AssemblyDefinition> _loaded = new Dictionary<string, AssemblyDefinition>(StringComparer.Ordinal);

    internal BundleResolver(string folder) { _folder = folder; }

    internal AssemblyDefinition Read(byte[] bytes)
    {
        var assembly = AssemblyDefinition.ReadAssembly(new MemoryStream(bytes, false), new ReaderParameters { AssemblyResolver = this });
        _loaded[assembly.Name.Name] = assembly;
        return assembly;
    }

    public AssemblyDefinition Resolve(AssemblyNameReference name) { return Resolve(name, null); }

    public AssemblyDefinition Resolve(AssemblyNameReference name, ReaderParameters parameters)
    {
        AssemblyDefinition assembly;
        if (_loaded.TryGetValue(name.Name, out assembly)) return assembly;
        string path = Path.Combine(_folder, name.Name + ".dll");
        if (!File.Exists(path)) throw new AssemblyResolutionException(name);
        return Read(File.ReadAllBytes(path));
    }

    // The engine's own programs are compiled into the game, so the bundle does not carry them. To write back a
    // default value of one of their enums Cecil wants to look up its number type, which the value itself tells.
    internal void AddMissingEnums(ModuleDefinition module)
    {
        foreach (var type in RuntimeAdapter.AllTypes(module.Types))
        {
            foreach (var field in type.Fields.Where(f => f.HasConstant)) AddMissingEnum(field.FieldType, field.Constant);
            foreach (var property in type.Properties.Where(p => p.HasConstant)) AddMissingEnum(property.PropertyType, property.Constant);
            foreach (var parameter in type.Methods.SelectMany(m => m.Parameters).Where(p => p.HasConstant))
                AddMissingEnum(parameter.ParameterType, parameter.Constant);
        }
    }

    private void AddMissingEnum(TypeReference type, object value)
    {
        if (value == null || value is string) return;
        var generic = type as GenericInstanceType;
        if (generic != null && generic.ElementType.FullName == "System.Nullable`1") type = generic.GenericArguments[0];
        else if (type is TypeSpecification) type = type.GetElementType();
        var scope = type.Scope as AssemblyNameReference;
        if (scope == null || type.IsPrimitive || File.Exists(Path.Combine(_folder, scope.Name + ".dll"))) return;
        AssemblyDefinition assembly;
        if (!_loaded.TryGetValue(scope.Name, out assembly))
        {
            assembly = AssemblyDefinition.CreateAssembly(new AssemblyNameDefinition(scope.Name, scope.Version), scope.Name, ModuleKind.Dll);
            _loaded[scope.Name] = assembly;
        }
        var module = assembly.MainModule;
        var stub = StandIn(module, type);
        if (stub.HasFields) return;
        stub.BaseType = new TypeReference("System", "Enum", module, module.TypeSystem.CoreLibrary, false);
        stub.Fields.Add(new FieldDefinition("value__", FieldAttributes.Public | FieldAttributes.SpecialName | FieldAttributes.RTSpecialName,
            NumberType(module.TypeSystem, value)));
    }

    private static TypeReference NumberType(TypeSystem types, object value)
    {
        switch (Type.GetTypeCode(value.GetType()))
        {
            case TypeCode.SByte: return types.SByte;
            case TypeCode.Byte: return types.Byte;
            case TypeCode.Int16: return types.Int16;
            case TypeCode.UInt16: return types.UInt16;
            case TypeCode.UInt32: return types.UInt32;
            case TypeCode.Int64: return types.Int64;
            case TypeCode.UInt64: return types.UInt64;
            default: return types.Int32;
        }
    }

    private static TypeDefinition StandIn(ModuleDefinition module, TypeReference type)
    {
        var siblings = type.DeclaringType == null ? module.Types : StandIn(module, type.DeclaringType).NestedTypes;
        var found = siblings.FirstOrDefault(t => t.Name == type.Name && t.Namespace == type.Namespace);
        if (found != null) return found;
        found = new TypeDefinition(type.Namespace, type.Name, type.DeclaringType == null ? TypeAttributes.Public : TypeAttributes.NestedPublic);
        siblings.Add(found);
        return found;
    }

    public void Dispose() { }
}

internal static class RuntimeAdapter
{
    private const string BootstrapType = "XingShu.XingShuUpdatedBootstrap";
    private const string ProfilesConstant = "CANONICAL_PROFILES_JSON";
    // Other plugins put their own types or references into the game program as well.
    private static readonly string[] ForeignPrefixes = { "XingShu", "APX", "CesiumLoader" };

    private sealed class Skipped
    {
        internal string Id, Detail;
        // The plugin members that are not called now, and the modules known to need them, if any are known.
        internal string[] Hooks = new string[0], Modules;
    }

    internal static void Run(string folder)
    {
        var json = new JavaScriptSerializer { MaxJsonLength = int.MaxValue };
        var job = json.Deserialize<Dictionary<string, object>>(File.ReadAllText(Path.Combine(folder, "job.json"), Encoding.UTF8));
        if (!Equals(job["formatVersion"], 1)) throw new InvalidDataException("Unknown job format");
        string outGame = Path.Combine(folder, Text(job, "outGame")), outPlugin = Path.Combine(folder, Text(job, "outPlugin"));
        string resultPath = Path.Combine(folder, "result.json");
        // Never leave the answer or the programs of an earlier run behind.
        foreach (string old in new[] { outGame, outPlugin, resultPath }) if (File.Exists(old)) File.Delete(old);

        Dictionary<string, object> result;
        try { result = Adapt(folder, job, outGame, outPlugin); }
        catch (RefusedException ex)
        {
            result = Result(false, ex.Reason, ex.Message, new RuntimeAdapterCompat.Outcome(), new string[0], new List<Skipped>());
        }
        File.WriteAllText(resultPath, json.Serialize(result), new UTF8Encoding(false));
    }

    private static string Text(IDictionary<string, object> values, string key)
    {
        object value;
        return values.TryGetValue(key, out value) ? value as string : null;
    }

    private static Dictionary<string, object> Result(bool ok, string reason, string detail,
        RuntimeAdapterCompat.Outcome compat, IEnumerable<string> paused, List<Skipped> skipped)
    {
        return new Dictionary<string, object>
        {
            { "formatVersion", 1 }, { "ok", ok }, { "reason", reason }, { "detail", detail },
            { "pausedModules", paused.ToArray() },
            { "skippedPatches", skipped.Select(s => new Dictionary<string, object> { { "id", s.Id }, { "detail", s.Detail } }).ToArray() },
            { "missing", (compat.Missing ?? new List<string>()).ToArray() },
            { "neutralized", (compat.Neutralized ?? new List<string>()).ToArray() },
            { "warnings", (compat.Warnings ?? new List<string>()).ToArray() }
        };
    }

    private static Dictionary<string, object> Adapt(string folder, Dictionary<string, object> job, string outGame, string outPlugin)
    {
        string references = Path.Combine(folder, Text(job, "references"));
        string basePath = Path.Combine(folder, Text(job, "baseGame"));
        var game = ReadInput(new BundleResolver(references), Path.Combine(folder, Text(job, "game")));
        string foreign = FindForeign(game.MainModule, references);
        if (foreign != null) throw new RefusedException("already-modified", foreign);
        var baseGame = ReadInput(new BundleResolver(Path.GetDirectoryName(basePath)), basePath);
        // The plugin is read against the new game program, so everything it resolves is the new version.
        var plugin = ReadInput((BundleResolver)game.MainModule.AssemblyResolver, Path.Combine(folder, Text(job, "plugin")));

        string metadata = Text(job, "metadata");
        var compat = RuntimeAdapterCompat.Apply(plugin, game, baseGame, references, string.IsNullOrEmpty(metadata) ? null : metadata);
        if (compat.CoreBroken) return Result(false, "core-broken", compat.Detail, compat, new string[0], new List<Skipped>());

        var skipped = new List<Skipped>();
        object profile;
        if (job.TryGetValue("profile", out profile) && profile != null)
        {
            string problem = WriteProfile(plugin.MainModule, (IDictionary<string, object>)profile);
            if (problem != null)
            {
                skipped.Add(new Skipped { Id = "platform-profile", Detail = problem, Modules = new string[0] });
                compat.Warnings.Add("the plugin may not recognise this game channel: " + problem);
            }
        }

        string entry = InstallBootstrap(game.MainModule, baseGame.MainModule, plugin.MainModule, compat);
        var published = new PluginUse(baseGame.MainModule, plugin.Name.Name);
        var patches = new GamePatches(game.MainModule, plugin.MainModule, compat.Unsafe).All().ToArray();
        foreach (var patch in patches) Install(patch, published, game.MainModule, compat, skipped);
        var reasons = CarryTheRest(game.MainModule, plugin.MainModule, published, patches, compat, skipped);
        DropUnusedReference(game.MainModule, plugin.Name.Name);

        var current = new PluginUse(game.MainModule, plugin.Name.Name);
        AddMissingCalls(published.Calls, current.Calls, patches, reasons, skipped);
        foreach (var users in current.Users)
            compat.Warnings.AddRange(published.Extra(published.Of(users.Key), users.Value, game.MainModule).Select(m => "the published game program does not use " + users.Key + " in " + m));
        var paused = (compat.PausedModules ?? new List<string>()).ToList();
        var toPause = new List<string>();
        foreach (var skip in skipped)
        {
            var modules = RuntimeAdapterCompat.Losing(compat, skip.Hooks, skip.Modules);
            if (modules.Length == 0 && (skip.Modules == null || skip.Modules.Length > 0)) compat.Warnings.Add("no module is known to need this: " + skip.Detail);
            toPause.AddRange(modules.Where(id => !paused.Contains(id) && !toPause.Contains(id)));
        }
        if (toPause.Count > 0) RuntimeAdapterCompat.PauseModules(plugin, toPause);
        paused.AddRange(toPause);
        RuntimeAdapterCompat.AddStandIns(game, compat);

        byte[] gameBytes = Write(game), pluginBytes;
        try { pluginBytes = Write(plugin); }
        // A default value of an enum that is gone.
        catch (ResolutionException ex) { throw new RefusedException("core-broken", ex.Message); }
        Verify(references, gameBytes, pluginBytes, entry, current.Calls, paused);
        foreach (string path in new[] { outGame, outPlugin }) Directory.CreateDirectory(Path.GetDirectoryName(path));
        File.WriteAllBytes(outGame, gameBytes);
        File.WriteAllBytes(outPlugin, pluginBytes);
        return Result(true, null, null, compat, paused, skipped);
    }

    private static AssemblyDefinition ReadInput(BundleResolver resolver, string path)
    {
        byte[] bytes = File.ReadAllBytes(path);
        try { return resolver.Read(bytes); }
        // Cecil reports damaged files with whatever exception the damage happens to cause.
        catch (Exception ex) { throw new RefusedException("unreadable", Path.GetFileName(path) + ": " + ex.Message); }
    }

    private static byte[] Write(AssemblyDefinition assembly)
    {
        // Without symbols Cecil also drops the debug entry that names a path on the build machine.
        ((BundleResolver)assembly.MainModule.AssemblyResolver).AddMissingEnums(assembly.MainModule);
        using (var stream = new MemoryStream())
        {
            assembly.Write(stream);
            return stream.ToArray();
        }
    }

    private static bool IsForeign(string name)
    {
        return ForeignPrefixes.Any(prefix => name.StartsWith(prefix, StringComparison.Ordinal));
    }

    private static string FindForeign(ModuleDefinition module, string folder)
    {
        string file = Directory.GetFiles(folder, "*.dll").Select(Path.GetFileName).FirstOrDefault(IsForeign);
        if (file != null) return "program " + file;
        var reference = module.AssemblyReferences.FirstOrDefault(r => IsForeign(r.Name));
        if (reference != null) return "reference " + reference.Name;
        var type = module.Types.FirstOrDefault(t => IsForeign(t.FullName));
        if (type != null) return "type " + type.FullName;
        // Some only leave the name of their type behind and look it up while the game runs.
        string text = AllTypes(module.Types).SelectMany(t => t.Methods).Where(m => m.HasBody).SelectMany(m => m.Body.Instructions)
            .Where(i => i.OpCode.Code == Code.Ldstr).Select(i => (string)i.Operand)
            .FirstOrDefault(t => IsForeign(t) && t.Contains("."));
        return text == null ? null : "text " + text;
    }

    internal static IEnumerable<TypeDefinition> AllTypes(IEnumerable<TypeDefinition> types)
    {
        foreach (var type in types)
        {
            yield return type;
            foreach (var nested in AllTypes(type.NestedTypes)) yield return nested;
        }
    }

    // Returns what is wrong, or null when the table and every compiled-in copy of it were changed.
    private static string WriteProfile(ModuleDefinition plugin, IDictionary<string, object> profile)
    {
        var constants = AllTypes(plugin.Types).SelectMany(t => t.Fields)
            .Where(f => f.Name == ProfilesConstant && f.HasConstant && f.Constant is string).ToArray();
        if (constants.Length != 1) return "Expected one " + ProfilesConstant + ", found " + constants.Length;
        string old = (string)constants[0].Constant, changed;
        try { changed = ProfileTable.Replace(old, profile); }
        catch (FormatException ex) { return ex.Message; }
        var copies = AllTypes(plugin.Types).SelectMany(t => t.Methods).Where(m => m.HasBody)
            .SelectMany(m => m.Body.Instructions).Where(i => i.OpCode.Code == Code.Ldstr && (string)i.Operand == old).ToArray();
        if (copies.Length == 0) return ProfilesConstant + " is not used anywhere";
        constants[0].Constant = changed;
        foreach (var copy in copies) copy.Operand = changed;
        return null;
    }

    // Returns the full name of the method that the game calls first now.
    private static string InstallBootstrap(ModuleDefinition game, ModuleDefinition baseGame, ModuleDefinition plugin, RuntimeAdapterCompat.Outcome compat)
    {
        var entry = FindEntry(game, baseGame);
        if (entry == null) throw new RefusedException("core-broken", "The published game program has no " + BootstrapType);
        var starts = Starts(game);
        if (starts.Length != 1) throw new RefusedException("entry-missing", "Expected one Core.GameManager.GameStart, found " + starts.Length);
        var own = new HashSet<TypeDefinition>(game.Types);
        string problem;
        var copy = RuntimeAdapterHooks.CarryEntry(game, baseGame, plugin, entry, out problem);
        if (problem == null)
        {
            // Nothing would catch it when this one fails, and the game would not start.
            var gaps = RuntimeAdapterCompat.EngineGaps(compat, game, game.Types.Where(t => !own.Contains(t)).SelectMany(Mentions));
            if (gaps.Count > 0) problem = entry.DeclaringType.FullName + " uses what the game no longer has: " + string.Join("; ", gaps);
        }
        if (problem != null) throw new RefusedException("core-broken", problem);
        var body = starts[0].Body;
        body.GetILProcessor().InsertBefore(body.Instructions[0], Instruction.Create(OpCodes.Call, copy));
        return copy.FullName;
    }

    private static MethodDefinition[] Starts(ModuleDefinition game)
    {
        var manager = game.GetType("Core.GameManager");
        return manager == null ? new MethodDefinition[0] : manager.Methods.Where(m => m.Name == "GameStart" && m.HasBody).ToArray();
    }

    // What the published game calls first, whatever its name is, unless that is something of the game itself.
    private static MethodDefinition FindEntry(ModuleDefinition game, ModuleDefinition baseGame)
    {
        var starts = Starts(baseGame);
        var first = starts.Length != 1 ? null : starts[0].Body.Instructions[0];
        var entry = first != null && first.OpCode.Code == Code.Call ? first.Operand as MethodDefinition : null;
        if (entry != null && IsEntry(entry) && game.GetType(entry.DeclaringType.FullName) == null) return entry;
        var type = baseGame.GetType(BootstrapType);
        return type == null ? null : type.Methods.FirstOrDefault(m => m.Name == "InstallOnce" && IsEntry(m));
    }

    private static bool IsEntry(MethodDefinition method)
    {
        return method.IsStatic && method.Parameters.Count == 0 && method.HasBody && method.ReturnType.FullName == "System.Void";
    }

    // Everything a type needs to be loaded and run.
    internal static IEnumerable<MemberReference> Mentions(TypeDefinition type)
    {
        return new MemberReference[] { type.BaseType }.Concat(type.Interfaces.Select(i => i.InterfaceType)).Concat(type.Fields.Select(f => f.FieldType))
            .Concat(type.Methods.SelectMany(Mentions)).Concat(type.NestedTypes.SelectMany(Mentions)).Where(m => m != null);
    }

    private static IEnumerable<MemberReference> Mentions(MethodDefinition method)
    {
        var signature = new MemberReference[] { method.ReturnType }.Concat(method.Parameters.Select(p => p.ParameterType)).Concat(method.Overrides);
        return !method.HasBody ? signature : signature.Concat(method.Body.Variables.Select(v => v.VariableType)).Concat(method.Body.ExceptionHandlers.Select(h => h.CatchType))
            .Concat(method.Body.Instructions.Select(i => i.Operand as MemberReference));
    }

    // Puts in one of the changes known here, as long as the author still makes it in the same places.
    private static void Install(GamePatch patch, PluginUse published, ModuleDefinition game, RuntimeAdapterCompat.Outcome compat, List<Skipped> skipped)
    {
        if (!published.Calls.Keys.Any(k => patch.Hooks.Any(h => IsHook(h, k))))
        {
            compat.Warnings.Add(patch.Id + " is left out, the published game program does not use " + string.Join(", ", patch.Hooks));
            return;
        }
        var undo = new Undo();
        try
        {
            patch.Apply(undo);
            var unused = published.Unused(undo.Added());
            if (unused.Length > 0) throw new AnchorException("The published game program does not use " + string.Join(", ", unused));
            var gaps = RuntimeAdapterCompat.EngineGaps(compat, game, undo.Added());
            if (gaps.Count > 0) throw new AnchorException("The game no longer has " + string.Join("; ", gaps));
            var extra = published.Extra(published.Of(patch), undo.Methods.Select(m => m.FullName), game);
            if (extra.Count > 0) throw new AnchorException("The published game program does not do this in " + string.Join(", ", extra));
        }
        catch (Exception ex)
        {
            // Whatever the reason, this change is left out as a whole and the others still go in.
            undo.Restore();
            skipped.Add(new Skipped { Id = patch.Id, Hooks = patch.Hooks, Modules = patch.Modules,
                Detail = ex is AnchorException ? ex.Message : ex.GetType().Name + ": " + ex.Message });
        }
    }

    private static bool IsHook(string hook, string member)
    {
        return hook == member || hook.EndsWith("::*") && member.StartsWith(hook.Substring(0, hook.Length - 1), StringComparison.Ordinal);
    }

    // When every change was left out nothing in the game program needs the plugin, and it must not ask for it.
    private static void DropUnusedReference(ModuleDefinition game, string plugin)
    {
        if (PluginCalls(game, plugin).Count > 0) return;
        foreach (var reference in game.AssemblyReferences.Where(r => r.Name == plugin).ToArray()) game.AssemblyReferences.Remove(reference);
    }

    // Plugin member -> the methods of the game program that use it.
    private static Dictionary<string, HashSet<string>> PluginCalls(ModuleDefinition game, string plugin)
    {
        var result = new Dictionary<string, HashSet<string>>(StringComparer.Ordinal);
        foreach (var method in AllTypes(game.Types).SelectMany(t => t.Methods).Where(m => m.HasBody))
            foreach (var instruction in method.Body.Instructions)
            {
                var member = instruction.Operand as MemberReference;
                if (!IsOf(member, plugin)) continue;
                HashSet<string> users;
                if (!result.TryGetValue(MemberKey(member), out users)) result[MemberKey(member)] = users = new HashSet<string>(StringComparer.Ordinal);
                users.Add(method.FullName);
            }
        return result;
    }

    private static bool IsOf(MemberReference member, string program)
    {
        var type = member as TypeReference ?? (member == null ? null : member.DeclaringType);
        if (type == null || type is GenericParameter) return false;
        var scope = type.GetElementType().Scope;
        return scope != null && scope.Name == program;
    }

    private static string MemberKey(MemberReference member)
    {
        return member is TypeReference ? member.FullName : member.DeclaringType.FullName + "::" + member.Name;
    }

    // Finds hooks the author has added to the game program since this list of changes was written.
    private static void AddMissingCalls(Dictionary<string, HashSet<string>> published, Dictionary<string, HashSet<string>> current,
        GamePatch[] known, Dictionary<string, string> reasons, List<Skipped> skipped)
    {
        var alreadyLeftOut = new HashSet<string>(skipped.Select(s => s.Id));
        foreach (var call in published.OrderBy(c => c.Key, StringComparer.Ordinal))
        {
            HashSet<string> users;
            if (!current.TryGetValue(call.Key, out users)) users = new HashSet<string>();
            var gone = Gone(call.Value, users);
            if (gone.Count == 0) continue;
            var patch = known.FirstOrDefault(p => p.Hooks.Any(h => IsHook(h, call.Key)));
            if (patch != null && alreadyLeftOut.Contains(patch.Id)) continue;
            foreach (string method in gone)
            {
                string reason;
                reasons.TryGetValue(method, out reason);
                skipped.Add(new Skipped { Id = patch != null ? patch.Id : "unknown-hook", Hooks = new[] { call.Key }, Modules = patch == null ? null : patch.Modules,
                    Detail = method + " -> " + call.Key + (reason == null ? "" : ": " + reason) });
            }
        }
    }

    private static List<string> Gone(HashSet<string> published, HashSet<string> current)
    {
        var gone = published.Where(m => !current.Contains(m)).OrderBy(m => m, StringComparer.Ordinal).ToList();
        // The same call in another method is a method the game renamed or split, not a missing one.
        foreach (string moved in current.Where(m => !published.Contains(m)))
        {
            if (gone.Count == 0) break;
            string owner = OuterType(moved);
            gone.RemoveAt(Math.Max(0, gone.FindIndex(m => OuterType(m) == owner)));
        }
        return gone;
    }

    // What the list above does not know, or could not find a place for, goes in the way the author did it.
    // Returns why the others did not.
    private static Dictionary<string, string> CarryTheRest(ModuleDefinition game, ModuleDefinition plugin, PluginUse published,
        GamePatch[] known, RuntimeAdapterCompat.Outcome compat, List<Skipped> skipped)
    {
        string name = plugin.Assembly.Name.Name;
        var methods = MissingUsers(published.Users, new PluginUse(game, name).Users);
        if (methods.Count == 0) return new Dictionary<string, string>();
        var carried = RuntimeAdapterHooks.Carry(game, published.Game, plugin, methods, compat.Unsafe.Contains);
        compat.Warnings.AddRange(carried.Changed.Select(c => "the game also changed " + c.Key + ": " + c.Value));
        var missing = MissingUsers(published.Users, new PluginUse(game, name).Users);
        foreach (var skip in skipped.ToArray())
        {
            var patch = known.FirstOrDefault(p => p.Id == skip.Id);
            if (patch == null) continue;
            var users = published.Of(patch);
            var failed = users.Where(m => missing.Contains(m) || carried.Failed.ContainsKey(m)).ToArray();
            if (users.Count > 0 && failed.Length == 0) skipped.Remove(skip);
            foreach (string method in failed.Where(carried.Failed.ContainsKey)) skip.Detail += "; not carried over to " + method + ": " + carried.Failed[method];
        }
        return carried.Failed;
    }

    private static HashSet<string> MissingUsers(Dictionary<string, HashSet<string>> published, Dictionary<string, HashSet<string>> current)
    {
        return new HashSet<string>(published.SelectMany(c => Gone(c.Value, current.ContainsKey(c.Key) ? current[c.Key] : new HashSet<string>())), StringComparer.Ordinal);
    }

    // Where a game program uses the plugin.
    private sealed class PluginUse
    {
        internal readonly ModuleDefinition Game;
        private readonly string _plugin;
        // Plugin member -> the methods that mention it.
        internal readonly Dictionary<string, HashSet<string>> Calls;
        // Plugin member, or helper type of the author -> the methods of the game that use it.
        internal readonly Dictionary<string, HashSet<string>> Users;

        internal PluginUse(ModuleDefinition game, string plugin)
        {
            Game = game;
            _plugin = plugin;
            Calls = PluginCalls(game, plugin);
            Users = Calls.ToDictionary(c => c.Key, c => new HashSet<string>(c.Value.Where(m => HelperOf(m) == null)), StringComparer.Ordinal);
            foreach (var helper in game.Types.Where(t => t.Name.StartsWith("XingShu", StringComparison.Ordinal))) Users[helper.FullName] = new HashSet<string>(StringComparer.Ordinal);
            foreach (var method in AllTypes(game.Types).SelectMany(t => t.Methods).Where(m => m.HasBody && HelperOf(m.FullName) == null))
                foreach (var used in method.Body.Instructions.Select(i => i.Operand as MethodReference).Where(m => m != null))
                {
                    HashSet<string> users;
                    if (used.DeclaringType != null && Users.TryGetValue(used.DeclaringType.FullName, out users)) users.Add(method.FullName);
                }
        }

        internal HashSet<string> Of(string used)
        {
            HashSet<string> users;
            return Users.TryGetValue(used, out users) ? users : new HashSet<string>(StringComparer.Ordinal);
        }

        // Helper types do the calls for the methods that use them.
        internal HashSet<string> Of(GamePatch patch)
        {
            return new HashSet<string>(Calls.Where(c => patch.Hooks.Any(h => IsHook(h, c.Key))).SelectMany(c => c.Value)
                .SelectMany(m => HelperOf(m) == null ? new[] { m } : Of(HelperOf(m)).ToArray()), StringComparer.Ordinal);
        }

        // Plugin members among these that this game program never calls.
        internal string[] Unused(IEnumerable<MemberReference> members)
        {
            return members.Where(m => !(m is TypeReference) && IsOf(m, _plugin)).Select(MemberKey).Where(k => !Calls.ContainsKey(k)).Distinct().ToArray();
        }

        // Which of the other game program's methods are not among the users in this one. One that this program does not
        // have, or that stands in for one the other no longer has, is a method the game renamed or split.
        internal List<string> Extra(HashSet<string> users, IEnumerable<string> others, ModuleDefinition otherGame)
        {
            var extra = others.Where(m => !users.Contains(m) && Has(Game, m)).OrderBy(m => m, StringComparer.Ordinal).ToList();
            return extra.Count == 0 ? extra : extra.Skip(users.Count(m => !Has(otherGame, m))).ToList();
        }

        private static bool Has(ModuleDefinition game, string method)
        {
            string name = method.Substring(method.IndexOf(' ') + 1);
            var type = game.GetType(name.Substring(0, name.IndexOf("::", StringComparison.Ordinal)));
            return type != null && type.Methods.Any(m => m.FullName == method);
        }
    }

    // The author's own type a method of the game program belongs to.
    private static string HelperOf(string method)
    {
        string type = OuterType(method);
        return type.Substring(type.LastIndexOf('.') + 1).StartsWith("XingShu", StringComparison.Ordinal) ? type : null;
    }

    private static string OuterType(string method)
    {
        string type = method.Substring(method.IndexOf(' ') + 1);
        return type.Substring(0, type.IndexOfAny(new[] { '/', ':' }));
    }

    private static void Verify(string references, byte[] gameBytes, byte[] pluginBytes, string entry, Dictionary<string, HashSet<string>> expected, List<string> paused)
    {
        var resolver = new BundleResolver(references);
        var game = resolver.Read(gameBytes);
        var plugin = resolver.Read(pluginBytes);
        var start = Starts(game.MainModule).Single();
        var entries = start.Body.Instructions.Where(i => i.Operand is MethodReference && ((MethodReference)i.Operand).FullName == entry).ToArray();
        if (entries.Length != 1 || entries[0] != start.Body.Instructions[0]) throw new InvalidDataException("The entry call was not written correctly");
        var written = PluginCalls(game.MainModule, plugin.Name.Name);
        if (written.Count != expected.Count || expected.Any(c => !written.ContainsKey(c.Key) || !written[c.Key].SetEquals(c.Value)))
            throw new InvalidDataException("The written game program differs from the prepared one");
        RuntimeAdapterCompat.CheckPaused(plugin.MainModule, paused);
        var broken = RuntimeAdapterCompat.Unresolved(game.MainModule, plugin.MainModule);
        if (broken.Count > 0) throw new InvalidDataException("The game program uses missing plugin members: " + string.Join("; ", broken));
        broken = RuntimeAdapterCompat.Unresolved(plugin.MainModule, game.MainModule);
        if (broken.Count > 0) throw new RefusedException("core-broken", "The plugin still uses missing game members: " + broken.Count + ", e.g. " + string.Join("; ", broken.Take(20)));
    }
}

// Changes single values in the plugin's table of game channels. The rest of the text stays as it was written.
internal static class ProfileTable
{
    private sealed class Span { internal int Start, End; }

    internal static string Replace(string table, IDictionary<string, object> profile)
    {
        string platform = Value(profile, "platformId");
        var matches = Entries(table).Where(e => e.ContainsKey("platformId") && Slice(table, e["platformId"]) == Quote(platform)).ToArray();
        if (matches.Length != 1) throw new FormatException("Expected one channel " + platform + ", found " + matches.Length);
        var entry = matches[0];
        string path = Value(profile, "bundleRelativePath"), version = Value(profile, "gameVersion");
        var values = new Dictionary<string, string>
        {
            { "gameVersion", version }, { "gameBuild", version },
            { "gameRuntimeDllSha256", Upper(Value(profile, "gameRuntimeDllSha256")) },
            { "bundleRelativePath", path == null ? null : path.Replace('/', '\\') },
            { "bundleId", Value(profile, "bundleId") },
            { "containerSha256", Upper(Value(profile, "containerSha256")) },
            { "resourceVersion", Value(profile, "resourceVersion") }
        };
        int last = entry.Values.Max(s => s.End);
        string added = "";
        foreach (var item in values.Where(v => !entry.ContainsKey(v.Key))) added += ",\n    " + Quote(item.Key) + ": " + Quote(item.Value);
        var text = new StringBuilder(table);
        text.Insert(last, added);
        // From the back, so that the earlier positions stay valid.
        foreach (var item in values.Where(v => entry.ContainsKey(v.Key)).OrderByDescending(v => entry[v.Key].Start))
        {
            var span = entry[item.Key];
            text.Remove(span.Start, span.End - span.Start).Insert(span.Start, Quote(item.Value));
        }
        return text.ToString();
    }

    // The plugin rejects empty texts in this table but accepts null, e.g. for a bundle outside the game folder.
    private static string Value(IDictionary<string, object> profile, string key)
    {
        object value;
        string text = profile.TryGetValue(key, out value) ? value as string : null;
        return string.IsNullOrEmpty(text) ? null : text;
    }

    private static string Upper(string value) { return value == null ? null : value.ToUpperInvariant(); }

    private static string Slice(string text, Span span) { return text.Substring(span.Start, span.End - span.Start); }

    private static string Quote(string value)
    {
        if (value == null) return "null";
        var text = new StringBuilder("\"");
        foreach (char c in value)
        {
            if (c == '"' || c == '\\') text.Append('\\').Append(c);
            else if (c < ' ') text.Append("\\u").Append(((int)c).ToString("x4"));
            else text.Append(c);
        }
        return text.Append('"').ToString();
    }

    private static List<Dictionary<string, Span>> Entries(string text)
    {
        var result = new List<Dictionary<string, Span>>();
        int at = Expect(text, 0, '[');
        if (Peek(text, ref at) == ']') return result;
        while (true)
        {
            var entry = new Dictionary<string, Span>(StringComparer.Ordinal);
            at = Expect(text, at, '{');
            if (Peek(text, ref at) == '}') at++;
            else
                while (true)
                {
                    Peek(text, ref at);
                    int end = Skip(text, at);
                    if (text[at] != '"') throw Broken(at);
                    string key = text.Substring(at + 1, end - at - 2);
                    at = Expect(text, end, ':');
                    Peek(text, ref at);
                    end = Skip(text, at);
                    if (entry.ContainsKey(key)) throw Broken(at);
                    entry[key] = new Span { Start = at, End = end };
                    at = end;
                    char next = Peek(text, ref at);
                    at++;
                    if (next == '}') break;
                    if (next != ',') throw Broken(at);
                }
            result.Add(entry);
            char separator = Peek(text, ref at);
            at++;
            if (separator == ']') return result;
            if (separator != ',') throw Broken(at);
        }
    }

    private static char Peek(string text, ref int at)
    {
        while (at < text.Length && char.IsWhiteSpace(text[at])) at++;
        if (at >= text.Length) throw Broken(at);
        return text[at];
    }

    private static int Expect(string text, int at, char wanted)
    {
        if (Peek(text, ref at) != wanted) throw Broken(at);
        return at + 1;
    }

    // Position after the value that starts here.
    private static int Skip(string text, int at)
    {
        int depth = 0, start = at;
        bool quoted = false;
        for (; at < text.Length; at++)
        {
            char c = text[at];
            if (quoted)
            {
                if (c == '\\') at++;
                else if (c == '"') { quoted = false; if (depth == 0) return at + 1; }
            }
            else if (c == '"') quoted = true;
            else if (c == '[' || c == '{') depth++;
            else if (depth > 0 && (c == ']' || c == '}')) { if (--depth == 0) return at + 1; }
            else if (depth == 0 && (c == ',' || c == ']' || c == '}' || char.IsWhiteSpace(c)))
            {
                if (at == start) throw Broken(at);
                return at;
            }
        }
        throw Broken(at);
    }

    private static FormatException Broken(int at) { return new FormatException("Unexpected text in the channel table at " + at); }
}

// Remembers methods before a change, so a change that fails halfway leaves nothing behind.
internal sealed class Undo
{
    // Changed method -> its instructions with what they referred to.
    private readonly Dictionary<MethodDefinition, Dictionary<Instruction, object>> _seen = new Dictionary<MethodDefinition, Dictionary<Instruction, object>>();
    private readonly List<TypeDefinition> _types = new List<TypeDefinition>();
    private readonly Stack<Action> _steps = new Stack<Action>();

    internal IEnumerable<MethodDefinition> Methods { get { return _seen.Keys; } }

    // What the game program did not mention in these places before.
    internal IEnumerable<MemberReference> Added()
    {
        return _types.SelectMany(RuntimeAdapter.Mentions).Concat(_seen.SelectMany(method => method.Key.Body.Instructions
            .Where(i => !method.Value.ContainsKey(i) || !ReferenceEquals(method.Value[i], i.Operand)).Select(i => i.Operand).OfType<MemberReference>()));
    }

    internal void Remember(MethodDefinition method)
    {
        if (_seen.ContainsKey(method)) return;
        var body = method.Body;
        _seen[method] = body.Instructions.ToDictionary(i => i, i => i.Operand);
        var instructions = body.Instructions.Select(i => new { Instruction = i, i.OpCode, i.Operand }).ToArray();
        var known = new HashSet<Instruction>(body.Instructions);
        int variables = body.Variables.Count;
        bool initLocals = body.InitLocals;
        _steps.Push(() =>
        {
            foreach (var added in body.Instructions.Where(i => !known.Contains(i)).ToArray()) body.Instructions.Remove(added);
            foreach (var old in instructions) { old.Instruction.OpCode = old.OpCode; old.Instruction.Operand = old.Operand; }
            while (body.Variables.Count > variables) body.Variables.RemoveAt(body.Variables.Count - 1);
            body.InitLocals = initLocals;
        });
    }

    internal void Add(ModuleDefinition module, TypeDefinition type)
    {
        module.Types.Add(type);
        _types.Add(type);
        _steps.Push(() => module.Types.Remove(type));
    }

    internal void Restore() { while (_steps.Count > 0) _steps.Pop()(); }
}

internal sealed class GamePatch
{
    internal string Id;
    // Launcher modules that show nothing or something wrong without this change.
    internal string[] Modules;
    // Plugin members this change makes the game program use.
    internal string[] Hooks;
    internal Action<Undo> Apply;
}

// The same changes as patch_thinking_time.ps1, patch_thinking_clock.cs and patch_modimg_loader.cs, in the same order.
// Every one looks for all of its places first and touches the game program afterwards.
internal sealed class GamePatches
{
    private const string Utilities = "XingShuRuntime.Utilities.";
    private const string Time = Utilities + "ThinkingTime", Clock = Utilities + "ThinkingClock", Stats = Utilities + "BattleStatsOverlay",
        Cooldown = Utilities + "MonsterCooldownRuntime", Library = "XingShu.Runtime.GameLibraryReplies",
        Ping = Utilities + "PingDisplayTiming", PingClock = Utilities + "PingClockState", Camera = Utilities + "MapCameraGUI",
        ModImages = Utilities + "ModImgTextureLoader";

    private readonly ModuleDefinition _game, _plugin;
    private readonly HashSet<string> _unsafe;

    internal GamePatches(ModuleDefinition game, ModuleDefinition plugin, HashSet<string> unsafeHooks)
    {
        _game = game;
        _plugin = plugin;
        _unsafe = unsafeHooks;
    }

    internal IEnumerable<GamePatch> All()
    {
        var speed = new[] { "game-speed" };
        yield return new GamePatch { Id = "thinking-time", Modules = speed, Hooks = new[] { Time + "::ScaleSeconds" }, Apply = ScaleDurations };
        yield return new GamePatch { Id = "decision-clock", Modules = speed, Hooks = new[] { Time + "::UseRealClock", Clock + "::*" }, Apply = ReplaceDecisionTimers };

        var stats = new[] { "battle-stats" };
        yield return Observer("stats-gold", stats, Stats, "Core.Unit.BattleProperty", "OnGoldChanged", "ObserveGold", false);
        yield return Observer("stats-settlement", stats, Stats, "GameLogic.BattleResultLogic", "OnGameFinishS2CServerCallBack", "ObserveSettlement", true);
        yield return Observer("stats-hero-info", stats, Stats, "GameLogic.BattleLogic", "OnGetHeroInfoS2CServerCallBackAsync", "ObserveHeroInfo", true);
        yield return Observer("stats-healing", stats, Stats, "GameLogic.ActionLogic", "OnUpdateHeroAttrS2CServerCallBack", "ObserveHealingSources", true);
        // MonsterCooldownRuntime passes the replies on to the player status display and, for uses and rounds, to the statistics.
        var status = new[] { "monster-status", "player-combat-hud" };
        var statusAndStats = new[] { "monster-status", "player-combat-hud", "battle-stats", "mutator-aid" };
        yield return Observer("cooldown-hero-info", status, Cooldown, "GameLogic.BattleLogic", "OnGetHeroInfoS2CServerCallBackAsync", "ObserveHeroInfo", true);
        yield return Observer("cooldown-attributes", status, Cooldown, "GameLogic.ActionLogic", "OnUpdateHeroAttrS2CServerCallBack", "ObserveAttributes", true);
        yield return Observer("cooldown-use", statusAndStats, Cooldown, "GameLogic.CardLogic", "OnUseEffectCardS2CServerCallBack", "ObserveUse", true);
        yield return Observer("cooldown-round", statusAndStats, Cooldown, "GameLogic.BattleLogic", "OnRoundStartS2CServerCallBack", "ObserveRound", true);
        yield return Observer("cooldown-action", new[] { "monster-status" }, Cooldown, "GameLogic.BattleLogic", "OnActionStartNotifyS2CServerCallBack", "ObserveAction", true);
        // Career and match records reach the launcher through the shared library sync, which is not a module.
        yield return Observer("library-career", new string[0], Library, "GameLogic.AccountLogic", "OnGetShowPlayerS2CServerCallBack", "ObserveCareer", true);
        yield return Observer("library-detail", new string[0], Library, "GameLogic.AccountLogic", "OnGetPlayerFightRecordS2CServerCallBack", "ObserveDetail", true);

        yield return new GamePatch { Id = "turn-progress", Modules = speed, Apply = GuardProgress,
            Hooks = new[] { Time + "::BeginProgress", Time + "::UpdateProgress", Time + "::AllowRemoteProgress", Time + "::ClearProgress" } };
        // Without these two, chat bubbles and marks go away sooner at a higher speed. The speed itself works.
        yield return new GamePatch { Id = "ping-timers", Modules = new string[0], Hooks = new[] { Ping + "::EnsureInitialized", PingClock + "::*" }, Apply = ReplacePingTimers };
        yield return new GamePatch { Id = "mark-effects", Modules = new string[0], Hooks = new[] { Ping + "::ResolveEffectDuration" }, Apply = ExtendMarkEffects };
        yield return new GamePatch { Id = "camera-jumps", Modules = new[] { "free-camera" }, Hooks = new[] { Camera + "::JumpToFreeCameraTarget" }, Apply = RedirectCameraJumps };
        yield return new GamePatch { Id = "mod-images", Modules = new[] { "static-portraits" }, Hooks = new[] { ModImages + "::*" }, Apply = LoadModImages };
    }

    private GamePatch Observer(string id, string[] modules, string hookType, string owner, string method, string callback, bool checkError)
    {
        return new GamePatch { Id = id, Modules = modules, Hooks = new[] { hookType + "::" + callback },
            Apply = undo => Observe(undo, hookType, owner, method, callback, checkError) };
    }

    // ---- Lookups. All of them say what is missing, because that text is the only trace of a skipped change.

    private static T One<T>(IEnumerable<T> found, string what)
    {
        var all = found.ToArray();
        if (all.Length != 1) throw new AnchorException("Expected one " + what + ", found " + all.Length);
        return all[0];
    }

    private static TypeDefinition Type(ModuleDefinition module, string name)
    {
        return One(module.Types.Where(t => t.FullName == name), name);
    }

    private MethodDefinition Method(string type, string name)
    {
        return One(Type(_game, type).Methods.Where(m => m.Name == name && m.HasBody), type + "::" + name);
    }

    private static Instruction OneInstruction(MethodDefinition method, Func<Instruction, bool> match, string what)
    {
        return One(method.Body.Instructions.Where(match), what + " in " + method.FullName);
    }

    private MethodDefinition Hook(string type, string name, params string[] parameters)
    {
        return Working(One(Type(_plugin, type).Methods.Where(m => m.Name == name && m.IsStatic && m.IsPublic &&
            m.Parameters.Select(p => p.ParameterType.FullName).SequenceEqual(parameters)), type + "::" + name + "(" + string.Join(",", parameters) + ")"));
    }

    // A plugin method that needs something this game program no longer has would fail in the middle of the game's own code.
    private MethodDefinition Working(MethodDefinition hook)
    {
        if (_unsafe.Contains(hook.FullName)) throw new AnchorException(hook.FullName + " does not work with this game program");
        return hook;
    }

    private static bool Named(Instruction instruction, string method)
    {
        var reference = instruction.Operand as MethodReference;
        return reference != null && reference.Name == method;
    }

    // Moves branches that led to one instruction to the one now in front of it.
    private static void Retarget(MethodDefinition method, Instruction from, Instruction to)
    {
        foreach (var instruction in method.Body.Instructions)
        {
            if (ReferenceEquals(instruction.Operand, from)) instruction.Operand = to;
            var targets = instruction.Operand as Instruction[];
            if (targets != null && targets.Contains(from)) instruction.Operand = targets.Select(t => t == from ? to : t).ToArray();
        }
    }

    // ---- Thinking time

    private void ScaleDurations(Undo undo)
    {
        var scaleInt = Hook(Time, "ScaleSeconds", "System.Int32");
        var scaleFloat = Hook(Time, "ScaleSeconds", "System.Single");
        var places = new List<KeyValuePair<MethodDefinition, Instruction>>();
        foreach (string name in new[] { "get_SELECT_ROLE_TIMELIMIT", "get_SELECT_ROLESKIN_TIMELIMIT" })
        {
            var limit = Method("StaticGlobalData", name);
            if (limit.ReturnType.FullName != "System.Int32") throw new AnchorException("Unexpected type of " + limit.FullName);
            places.AddRange(limit.Body.Instructions.Where(i => i.OpCode.Code == Code.Ret).Select(i => new KeyValuePair<MethodDefinition, Instruction>(limit, i)));
        }
        var turn = Method("GameLogic.OperationTimer", "ActionDownTime");
        var assignments = turn.Body.Instructions.Where(i => i.OpCode.Code == Code.Stsfld && ((FieldReference)i.Operand).Name == "operationTime").ToArray();
        if (assignments.Length == 0 || assignments.Any(i => ((FieldReference)i.Operand).FieldType.FullName != "System.Single"))
            throw new AnchorException("No assignment of operationTime in " + turn.FullName);
        places.AddRange(assignments.Select(i => new KeyValuePair<MethodDefinition, Instruction>(turn, i)));

        var hookInt = _game.ImportReference(scaleInt);
        var hookFloat = _game.ImportReference(scaleFloat);
        foreach (var group in places.GroupBy(p => p.Key))
        {
            undo.Remember(group.Key);
            group.Key.Body.SimplifyMacros();
            foreach (var place in group)
            {
                var call = Instruction.Create(OpCodes.Call, group.Key == turn ? hookFloat : hookInt);
                group.Key.Body.GetILProcessor().InsertBefore(place.Value, call);
                Retarget(group.Key, place.Value, call);
            }
            group.Key.Body.OptimizeMacros();
        }
    }

    // ---- Timers that keep real time while the game runs faster

    private static bool IsTimerRegistration(Instruction instruction)
    {
        var method = instruction.Operand as MethodReference;
        return method != null && method.DeclaringType.FullName == "UnityTimer.Timer" && method.Name == "Register";
    }

    private static Instruction TimerRegistration(MethodDefinition method)
    {
        var call = OneInstruction(method, IsTimerRegistration, "timer");
        var register = (MethodReference)call.Operand;
        // The wrapper hands on these by position.
        var expected = new Dictionary<int, string> { { 0, "System.Single" }, { 1, "System.Single" }, { 2, "System.Action" },
            { 4, "System.Action" }, { 7, "System.Action`1<System.Single>" } };
        if (register.HasThis || register.Parameters.Count != 13 || expected.Any(e => register.Parameters[e.Key].ParameterType.FullName != e.Value))
            throw new AnchorException("Unexpected timer signature in " + method.FullName);
        return call;
    }

    private void ReplaceDecisionTimers(Undo undo)
    {
        var useRealClock = Hook(Time, "UseRealClock");
        // Resource 150 moved hero selection from Refresh into RefreshChoiceHero.
        var hero = One(Type(_game, "UI.RoomHeroPanel").Methods.Where(m => m.HasBody && (m.Name == "Refresh" || m.Name == "RefreshChoiceHero") &&
            m.Body.Instructions.Any(IsTimerRegistration)), "hero-selection timer in Refresh or RefreshChoiceHero");
        var methods = new List<MethodDefinition> { hero, Method("UI.RoomHeroPanel", "RefreshSelectSkin"), Method("GameLogic.OperationTimer", "ActionDownTime") };
        // Numbered in the order of the game program, like the published ones.
        methods = _game.Types.SelectMany(t => t.Methods).Where(methods.Contains).ToList();
        ReplaceTimers(undo, methods, "XingShuDecisionTimer", Clock, useRealClock, true);
    }

    private void ReplacePingTimers(Undo undo)
    {
        var initialize = Hook(Ping, "EnsureInitialized");
        ReplaceTimers(undo, new List<MethodDefinition> { Method("UI.UIExpression_Com_ChatItem", "RefreshInfo"),
            Method("UI.UIExpression_Com_ExpressionItem", "RefreshInfo") }, "XingShuPingTimer", PingClock, initialize, false);
    }

    private void ReplaceTimers(Undo undo, List<MethodDefinition> methods, string ownerName, string stateName, MethodDefinition first, bool optional)
    {
        var stateType = Type(_plugin, stateName);
        foreach (var method in stateType.Methods) Working(method);
        var state = new TimerState
        {
            Type = _game.ImportReference(stateType),
            Create = _game.ImportReference(One(stateType.Methods.Where(m => m.IsConstructor && m.IsPublic && !m.IsStatic && m.Parameters.Count == 5), stateName + " constructor")),
            Attach = _game.ImportReference(One(stateType.Methods.Where(m => m.Name == "AttachStop"), stateName + "::AttachStop")),
            Cancelled = _game.ImportReference(One(stateType.Fields.Where(f => f.Name == "Cancelled"), stateName + "::Cancelled")),
            Tick = _game.ImportReference(One(stateType.Fields.Where(f => f.Name == "Tick"), stateName + "::Tick")),
            First = _game.ImportReference(first), Optional = optional
        };
        var calls = methods.Select(TimerRegistration).ToArray();
        var owner = new TypeDefinition("", ownerName, TypeAttributes.NotPublic | TypeAttributes.Abstract | TypeAttributes.Sealed, _game.TypeSystem.Object);
        for (int i = 0; i < calls.Length; i++) owner.Methods.Add(TimerWrapper("Register" + i, (MethodReference)calls[i].Operand, state));

        undo.Add(_game, owner);
        for (int i = 0; i < calls.Length; i++)
        {
            undo.Remember(methods[i]);
            calls[i].Operand = owner.Methods[i];
        }
    }

    private sealed class TimerState
    {
        internal TypeReference Type;
        internal MethodReference Create, Attach, First;
        internal FieldReference Cancelled, Tick;
        internal bool Optional;
    }

    // Starts an endless timer that drives the plugin's own clock, and cancels it when that clock is done.
    private MethodDefinition TimerWrapper(string name, MethodReference register, TimerState hook)
    {
        var timerType = _game.ImportReference(register.ReturnType);
        var wrapper = new MethodDefinition(name, MethodAttributes.Static | MethodAttributes.Assembly, timerType);
        foreach (var p in register.Parameters)
            wrapper.Parameters.Add(new ParameterDefinition(p.Name, ParameterAttributes.None, _game.ImportReference(p.ParameterType)));
        wrapper.Body.InitLocals = true;
        var state = new VariableDefinition(hook.Type);
        var timer = new VariableDefinition(timerType);
        wrapper.Body.Variables.Add(state);
        wrapper.Body.Variables.Add(timer);
        var il = wrapper.Body.GetILProcessor();
        var original = il.Create(OpCodes.Nop);
        il.Emit(OpCodes.Call, hook.First);
        if (hook.Optional) il.Emit(OpCodes.Brfalse, original);
        foreach (int i in new[] { 0, 1, 2, 4, 7 }) il.Emit(OpCodes.Ldarg, wrapper.Parameters[i]);
        il.Emit(OpCodes.Newobj, hook.Create);
        il.Emit(OpCodes.Stloc, state);
        for (int i = 0; i < 13; i++)
        {
            if (i == 1) il.Emit(OpCodes.Ldc_R4, float.MaxValue);
            else if (i == 2) il.Emit(OpCodes.Ldnull);
            else if (i == 4 || i == 7)
            {
                il.Emit(OpCodes.Ldloc, state);
                il.Emit(OpCodes.Ldfld, i == 4 ? hook.Cancelled : hook.Tick);
            }
            else il.Emit(OpCodes.Ldarg, wrapper.Parameters[i]);
        }
        il.Emit(OpCodes.Call, register);
        il.Emit(OpCodes.Stloc, timer);
        var cancel = new MethodReference("Cancel", _game.TypeSystem.Void, timerType) { HasThis = true };
        var actionConstructor = new MethodReference(".ctor", _game.TypeSystem.Void, _game.ImportReference(register.Parameters[2].ParameterType)) { HasThis = true };
        actionConstructor.Parameters.Add(new ParameterDefinition(_game.TypeSystem.Object));
        actionConstructor.Parameters.Add(new ParameterDefinition(_game.TypeSystem.IntPtr));
        il.Emit(OpCodes.Ldloc, state);
        il.Emit(OpCodes.Ldloc, timer);
        il.Emit(OpCodes.Ldftn, cancel);
        il.Emit(OpCodes.Newobj, actionConstructor);
        il.Emit(OpCodes.Callvirt, hook.Attach);
        il.Emit(OpCodes.Ldloc, timer);
        il.Emit(OpCodes.Ret);
        if (!hook.Optional) return wrapper;
        il.Append(original);
        foreach (var p in wrapper.Parameters) il.Emit(OpCodes.Ldarg, p);
        il.Emit(OpCodes.Call, register);
        il.Emit(OpCodes.Ret);
        return wrapper;
    }

    // ---- Replies the plugin reads before the game handles them

    private void Observe(Undo undo, string hookType, string owner, string methodName, string callback, bool checkError)
    {
        var method = Method(owner, methodName);
        var hook = Working(One(Type(_plugin, hookType).Methods.Where(m => m.Name == callback && m.IsStatic), hookType + "::" + callback));
        if (hook.ReturnType.FullName != "System.Void" || hook.Parameters.Count != 1 || method.Parameters.Count == 0 ||
            hook.Parameters[0].ParameterType.FullName != method.Parameters[0].ParameterType.FullName ||
            (checkError && (method.Parameters.Count < 2 || method.Parameters[1].ParameterType.FullName != "System.Int32")))
            throw new AnchorException("Unexpected observer signature: " + owner + "::" + methodName);

        var imported = _game.ImportReference(hook);
        undo.Remember(method);
        var il = method.Body.GetILProcessor();
        var first = method.Body.Instructions[0];
        if (checkError)
        {
            il.InsertBefore(first, il.Create(OpCodes.Ldarg, method.Parameters[1]));
            il.InsertBefore(first, il.Create(OpCodes.Brtrue, first));
        }
        il.InsertBefore(first, il.Create(OpCodes.Ldarg, method.Parameters[0]));
        il.InsertBefore(first, il.Create(OpCodes.Call, imported));
    }

    // ---- Progress bar of the current turn

    private void GuardProgress(Undo undo)
    {
        const string window = "UI.OperateTimeWindow";
        var begin = Hook(Time, "BeginProgress", "System.Object", "System.Single");
        var update = Hook(Time, "UpdateProgress", window, "System.Int32", "System.Single", "System.String", "System.Boolean", "System.Object");
        var allow = Hook(Time, "AllowRemoteProgress");
        var clear = Hook(Time, "ClearProgress");
        var operation = Type(_game, "GameLogic.OperationTimer");
        var start = Method(operation.FullName, "ActionDownTime");
        var closure = One(operation.NestedTypes.Where(t => t.Methods.Any(m => m.Name == "<ActionDownTime>b__2")), "closure of ActionDownTime");
        var duration = One(operation.Fields.Where(f => f.Name == "operationTime" && f.IsStatic), "operationTime");
        var show = OneInstruction(start, i => Named(i, "TryShowTimerToPlayer"), "TryShowTimerToPlayer");
        // Loading its two values takes four instructions; the first one loads the closure from a local.
        var anchor = show;
        for (int i = 0; i < 4 && anchor != null; i++) anchor = anchor.Previous;
        var callbacks = closure.Methods.Where(m => m.HasBody && m.Name.StartsWith("<ActionDownTime>b__", StringComparison.Ordinal)).ToArray();
        var updates = callbacks.Select(m => OneInstruction(m, i => Named(i, "UpdateOperationProgress"), "UpdateOperationProgress")).ToArray();
        foreach (var call in updates)
        {
            var method = (MethodReference)call.Operand;
            if (method.DeclaringType.FullName != window || !method.HasThis || method.ReturnType.FullName != "System.Void" ||
                !method.Parameters.Select(p => p.ParameterType.FullName).SequenceEqual(new[] { "System.Int32", "System.Single", "System.String", "System.Boolean" }))
                throw new AnchorException("Unexpected signature of UpdateOperationProgress");
        }
        var remote = Method(window, "UpdateShowProgress");
        if (remote.ReturnType.FullName != "System.Void") throw new AnchorException("Unexpected type of UpdateShowProgress");
        var dispose = Method(operation.FullName, "Dispose");
        var owner = One(start.Body.Variables.Where(v => v.VariableType.FullName == closure.FullName), "closure variable in ActionDownTime");

        undo.Remember(start);
        start.Body.SimplifyMacros();
        if (anchor == null || anchor.OpCode.Code != Code.Ldloc) throw new AnchorException("Unexpected local progress registration");
        var il = start.Body.GetILProcessor();
        var first = il.Create(OpCodes.Ldloc, owner);
        il.InsertBefore(anchor, first);
        il.InsertBefore(anchor, il.Create(OpCodes.Ldsfld, duration));
        il.InsertBefore(anchor, il.Create(OpCodes.Call, _game.ImportReference(begin)));
        Retarget(start, anchor, first);
        start.Body.OptimizeMacros();

        for (int i = 0; i < callbacks.Length; i++)
        {
            undo.Remember(callbacks[i]);
            callbacks[i].Body.SimplifyMacros();
            var self = Instruction.Create(OpCodes.Ldarg, callbacks[i].Body.ThisParameter);
            callbacks[i].Body.GetILProcessor().InsertBefore(updates[i], self);
            Retarget(callbacks[i], updates[i], self);
            updates[i].OpCode = OpCodes.Call;
            updates[i].Operand = _game.ImportReference(update);
            callbacks[i].Body.OptimizeMacros();
        }

        undo.Remember(remote);
        remote.Body.SimplifyMacros();
        il = remote.Body.GetILProcessor();
        first = remote.Body.Instructions[0];
        il.InsertBefore(first, il.Create(OpCodes.Call, _game.ImportReference(allow)));
        il.InsertBefore(first, il.Create(OpCodes.Brtrue, first));
        il.InsertBefore(first, il.Create(OpCodes.Ret));
        remote.Body.OptimizeMacros();

        undo.Remember(dispose);
        dispose.Body.GetILProcessor().InsertBefore(dispose.Body.Instructions[0], Instruction.Create(OpCodes.Call, _game.ImportReference(clear)));
    }

    // ---- Marks on the board stay visible long enough while the game runs faster

    private void ExtendMarkEffects(Undo undo)
    {
        var resolve = Hook(Ping, "ResolveEffectDuration", "System.Single", "System.String");
        var key = One(Type(_game, "Core.Effect").Fields.Where(f => f.Name == "effectPoolKey" && !f.IsStatic && f.FieldType.FullName == "System.String"), "Core.Effect::effectPoolKey");
        foreach (string name in new[] { "Core.GameEffect", "Core.GameCycleEffect" })
            if (!Inherits(Type(_game, name), key.DeclaringType)) throw new AnchorException(name + " is no longer a Core.Effect");
        var play = Method("Core.GameEffect", "Play");
        var timeline = Method("Core.GameEffect", "PlayTimeline");
        var loop = Method("Core.GameCycleEffect", "PlayLoopEffect");
        var places = new Dictionary<MethodDefinition, Instruction>
        {
            { play, OneInstruction(play, i => i.OpCode.Code == Code.Ldfld &&
                ((FieldReference)i.Operand).FullName.EndsWith("Core.GameEffect::duration", StringComparison.Ordinal), "duration") },
            { timeline, OneInstruction(timeline, i => i.OpCode.Code == Code.Conv_R4 && i.Previous != null && Named(i.Previous, "get_duration"), "get_duration") },
            { loop, OneInstruction(loop, i => i.OpCode.Code == Code.Div && i.Previous != null && Named(i.Previous, "get_effectSpeed"), "get_effectSpeed") }
        };

        var hook = _game.ImportReference(resolve);
        foreach (var place in places)
        {
            undo.Remember(place.Key);
            place.Key.Body.SimplifyMacros();
            var il = place.Key.Body.GetILProcessor();
            il.InsertAfter(place.Value, il.Create(OpCodes.Call, hook));
            il.InsertAfter(place.Value, il.Create(OpCodes.Ldfld, key));
            il.InsertAfter(place.Value, il.Create(OpCodes.Ldarg, place.Key.Body.ThisParameter));
            place.Key.Body.OptimizeMacros();
        }
    }

    private static bool Inherits(TypeDefinition type, TypeDefinition ancestor)
    {
        for (var current = type; current != null; current = current.BaseType as TypeDefinition)
            if (current == ancestor) return true;
        return false;
    }

    // ---- Free camera

    private void RedirectCameraJumps(Undo undo)
    {
        var jump = Hook(Camera, "JumpToFreeCameraTarget", "Core.Camera.CameraManager", "UnityEngine.Vector3");
        var methods = new[] { Method("GameLogic.BattleLandMessage", "ShowAddressInfo"), Method("GameLogic.BattlePlayerMarkMessage", "ShowAddressInfo"),
            Method("UI.BattleInfoPanel", "OnClickMiniMap"), Method("Core.Camera.CameraManager", "MoveCameraToPlayer"), Method("UI.UIBattleInfo_Com_Player", "OnClickPlayer") };
        var calls = methods.Select(m => OneInstruction(m, i => Named(i, "ControlFreeCamera"), "ControlFreeCamera")).ToArray();
        foreach (var call in calls)
        {
            var method = (MethodReference)call.Operand;
            if (method.DeclaringType.FullName != "Core.Camera.CameraManager" || !method.HasThis || method.ReturnType.FullName != "System.Void" ||
                !method.Parameters.Select(p => p.ParameterType.FullName).SequenceEqual(new[] { "UnityEngine.Vector3" }))
                throw new AnchorException("Unexpected signature of ControlFreeCamera");
        }

        var hook = _game.ImportReference(jump);
        for (int i = 0; i < calls.Length; i++)
        {
            undo.Remember(methods[i]);
            calls[i].OpCode = OpCodes.Call;
            calls[i].Operand = hook;
        }
    }

    // ---- Pictures from the mod folder

    private void LoadModImages(Undo undo)
    {
        var load = One(Type(_game, "UI.TextureLoader").Methods.Where(m => m.Name == "LoadExternal" && m.HasBody && m.Parameters.Count == 0), "UI.TextureLoader::LoadExternal");
        var loader = Type(_game, "FairyGUI.GLoader");
        var texture = Type(_game, "FairyGUI.NTexture");
        if (!Inherits(load.DeclaringType, loader)) throw new AnchorException("UI.TextureLoader is no longer a FairyGUI.GLoader");
        var completed = One(load.DeclaringType.Methods.Where(m => m.Name == "OnLoadCompleted" && m.Parameters.Count == 1 &&
            m.Parameters[0].ParameterType.FullName == texture.FullName), "UI.TextureLoader::OnLoadCompleted");
        var url = One(loader.Methods.Where(m => m.Name == "get_url" && m.Parameters.Count == 0), "FairyGUI.GLoader::get_url");
        var hooks = Type(_plugin, ModImages).Methods.Where(m => m.IsStatic && m.ReturnType.FullName == texture.FullName).ToArray();
        var hook = hooks.FirstOrDefault(m => m.Name == "TryResolveForLoader" && m.Parameters.Count == 2 &&
            m.Parameters[0].ParameterType.FullName == loader.FullName && m.Parameters[1].ParameterType.FullName == "System.String");
        bool withLoader = hook != null;
        if (!withLoader) hook = One(hooks.Where(m => m.Name == "TryResolve" && m.Parameters.Count == 1 &&
            m.Parameters[0].ParameterType.FullName == "System.String"), ModImages + "::TryResolve");
        Working(hook);

        // Built by hand: importing it would make the game program refer to its own FairyGUI types from outside.
        var resolve = new MethodReference(hook.Name, texture, _game.ImportReference(hook.DeclaringType)) { HasThis = false };
        if (withLoader) resolve.Parameters.Add(new ParameterDefinition(loader));
        resolve.Parameters.Add(new ParameterDefinition(_game.TypeSystem.String));

        undo.Remember(load);
        load.Body.SimplifyMacros();
        load.Body.InitLocals = true;
        var found = new VariableDefinition(texture);
        load.Body.Variables.Add(found);
        var first = load.Body.Instructions[0];
        var il = load.Body.GetILProcessor();
        var self = load.Body.ThisParameter;
        var prefix = new List<Instruction>();
        if (withLoader) prefix.Add(il.Create(OpCodes.Ldarg, self));
        prefix.AddRange(new[]
        {
            il.Create(OpCodes.Ldarg, self), il.Create(OpCodes.Call, url), il.Create(OpCodes.Call, resolve),
            il.Create(OpCodes.Stloc, found), il.Create(OpCodes.Ldloc, found), il.Create(OpCodes.Brfalse, first),
            il.Create(OpCodes.Ldarg, self), il.Create(OpCodes.Ldloc, found), il.Create(OpCodes.Call, completed), il.Create(OpCodes.Ret)
        });
        foreach (var instruction in prefix) il.InsertBefore(first, instruction);
        load.Body.OptimizeMacros();
    }
}
