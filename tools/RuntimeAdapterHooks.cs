using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using Mono.Cecil;
using Mono.Cecil.Cil;
using Mono.Cecil.Rocks;

// Finds what the author added to methods of the published game program and adds the same to the new one.
// The game program the published one was made from is not at hand. So what only the published one has is either
// a change by the author or code the game has dropped since, and most rules below are there to tell them apart.
internal static class RuntimeAdapterHooks
{
    internal sealed class Result
    {
        public List<string> Installed = new List<string>();
        public Dictionary<string, string> Failed = new Dictionary<string, string>(StringComparer.Ordinal);
        // Installed although the game has changed the method somewhere else.
        public Dictionary<string, string> Changed = new Dictionary<string, string>(StringComparer.Ordinal);
    }

    // The change does not fit. The text is the only trace of it.
    private class MismatchException : Exception
    {
        internal MismatchException(string message) : base(message) { }
    }

    // Something the added code needs is not there. Says more than how the code did not fit when that was tried another way.
    private sealed class MissingException : MismatchException
    {
        internal MissingException(string message) : base(message) { }

        internal static MismatchException Choose(MismatchException first, MismatchException next)
        {
            return first == null || next is MissingException && !(first is MissingException) ? next : first;
        }
    }

    private const string HelperPrefix = "XingShu";
    // Where the game has changed a method, this many instructions on both sides of a change must be the same.
    private const int Neighbours = 4;
    private const int LongestHook = 64;
    private const long LargestComparison = 40000000;

    // methods: full names in the published game program. isUnsafe: full name of a plugin method that no longer works.
    internal static Result Carry(ModuleDefinition game, ModuleDefinition baseGame, ModuleDefinition plugin,
        IEnumerable<string> methods, Func<string, bool> isUnsafe)
    {
        var result = new Result();
        var wanted = new HashSet<string>(methods, StringComparer.Ordinal);
        var names = new HashSet<string>(wanted.Select(SimpleName), StringComparer.Ordinal);
        var missing = new HashSet<string>(wanted, StringComparer.Ordinal);
        var programs = new Programs(game, baseGame, plugin, isUnsafe ?? (name => false));
        // In the order of the published program, so that helpers are numbered the same way in every run.
        // Two methods have the same full name when only one of them has type parameters.
        var found = baseGame.GetTypes().SelectMany(t => t.Methods).Where(m => names.Contains(m.Name) && wanted.Contains(m.FullName)).ToArray();
        var used = new HashSet<string>(found.Where(programs.UsesPlugin).Select(m => m.FullName), StringComparer.Ordinal);
        foreach (var method in found.Where(m => programs.UsesPlugin(m) || !used.Contains(m.FullName)))
        {
            string name = method.FullName, changed = null, failed = null;
            missing.Remove(name);
            programs.Import.Begin();
            try { changed = new Placement(programs, method).Run(); }
            catch (MismatchException ex) { failed = ex.Message; }
            // Whatever the reason, this method stays as it was and the others still get their changes.
            catch (Exception ex) { failed = ex.GetType().Name + ": " + ex.Message; }
            if (failed != null)
            {
                programs.Import.Discard();
                result.Failed[name] = failed;
                result.Installed.Remove(name);
                continue;
            }
            if (!result.Failed.ContainsKey(name) && !result.Installed.Contains(name)) result.Installed.Add(name);
            if (changed != null) result.Changed[name] = changed;
        }
        foreach (string name in missing) result.Failed[name] = "The published game program has no such method";
        return result;
    }

    // Copies the author's method that starts the plugin, with everything of the author it needs, and returns the copy.
    // Whether the engine has what it uses is left to the caller: it does a lot that the game itself never does.
    internal static MethodDefinition CarryEntry(ModuleDefinition game, ModuleDefinition baseGame, ModuleDefinition plugin, MethodDefinition entry, out string problem)
    {
        var programs = new Programs(game, baseGame, plugin, name => false) { Entry = Outermost(entry.DeclaringType).FullName, LooksAtEngine = false };
        problem = null;
        try
        {
            var copy = (MethodDefinition)programs.Import.Method(entry, entry);
            programs.Import.Keep();
            return copy;
        }
        catch (MismatchException ex) { problem = ex.Message; }
        return null;
    }

    private static TypeDefinition Outermost(TypeDefinition type)
    {
        while (type.DeclaringType != null) type = type.DeclaringType;
        return type;
    }

    private static string SimpleName(string fullName)
    {
        int start = fullName.IndexOf("::", StringComparison.Ordinal) + 2;
        int end = start < 2 ? -1 : fullName.IndexOf('(', start);
        return end < 0 ? fullName : fullName.Substring(start, end - start);
    }

    // ---- The three programs

    private sealed class Programs
    {
        internal readonly ModuleDefinition Game, Base, Plugin;
        internal readonly Func<string, bool> IsUnsafe;
        internal readonly Counterparts Counterparts;
        internal readonly Names GameNames, BaseNames, PluginNames;
        internal readonly Importer Import;
        // The type that starts the plugin, which may have any name.
        internal string Entry;
        internal bool LooksAtEngine = true;
        private readonly Dictionary<ModuleDefinition, Dictionary<string, TypeDefinition>> _types =
            new Dictionary<ModuleDefinition, Dictionary<string, TypeDefinition>>();
        private readonly Dictionary<string, int> _helpers = new Dictionary<string, int>(StringComparer.Ordinal);

        internal Programs(ModuleDefinition game, ModuleDefinition baseGame, ModuleDefinition plugin, Func<string, bool> isUnsafe)
        {
            Game = game;
            Base = baseGame;
            Plugin = plugin;
            IsUnsafe = isUnsafe;
            Counterparts = new Counterparts(this);
            GameNames = new Names(this, game);
            BaseNames = new Names(this, baseGame);
            PluginNames = new Names(this, plugin);
            Import = new Importer(this);
        }

        internal TypeDefinition Find(ModuleDefinition module, string fullName)
        {
            Dictionary<string, TypeDefinition> types;
            if (!_types.TryGetValue(module, out types))
            {
                _types[module] = types = new Dictionary<string, TypeDefinition>(StringComparer.Ordinal);
                foreach (var type in module.GetTypes()) types[type.FullName] = type;
            }
            TypeDefinition found;
            return types.TryGetValue(fullName, out found) ? found : null;
        }

        internal void Add(TypeDefinition type) { _types[Game][type.FullName] = type; }

        // The definition when a plain type belongs to this program. Changes made with Cecil can also refer to the
        // program they are in by its name, as if it were another one.
        internal TypeDefinition Own(TypeReference type, ModuleDefinition module)
        {
            var definition = type as TypeDefinition;
            if (definition != null) return definition.Module == module ? definition : null;
            var scope = type.Scope;
            if (scope == null || (scope != module && scope.Name != module.Assembly.Name.Name)) return null;
            return Find(module, type.FullName);
        }

        internal bool IsPlugin(TypeReference type)
        {
            return type.Scope != null && type.Scope.Name == Plugin.Assembly.Name.Name;
        }

        internal bool IsHelper(TypeDefinition type)
        {
            type = Outermost(type);
            return type.FullName == Entry || type.Name.StartsWith(HelperPrefix, StringComparison.Ordinal) || type.Namespace.StartsWith(HelperPrefix, StringComparison.Ordinal);
        }

        // Whether this belongs to the plugin or to what the author put next to the game's own types.
        internal bool IsOurs(MemberReference member, ModuleDefinition module)
        {
            if (member == null) return false;
            var type = member as TypeReference;
            if (type == null)
            {
                var method = member as GenericInstanceMethod;
                return IsOurs(member.DeclaringType, module) || (method != null && method.GenericArguments.Any(a => IsOurs(a, module)));
            }
            if (type is GenericParameter) return false;
            var generic = type as GenericInstanceType;
            if (generic != null && generic.GenericArguments.Any(a => IsOurs(a, module))) return true;
            var element = type.GetElementType();
            if (element is GenericParameter) return false;
            if (IsPlugin(element)) return true;
            var own = Own(element, module);
            return own != null && IsHelper(own);
        }

        internal bool UsesPlugin(MethodDefinition method)
        {
            return method.HasBody && method.Body.Instructions.Any(i => IsOurs(i.Operand as MemberReference, method.Module));
        }

        // Equal texts get equal numbers.
        internal int HelperNumber(string text)
        {
            int number;
            if (!_helpers.TryGetValue(text, out number)) _helpers[text] = number = _helpers.Count;
            return number;
        }
    }

    // ---- Names. Both game programs are described in the names of the new one, without the program a type is in.

    private sealed class Names
    {
        private readonly Programs _programs;
        private readonly ModuleDefinition _module;
        private readonly Dictionary<TypeReference, string> _plain = new Dictionary<TypeReference, string>();
        private readonly Dictionary<MethodDefinition, string> _helpers = new Dictionary<MethodDefinition, string>();

        internal Names(Programs programs, ModuleDefinition module)
        {
            _programs = programs;
            _module = module;
        }

        internal ModuleDefinition Module { get { return _module; } }

        internal string Type(TypeReference type) { return Type(type, null, null); }

        // With arguments, the type parameters of a member are replaced by what it is used with.
        private string Type(TypeReference type, IList<TypeReference> ofType, IList<TypeReference> ofMethod)
        {
            var parameter = type as GenericParameter;
            if (parameter != null)
            {
                bool belongsToType = parameter.Type == GenericParameterType.Type;
                var arguments = belongsToType ? ofType : ofMethod;
                if (arguments != null && parameter.Position < arguments.Count) return Type(arguments[parameter.Position]);
                return (belongsToType ? "!" : "!!") + parameter.Position;
            }
            var generic = type as GenericInstanceType;
            if (generic != null)
                return Plain(generic.ElementType) + "<" + string.Join(",", generic.GenericArguments.Select(a => Type(a, ofType, ofMethod))) + ">";
            var array = type as ArrayType;
            if (array != null)
                return Type(array.ElementType, ofType, ofMethod) + (array.IsVector ? "[]" : "[" + new string(',', array.Rank - 1) + "*]");
            var required = type as RequiredModifierType;
            if (required != null) return Type(required.ElementType, ofType, ofMethod) + " modreq(" + Type(required.ModifierType) + ")";
            var optional = type as OptionalModifierType;
            if (optional != null) return Type(optional.ElementType, ofType, ofMethod) + " modopt(" + Type(optional.ModifierType) + ")";
            var pointer = type as FunctionPointerType;
            if (pointer != null) return "method " + Type(pointer.ReturnType) + "(" + string.Join(",", pointer.Parameters.Select(p => Type(p.ParameterType))) + ")";
            var specification = type as TypeSpecification;
            if (specification == null) return Plain(type);
            return Type(specification.ElementType, ofType, ofMethod) +
                (type is ByReferenceType ? "&" : type is PointerType ? "*" : type is PinnedType ? " pinned" : " " + type.GetType().Name);
        }

        private string Plain(TypeReference type)
        {
            string name;
            if (_plain.TryGetValue(type, out name)) return name;
            name = type.FullName;
            if (_module == _programs.Base)
            {
                var own = _programs.Own(type, _module);
                if (own != null && !_programs.IsHelper(own))
                {
                    var counterpart = _programs.Counterparts.Type(own);
                    name = counterpart != null ? counterpart.FullName : "?" + name;
                }
            }
            return _plain[type] = name;
        }

        // The part of a method that has to be the same for it to be the same method.
        internal string Signature(MethodReference method, string name)
        {
            method = method.GetElementMethod();
            return Type(method.ReturnType) + " " + name + "`" + method.GenericParameters.Count + "(" +
                string.Join(",", method.Parameters.Select(p => Type(p.ParameterType))) + ")" + (method.HasThis ? "" : " static");
        }

        internal string Method(MethodReference method)
        {
            var element = method.GetElementMethod();
            string name = element.Name;
            var own = method.DeclaringType is ArrayType ? null : _programs.Own(method.DeclaringType.GetElementType(), _module);
            bool isHelper = own != null && _programs.IsHelper(own);
            if (isHelper && !Importer.IsStateful(own))
            {
                // Helpers are numbered in the order they were needed, which says nothing about what they do.
                var helper = own.Methods.FirstOrDefault(m => m == element || Signature(m, m.Name) == Signature(element, name));
                if (helper != null) return "helper " + own.FullName + " " + _programs.HelperNumber(Helper(helper));
            }
            if (own != null && !isHelper && _module == _programs.Base && Counterparts.IsNumbered(name))
            {
                var definition = own.Methods.FirstOrDefault(m => m.Name == name);
                var counterpart = definition == null ? null : _programs.Counterparts.Method(definition);
                name = counterpart != null ? counterpart.Name : "?" + name;
            }
            var instance = method as GenericInstanceMethod;
            return Type(method.DeclaringType) + "::" + Signature(element, name) +
                (instance == null ? "" : "<" + string.Join(",", instance.GenericArguments.Select(Type)) + ">");
        }

        internal string Field(FieldReference field)
        {
            string name = field.Name;
            var own = _programs.Own(field.DeclaringType.GetElementType(), _module);
            if (own != null && !_programs.IsHelper(own) && _module == _programs.Base && Counterparts.IsNumbered(name))
            {
                var definition = own.Fields.FirstOrDefault(f => f.Name == name);
                var counterpart = definition == null ? null : _programs.Counterparts.Field(definition);
                name = counterpart != null ? counterpart.Name : "?" + name;
            }
            return Type(field.DeclaringType) + "::" + Type(field.FieldType) + " " + name;
        }

        // Everything a helper does, as text.
        internal string Helper(MethodDefinition method)
        {
            string text;
            if (_helpers.TryGetValue(method, out text)) return text;
            // Stands for the helper while its own text is put together, in case it calls itself.
            _helpers[method] = method.FullName;
            text = Signature(method, "");
            if (method.HasBody)
            {
                var listing = new Listing(_programs, method, this);
                text += "\n" + string.Join(",", method.Body.Variables.Select(v => Type(v.VariableType))) + "\n" +
                    string.Join("\n", listing.Lines.Select(l => l.Text + " " + l.Slot + " " + string.Join(",", l.Targets))) + "\n" +
                    string.Join("\n", listing.Ranges.Select(r => r.Kind + " " + string.Join(",", r.Edges)));
            }
            return _helpers[method] = text;
        }

        // ---- What a member takes from the stack and leaves there

        private static void Arguments(MemberReference member, out IList<TypeReference> ofType, out IList<TypeReference> ofMethod)
        {
            var type = member.DeclaringType as GenericInstanceType;
            var method = member as GenericInstanceMethod;
            ofType = type == null ? null : type.GenericArguments;
            ofMethod = method == null ? null : method.GenericArguments;
        }

        internal List<string> Takes(MethodReference method, bool creates)
        {
            IList<TypeReference> ofType, ofMethod;
            Arguments(method, out ofType, out ofMethod);
            var result = new List<string>();
            if (method.HasThis && !creates) result.Add(Type(method.DeclaringType) + (method.DeclaringType.IsValueType ? "&" : ""));
            result.AddRange(method.Parameters.Select(p => Type(p.ParameterType, ofType, ofMethod)));
            return result;
        }

        // null for nothing.
        internal string Leaves(MethodReference method, bool creates)
        {
            IList<TypeReference> ofType, ofMethod;
            Arguments(method, out ofType, out ofMethod);
            if (creates) return Type(method.DeclaringType);
            string type = Type(method.ReturnType, ofType, ofMethod);
            return type == "System.Void" ? null : type;
        }

        internal string Value(FieldReference field)
        {
            IList<TypeReference> ofType, ofMethod;
            Arguments(field, out ofType, out ofMethod);
            return Type(field.FieldType, ofType, ofMethod);
        }
    }

    // ---- Which type, method or field of the new game program is the same as one of the published program

    private sealed class Counterparts
    {
        // The compiler numbers lambdas, closures and async methods by the place of their method in its type,
        // so one more method in front of it renames them all. What does not change is the method they belong to.
        // The second number, and the only one of a lambda inside a closure, counts within that method.
        private static readonly Regex Numbered = new Regex(@"^(<.*>(?:(?:c__DisplayClass|b__|9__|g__[^|]*\|)(?=\d+_)|(?:c__|d__|o__)(?=\d)))(\d+)(.*)$", RegexOptions.CultureInvariant);

        private readonly Programs _programs;
        private readonly Dictionary<TypeDefinition, TypeDefinition> _types = new Dictionary<TypeDefinition, TypeDefinition>();
        private readonly Dictionary<TypeDefinition, Dictionary<IMemberDefinition, HashSet<MethodDefinition>>> _users =
            new Dictionary<TypeDefinition, Dictionary<IMemberDefinition, HashSet<MethodDefinition>>>();
        private readonly Dictionary<string, string> _origins = new Dictionary<string, string>(StringComparer.Ordinal);

        internal Counterparts(Programs programs) { _programs = programs; }

        internal static bool IsNumbered(string name) { return name.Length > 0 && name[0] == '<' && Numbered.IsMatch(name); }

        private static string WithoutNumber(string name) { return Numbered.Replace(name, "$1#$3"); }

        internal TypeDefinition Type(TypeDefinition type)
        {
            TypeDefinition found;
            if (_types.TryGetValue(type, out found)) return found;
            if (type.DeclaringType == null) found = _programs.Find(_programs.Game, type.FullName);
            else
            {
                var parent = Type(type.DeclaringType);
                if (parent != null) found = Pair(type, type.DeclaringType.NestedTypes, parent.NestedTypes, t => t.GenericParameters.Count.ToString());
            }
            return _types[type] = found;
        }

        internal MethodDefinition Method(MethodDefinition method)
        {
            var type = Type(method.DeclaringType);
            if (type == null) return null;
            return Pair(method, method.DeclaringType.Methods, type.Methods,
                m => (m.Module == _programs.Base ? _programs.BaseNames : _programs.GameNames).Signature(m, ""));
        }

        internal FieldDefinition Field(FieldDefinition field)
        {
            var type = Type(field.DeclaringType);
            if (type == null) return null;
            return Pair(field, field.DeclaringType.Fields, type.Fields,
                f => (f.Module == _programs.Base ? _programs.BaseNames : _programs.GameNames).Type(f.FieldType));
        }

        private T Pair<T>(T wanted, IEnumerable<T> siblings, IEnumerable<T> candidates, Func<T, string> shape) where T : class, IMemberDefinition
        {
            bool numbered = IsNumbered(wanted.Name);
            string name = numbered ? WithoutNumber(wanted.Name) : wanted.Name, wantedShape = null;
            Func<T, bool> fits = c => (numbered ? IsNumbered(c.Name) && WithoutNumber(c.Name) == name : c.Name == name) &&
                shape(c) == (wantedShape ?? (wantedShape = shape(wanted)));
            var found = candidates.Where(fits).ToArray();
            if (!numbered) return found.Length == 1 ? found[0] : null;
            var alike = siblings.Where(fits).ToArray();
            // The parameters of the method may have changed, its name alone will do when nothing else has the same one.
            foreach (bool full in new[] { true, false })
            {
                string origin = Origin(wanted, full);
                if (origin.Length == 0 || alike.Count(s => Origin(s, full) == origin) != 1) continue;
                var same = found.Where(c => Origin(c, full) == origin).ToArray();
                if (same.Length > 0) return same.Length == 1 ? same[0] : null;
            }
            return null;
        }

        // The methods in the source text that lead to something the compiler made up.
        private string Origin(IMemberDefinition member, bool full)
        {
            bool isBase = Module(member) == _programs.Base;
            string key = (isBase ? "b" : "g") + (full ? "f " : "n ") + member.FullName, text;
            if (_origins.TryGetValue(key, out text)) return text;
            var result = new SortedSet<string>(StringComparer.Ordinal);
            var seen = new HashSet<IMemberDefinition>();
            var open = new Stack<IMemberDefinition>();
            open.Push(member);
            while (open.Count > 0)
            {
                var current = open.Pop();
                if (!seen.Add(current)) continue;
                HashSet<MethodDefinition> users;
                if (!Users(current).TryGetValue(current, out users)) continue;
                foreach (var user in users)
                {
                    int before = open.Count;
                    if (IsNumbered(user.Name)) open.Push(user);
                    for (var type = user.DeclaringType; type != null; type = type.DeclaringType) if (IsNumbered(type.Name)) open.Push(type);
                    if (open.Count == before) result.Add(full ? user.FullName : user.DeclaringType.FullName + "::" + user.Name);
                }
            }
            return _origins[key] = string.Join("\n", result);
        }

        private static ModuleDefinition Module(IMemberDefinition member)
        {
            return ((MemberReference)member).Module;
        }

        private static TypeDefinition Outermost(IMemberDefinition member)
        {
            return RuntimeAdapterHooks.Outermost(member as TypeDefinition ?? member.DeclaringType);
        }

        private Dictionary<IMemberDefinition, HashSet<MethodDefinition>> Users(IMemberDefinition member)
        {
            var outer = Outermost(member);
            Dictionary<IMemberDefinition, HashSet<MethodDefinition>> users;
            if (_users.TryGetValue(outer, out users)) return users;
            _users[outer] = users = new Dictionary<IMemberDefinition, HashSet<MethodDefinition>>();
            var open = new Stack<TypeDefinition>();
            open.Push(outer);
            while (open.Count > 0)
            {
                var type = open.Pop();
                foreach (var nested in type.NestedTypes) open.Push(nested);
                foreach (var method in type.Methods.Where(m => m.HasBody))
                {
                    foreach (var variable in method.Body.Variables) AddUser(users, outer, method, variable.VariableType);
                    foreach (var instruction in method.Body.Instructions) AddUser(users, outer, method, instruction.Operand as MemberReference);
                }
            }
            return users;
        }

        private static void AddUser(Dictionary<IMemberDefinition, HashSet<MethodDefinition>> users, TypeDefinition outer, MethodDefinition user, MemberReference used)
        {
            if (used == null || used is GenericParameter) return;
            var type = used as TypeReference;
            if (type == null)
            {
                AddUser(users, outer, user, used.DeclaringType);
                var instance = used as GenericInstanceMethod;
                if (instance != null) foreach (var argument in instance.GenericArguments) AddUser(users, outer, user, argument);
                var owner = used.DeclaringType == null ? null : used.DeclaringType.GetElementType() as TypeDefinition;
                if (owner == null || !IsNumbered(used.Name) || Outermost(owner) != outer) return;
                var member = used is FieldReference ? (IMemberDefinition)owner.Fields.FirstOrDefault(f => f.Name == used.Name)
                    : owner.Methods.FirstOrDefault(m => m.Name == used.Name);
                if (member != null && member != user) AddUser(users, member, user);
                return;
            }
            var generic = type as GenericInstanceType;
            if (generic != null) foreach (var argument in generic.GenericArguments) AddUser(users, outer, user, argument);
            var definition = type.GetElementType() as TypeDefinition;
            if (definition == null || Outermost(definition) != outer) return;
            for (; definition != null; definition = definition.DeclaringType)
                if (IsNumbered(definition.Name) && !IsInside(user, definition)) AddUser(users, definition, user);
        }

        private static void AddUser(Dictionary<IMemberDefinition, HashSet<MethodDefinition>> users, IMemberDefinition used, MethodDefinition user)
        {
            HashSet<MethodDefinition> known;
            if (!users.TryGetValue(used, out known)) users[used] = known = new HashSet<MethodDefinition>();
            known.Add(user);
        }

        private static bool IsInside(MethodDefinition method, TypeDefinition type)
        {
            for (var current = method.DeclaringType; current != null; current = current.DeclaringType) if (current == type) return true;
            return false;
        }
    }

    // ---- A method body that can be compared: long forms only, places instead of references to instructions

    private sealed class Line
    {
        internal Instruction Source;
        internal OpCode OpCode;
        internal object Operand;
        // Number of an argument, counting "this", or of a local variable.
        internal int Slot = -1;
        internal bool IsLocal, IsOurs;
        // Leaves out the number of a local variable and the places a jump leads to.
        internal string Text;
        internal int[] Targets = new int[0];

        internal Line Copy() { return (Line)MemberwiseClone(); }
        internal bool Is(Code code) { return OpCode.Code == code; }
        internal bool IsCall { get { return Is(Code.Call) || Is(Code.Callvirt) || Is(Code.Newobj); } }
        internal bool EndsFlow { get { return Is(Code.Br) || Is(Code.Ret) || Is(Code.Throw) || Is(Code.Leave) || Is(Code.Rethrow) || Is(Code.Endfinally) || Is(Code.Endfilter); } }
    }

    // Try start, try end, handler start, handler end, filter start. The place after the last line stands for the end, -1 for no filter.
    private sealed class Range
    {
        internal string Kind;
        internal int[] Edges;
    }

    private sealed class Listing
    {
        private struct LongForm { internal OpCode OpCode; internal int Value; }
        private static readonly Dictionary<Code, LongForm> LongForms = ReadLongForms();

        internal readonly MethodDefinition Method;
        internal readonly Names Names;
        internal readonly List<Line> Lines;
        internal readonly List<Range> Ranges;

        internal Listing(MethodDefinition method, Names names, List<Line> lines, List<Range> ranges)
        {
            Method = method;
            Names = names;
            Lines = lines;
            Ranges = ranges;
        }

        internal Listing(Programs programs, MethodDefinition method, Names names)
        {
            Method = method;
            Names = names;
            Lines = new List<Line>();
            Ranges = new List<Range>();
            var places = new Dictionary<Instruction, int>();
            foreach (var instruction in method.Body.Instructions) places[instruction] = places.Count;
            foreach (var instruction in method.Body.Instructions) Lines.Add(Read(programs, instruction, places));
            Func<Instruction, int> at = i => i == null ? places.Count : places[i];
            foreach (var handler in method.Body.ExceptionHandlers)
                Ranges.Add(new Range
                {
                    Kind = handler.HandlerType + " " + (handler.CatchType == null ? "" : names.Type(handler.CatchType)),
                    Edges = new[] { at(handler.TryStart), at(handler.TryEnd), at(handler.HandlerStart), at(handler.HandlerEnd),
                        handler.FilterStart == null ? -1 : at(handler.FilterStart) }
                });
        }

        private static Dictionary<Code, LongForm> ReadLongForms()
        {
            var all = typeof(OpCodes).GetFields().Select(f => (OpCode)f.GetValue(null)).ToDictionary(o => o.Name, StringComparer.Ordinal);
            var result = new Dictionary<Code, LongForm>();
            foreach (var opCode in all.Values)
            {
                int dot = opCode.Name.LastIndexOf('.');
                string start = dot < 0 ? "" : opCode.Name.Substring(0, dot), end = opCode.Name.Substring(dot + 1);
                int value;
                if (start != "ldarg" && start != "ldloc" && start != "stloc" && start != "ldc.i4") { if (end != "s") continue; value = -1; }
                else if (end == "m1") value = -1;
                else if (!int.TryParse(end, out value)) value = -1;
                result[opCode.Code] = new LongForm { OpCode = all[start], Value = value };
            }
            return result;
        }

        private Line Read(Programs programs, Instruction instruction, Dictionary<Instruction, int> places)
        {
            var line = new Line { Source = instruction, OpCode = instruction.OpCode, Operand = instruction.Operand };
            LongForm form;
            bool isShort = LongForms.TryGetValue(instruction.OpCode.Code, out form);
            if (isShort) line.OpCode = form.OpCode;
            string operand = "";
            switch (line.OpCode.Code)
            {
                case Code.Ldarg: case Code.Ldarga: case Code.Starg:
                    var parameter = instruction.Operand as ParameterDefinition;
                    line.Slot = parameter == null ? form.Value : parameter.Index + (Method.HasThis ? 1 : 0);
                    operand = line.Slot.ToString();
                    break;
                case Code.Ldloc: case Code.Ldloca: case Code.Stloc:
                    var variable = instruction.Operand as VariableDefinition ?? Method.Body.Variables[form.Value];
                    line.Slot = variable.Index;
                    line.IsLocal = true;
                    line.IsOurs = programs.IsOurs(variable.VariableType, Names.Module);
                    operand = Names.Type(variable.VariableType);
                    break;
                case Code.Ldc_I4:
                    line.Operand = instruction.Operand == null ? form.Value : Convert.ToInt32(instruction.Operand);
                    operand = line.Operand.ToString();
                    break;
                default:
                    operand = Describe(programs, line, places);
                    break;
            }
            line.Text = line.OpCode.Name + " " + operand;
            return line;
        }

        private string Describe(Programs programs, Line line, Dictionary<Instruction, int> places)
        {
            object operand = line.Operand;
            if (operand == null) return "";
            if (operand is Instruction) { line.Targets = new[] { places[(Instruction)operand] }; return ""; }
            if (operand is Instruction[]) { line.Targets = ((Instruction[])operand).Select(i => places[i]).ToArray(); return line.Targets.Length.ToString(); }
            line.IsOurs = programs.IsOurs(operand as MemberReference, Names.Module);
            if (operand is TypeReference) return Names.Type((TypeReference)operand);
            if (operand is MethodReference) return Names.Method((MethodReference)operand);
            if (operand is FieldReference) return Names.Field((FieldReference)operand);
            if (operand is double) return BitConverter.DoubleToInt64Bits((double)operand).ToString();
            if (operand is float) return BitConverter.ToInt32(BitConverter.GetBytes((float)operand), 0).ToString();
            return operand.ToString();
        }

        internal string At(int place)
        {
            return place >= Lines.Count ? "the end" : Lines[place].Text;
        }

        // Which protected blocks this line is in.
        internal static string Enclosing(IEnumerable<Range> ranges, int place)
        {
            return string.Join("; ", ranges.Select(r => (r.Edges[0] <= place && place < r.Edges[1] ? "try " + r.Kind : "") +
                (r.Edges[2] <= place && place < r.Edges[3] ? "handler " + r.Kind : "") +
                (r.Edges[4] >= 0 && r.Edges[4] <= place && place < r.Edges[2] ? "filter " + r.Kind : "")).Where(t => t.Length > 0));
        }
    }

    // ---- Copies of members of the published program that the new one can use

    private sealed class Importer
    {
        private readonly Programs _programs;
        private readonly ModuleDefinition _game;
        private readonly Dictionary<string, AssemblyDefinition> _libraries = new Dictionary<string, AssemblyDefinition>(StringComparer.Ordinal);
        private readonly Dictionary<MethodDefinition, MethodDefinition> _helpers = new Dictionary<MethodDefinition, MethodDefinition>();
        private readonly Dictionary<TypeDefinition, TypeDefinition> _helperTypes = new Dictionary<TypeDefinition, TypeDefinition>();
        private HashSet<string> _knownTypes, _knownMembers;
        // Of the method at hand. Nothing of it reaches the game program before the whole method is known to fit.
        private readonly List<MethodDefinition> _newHelpers = new List<MethodDefinition>();
        private readonly List<TypeDefinition> _newHelperTypes = new List<TypeDefinition>();
        private readonly Dictionary<MethodDefinition, TypeDefinition> _helperOwners = new Dictionary<MethodDefinition, TypeDefinition>();
        // Bodies wait until everything is declared, because helpers can use each other in any order.
        private readonly Queue<Action> _open = new Queue<Action>();
        private bool _isBusy;
        private int _references;
        // The types a member is declared with exist when the member does.
        private bool _isKnown;

        internal Importer(Programs programs)
        {
            _programs = programs;
            _game = programs.Game;
        }

        internal void Begin()
        {
            _references = _game.AssemblyReferences.Count;
            _newHelpers.Clear();
            _newHelperTypes.Clear();
        }

        internal void Discard()
        {
            foreach (var method in _helpers.Where(h => _newHelpers.Contains(h.Value)).Select(h => h.Key).ToArray()) _helpers.Remove(method);
            foreach (var type in _helperTypes.Where(h => _newHelperTypes.Contains(h.Value)).Select(h => h.Key).ToArray()) _helperTypes.Remove(type);
            _open.Clear();
            while (_game.AssemblyReferences.Count > _references) _game.AssemblyReferences.RemoveAt(_game.AssemblyReferences.Count - 1);
        }

        internal void Keep()
        {
            foreach (var type in _newHelperTypes)
            {
                if (type.DeclaringType == null) _game.Types.Add(type);
                _programs.Add(type);
            }
            foreach (var method in _newHelpers.Where(_helperOwners.ContainsKey)) _helperOwners[method].Methods.Add(method);
            _newHelpers.Clear();
            _newHelperTypes.Clear();
        }

        internal object Operand(object operand, MethodDefinition user)
        {
            if (operand is TypeReference) return Type((TypeReference)operand, user.DeclaringType, user);
            if (operand is MethodReference) return Method((MethodReference)operand, user);
            if (operand is FieldReference) return Field((FieldReference)operand, user);
            if (operand is Mono.Cecil.CallSite) throw new MismatchException("Calls through a function pointer are not supported");
            return operand;
        }

        // ofType and ofMethod own the type parameters that a type refers to by number.
        internal TypeReference Type(TypeReference type, IGenericParameterProvider ofType, IGenericParameterProvider ofMethod)
        {
            var parameter = type as GenericParameter;
            if (parameter != null) return Parameter(parameter.Type == GenericParameterType.Type ? ofType : ofMethod, parameter.Position);
            var generic = type as GenericInstanceType;
            if (generic != null)
            {
                var instance = new GenericInstanceType(Type(generic.ElementType, ofType, ofMethod));
                foreach (var argument in generic.GenericArguments) instance.GenericArguments.Add(Type(argument, ofType, ofMethod));
                return instance;
            }
            var array = type as ArrayType;
            if (array != null)
            {
                var copy = new ArrayType(Type(array.ElementType, ofType, ofMethod), array.Rank);
                if (!array.IsVector)
                {
                    copy.Dimensions.Clear();
                    foreach (var dimension in array.Dimensions) copy.Dimensions.Add(dimension);
                }
                return copy;
            }
            if (type is ByReferenceType) return new ByReferenceType(Type(((TypeSpecification)type).ElementType, ofType, ofMethod));
            if (type is PointerType) return new PointerType(Type(((TypeSpecification)type).ElementType, ofType, ofMethod));
            if (type is PinnedType) return new PinnedType(Type(((TypeSpecification)type).ElementType, ofType, ofMethod));
            var required = type as RequiredModifierType;
            if (required != null) return new RequiredModifierType(Type(required.ModifierType, ofType, ofMethod), Type(required.ElementType, ofType, ofMethod));
            if (type is TypeSpecification) throw new MismatchException("Unknown kind of type: " + type.FullName);

            var own = _programs.Own(type, _programs.Base);
            if (own != null)
            {
                if (_programs.IsHelper(own)) return HelperType(own);
                var counterpart = _programs.Counterparts.Type(own);
                if (counterpart == null) throw new MissingException("The game no longer has the type " + own.FullName);
                return counterpart;
            }
            if (!_isKnown && _programs.LooksAtEngine && (type.MetadataType == MetadataType.Class || type.MetadataType == MetadataType.ValueType)) Definition(type);
            return _game.ImportReference(type);
        }

        private static GenericParameter Parameter(IGenericParameterProvider owner, int position)
        {
            if (owner == null || (owner.IsDefinition && owner.GenericParameters.Count <= position))
                throw new MismatchException("Unknown type parameter " + position);
            while (owner.GenericParameters.Count <= position) owner.GenericParameters.Add(new GenericParameter(owner));
            return owner.GenericParameters[position];
        }

        // ---- Do the members exist? They have to be in the very type that is named: looking further up would find
        // another member with the same name.

        // null: the program is not at hand, but the game already uses the type.
        private TypeDefinition Definition(TypeReference type)
        {
            if (_programs.IsPlugin(type))
            {
                var found = _programs.Find(_programs.Plugin, type.FullName);
                if (found == null) throw new MissingException("The plugin has no type " + type.FullName);
                return found;
            }
            var library = Library(type);
            if (library != null)
            {
                var found = library.MainModule.GetType(type.FullName);
                if (found == null)
                {
                    var forwarded = library.MainModule.ExportedTypes.FirstOrDefault(t => t.FullName == type.FullName);
                    try { found = forwarded == null ? null : forwarded.Resolve(); }
                    catch (AssemblyResolutionException) { }
                }
                if (found != null) return found;
                throw new MissingException(type.Scope.Name + " no longer has the type " + type.FullName);
            }
            // The engine is compiled into the game, so its programs cannot be looked at.
            if (_knownTypes == null) _knownTypes = new HashSet<string>(_game.GetTypeReferences().Select(t => t.FullName), StringComparer.Ordinal);
            if (!_knownTypes.Contains(type.FullName)) throw new MissingException("Cannot tell whether the type " + type.FullName + " exists");
            return null;
        }

        private AssemblyDefinition Library(TypeReference type)
        {
            var name = type.Scope as AssemblyNameReference;
            if (name == null) throw new MismatchException("Unknown origin of the type " + type.FullName);
            AssemblyDefinition library;
            if (_libraries.TryGetValue(name.Name, out library)) return library;
            try { library = _game.AssemblyResolver.Resolve(name); }
            catch (AssemblyResolutionException) { }
            return _libraries[name.Name] = library;
        }

        private void RequireKnown(MemberReference member, string text)
        {
            if (_knownMembers == null)
                _knownMembers = new HashSet<string>(_game.GetMemberReferences().Where(m => !(m.DeclaringType is ArrayType) && !(m.DeclaringType is GenericParameter))
                    .Select(m => Element(_programs.GameNames, m)), StringComparer.Ordinal);
            if (!_knownMembers.Contains(text)) throw new MissingException("Cannot tell whether " + member.FullName + " exists");
        }

        private static string Element(Names names, MemberReference member)
        {
            var method = member as MethodReference;
            return names.Type(member.DeclaringType.GetElementType()) + "::" + (method != null ? names.Signature(method, method.Name)
                : names.Type(((FieldReference)member).FieldType) + " " + member.Name);
        }

        private Names NamesOf(TypeDefinition type)
        {
            return type.Module == _programs.Plugin ? _programs.PluginNames : _programs.GameNames;
        }

        internal MethodDefinition PluginMethod(MethodReference method)
        {
            var type = Definition(method.DeclaringType.GetElementType());
            string wanted = _programs.BaseNames.Signature(method, method.Name);
            var found = type.Methods.FirstOrDefault(m => m.Name == method.Name && _programs.PluginNames.Signature(m, m.Name) == wanted);
            if (found == null) throw new MissingException("The plugin has no " + method.GetElementMethod().FullName);
            return found;
        }

        internal MethodReference Method(MethodReference method, MethodDefinition user)
        {
            var element = method.GetElementMethod();
            var own = method.DeclaringType is ArrayType ? null : _programs.Own(method.DeclaringType.GetElementType(), _programs.Base);
            MethodReference copy;
            if (own != null) copy = OnType(_programs.IsHelper(own) ? HelperMethod(element, own) : GameMethod(element, own), method.DeclaringType, user);
            else copy = OtherMethod(element, method.DeclaringType, user);
            var instance = method as GenericInstanceMethod;
            if (instance == null) return copy;
            var result = new GenericInstanceMethod(copy);
            foreach (var argument in instance.GenericArguments) result.GenericArguments.Add(Type(argument, user.DeclaringType, user));
            return result;
        }

        private MethodDefinition GameMethod(MethodReference method, TypeDefinition own)
        {
            var definition = method as MethodDefinition ??
                own.Methods.FirstOrDefault(m => m.Name == method.Name && _programs.BaseNames.Signature(m, "") == _programs.BaseNames.Signature(method, ""));
            var found = definition == null ? null : _programs.Counterparts.Method(definition);
            if (found == null) throw new MissingException("The game no longer has " + method.FullName);
            return found;
        }

        // A member of a generic type keeps the type parameters of its definition.
        private MethodReference OnType(MethodDefinition found, TypeReference declaringType, MethodDefinition user)
        {
            if (!(declaringType is GenericInstanceType)) return found;
            var copy = new MethodReference(found.Name, found.ReturnType, Type(declaringType, user.DeclaringType, user))
            { HasThis = found.HasThis, ExplicitThis = found.ExplicitThis, CallingConvention = found.CallingConvention };
            foreach (var parameter in found.Parameters) copy.Parameters.Add(new ParameterDefinition(parameter.ParameterType));
            foreach (var parameter in found.GenericParameters) copy.GenericParameters.Add(new GenericParameter(parameter.Name, copy));
            return copy;
        }

        private MethodReference OtherMethod(MethodReference method, TypeReference declaringType, MethodDefinition user)
        {
            if (method.CallingConvention == MethodCallingConvention.VarArg) throw new MismatchException("Variable arguments are not supported: " + method.FullName);
            var type = Type(declaringType, user.DeclaringType, user);
            // Array methods are made up by the runtime.
            if (!(declaringType is ArrayType))
            {
                if (_programs.IsPlugin(declaringType.GetElementType())) PluginMethod(method);
                else if (_programs.LooksAtEngine)
                {
                    var definition = Definition(declaringType.GetElementType());
                    string wanted = _programs.BaseNames.Signature(method, method.Name);
                    if (definition == null) RequireKnown(method, Element(_programs.BaseNames, method));
                    else if (!definition.Methods.Any(m => m.Name == method.Name && _programs.GameNames.Signature(m, m.Name) == wanted))
                        throw new MissingException(declaringType.Scope.Name + " no longer has " + method.FullName);
                }
            }
            var copy = new MethodReference(method.Name, _game.TypeSystem.Void, type)
            { HasThis = method.HasThis, ExplicitThis = method.ExplicitThis, CallingConvention = method.CallingConvention };
            for (int i = 0; i < method.GenericParameters.Count; i++) copy.GenericParameters.Add(new GenericParameter(copy));
            var owner = type.GetElementType();
            copy.ReturnType = Declared(method.ReturnType, owner, copy);
            foreach (var parameter in method.Parameters) copy.Parameters.Add(new ParameterDefinition(Declared(parameter.ParameterType, owner, copy)));
            return copy;
        }

        private FieldReference Field(FieldReference field, MethodDefinition user)
        {
            var own = _programs.Own(field.DeclaringType.GetElementType(), _programs.Base);
            if (own != null)
            {
                FieldDefinition found;
                if (_programs.IsHelper(own)) found = HelperType(own).Fields.FirstOrDefault(f => f.Name == field.Name);
                else
                {
                    var definition = own.Fields.FirstOrDefault(f => f.Name == field.Name);
                    found = definition == null ? null : _programs.Counterparts.Field(definition);
                }
                if (found == null) throw new MissingException("The game no longer has " + field.FullName);
                return !(field.DeclaringType is GenericInstanceType) ? (FieldReference)found
                    : new FieldReference(found.Name, found.FieldType, Type(field.DeclaringType, user.DeclaringType, user));
            }
            var type = Type(field.DeclaringType, user.DeclaringType, user);
            if (_programs.LooksAtEngine || _programs.IsPlugin(field.DeclaringType.GetElementType()))
            {
                var declaring = Definition(field.DeclaringType.GetElementType());
                string wanted = _programs.BaseNames.Type(field.FieldType);
                if (declaring == null) RequireKnown(field, Element(_programs.BaseNames, field));
                else if (!declaring.Fields.Any(f => f.Name == field.Name && NamesOf(declaring).Type(f.FieldType) == wanted))
                    throw new MissingException(field.DeclaringType.Scope.Name + " no longer has " + field.FullName);
            }
            return new FieldReference(field.Name, Declared(field.FieldType, type.GetElementType(), null), type);
        }

        private TypeReference Declared(TypeReference type, IGenericParameterProvider ofType, IGenericParameterProvider ofMethod)
        {
            _isKnown = true;
            try { return Type(type, ofType, ofMethod); }
            finally { _isKnown = false; }
        }

        // ---- Types the author put into the game program

        // A type that is more than a list of methods only makes sense as a whole.
        internal static bool IsStateful(TypeDefinition type)
        {
            return type.IsNested || type.HasNestedTypes || type.HasFields || type.HasInterfaces || type.HasGenericParameters || type.HasProperties || type.HasEvents ||
                type.Methods.Any(m => !m.IsStatic || m.IsConstructor);
        }

        private TypeDefinition HelperType(TypeDefinition source)
        {
            TypeDefinition type;
            if (_helperTypes.TryGetValue(source, out type)) return type;
            if (source.IsNested)
            {
                // Comes with the type it is in.
                var outer = HelperType(source.DeclaringType);
                if (_helperTypes.TryGetValue(source, out type)) return type;
                type = outer.NestedTypes.FirstOrDefault(t => t.Name == source.Name);
                if (type == null) throw new MissingException("The game program has no " + source.FullName);
                return _helperTypes[source] = type;
            }
            type = _programs.Find(_game, source.FullName);
            if (type != null)
            {
                if (IsStateful(source) && !SameHelper(source, type)) throw new MismatchException("The game program already has another " + source.FullName);
                return _helperTypes[source] = type;
            }
            type = Shell(source);
            bool busy = _isBusy;
            _isBusy = true;
            try { Shape(source, type); }
            finally { _isBusy = busy; }
            FillOpen();
            return type;
        }

        // The type and the ones in it, still empty, so that everything can refer to them.
        private TypeDefinition Shell(TypeDefinition source)
        {
            var type = new TypeDefinition(source.Namespace, source.Name, source.Attributes);
            if (source.HasLayoutInfo)
            {
                type.PackingSize = source.PackingSize;
                type.ClassSize = source.ClassSize;
            }
            foreach (var parameter in source.GenericParameters) type.GenericParameters.Add(new GenericParameter(parameter.Name, type) { Attributes = parameter.Attributes });
            _helperTypes[source] = type;
            _newHelperTypes.Add(type);
            foreach (var nested in source.NestedTypes) type.NestedTypes.Add(Shell(nested));
            return type;
        }

        // Attributes are left out, like in the author's own tool. Nothing at run time asks for them.
        private void Shape(TypeDefinition source, TypeDefinition type)
        {
            type.BaseType = source.BaseType == null ? null : Type(source.BaseType, type, null);
            if (!IsStateful(source)) return;
            CopyConstraints(source, type, type, null);
            foreach (var face in source.Interfaces) type.Interfaces.Add(new InterfaceImplementation(Type(face.InterfaceType, type, null)));
            foreach (var field in source.Fields)
            {
                if (field.RVA != 0) throw new MismatchException("Initial data is not supported: " + field.FullName);
                var copy = new FieldDefinition(field.Name, field.Attributes, Type(field.FieldType, type, null));
                if (field.HasConstant) copy.Constant = field.Constant;
                if (field.HasLayoutInfo) copy.Offset = field.Offset;
                type.Fields.Add(copy);
            }
            foreach (var method in source.Methods)
            {
                var copy = Declare(method, method.Name, type);
                _helpers[method] = copy;
                _newHelpers.Add(copy);
                type.Methods.Add(copy);
            }
            Func<MethodDefinition, MethodDefinition> own = method => method == null ? null : _helpers[method];
            foreach (var property in source.Properties)
                type.Properties.Add(new PropertyDefinition(property.Name, property.Attributes, Type(property.PropertyType, type, null))
                { HasThis = property.HasThis, GetMethod = own(property.GetMethod), SetMethod = own(property.SetMethod) });
            foreach (var member in source.Events)
                type.Events.Add(new EventDefinition(member.Name, member.Attributes, Type(member.EventType, type, null))
                { AddMethod = own(member.AddMethod), RemoveMethod = own(member.RemoveMethod), InvokeMethod = own(member.InvokeMethod) });
            foreach (var nested in source.NestedTypes) Shape(nested, _helperTypes[nested]);
        }

        private void CopyConstraints(IGenericParameterProvider source, IGenericParameterProvider copy, IGenericParameterProvider ofType, IGenericParameterProvider ofMethod)
        {
            for (int i = 0; i < source.GenericParameters.Count; i++)
                foreach (var constraint in source.GenericParameters[i].Constraints)
                    copy.GenericParameters[i].Constraints.Add(new GenericParameterConstraint(Type(constraint.ConstraintType, ofType, ofMethod)));
        }

        private void FillOpen()
        {
            if (_isBusy) return;
            _isBusy = true;
            try { while (_open.Count > 0) _open.Dequeue()(); }
            finally { _isBusy = false; }
        }

        private bool SameHelper(TypeDefinition source, TypeDefinition type)
        {
            return Text(source, _programs.BaseNames) == Text(type, _programs.GameNames);
        }

        private static string Text(TypeDefinition type, Names names)
        {
            return type.FullName + " " + (type.BaseType == null ? "" : names.Type(type.BaseType)) + "\n" + string.Join("\n",
                type.Fields.Select(f => names.Type(f.FieldType) + " " + f.Name + " " + f.Attributes + " " + f.Constant)
                .Concat(type.Interfaces.Select(i => names.Type(i.InterfaceType)))
                .Concat(type.Methods.Select(m => m.Name + names.Helper(m)))
                .Concat(type.NestedTypes.Select(t => Text(t, names))).OrderBy(s => s, StringComparer.Ordinal));
        }

        private MethodDefinition HelperMethod(MethodReference reference, TypeDefinition owner)
        {
            var source = reference as MethodDefinition ??
                owner.Methods.FirstOrDefault(m => m.Name == reference.Name && _programs.BaseNames.Signature(m, "") == _programs.BaseNames.Signature(reference, ""));
            if (source == null) throw new MissingException("The published game program has no " + reference.FullName);
            MethodDefinition method;
            if (_helpers.TryGetValue(source, out method)) return method;
            var type = HelperType(owner);
            if (_helpers.TryGetValue(source, out method)) return method;
            if (IsStateful(owner))
            {
                method = type.Methods.FirstOrDefault(m => m.Name == source.Name && _programs.GameNames.Signature(m, "") == _programs.BaseNames.Signature(source, ""));
                if (method == null) throw new MissingException("The game program has no " + source.FullName);
                return _helpers[source] = method;
            }
            var taken = new HashSet<string>(type.Methods.Concat(_newHelpers.Where(m => _helperOwners.ContainsKey(m) && _helperOwners[m] == type)).Select(m => m.Name), StringComparer.Ordinal);
            if (taken.Contains(source.Name))
            {
                // The same one may be there already, possibly under another number.
                string text = _programs.BaseNames.Helper(source);
                method = type.Methods.FirstOrDefault(m => _programs.GameNames.Helper(m) == text);
                if (method != null) return _helpers[source] = method;
            }
            string name = source.Name, stem = source.Name.TrimEnd("0123456789".ToCharArray());
            for (int number = 0; taken.Contains(name); number++) name = stem + number;
            method = Declare(source, name, type);
            _helpers[source] = method;
            _newHelpers.Add(method);
            _helperOwners[method] = type;
            FillOpen();
            return method;
        }

        // Its body follows when everything is declared.
        private MethodDefinition Declare(MethodDefinition source, string name, TypeDefinition owner)
        {
            if (source.HasPInvokeInfo || !source.HasBody && !source.IsAbstract && !source.IsRuntime) throw new MismatchException("A method without code is not supported: " + source.FullName);
            var method = new MethodDefinition(name, source.Attributes, _game.TypeSystem.Void) { ImplAttributes = source.ImplAttributes };
            foreach (var parameter in source.GenericParameters) method.GenericParameters.Add(new GenericParameter(parameter.Name, method) { Attributes = parameter.Attributes });
            CopyConstraints(source, method, owner, method);
            method.ReturnType = Type(source.ReturnType, owner, method);
            foreach (var parameter in source.Parameters)
            {
                var copy = new ParameterDefinition(parameter.Name, parameter.Attributes, Type(parameter.ParameterType, owner, method));
                if (parameter.HasConstant) copy.Constant = parameter.Constant;
                method.Parameters.Add(copy);
            }
            _open.Enqueue(() =>
            {
                try
                {
                    foreach (var other in source.Overrides) method.Overrides.Add(Method(other, method));
                    if (source.HasBody) Fill(source, method, owner);
                }
                catch (MissingException ex) { throw new MissingException(source.FullName + ": " + ex.Message); }
                catch (MismatchException ex) { throw new MismatchException(source.FullName + ": " + ex.Message); }
            });
            return method;
        }

        private void Fill(MethodDefinition source, MethodDefinition method, TypeDefinition owner)
        {
            var body = method.Body;
            body.InitLocals = source.Body.InitLocals;
            foreach (var variable in source.Body.Variables) body.Variables.Add(new VariableDefinition(Type(variable.VariableType, owner, method)));
            var copies = source.Body.Instructions.ToDictionary(i => i, i => Instruction.Create(OpCodes.Nop));
            foreach (var instruction in source.Body.Instructions)
            {
                var copy = copies[instruction];
                object operand = instruction.Operand;
                RequireWorking(operand as MethodReference);
                copy.OpCode = instruction.OpCode;
                if (operand is Instruction) copy.Operand = copies[(Instruction)operand];
                else if (operand is Instruction[]) copy.Operand = ((Instruction[])operand).Select(i => copies[i]).ToArray();
                else if (operand is VariableDefinition) copy.Operand = body.Variables[((VariableDefinition)operand).Index];
                else if (operand is ParameterDefinition)
                    copy.Operand = ((ParameterDefinition)operand).Index < 0 ? body.ThisParameter : method.Parameters[((ParameterDefinition)operand).Index];
                else copy.Operand = Operand(operand, method);
                body.Instructions.Add(copy);
            }
            Func<Instruction, Instruction> at = i => i == null ? null : copies[i];
            foreach (var handler in source.Body.ExceptionHandlers)
                body.ExceptionHandlers.Add(new ExceptionHandler(handler.HandlerType)
                {
                    CatchType = handler.CatchType == null ? null : Type(handler.CatchType, owner, method),
                    TryStart = at(handler.TryStart), TryEnd = at(handler.TryEnd), FilterStart = at(handler.FilterStart),
                    HandlerStart = at(handler.HandlerStart), HandlerEnd = at(handler.HandlerEnd)
                });
        }

        // A plugin method that no longer works would fail in the middle of the game's own code.
        internal void RequireWorking(MethodReference method)
        {
            if (method == null || method.DeclaringType is ArrayType || !_programs.IsPlugin(method.DeclaringType.GetElementType())) return;
            var definition = PluginMethod(method);
            if (_programs.IsUnsafe(definition.FullName))
                throw new MissingException(definition.FullName + " no longer works with this game program");
        }
    }

    // ---- What a few added lines do

    private sealed class Span
    {
        internal int Start, End;
        // Types of the values on the stack that the lines use up, the topmost last.
        internal List<string> Taken;
        // Places outside that the lines jump to, apart from the one right behind them.
        internal List<int> Exits = new List<int>();
        // The call that takes the place of a call of the game, or -1.
        internal int Replacement = -1;
        // The line of the new game program in front of which it goes, or the one that is replaced.
        internal int At;

        internal bool Contains(int place) { return place >= Start && place < End; }
    }

    // Follows the values on the stack through added lines to see whether all of them belong to the plugin call among them.
    private sealed class Analysis
    {
        private sealed class Slot
        {
            internal List<int> From = new List<int>();
            // How deep below the first line the value was, or -1 when one of the lines made it.
            internal int Depth = -1;
            internal string Type;
        }

        private sealed class State
        {
            internal int Taken;
            internal List<Slot> Stack = new List<Slot>();

            internal State Copy()
            {
                return new State { Taken = Taken, Stack = Stack.Select(s => new Slot { From = s.From.ToList(), Depth = s.Depth, Type = s.Type }).ToList() };
            }

            internal void Reach(int taken)
            {
                for (; Taken < taken; Taken++) Stack.Insert(0, new Slot { Depth = Taken });
            }
        }

        private readonly Programs _programs;
        private readonly Listing _code;
        private readonly Names _names;
        private readonly int _start, _end;
        private readonly bool _strict;
        private readonly Func<int, bool> _isNew;
        private readonly int[] _group;
        private readonly Dictionary<int, State> _labels = new Dictionary<int, State>();
        private readonly Dictionary<int, string> _takenTypes = new Dictionary<int, string>();
        private readonly Dictionary<int, List<Slot>> _arguments = new Dictionary<int, List<Slot>>();
        private readonly Dictionary<int, List<int>> _consumers = new Dictionary<int, List<int>>();
        private readonly HashSet<int> _controlled = new HashSet<int>();
        private readonly List<int> _exits = new List<int>();

        // isNew: whether a local variable is only used by added lines.
        private Analysis(Programs programs, Listing code, int start, int end, bool strict, Func<int, bool> isNew)
        {
            _programs = programs;
            _code = code;
            _names = code.Names;
            _start = start;
            _end = end;
            _strict = strict;
            _isNew = isNew;
            _group = Enumerable.Range(0, end - start).ToArray();
        }

        // Throws when the lines are not the author's alone. replaced: the call of the game that is no longer made.
        // strict: the game has changed the method, so the lines may also be left over from what it dropped.
        internal static Span Read(Programs programs, Listing code, int start, int end, Line replaced, Names replacedNames, bool strict, Func<int, bool> isNew)
        {
            var analysis = new Analysis(programs, code, start, end, strict, isNew);
            var last = analysis.Follow();
            var span = new Span { Start = start, End = end, Exits = analysis._exits };
            analysis.CheckBalance(last, replaced, replacedNames, span);
            analysis.CheckConnected();
            if (strict) analysis.CheckHarmless();
            for (int i = start; i < end; i++)
                if (i != span.Replacement && code.Lines[i].IsOurs && code.Lines[i].IsCall)
                {
                    analysis.CheckNotReplacement(i);
                    analysis.CheckWrapped(i);
                }
            return span;
        }

        private static MismatchException Unknown(string what, Line line)
        {
            return new MismatchException(what + ": " + line.Text);
        }

        private int Group(int line)
        {
            int i = line - _start;
            while (_group[i] != i) i = _group[i] = _group[_group[i]];
            return i;
        }

        private void Join(int a, int b) { _group[Group(a)] = Group(b); }

        private Slot Pop(State state, int line, string type)
        {
            Slot slot;
            if (state.Stack.Count == 0) slot = new Slot { Depth = state.Taken++ };
            else
            {
                slot = state.Stack[state.Stack.Count - 1];
                state.Stack.RemoveAt(state.Stack.Count - 1);
            }
            if (slot.Depth >= 0 && type != null) _takenTypes[slot.Depth] = type;
            foreach (int from in slot.From)
            {
                Join(line, from);
                if (!_consumers.ContainsKey(from)) _consumers[from] = new List<int>();
                _consumers[from].Add(line);
            }
            return slot;
        }

        private static void Push(State state, int line, string type)
        {
            state.Stack.Add(new Slot { From = new List<int> { line }, Type = type });
        }

        private static State Merge(State a, State b, Line line)
        {
            if (a == null || b == null) return a ?? b;
            int taken = Math.Max(a.Taken, b.Taken);
            a.Reach(taken);
            b.Reach(taken);
            if (a.Stack.Count != b.Stack.Count) throw Unknown("The added code leaves different values behind", line);
            for (int i = 0; i < a.Stack.Count; i++)
            {
                Slot x = a.Stack[i], y = b.Stack[i];
                if (x.Depth != y.Depth) x.Depth = -1;
                x.From = x.From.Union(y.From).ToList();
                if (x.Type == "null") x.Type = y.Type;
                else if (y.Type != "null" && x.Type != y.Type) x.Type = null;
            }
            return a;
        }

        private void Jump(State state, int line, int target)
        {
            if (target > line && target <= _end)
            {
                State known;
                _labels.TryGetValue(target, out known);
                _labels[target] = Merge(state.Copy(), known, _code.Lines[line]);
                return;
            }
            if (target >= _start && target <= line) throw Unknown("The added code contains a loop", _code.Lines[line]);
            if (state.Stack.Count > 0 || state.Taken > 0) throw Unknown("The added code jumps away with values on the stack", _code.Lines[line]);
            _exits.Add(target);
        }

        private State Follow()
        {
            var state = new State();
            for (int i = _start; i < _end; i++)
            {
                var line = _code.Lines[i];
                State label;
                if (_labels.TryGetValue(i, out label)) state = Merge(label, state, line);
                if (state == null) throw Unknown("Part of the added code is never reached", line);
                if (Step(state, i, line)) state = null;
            }
            State end;
            if (_labels.TryGetValue(_end, out end)) state = Merge(end, state, _code.Lines[_end - 1]);
            return state;
        }

        // Returns whether the next line can only be reached by a jump.
        private bool Step(State state, int i, Line line)
        {
            if (line.OpCode.OpCodeType == OpCodeType.Prefix)
            {
                if (i + 1 == _end) throw Unknown("Incomplete added code", line);
                Join(i, i + 1);
                return false;
            }
            switch (line.OpCode.Code)
            {
                case Code.Nop: return false;
                case Code.Leave: case Code.Switch: case Code.Calli: case Code.Jmp: case Code.Endfinally: case Code.Endfilter: case Code.Rethrow:
                    throw Unknown("Unsupported instruction in the added code", line);
                case Code.Ret:
                    if (_code.Method.ReturnType.FullName != "System.Void") Pop(state, i, null);
                    if (state.Stack.Count > 0 || state.Taken > 0) throw Unknown("The added code returns with values on the stack", line);
                    return true;
                case Code.Throw:
                    Pop(state, i, null);
                    return true;
                case Code.Call: case Code.Callvirt: case Code.Newobj:
                    var method = (MethodReference)line.Operand;
                    bool creates = line.Is(Code.Newobj);
                    var slots = new List<Slot>();
                    foreach (string type in Enumerable.Reverse(_names.Takes(method, creates))) slots.Insert(0, Pop(state, i, type));
                    _arguments[i] = slots;
                    string left = _names.Leaves(method, creates);
                    if (left != null) Push(state, i, left);
                    return false;
                case Code.Dup:
                    var top = Pop(state, i, null);
                    state.Stack.Add(top);
                    state.Stack.Add(new Slot { From = new List<int> { i }, Depth = top.Depth, Type = top.Type });
                    return false;
            }
            if (line.Targets.Length > 0)
            {
                for (int n = Pops(line.OpCode.StackBehaviourPop); n > 0; n--) Pop(state, i, null);
                Jump(state, i, line.Targets[0]);
                return line.Is(Code.Br);
            }
            string value = ValueType(line);
            bool stores = line.OpCode.StackBehaviourPush == StackBehaviour.Push0;
            for (int n = Pops(line.OpCode.StackBehaviourPop), first = n; n > 0; n--) Pop(state, i, stores && n == first ? value : null);
            if (!stores) Push(state, i, value);
            return false;
        }

        private static int Pops(StackBehaviour behaviour)
        {
            switch (behaviour)
            {
                case StackBehaviour.Pop0: return 0;
                case StackBehaviour.Pop1: case StackBehaviour.Popi: case StackBehaviour.Popref: return 1;
                case StackBehaviour.Popi_popi_popi: case StackBehaviour.Popref_popi_popi: case StackBehaviour.Popref_popi_popi8:
                case StackBehaviour.Popref_popi_popr4: case StackBehaviour.Popref_popi_popr8: case StackBehaviour.Popref_popi_popref: return 3;
                case StackBehaviour.PopAll: case StackBehaviour.Varpop: throw new MismatchException("Unsupported instruction in the added code");
                default: return 2;
            }
        }

        // Type of what a line puts on the stack, or takes from its top and keeps. null when it is not worth knowing.
        private string ValueType(Line line)
        {
            switch (line.OpCode.Code)
            {
                case Code.Ldarg: case Code.Starg: return ArgumentType(line.Slot);
                case Code.Ldarga: return ArgumentType(line.Slot) + "&";
                case Code.Ldloc: case Code.Stloc: return _names.Type(_code.Method.Body.Variables[line.Slot].VariableType);
                case Code.Ldloca: return _names.Type(_code.Method.Body.Variables[line.Slot].VariableType) + "&";
                case Code.Ldfld: case Code.Ldsfld: case Code.Stfld: case Code.Stsfld: return _names.Value((FieldReference)line.Operand);
                case Code.Ldflda: case Code.Ldsflda: return _names.Value((FieldReference)line.Operand) + "&";
                case Code.Ldnull: return "null";
                case Code.Ldstr: return "System.String";
                case Code.Ldc_I4: case Code.Ceq: case Code.Cgt: case Code.Cgt_Un: case Code.Clt: case Code.Clt_Un: case Code.Conv_I4: return "System.Int32";
                case Code.Ldc_I8: case Code.Conv_I8: return "System.Int64";
                case Code.Ldc_R4: case Code.Conv_R4: return "System.Single";
                case Code.Ldc_R8: case Code.Conv_R8: return "System.Double";
                case Code.Castclass: case Code.Isinst: case Code.Unbox_Any: case Code.Ldobj: return _names.Type((TypeReference)line.Operand);
                case Code.Newarr: return _names.Type((TypeReference)line.Operand) + "[]";
                case Code.Box: return "System.Object";
                default: return null;
            }
        }

        private string ArgumentType(int slot)
        {
            var method = _code.Method;
            if (method.HasThis && slot == 0) return _names.Type(method.DeclaringType) + (method.DeclaringType.IsValueType ? "&" : "");
            return _names.Type(method.Parameters[slot - (method.HasThis ? 1 : 0)].ParameterType);
        }

        // The game's code around must find the same values on the stack as without the added lines.
        private void CheckBalance(State last, Line replaced, Names replacedNames, Span span)
        {
            var first = _code.Lines[_start];
            var left = last == null ? new List<Slot>() : last.Stack;
            int count = last == null ? 0 : last.Taken;
            span.Taken = Enumerable.Range(0, count).Select(d => { string type; return _takenTypes.TryGetValue(d, out type) ? type : null; }).Reverse().ToList();
            if (replaced == null)
            {
                if (last == null) return;
                if (left.Count != count) throw Unknown("The added code changes the number of values on the stack", first);
                for (int i = 0; i < count; i++)
                    if (left[i].Depth != count - 1 - i && (span.Taken[i] == null || left[i].Type != span.Taken[i]))
                        throw Unknown("The added code changes the type of a value on the stack", first);
                return;
            }
            if (last == null) throw Unknown("The added code never returns to the game", first);
            var user = _arguments.Where(a => a.Value.Any(s => s.Depth >= 0)).Select(a => a.Key).ToArray();
            var calls = Enumerable.Range(_start, _end - _start).Where(i => _code.Lines[i].IsOurs && _code.Lines[i].IsCall).ToArray();
            int call = user.Length == 1 ? user[0] : user.Length == 0 && calls.Length == 1 ? calls[0] : -1;
            if (call < 0 || !_code.Lines[call].IsOurs) throw Unknown("Nothing of the plugin takes the place of a call", replaced);
            var method = (MethodReference)replaced.Operand;
            bool creates = replaced.Is(Code.Newobj);
            var takes = replacedNames.Takes(method, creates);
            string leaves = replacedNames.Leaves(method, creates);
            var originals = Originals((MethodReference)_code.Lines[call].Operand, false);
            bool confirmed = originals.Contains(replacedNames.Method(method));
            if (!confirmed && (originals.Count > 0 || _strict))
                throw new MismatchException("The plugin replaces " + (originals.FirstOrDefault() ?? "another call") + ", but the game calls " + replacedNames.Method(method));
            // The object may be of a more special type than the one that declares the method.
            bool same = takes.Count == count && Enumerable.Range(0, count).All(i => takes[i] == span.Taken[i] || (i == 0 && method.HasThis && confirmed));
            if (!same || left.Count != (leaves == null ? 0 : 1) || (leaves != null && left[0].Type != leaves))
                throw Unknown("The plugin call does not take the same values as the call it replaces", replaced);
            span.Replacement = call;
        }

        // Calls inside a plugin method or helper that take its first arguments and give its answer.
        // A method that replaces a call of the game still makes that call in the end.
        private List<string> Originals(MethodReference method, bool onlyGame)
        {
            var element = method.GetElementMethod();
            MethodDefinition definition;
            Names names;
            var type = method.DeclaringType.GetElementType();
            if (_programs.IsPlugin(type))
            {
                definition = _programs.Import.PluginMethod(method);
                names = _programs.PluginNames;
            }
            else
            {
                var own = _programs.Own(type, _programs.Base);
                names = _programs.BaseNames;
                definition = element as MethodDefinition ?? (own == null ? null : own.Methods.FirstOrDefault(m => names.Signature(m, m.Name) == names.Signature(element, element.Name)));
            }
            var result = new List<string>();
            if (definition == null || !definition.HasBody || definition.IsConstructor) return result;
            var takes = names.Takes(definition, false);
            string leaves = names.Leaves(definition, false);
            foreach (var instruction in definition.Body.Instructions.Where(i => i.OpCode.Code == Code.Call || i.OpCode.Code == Code.Callvirt))
            {
                var called = (MethodReference)instruction.Operand;
                if (called.DeclaringType is ArrayType || called.GetElementMethod() == definition) continue;
                var owner = called.DeclaringType.GetElementType();
                if (onlyGame && (owner is GenericParameter || owner.Scope.Name != _programs.Game.Assembly.Name.Name && _programs.Own(owner, _programs.Base) == null)) continue;
                var wanted = names.Takes(called, false);
                // Without arguments there is nothing to recognise a call by.
                if (names.Leaves(called, false) != leaves || wanted.Count == 0 || wanted.Count > takes.Count) continue;
                if (wanted.SequenceEqual(takes.Take(wanted.Count))) result.Add(names.Method(called));
            }
            return result;
        }

        private void CheckNotReplacement(int line)
        {
            var method = (MethodReference)_code.Lines[line].Operand;
            string original = Originals(method, true).FirstOrDefault();
            if (original != null) throw new MismatchException(method.Name + " of the plugin replaces " + original + ", which the game no longer calls here");
        }

        private bool IsBranch(int i) { return _code.Lines[i].Targets.Length > 0; }

        private int SkipEnd(int i) { return Math.Min(_code.Lines[i].Targets[0], _end); }

        private void CheckConnected()
        {
            var lines = Enumerable.Range(_start, _end - _start).ToArray();
            foreach (var group in lines.Where(i => _code.Lines[i].IsLocal && _isNew(_code.Lines[i].Slot)).GroupBy(i => _code.Lines[i].Slot))
                foreach (int i in group) Join(i, group.First());
            var ours = new HashSet<int>(lines.Where(i => _code.Lines[i].IsOurs).Select(Group));
            var known = new HashSet<int>(lines.Where(i => ours.Contains(Group(i)) || _code.Lines[i].Is(Code.Nop)));
            if (ours.Count == 0) throw Unknown("Code without the plugin", _code.Lines[_start]);
            for (bool again = true; again;)
            {
                again = false;
                foreach (int i in lines.Where(IsBranch))
                {
                    var skipped = Enumerable.Range(i + 1, Math.Max(0, SkipEnd(i) - i - 1)).ToArray();
                    bool conditional = !_code.Lines[i].Is(Code.Br);
                    // Decided by the plugin: whatever is skipped or not belongs to it.
                    if ((conditional && ours.Contains(Group(i))) || _controlled.Contains(i))
                        foreach (int s in skipped) again |= _controlled.Add(s) | known.Add(s);
                    // Decides whether the plugin is called at all.
                    else if (skipped.Any(s => _code.Lines[s].IsOurs))
                        foreach (int s in lines.Where(s => Group(s) == Group(i))) again |= known.Add(s);
                }
            }
            foreach (int i in lines.Where(i => !known.Contains(i)))
            {
                var line = _code.Lines[i];
                if ((line.Is(Code.Ret) || line.Is(Code.Br)) && lines.Any(j => j < i && _code.Lines[j].IsOurs)) continue;
                throw Unknown("Not part of the author's change", line);
            }
        }

        // What the game dropped can look like an addition when the author had changed something in the middle of it.
        // So only accept what makes sense as an addition: it must not do anything of the game's own accord.
        private void CheckHarmless()
        {
            for (int i = _start; i < _end; i++)
            {
                var line = _code.Lines[i];
                if (_controlled.Contains(i) && EndsInReturn(i)) continue;
                if (line.IsOurs) continue;
                switch (line.OpCode.Code)
                {
                    case Code.Call: case Code.Callvirt:
                        string name = ((MethodReference)line.Operand).Name;
                        if (name.StartsWith("get_", StringComparison.Ordinal) || name.StartsWith("op_", StringComparison.Ordinal)) continue;
                        break;
                    case Code.Newobj: case Code.Stfld: case Code.Stsfld: case Code.Stobj: case Code.Cpobj: case Code.Initobj: case Code.Cpblk: case Code.Initblk: case Code.Throw:
                        break;
                    default:
                        if (!line.OpCode.Name.StartsWith("stelem", StringComparison.Ordinal) && !line.OpCode.Name.StartsWith("stind", StringComparison.Ordinal)) continue;
                        break;
                }
                throw Unknown("The game may have dropped this itself", line);
            }
        }

        // The block that is skipped or not ends with a return, like a detour around the game's own code.
        private bool EndsInReturn(int line)
        {
            return Enumerable.Range(_start, line - _start).Any(i => IsBranch(i) && SkipEnd(i) > line && _code.Lines[SkipEnd(i) - 1].Is(Code.Ret));
        }

        // A method that gets a value and answers with another one of the same type was put around something. When that
        // is not there any more, the game has dropped it. Only a question at the start of a method can be a new one.
        private void CheckWrapped(int call)
        {
            var line = _code.Lines[call];
            var method = (MethodReference)line.Operand;
            bool creates = line.Is(Code.Newobj);
            string leaves = _names.Leaves(method, creates);
            var takes = _names.Takes(method, creates);
            List<int> consumers;
            if (!_consumers.TryGetValue(call, out consumers)) consumers = new List<int>();
            // Nobody uses the answer.
            if (consumers.Count > 0 && consumers.All(c => _code.Lines[c].Is(Code.Pop))) return;
            for (int i = 0; i < takes.Count; i++)
            {
                var slot = _arguments[call][i];
                if (leaves == null || takes[i] != leaves || slot.Depth >= 0) continue;
                var from = slot.From.Select(f => _code.Lines[f]).ToArray();
                bool same = from.Length == 1 && (from[0].Is(Code.Ldarg) || from[0].Is(Code.Ldloc)) && consumers.Count > 0 &&
                    consumers.All(c => _code.Lines[c].Slot == from[0].Slot && _code.Lines[c].Is(from[0].Is(Code.Ldarg) ? Code.Starg : Code.Stloc));
                bool asks = !_strict && _start == 0 && consumers.Count > 0 && consumers.All(IsBranch);
                if (!same && !asks && !from.All(f => f.IsOurs)) throw Unknown("The game may have dropped the value that is changed here", line);
            }
        }
    }

    // ---- One method

    private sealed class Placement
    {
        private readonly Programs _programs;
        private readonly MethodDefinition _old;
        private MethodDefinition _new;
        private Listing _game, _full, _code;
        // Place in _code -> place in _game, or -1. Place in _game -> place in _code, or -1.
        private int[] _toGame, _toCode;
        // Local variable of the published method -> of the new one, or -1.
        private int[] _variables;
        private List<Span> _spans;
        private List<string> _notes;

        // Recognised by what they do, without comparing the two versions: added at the start, and in front of every return.
        private List<Line> _entry, _exit;

        internal Placement(Programs programs, MethodDefinition method)
        {
            _programs = programs;
            _old = method;
        }

        // Returns what the game has changed in the method, or null.
        internal string Run()
        {
            if (!_old.HasBody) throw new MismatchException("The published method is empty");
            _notes = new List<string>();
            _new = FindMethod();
            _full = new Listing(_programs, _old, _programs.BaseNames);
            _game = new Listing(_programs, _new, _programs.GameNames);
            if (!_full.Lines.Any(l => l.IsOurs)) throw new MismatchException("The published method does not use the plugin");

            MismatchException reason = null;
            foreach (bool exact in new[] { true, false })
                foreach (bool sameVariables in new[] { true, false })
                {
                    if (sameVariables && !HasSameVariables()) continue;
                    int notes = _notes.Count;
                    try
                    {
                        Prepare(exact);
                        _variables = sameVariables ? Enumerable.Range(0, _old.Body.Variables.Count).Select(i => i < _new.Body.Variables.Count ? i : -1).ToArray() : GuessVariables();
                        Align(false);
                        if (exact && !FindExact()) continue;
                        if (!exact) FindChanged();
                        if (_spans.Count + _entry.Count + _exit.Count == 0) return null;
                        Write();
                        return _notes.Count == 0 ? null : string.Join("; ", _notes);
                    }
                    catch (MismatchException ex)
                    {
                        reason = MissingException.Choose(reason, ex);
                        _notes.RemoveRange(notes, _notes.Count - notes);
                    }
                    // What a failed attempt has prepared must not get into the game program.
                    _programs.Import.Discard();
                    _programs.Import.Begin();
                }
            throw reason ?? new MismatchException("The game has changed the method");
        }

        private MethodDefinition FindMethod()
        {
            var type = _programs.Counterparts.Type(_old.DeclaringType);
            if (type == null) throw new MismatchException("The game no longer has the type " + _old.DeclaringType.FullName);
            var found = _programs.Counterparts.Method(_old);
            if (found == null)
            {
                // Parameters added at the end do not move the others. Only when the name cannot mean another method.
                var alike = type.Methods.Where(m => m.Name == _old.Name).ToArray();
                if (alike.Length == 1 && _old.DeclaringType.Methods.Count(m => m.Name == _old.Name) == 1 && !Counterparts.IsNumbered(_old.Name) &&
                    alike[0].HasThis == _old.HasThis && alike[0].GenericParameters.Count == _old.GenericParameters.Count &&
                    alike[0].Parameters.Count > _old.Parameters.Count &&
                    _programs.GameNames.Type(alike[0].ReturnType) == _programs.BaseNames.Type(_old.ReturnType) &&
                    _old.Parameters.Select((p, i) => _programs.BaseNames.Type(p.ParameterType) == _programs.GameNames.Type(alike[0].Parameters[i].ParameterType)).All(same => same))
                {
                    found = alike[0];
                    _notes.Add("The game has added " + (found.Parameters.Count - _old.Parameters.Count) + " parameters at the end");
                }
                else throw new MismatchException(alike.Length == 0 ? "The game no longer has this method" : "The parameters or the result of the method have changed");
            }
            if (!found.HasBody) throw new MismatchException("The method is empty in the game");
            return found;
        }

        private bool HasSameVariables()
        {
            var ours = _old.Body.Variables;
            var theirs = _new.Body.Variables;
            return theirs.Count <= ours.Count && theirs.Select((v, i) => _programs.GameNames.Type(v.VariableType) == _programs.BaseNames.Type(ours[i].VariableType)).All(same => same);
        }

        // Pairs the local variables by the lines that use them, when their numbers have moved.
        private int[] GuessVariables()
        {
            Align(true);
            var votes = new Dictionary<int, Dictionary<int, int>>();
            for (int i = 0; i < _code.Lines.Count; i++)
            {
                if (_toGame[i] < 0 || !_code.Lines[i].IsLocal) continue;
                int from = _code.Lines[i].Slot, to = _game.Lines[_toGame[i]].Slot;
                if (!votes.ContainsKey(from)) votes[from] = new Dictionary<int, int>();
                votes[from][to] = votes[from].ContainsKey(to) ? votes[from][to] + 1 : 1;
            }
            var result = Enumerable.Repeat(-1, _old.Body.Variables.Count).ToArray();
            var taken = new HashSet<int>();
            foreach (var vote in votes.SelectMany(v => v.Value.Select(t => new { From = v.Key, To = t.Key, Count = t.Value }))
                .OrderByDescending(v => v.Count).ThenBy(v => v.From).ThenBy(v => v.To))
                if (result[vote.From] < 0 && taken.Add(vote.To)) result[vote.From] = vote.To;
            return result;
        }

        // ---- Comparing

        // Longest common part, and among those the one with the fewest gaps: an addition is one piece.
        private void Align(bool ignoreNumbers)
        {
            var numbers = new Dictionary<string, int>(StringComparer.Ordinal);
            Func<string, int> number = text =>
            {
                int known;
                if (!numbers.TryGetValue(text, out known)) numbers[text] = known = numbers.Count;
                return known;
            };
            var a = _game.Lines.Select(l => number(l.IsLocal && !ignoreNumbers ? l.Text + " #" + l.Slot : l.Text)).ToArray();
            var b = _code.Lines.Select(l => number(!l.IsLocal || ignoreNumbers ? l.Text : l.Text + (_variables[l.Slot] < 0 ? " new" + l.Slot : " #" + _variables[l.Slot]))).ToArray();
            _toGame = Enumerable.Repeat(-1, b.Length).ToArray();
            _toCode = Enumerable.Repeat(-1, a.Length).ToArray();
            int start = 0, tail = 0;
            while (start < a.Length && start < b.Length && a[start] == b[start]) { Match(start, start); start++; }
            while (tail < a.Length - start && tail < b.Length - start && a[a.Length - 1 - tail] == b[b.Length - 1 - tail])
            {
                tail++;
                Match(a.Length - tail, b.Length - tail);
            }
            int rows = a.Length - start - tail, columns = b.Length - start - tail;
            if (rows == 0 || columns == 0) return;
            if ((long)(rows + 1) * (columns + 1) > LargestComparison) throw new MismatchException("The method is too long to compare");

            // After a pair (0), after a line only the game has (1), after a line only the published method has (2).
            const int Pair = 1000000, None = int.MinValue / 2;
            int width = columns + 1;
            var trace = new byte[(rows + 1) * width];
            var last = new[] { new int[width], new int[width], new int[width] };
            var next = new[] { new int[width], new int[width], new int[width] };
            for (int j = 0; j < width; j++)
            {
                last[0][j] = j == 0 ? 0 : None;
                last[1][j] = None;
                last[2][j] = j == 0 ? None : -1;
                trace[j] = (byte)((j == 1 ? 0 : 2) << 4);
            }
            for (int i = 1; i <= rows; i++)
            {
                for (int j = 0; j < width; j++)
                {
                    int from = 0, down = 0, right = 0;
                    if (j > 0 && a[start + i - 1] == b[start + j - 1])
                    {
                        from = Best(last[0][j - 1], last[1][j - 1], last[2][j - 1]);
                        next[0][j] = last[from][j - 1] + Pair;
                    }
                    else next[0][j] = None;
                    down = Best(last[0][j] - 1, last[1][j], last[2][j]);
                    next[1][j] = last[down][j] - (down == 0 ? 1 : 0);
                    if (j > 0)
                    {
                        right = Best(next[0][j - 1] - 1, next[1][j - 1], next[2][j - 1]);
                        next[2][j] = next[right][j - 1] - (right == 0 ? 1 : 0);
                    }
                    else next[2][j] = None;
                    trace[i * width + j] = (byte)(from | down << 2 | right << 4);
                }
                var swap = last; last = next; next = swap;
            }
            int row = rows, column = columns, state = Best(last[0][columns], last[1][columns], last[2][columns]);
            while (row > 0 || column > 0)
            {
                int step = trace[row * width + column];
                if (state == 0) { Match(start + --row, start + --column); state = step & 3; }
                else if (state == 1) { row--; state = step >> 2 & 3; }
                else { column--; state = step >> 4 & 3; }
            }
        }

        private static int Best(int a, int b, int c) { return a >= b && a >= c ? 0 : b >= c ? 1 : 2; }

        private void Match(int game, int code)
        {
            _toGame[code] = game;
            _toCode[game] = code;
        }

        private sealed class Gap { internal int GameStart, GameEnd, CodeStart, CodeEnd; }

        private List<Gap> Gaps()
        {
            var result = new List<Gap>();
            for (int g = 0, c = 0; g < _game.Lines.Count || c < _code.Lines.Count;)
            {
                if (g < _game.Lines.Count && _toCode[g] == c) { g++; c++; continue; }
                var gap = new Gap { GameStart = g, CodeStart = c };
                while (g < _game.Lines.Count && _toCode[g] < 0) g++;
                while (c < _code.Lines.Count && _toGame[c] < 0) c++;
                gap.GameEnd = g;
                gap.CodeEnd = c;
                result.Add(gap);
            }
            return result;
        }

        private bool UsesPlugin(Gap gap)
        {
            return _code.Lines.GetRange(gap.CodeStart, gap.CodeEnd - gap.CodeStart).Any(l => l.IsOurs);
        }

        // A variable nothing but the added lines uses is the author's own.
        private Func<int, bool> IsNew(int start, int end)
        {
            return slot => _variables[slot] < 0 && !_code.Lines.Where((l, i) => l.IsLocal && l.Slot == slot && _toGame[i] >= 0).Any();
        }

        private Span ReadSpan(Gap gap, bool strict)
        {
            if (gap.GameEnd - gap.GameStart == 1 && _game.Lines[gap.GameStart].IsCall)
            {
                var span = Analysis.Read(_programs, _code, gap.CodeStart, gap.CodeEnd, _game.Lines[gap.GameStart], _programs.GameNames, strict, IsNew(gap.CodeStart, gap.CodeEnd));
                span.At = gap.GameStart;
                return span;
            }
            if (gap.GameEnd > gap.GameStart) throw new MismatchException("The game has changed the code right next to the plugin's: " + _game.At(gap.GameStart));
            if (gap.GameStart == _game.Lines.Count) throw new MismatchException("The added code is behind the end of the method");
            // The same lines can be cut out some steps earlier or later when both ends are alike. Only one cut is a unit.
            var shifts = new List<int> { 0 };
            foreach (int step in new[] { -1, 1 })
                for (int shift = step; ; shift += step)
                {
                    int entering = step < 0 ? gap.CodeStart + shift : gap.CodeEnd + shift - 1, leaving = step < 0 ? gap.CodeEnd + shift : gap.CodeStart + shift - 1;
                    if (entering < 0 || entering >= _code.Lines.Count || _toGame[entering] != gap.GameStart + (step < 0 ? shift : shift - 1)) break;
                    if (_code.Lines[entering].Text != _code.Lines[leaving].Text || _code.Lines[entering].Slot != _code.Lines[leaving].Slot) break;
                    shifts.Add(shift);
                }
            MismatchException reason = null;
            foreach (int shift in shifts)
                try
                {
                    int start = gap.CodeStart + shift, end = gap.CodeEnd + shift;
                    var span = Analysis.Read(_programs, _code, start, end, null, null, strict, IsNew(start, end));
                    Move(gap, shift);
                    span.At = gap.GameStart;
                    return span;
                }
                catch (MismatchException ex) { reason = MissingException.Choose(reason, ex); }
            throw reason;
        }

        private void Move(Gap gap, int steps)
        {
            for (; steps < 0; steps++) Repair(--gap.CodeEnd, --gap.CodeStart, --gap.GameStart);
            for (; steps > 0; steps--) Repair(gap.CodeStart++, gap.CodeEnd++, gap.GameStart++);
        }

        private void Repair(int added, int removed, int game)
        {
            _toGame[removed] = -1;
            Match(game, added);
        }

        private Span SpanAt(int gamePlace)
        {
            return _spans.FirstOrDefault(s => s.At == gamePlace);
        }

        private Span SpanOf(int codePlace)
        {
            return _spans.FirstOrDefault(s => s.Contains(codePlace));
        }

        // The game's lines are all there. Returns false when they are not.
        private bool FindExact()
        {
            _spans = new List<Span>();
            var gaps = Gaps();
            if (gaps.Any(g => !UsesPlugin(g) || g.GameEnd - g.GameStart > 1 || (g.GameEnd > g.GameStart && !_game.Lines[g.GameStart].IsCall))) return false;
            if (gaps.Any(g => _game.Lines.GetRange(g.GameStart, g.GameEnd - g.GameStart).Any(l => l.IsOurs))) return false;
            foreach (var gap in gaps) _spans.Add(ReadSpan(gap, false));
            for (int i = 0; i < _game.Lines.Count; i++)
                for (int t = 0; t < _game.Lines[i].Targets.Length; t++)
                    if (!SamePlace(_game.Lines[i].Targets[t], _code.Lines[_toCode[i]].Targets[t])) return false;
            return _game.Ranges.Count == _code.Ranges.Count && !_game.Ranges.Where((r, i) => !SameRange(r, _code.Ranges[i])).Any();
        }

        // Whether two places are the same one, or the published method goes to the code added there first.
        private bool SamePlace(int game, int code)
        {
            if (game < 0 || code < 0) return game == code;
            if (game == _game.Lines.Count || code == _code.Lines.Count) return game == _game.Lines.Count && code == _code.Lines.Count;
            var span = SpanAt(game);
            return _toGame[code] == game || (span != null && span.Contains(code));
        }

        private bool SameRange(Range game, Range code)
        {
            return game.Kind == code.Kind && game.Edges.Select((e, i) => SamePlace(e, code.Edges[i])).All(same => same);
        }

        // ---- The game has changed the method as well

        private void FindChanged()
        {
            _spans = new List<Span>();
            int added = 0, removed = 0;
            var theirs = new List<Line>();
            foreach (var gap in Gaps())
            {
                var lines = _game.Lines.GetRange(gap.GameStart, gap.GameEnd - gap.GameStart);
                if (lines.Any(l => l.IsOurs)) throw new MismatchException("The method already has other code of the plugin: " + lines.First(l => l.IsOurs).Text);
                if (UsesPlugin(gap)) { _spans.Add(ReadSpan(gap, true)); continue; }
                added += lines.Count;
                removed += gap.CodeEnd - gap.CodeStart;
                theirs.AddRange(lines);
            }
            foreach (var span in _spans) CheckSurroundings(span, theirs);
            _notes.Add("The game has added " + added + " and removed " + removed + " instructions elsewhere");
        }

        private void CheckSurroundings(Span span, List<Line> theirs)
        {
            bool replaces = span.Replacement >= 0;
            string what = " next to " + _code.Lines.Skip(span.Start).First(l => l.IsOurs).Text;
            int from = span.At, to = span.At + (replaces ? 1 : 0);
            if (!IsSame(span, -1, ref from)) throw new MismatchException("The game has changed the code just before" + what.Substring(8));
            if (!IsSame(span, 1, ref to)) throw new MismatchException("The game has changed the code just after" + what.Substring(8));

            var game = _game.Lines.Select(l => l.Text + (l.IsLocal ? " " + l.Slot : "")).ToList();
            var code = Enumerable.Range(0, _code.Lines.Count).Where(i => SpanOf(i) == null || SpanOf(i).Replacement == i)
                .Select(i => SpanOf(i) != null ? game[SpanOf(i).At] : _code.Lines[i].Text + (_code.Lines[i].IsLocal ? " " + _variables[_code.Lines[i].Slot] : "")).ToList();
            bool unique = false;
            for (int size = Neighbours; !unique; size *= 2)
            {
                int left = Math.Max(from, span.At - size), right = Math.Min(to, span.At + (replaces ? 1 : 0) + size);
                var pattern = game.GetRange(left, right - left);
                unique = Count(game, pattern) == 1 && Count(code, pattern) == 1;
                if (left == from && right == to) break;
            }
            if (!unique) throw new MismatchException("More than one place looks like the one" + what);

            // One more place of the same kind would need the change as well, and nobody has decided that yet.
            var typical = new List<string>();
            if (replaces) typical.Add(_game.Lines[span.At].Text);
            else if (span.Taken.Count > 0)
            {
                var next = _game.Lines[span.At];
                if (next.IsCall || next.Is(Code.Stfld) || next.Is(Code.Stsfld) || next.Is(Code.Ret)) typical.Add(next.Text);
                var previous = _game.Lines[span.At - 1];
                if (previous.IsCall || previous.Is(Code.Ldfld) || previous.Is(Code.Ldsfld)) typical.Add(previous.Text);
            }
            var another = theirs.FirstOrDefault(l => typical.Contains(l.Text));
            if (another != null) throw new MismatchException("The game has added another place like the one" + what + ": " + another.Text);
        }

        private static int Count(List<string> lines, List<string> pattern)
        {
            return Enumerable.Range(0, Math.Max(0, lines.Count - pattern.Count + 1)).Count(start => !pattern.Where((p, i) => lines[start + i] != p).Any());
        }

        // Whether enough lines on one side are the same. Moves the place to the last one that is.
        // Code the author has added there does not count, and the edge of the method is as good as any number of lines.
        private bool IsSame(Span span, int step, ref int place)
        {
            int game = step < 0 ? place - 1 : place, code = step < 0 ? span.Start - 1 : span.End, count = 0;
            while (code >= 0 && code < _code.Lines.Count)
            {
                var other = SpanOf(code);
                if (other != null && other.Replacement < 0) { code = step < 0 ? other.Start - 1 : other.End; continue; }
                if (game < 0 || game >= _game.Lines.Count || (other == null ? _toGame[code] : other.At) != game) return count >= Neighbours;
                place += step;
                game += step;
                code = other == null ? code + step : step < 0 ? other.Start - 1 : other.End;
                count++;
            }
            return count >= Neighbours || game < 0 || game >= _game.Lines.Count;
        }

        // ---- Changes that need no surroundings

        private void Prepare(bool exact)
        {
            _entry = new List<Line>();
            _exit = new List<Line>();
            _code = _full;
            // What the method has got already can only be told apart by comparing.
            if (exact || _game.Lines.Any(l => l.IsOurs)) return;
            _variables = Enumerable.Repeat(-1, _old.Body.Variables.Count).ToArray();
            int start = 0;
            for (int end = FindUnit(start); end > 0; end = FindUnit(start)) start = end;
            // Then the added code runs more than once.
            if (_full.Lines.Where((l, i) => i >= start && l.Targets.Any(t => t < start)).Any()) start = 0;
            var exits = new HashSet<int>();
            int length = CommonExit(start);
            if (length > 0)
                for (int i = start; i < _full.Lines.Count; i++)
                    if (_full.Lines[i].Is(Code.Ret)) for (int j = i - length; j < i; j++) exits.Add(j);
            if (start == 0 && exits.Count == 0) return;

            _entry = _full.Lines.GetRange(0, start);
            if (length > 0)
            {
                int first = exits.Min();
                _exit = _full.Lines.GetRange(first, length).Select(l => l.Copy()).ToList();
                foreach (var line in _exit) line.Targets = line.Targets.Select(t => t - first).ToArray();
            }
            // What is left is the method as the game had it, apart from changes in the middle.
            var places = new int[_full.Lines.Count + 1];
            var lines = new List<Line>();
            for (int i = 0; i < _full.Lines.Count; i++)
            {
                places[i] = lines.Count;
                if (i >= start && !exits.Contains(i)) lines.Add(_full.Lines[i].Copy());
            }
            places[_full.Lines.Count] = lines.Count;
            foreach (var line in lines) line.Targets = line.Targets.Select(t => places[t]).ToArray();
            _code = new Listing(_old, _full.Names, lines, _full.Ranges.Select(r => new Range { Kind = r.Kind, Edges = r.Edges.Select(e => e < 0 ? e : places[e]).ToArray() }).ToList());
        }

        // End of the shortest piece from here that makes sense on its own, or 0.
        private int FindUnit(int start)
        {
            for (int end = start + 1; end < _full.Lines.Count && end - start <= LongestHook; end++)
            {
                if (!_full.Lines.GetRange(start, end - start).Any(l => l.IsOurs)) continue;
                if (IsUnit(start, end, 0)) return end;
            }
            return 0;
        }

        private bool IsUnit(int start, int end, int taken)
        {
            Func<int, bool> own = slot => !_full.Lines.Where((l, i) => (i < start || i >= end) && l.IsLocal && l.Slot == slot).Any();
            if (_full.Lines.GetRange(start, end - start).Any(l => l.IsLocal && !own(l.Slot))) return false;
            if (_full.Lines.Where((l, i) => (i < start || i >= end) && l.Targets.Any(t => t > start && t < end)).Any()) return false;
            if (_full.Ranges.Any(r => r.Edges.Any(e => e > start && e < end) || (r.Edges[0] <= start && start < r.Edges[1]) || (r.Edges[2] <= start && start < r.Edges[3]))) return false;
            try
            {
                var span = Analysis.Read(_programs, _full, start, end, null, null, true, own);
                return span.Taken.Count == taken && span.Exits.Count == 0;
            }
            catch (MismatchException) { return false; }
        }

        // Number of added lines that are the same in front of every return, or 0.
        private int CommonExit(int start)
        {
            var returns = Enumerable.Range(start, _full.Lines.Count - start).Where(i => _full.Lines[i].Is(Code.Ret)).ToArray();
            if (returns.Length == 0) return 0;
            int length = 0, taken = _old.ReturnType.FullName == "System.Void" ? 0 : 1;
            for (int more = 1; length + more <= LongestHook && returns[0] - length - more >= start; more++)
            {
                int end = returns[0] - length;
                if (!_full.Lines.GetRange(end - more, more).Any(l => l.IsOurs) || !IsUnit(end - more, end, taken)) continue;
                length += more;
                more = 0;
            }
            if (length == 0) return 0;
            Func<int, string> text = r => string.Join("\n", Enumerable.Range(r - length, length).Select(i =>
                _full.Lines[i].Text + " " + _full.Lines[i].Slot + " " + string.Join(",", _full.Lines[i].Targets.Select(t => t - r))));
            string first = text(returns[0]);
            for (int i = 0; i < returns.Length; i++)
            {
                int from = returns[i] - length;
                if (from < start || (i > 0 && from <= returns[i - 1]) || text(returns[i]) != first) return 0;
                // A jump past the added code, or into the middle of it.
                if (_full.Lines.Where((l, j) => (j < from || j > returns[i]) && l.Targets.Any(t => t > from && t <= returns[i])).Any()) return 0;
                if (_full.Lines.GetRange(from, length).Any(l => l.IsLocal)) return 0;
            }
            return length;
        }

        // ---- Writing. Everything is prepared first, so a failure leaves the method alone.

        private void Write()
        {
            var body = _new.Body;
            var newVariables = new Dictionary<int, VariableDefinition>();
            var before = new Dictionary<int, List<Instruction>>();
            var copies = new Dictionary<int, Instruction>();
            var landings = new Dictionary<int, Instruction>();
            var changes = new List<Action>();
            Func<int, List<Instruction>> at = place =>
            {
                List<Instruction> list;
                if (!before.TryGetValue(place, out list)) before[place] = list = new List<Instruction>();
                return list;
            };

            var entry = _entry.Select(l => Create(l, newVariables)).ToList();
            at(0).AddRange(entry);
            foreach (var span in _spans)
                for (int i = span.Start; i < span.End; i++)
                {
                    var copy = Create(_code.Lines[i], newVariables);
                    if (i != span.Replacement)
                    {
                        copies[i] = copy;
                        at(span.Replacement >= 0 && i > span.Replacement ? span.At + 1 : span.At).Add(copy);
                        continue;
                    }
                    // Jumps to the replaced call stay valid when the instruction itself is changed.
                    var call = copies[i] = _game.Lines[span.At].Source;
                    changes.Add(() => { call.OpCode = copy.OpCode; call.Operand = copy.Operand; });
                }
            if (_exit.Count > 0)
                for (int i = 0; i < _game.Lines.Count; i++)
                {
                    if (!_game.Lines[i].Is(Code.Ret)) continue;
                    var exit = _exit.Select(l => Create(l, newVariables)).ToList();
                    for (int j = 0; j < exit.Count; j++)
                        if (_exit[j].Targets.Length > 0) exit[j].Operand = _exit[j].Targets[0] == exit.Count ? _game.Lines[i].Source : exit[_exit[j].Targets[0]];
                    at(i).AddRange(exit);
                    landings[i] = exit[0];
                }

            if (_exit.Count > 0 && landings.Count == 0) throw new MismatchException("The method no longer returns");

            Func<int, Instruction> landing = place =>
            {
                Instruction found;
                return landings.TryGetValue(place, out found) ? found : _game.Lines[place].Source;
            };
            for (int i = 0; i < _entry.Count; i++)
                if (_entry[i].Targets.Length > 0)
                    entry[i].Operand = _entry[i].Targets[0] < entry.Count ? entry[_entry[i].Targets[0]] : at(0).Skip(entry.Count).FirstOrDefault() ?? _game.Lines[0].Source;
            foreach (var span in _spans)
                for (int i = span.Start; i < span.End; i++)
                {
                    if (_code.Lines[i].Targets.Length == 0) continue;
                    int target = _code.Lines[i].Targets[0];
                    if (copies.ContainsKey(target)) { copies[i].Operand = copies[target]; continue; }
                    // Right behind the added code the next line may be a new one, everywhere else it must be the same.
                    int place = target < _code.Lines.Count ? _toGame[target] : -1;
                    if (place < 0) throw new MismatchException("The game has changed the code the plugin's jumps to: " + _code.At(target));
                    if (_notes.Count > 0 && target != span.End) CheckTarget(place, target);
                    copies[i].Operand = landing(place);
                }
            RedirectJumps(copies, landing, changes);
            var ranges = RedirectRanges(copies, landings, changes);
            CheckBlocks(before, copies, landings, ranges);

            // Jumps can only become too short when something is added.
            bool grows = before.Values.Any(b => b.Count > 0);
            if (grows) body.SimplifyMacros();
            foreach (var variable in newVariables.OrderBy(v => v.Key)) body.Variables.Add(variable.Value);
            if (newVariables.Count > 0) body.InitLocals |= _old.Body.InitLocals;
            foreach (var change in changes) change();
            foreach (int place in before.Keys.OrderByDescending(k => k))
            {
                int index = place < _game.Lines.Count ? body.Instructions.IndexOf(_game.Lines[place].Source) : body.Instructions.Count;
                foreach (var instruction in before[place]) body.Instructions.Insert(index++, instruction);
            }
            if (grows) body.OptimizeMacros();
            _programs.Import.Keep();
        }

        private Instruction Create(Line line, Dictionary<int, VariableDefinition> newVariables)
        {
            var instruction = Instruction.Create(OpCodes.Nop);
            instruction.OpCode = line.OpCode;
            _programs.Import.RequireWorking(line.Operand as MethodReference);
            if (line.Targets.Length > 0) return instruction;
            if (line.IsLocal)
            {
                int place = _variables[line.Slot];
                if (place >= 0) { instruction.Operand = _new.Body.Variables[place]; return instruction; }
                if (_code.Lines.Where((l, i) => l.IsLocal && l.Slot == line.Slot && SpanOf(i) == null).Any())
                    throw new MismatchException("The game no longer has a local variable the plugin needs: " + line.Text);
                VariableDefinition variable;
                if (!newVariables.TryGetValue(line.Slot, out variable))
                    newVariables[line.Slot] = variable = new VariableDefinition(_programs.Import.Type(_old.Body.Variables[line.Slot].VariableType, _new.DeclaringType, _new));
                instruction.Operand = variable;
            }
            else if (line.Slot >= 0) instruction.Operand = _new.HasThis && line.Slot == 0 ? _new.Body.ThisParameter : _new.Parameters[line.Slot - (_new.HasThis ? 1 : 0)];
            else instruction.Operand = _programs.Import.Operand(line.Operand, _new);
            return instruction;
        }

        private void CheckTarget(int game, int code)
        {
            var target = new Span { Start = code, End = code, At = game };
            int from = game, to = game;
            if (!IsSame(target, -1, ref from) || !IsSame(target, 1, ref to))
                throw new MismatchException("The game has changed the code around the place the plugin's jumps to: " + _code.At(code));
        }

        // Sends jumps to a place with added code there first when the published method does the same.
        private void RedirectJumps(Dictionary<int, Instruction> copies, Func<int, Instruction> landing, List<Action> changes)
        {
            for (int i = 0; i < _game.Lines.Count; i++)
            {
                var line = _game.Lines[i];
                if (line.Targets.Length == 0) continue;
                var targets = line.Targets.Select(landing).ToArray();
                for (int t = 0; t < targets.Length; t++)
                {
                    int place = line.Targets[t], published = _toCode[i] < 0 ? -1 : _code.Lines[_toCode[i]].Targets[t];
                    var span = SpanAt(place);
                    if (published >= 0 && _toGame[published] == place && SpanOf(published) == null) continue;
                    if (published >= 0 && SpanOf(published) != null)
                    {
                        if (span != SpanOf(published)) throw new MismatchException("The game no longer jumps to the place of the added code: " + _code.At(published));
                        targets[t] = copies[published];
                        continue;
                    }
                    if (span == null) continue;
                    // The game has added this jump. A value on the stack has to be treated the same on every way.
                    if (span.Taken.Count == 0 && span.Replacement < 0) throw new MismatchException("The game has added a jump to the place of the added code: " + _game.At(place));
                    targets[t] = copies[span.Start];
                }
                bool several = line.Is(Code.Switch);
                changes.Add(() => { line.Source.Operand = several ? (object)targets : targets[0]; });
            }
        }

        private sealed class Block
        {
            internal string Kind;
            internal Instruction[] Edges;
        }

        private List<Block> RedirectRanges(Dictionary<int, Instruction> copies, Dictionary<int, Instruction> landings, List<Action> changes)
        {
            var result = new List<Block>();
            var open = _code.Ranges.ToList();
            for (int i = 0; i < _game.Ranges.Count; i++)
            {
                var range = _game.Ranges[i];
                var published = open.FirstOrDefault(r => SameRange(range, r));
                if (published != null) open.Remove(published);
                else if (range.Edges.Any(e => e >= 0 && SpanAt(e) != null)) throw new MismatchException("The game has changed a protected block at the added code");
                var handler = _new.Body.ExceptionHandlers[i];
                var block = new Block { Kind = range.Kind, Edges = new[] { handler.TryStart, handler.TryEnd, handler.HandlerStart, handler.HandlerEnd, handler.FilterStart } };
                for (int e = 0; e < block.Edges.Length; e++)
                {
                    Instruction moved;
                    if (published != null && copies.TryGetValue(published.Edges[e], out moved)) block.Edges[e] = moved;
                    // What is added in front of a return behind the block must not become a part of the block.
                    else if (landings.TryGetValue(range.Edges[e], out moved)) block.Edges[e] = moved;
                }
                result.Add(block);
                changes.Add(() =>
                {
                    handler.TryStart = block.Edges[0];
                    handler.TryEnd = block.Edges[1];
                    handler.HandlerStart = block.Edges[2];
                    handler.HandlerEnd = block.Edges[3];
                    handler.FilterStart = block.Edges[4];
                });
            }
            if (open.Any(r => r.Edges.Any(e => e >= 0 && SpanOf(e) != null)))
                throw new MismatchException("The added code has a protected block of its own, or the game has dropped the one it was in");
            return result;
        }

        // The added code must end up inside the same protected blocks: a return is not allowed in there, for example.
        private void CheckBlocks(Dictionary<int, List<Instruction>> before, Dictionary<int, Instruction> copies, Dictionary<int, Instruction> landings, List<Block> blocks)
        {
            var places = new Dictionary<Instruction, int>();
            for (int i = 0; i <= _game.Lines.Count; i++)
            {
                if (before.ContainsKey(i)) foreach (var instruction in before[i]) places[instruction] = places.Count;
                if (i < _game.Lines.Count) places[_game.Lines[i].Source] = places.Count;
            }
            var ranges = blocks.Select(b => new Range { Kind = b.Kind, Edges = b.Edges.Select((e, i) => e != null ? places[e] : i == 4 ? -1 : places.Count).ToArray() }).ToList();
            foreach (var span in _spans)
                for (int i = span.Start; i < span.End; i++)
                    if (Listing.Enclosing(_code.Ranges, i) != Listing.Enclosing(ranges, places[copies[i]]))
                        throw new MismatchException("The game has changed the protected blocks around the added code");
            if ((_entry.Count > 0 && Listing.Enclosing(ranges, 0) != "") || landings.Values.Any(l => Listing.Enclosing(ranges, places[l]) != ""))
                throw new MismatchException("The added code would end up in a protected block");
        }
    }
}
