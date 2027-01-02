using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using Mono.Cecil;
using Mono.Cecil.Cil;
using Mono.Cecil.Rocks;
using AdapterCompat;

namespace AdapterCompat
{

// Names of types and members as the game's runtime compares them: owner, name, generic arity and full signature,
// looked up in the very type that is named. Cecil's Resolve() also climbs to base types, so it never decides what exists.
internal static class InterfaceText
{
    internal static TypeReference Element(TypeReference type)
    {
        while (type is TypeSpecification) type = ((TypeSpecification)type).ElementType;
        return type;
    }

    // The program a type lives in, or null for a generic parameter.
    internal static string Program(TypeReference type)
    {
        type = Element(type);
        if (type == null || type is GenericParameter) return null;
        while (type.DeclaringType != null) type = type.DeclaringType;
        var module = type.Scope as ModuleDefinition;
        return module != null ? module.Assembly.Name.Name : type.Scope == null ? null : type.Scope.Name;
    }

    internal static string Of(TypeReference type) { return Of(type, null); }

    // Type arguments replace the parameters of a generic owner, so members of a closed base type can be compared.
    internal static string Of(TypeReference type, IList<string> arguments)
    {
        var parameter = type as GenericParameter;
        if (parameter != null)
            return parameter.Type == GenericParameterType.Method ? "!!" + parameter.Position
                : arguments != null && parameter.Position < arguments.Count ? arguments[parameter.Position] : "!" + parameter.Position;
        var generic = type as GenericInstanceType;
        if (generic != null) return Of(generic.ElementType, arguments) + "<" + string.Join(",", generic.GenericArguments.Select(a => Of(a, arguments))) + ">";
        var array = type as ArrayType;
        if (array != null) return Of(array.ElementType, arguments) + "[" + new string(',', array.Rank - 1) + "]";
        if (type is ByReferenceType) return Of(((ByReferenceType)type).ElementType, arguments) + "&";
        if (type is PointerType) return Of(((PointerType)type).ElementType, arguments) + "*";
        if (type is FunctionPointerType) return "function*";
        return type is TypeSpecification ? Of(((TypeSpecification)type).ElementType, arguments) : type.FullName;
    }

    internal static string Tail(FieldReference field, IList<string> arguments)
    {
        return field.Name + " : " + Of(field.FieldType, arguments);
    }

    internal static string Tail(MethodReference method, IList<string> arguments)
    {
        method = method.GetElementMethod();
        return method.Name + (method.HasGenericParameters ? "`" + method.GenericParameters.Count : "") + "(" +
            string.Join(",", method.Parameters.Select(p => Of(p.ParameterType, arguments))) + ") : " + Of(method.ReturnType, arguments) +
            (method.HasThis ? "" : " static");
    }

    internal static string Tail(MemberReference member)
    {
        var field = member as FieldReference;
        return field != null ? Tail(field, null) : Tail((MethodReference)member, null);
    }

    internal static string Owner(MemberReference member) { return Element(member.DeclaringType).FullName; }

    internal static string Of(MemberReference member) { return Owner(member) + "::" + Tail(member); }

    // Every type mentioned inside a type.
    internal static IEnumerable<TypeReference> Parts(TypeReference type)
    {
        if (type == null || type is GenericParameter) yield break;
        var generic = type as GenericInstanceType;
        if (generic != null) foreach (var part in generic.GenericArguments.SelectMany(Parts)) yield return part;
        var pointer = type as FunctionPointerType;
        if (pointer != null)
        {
            foreach (var part in Parts(pointer.ReturnType).Concat(pointer.Parameters.SelectMany(p => Parts(p.ParameterType)))) yield return part;
            yield break;
        }
        if (type is TypeSpecification) foreach (var part in Parts(((TypeSpecification)type).ElementType)) yield return part;
        else yield return type;
    }

    internal static IEnumerable<TypeReference> Parts(MemberReference member)
    {
        var field = member as FieldReference;
        if (field != null) return Parts(field.DeclaringType).Concat(Parts(field.FieldType));
        var method = (MethodReference)member;
        var arguments = method is GenericInstanceMethod ? ((GenericInstanceMethod)method).GenericArguments.SelectMany(Parts) : new TypeReference[0];
        method = method.GetElementMethod();
        return Parts(method.DeclaringType).Concat(arguments).Concat(Parts(method.ReturnType)).Concat(method.Parameters.SelectMany(p => Parts(p.ParameterType)));
    }

    internal static TypeDefinition Outermost(TypeDefinition type)
    {
        while (type.DeclaringType != null) type = type.DeclaringType;
        return type;
    }

    internal static string Short(string typeName) { return typeName.Substring(typeName.LastIndexOfAny(new[] { '.', '/' }) + 1); }
}

// What one program offers, by the names above.
internal sealed class ProgramIndex
{
    internal readonly ModuleDefinition Module;
    internal readonly string Name;
    internal readonly Dictionary<string, TypeDefinition> Types = new Dictionary<string, TypeDefinition>(StringComparer.Ordinal);
    private readonly Dictionary<TypeDefinition, Dictionary<string, IMemberDefinition>> _members = new Dictionary<TypeDefinition, Dictionary<string, IMemberDefinition>>();

    internal ProgramIndex(ModuleDefinition module)
    {
        Module = module;
        Name = module.Assembly.Name.Name;
        foreach (var type in module.GetTypes()) Types[type.FullName] = type;
    }

    internal TypeDefinition Type(string name)
    {
        TypeDefinition type;
        return Types.TryGetValue(name, out type) ? type : null;
    }

    internal IMemberDefinition Member(MemberReference member)
    {
        var owner = Type(InterfaceText.Owner(member));
        IMemberDefinition found;
        return owner != null && Members(owner).TryGetValue(InterfaceText.Tail(member), out found) ? found : null;
    }

    internal Dictionary<string, IMemberDefinition> Members(TypeDefinition type)
    {
        Dictionary<string, IMemberDefinition> members;
        if (_members.TryGetValue(type, out members)) return members;
        _members[type] = members = new Dictionary<string, IMemberDefinition>(StringComparer.Ordinal);
        foreach (var field in type.Fields) members[InterfaceText.Tail(field, null)] = field;
        foreach (var method in type.Methods) members[InterfaceText.Tail(method, null)] = method;
        return members;
    }

    // A signature also says whether a type is a class or a value, and the runtime compares that too. A reference that
    // has not been met in a signature always looks like a class.
    internal bool Fits(TypeReference reference)
    {
        var type = Type(reference.FullName);
        return type != null && (type.IsValueType || !reference.IsValueType);
    }
}

internal enum EdgeKind { Call, Static, State, Delegate, Engine }

internal sealed class Edge
{
    internal MethodDefinition From, To;
    // An exception from the target does not get past the method that calls it.
    internal bool Guarded;
    internal EdgeKind Kind;
}

// Who calls whom inside the plugin, and which methods touch which game interface.
internal sealed class PluginCode
{
    // Methods the engine calls by name on every component.
    private static readonly HashSet<string> EngineMessages = new HashSet<string>(("Awake Start OnEnable OnDisable OnDestroy Update LateUpdate " +
        "FixedUpdate OnGUI OnApplicationFocus OnApplicationPause OnApplicationQuit OnRenderObject OnPreRender OnPostRender OnPreCull OnRenderImage " +
        "OnPopulateMesh OnValidate OnRectTransformDimensionsChange OnTransformParentChanged OnTransformChildrenChanged OnPointerClick OnPointerDown " +
        "OnPointerUp OnDrag OnBeginDrag OnEndDrag OnScroll OnPointerEnter OnPointerExit").Split(' '));

    internal readonly ModuleDefinition Module;
    internal readonly string Game;
    internal readonly List<MethodDefinition> Methods = new List<MethodDefinition>();
    internal readonly Dictionary<MethodDefinition, List<Edge>> Out = new Dictionary<MethodDefinition, List<Edge>>(), In = new Dictionary<MethodDefinition, List<Edge>>();
    // Game member or type name -> plugin methods with it in their body.
    internal readonly Dictionary<string, HashSet<MethodDefinition>> Users = new Dictionary<string, HashSet<MethodDefinition>>(StringComparer.Ordinal);
    // The same for the engine and system programs.
    internal readonly Dictionary<string, HashSet<MethodDefinition>> OuterUsers = new Dictionary<string, HashSet<MethodDefinition>>(StringComparer.Ordinal);
    // Types of other programs the plugin cannot be loaded without -> where they are written.
    internal readonly Dictionary<string, string> LoadTypes = new Dictionary<string, string>(StringComparer.Ordinal);
    // Every string in the code -> the methods it is in.
    internal readonly Dictionary<string, HashSet<MethodDefinition>> Texts = new Dictionary<string, HashSet<MethodDefinition>>(StringComparer.Ordinal);
    internal readonly HashSet<string> Constructed = new HashSet<string>(StringComparer.Ordinal);
    internal readonly Dictionary<MethodDefinition, List<MethodDefinition>> Overrides = new Dictionary<MethodDefinition, List<MethodDefinition>>();
    // Places that put something else than null into a field of the plugin.
    internal readonly Dictionary<string, HashSet<Instruction>> FieldStores = new Dictionary<string, HashSet<Instruction>>(StringComparer.Ordinal);
    internal readonly Dictionary<string, HashSet<MethodDefinition>> FieldReaders = new Dictionary<string, HashSet<MethodDefinition>>(StringComparer.Ordinal);
    // Methods the plugin puts where the game had a callback of its own, and the ones that pass the call on to it.
    internal readonly HashSet<MethodDefinition> Callbacks = new HashSet<MethodDefinition>();
    // Methods handed to somebody as a delegate that returns a value.
    internal readonly HashSet<MethodDefinition> Answers = new HashSet<MethodDefinition>();
    private readonly HashSet<string> _hookTypes = new HashSet<string>(StringComparer.Ordinal);
    private readonly Dictionary<MethodDefinition, HashSet<string>> _delegates = new Dictionary<MethodDefinition, HashSet<string>>(), _invokes = new Dictionary<MethodDefinition, HashSet<string>>();
    private readonly HashSet<MethodDefinition> _overriding = new HashSet<MethodDefinition>();

    internal PluginCode(ModuleDefinition module, string game)
    {
        Module = module;
        Game = game;
        var types = module.GetTypes().ToArray();
        foreach (var method in types.SelectMany(t => t.Methods))
        {
            Methods.Add(method);
            Out[method] = new List<Edge>();
            In[method] = new List<Edge>();
        }
        foreach (var type in types)
        {
            FindOverrides(type);
            Loads(type.BaseType, "base type of " + type.FullName);
            foreach (var face in type.Interfaces) Loads(face.InterfaceType, "interface of " + type.FullName);
            foreach (var field in type.Fields) Loads(field.FieldType, field.FullName);
            foreach (var method in type.Methods)
            {
                Loads(method.ReturnType, method.FullName);
                foreach (var parameter in method.Parameters) Loads(parameter.ParameterType, method.FullName);
            }
        }
        foreach (var method in Methods.Where(m => m.HasBody)) Scan(method);
        foreach (var edge in Out.Values.SelectMany(e => e)) In[edge.To].Add(edge);
        // Delegates of the system are used for everything, so there it takes both: handed over as one, and calling one.
        foreach (var pair in _delegates.Concat(_invokes))
        {
            HashSet<string> invoked;
            foreach (string type in pair.Value.Where(_hookTypes.Contains))
                if (!type.StartsWith("System.", StringComparison.Ordinal) || (_invokes.TryGetValue(pair.Key, out invoked) && invoked.Contains(type) && _delegates.ContainsKey(pair.Key))) Callbacks.Add(pair.Key);
        }
        foreach (var method in _delegates.Keys) if (method.ReturnType.FullName != "System.Void") Answers.Add(method);
    }

    internal bool IsGame(TypeReference type) { return InterfaceText.Program(type) == Game; }

    private bool IsOutside(TypeReference type) { return !(type is GenericParameter) && !(type.IsDefinition && type.Module == Module); }

    internal static bool IsStateMachine(TypeDefinition type, bool async)
    {
        string name = async ? "System.Runtime.CompilerServices.IAsyncStateMachine" : "System.Collections.IEnumerator";
        return type.IsNested && type.Name.StartsWith("<", StringComparison.Ordinal) && type.Interfaces.Any(i => i.InterfaceType.FullName == name);
    }

    // A failure can be the way a check says no. Taking that away would let everything through.
    internal static bool Objects(MethodDefinition method) { return method.Body.Instructions.Any(i => i.OpCode.Code == Code.Throw); }

    internal static bool IsAsyncStep(MethodDefinition method) { return method.Name == "MoveNext" && IsStateMachine(method.DeclaringType, true); }

    internal static bool CatchesAll(ExceptionHandler handler)
    {
        if (handler.HandlerType == ExceptionHandlerType.Filter) return true;
        return handler.HandlerType == ExceptionHandlerType.Catch && (handler.CatchType == null || handler.CatchType.FullName == "System.Exception" ||
            handler.CatchType.FullName == "System.Object" || handler.CatchType.FullName == "System.SystemException");
    }

    // The outermost handler of an async method hands the exception to whoever waits for it.
    internal static bool PassesOn(ExceptionHandler handler)
    {
        for (var i = handler.HandlerStart; i != null && i != handler.HandlerEnd; i = i.Next)
        {
            var called = i.Operand as MethodReference;
            if (called != null && called.Name == "SetException") return true;
            if (i.OpCode.Code == Code.Rethrow) return true;
        }
        return false;
    }

    private void Loads(TypeReference type, string where)
    {
        foreach (var part in InterfaceText.Parts(type)) if (IsOutside(part) && !LoadTypes.ContainsKey(part.FullName)) LoadTypes[part.FullName] = where;
    }

    private void FindOverrides(TypeDefinition type)
    {
        foreach (var method in type.Methods.Where(m => m.IsVirtual))
        {
            foreach (var target in method.Overrides) AddOverride(Definition(target), method);
            for (var ancestor = InterfaceText.Element(type.BaseType) as TypeDefinition; ancestor != null; ancestor = InterfaceText.Element(ancestor.BaseType) as TypeDefinition)
                foreach (var target in ancestor.Methods.Where(m => m.IsVirtual && SameShape(m, method))) AddOverride(target, method);
            foreach (var face in type.Interfaces.Select(i => InterfaceText.Element(i.InterfaceType) as TypeDefinition).Where(t => t != null))
                foreach (var target in face.Methods.Where(m => SameShape(m, method))) AddOverride(target, method);
        }
    }

    private static bool SameShape(MethodReference one, MethodReference other) { return one.Name == other.Name && one.Parameters.Count == other.Parameters.Count; }

    private void AddOverride(MethodDefinition target, MethodDefinition method)
    {
        if (target == null) return;
        List<MethodDefinition> known;
        if (!Overrides.TryGetValue(target, out known)) Overrides[target] = known = new List<MethodDefinition>();
        if (!known.Contains(method)) known.Add(method);
        _overriding.Add(method);
    }

    // The plugin's own method behind a reference. References into generic types of the plugin are not definitions yet.
    internal MethodDefinition Definition(MethodReference method)
    {
        if (method == null) return null;
        var element = method.GetElementMethod();
        var definition = element as MethodDefinition;
        if (definition != null) return definition.Module == Module ? definition : null;
        var owner = InterfaceText.Element(element.DeclaringType) as TypeDefinition;
        if (owner == null || owner.Module != Module) return null;
        string tail = InterfaceText.Tail(element, null);
        return owner.Methods.FirstOrDefault(m => m.Name == element.Name && InterfaceText.Tail(m, null) == tail);
    }

    private void Connect(MethodDefinition from, MethodDefinition to, bool guarded, EdgeKind kind)
    {
        List<Edge> edges = Out[from];
        foreach (var edge in edges) if (edge.To == to && edge.Kind == kind && edge.Guarded == guarded) return;
        edges.Add(new Edge { From = from, To = to, Guarded = guarded, Kind = kind });
    }

    private static void Use<T>(string name, T method, Dictionary<string, HashSet<T>> users)
    {
        HashSet<T> found;
        if (!users.TryGetValue(name, out found)) users[name] = found = new HashSet<T>();
        found.Add(method);
    }

    internal IEnumerable<MethodDefinition> UsersOf(string name)
    {
        HashSet<MethodDefinition> found;
        return Users.TryGetValue(name, out found) || OuterUsers.TryGetValue(name, out found) ? found : (IEnumerable<MethodDefinition>)new MethodDefinition[0];
    }

    // A reference in the plugin was changed to name something else.
    internal void Rename(string name, string next)
    {
        foreach (var method in UsersOf(name).ToArray()) Use(next, method, Users);
        Users.Remove(name);
    }

    private static void Note(MethodDefinition method, string type, Dictionary<MethodDefinition, HashSet<string>> notes)
    {
        HashSet<string> found;
        if (!notes.TryGetValue(method, out found)) notes[method] = found = new HashSet<string>(StringComparer.Ordinal);
        found.Add(type);
    }

    private void Mention(MethodDefinition method, IEnumerable<TypeReference> types)
    {
        foreach (var type in types) if (IsOutside(type)) Use(type.FullName, method, IsGame(type) ? Users : OuterUsers);
    }

    private void Scan(MethodDefinition method)
    {
        var body = method.Body;
        foreach (var variable in body.Variables)
        {
            Mention(method, InterfaceText.Parts(variable.VariableType));
            var machine = InterfaceText.Element(variable.VariableType) as TypeDefinition;
            if (machine != null && IsStateMachine(machine, true)) Connect(method, machine.Methods.First(m => m.Name == "MoveNext"), false, EdgeKind.State);
        }
        foreach (var handler in body.ExceptionHandlers) Mention(method, InterfaceText.Parts(handler.CatchType));
        var guards = new List<ExceptionHandler>();
        var starts = body.ExceptionHandlers.Where(CatchesAll).Where(h => !PassesOn(h)).ToArray();
        foreach (var instruction in body.Instructions)
        {
            if (starts.Length > 0)
            {
                guards.RemoveAll(h => h.TryEnd == instruction);
                guards.AddRange(starts.Where(h => h.TryStart == instruction));
            }
            var text = instruction.Operand as string;
            if (text != null) Use(text, method, Texts);
            var member = instruction.Operand as MemberReference;
            if (member == null) continue;
            var type = member as TypeReference;
            if (type != null)
            {
                Mention(method, InterfaceText.Parts(type));
                // UtilityRuntime names the parts it installs and calls Install by name.
                var named = InterfaceText.Element(type) as TypeDefinition;
                if (instruction.OpCode.Code == Code.Ldtoken && named != null && method.DeclaringType.Name == "UtilityRuntime")
                    foreach (var install in named.Methods.Where(m => m.Name == "Install")) Connect(method, install, true, EdgeKind.Call);
                continue;
            }
            Mention(method, InterfaceText.Parts(member));
            if (IsOutside(InterfaceText.Element(member.DeclaringType))) Use(InterfaceText.Of(member), method, IsGame(member.DeclaringType) ? Users : OuterUsers);
            var field = member as FieldReference;
            if (field != null)
            {
                bool reads = instruction.OpCode.Code == Code.Ldfld || instruction.OpCode.Code == Code.Ldsfld;
                if (!IsGame(field.DeclaringType))
                {
                    Use(field.FullName, method, FieldReaders);
                    if (!reads && (instruction.Previous == null || instruction.Previous.OpCode.Code != Code.Ldnull)) Use(field.FullName, instruction, FieldStores);
                }
                else if (!reads) _hookTypes.Add(InterfaceText.Of(field.FieldType));
                if (instruction.OpCode.Code == Code.Ldsfld || instruction.OpCode.Code == Code.Stsfld || instruction.OpCode.Code == Code.Ldsflda)
                    ConnectSetup(method, field.DeclaringType, guards.Count > 0);
                continue;
            }
            Call(method, instruction, (MethodReference)member, guards.Count > 0);
        }
    }

    private void Call(MethodDefinition method, Instruction instruction, MethodReference called, bool guarded)
    {
        var code = instruction.OpCode.Code;
        if (code == Code.Newobj) Constructed.Add(InterfaceText.Owner(called));
        if (called.Name == "Invoke") Note(method, InterfaceText.Of(called.DeclaringType), _invokes);
        var generic = called as GenericInstanceMethod;
        if (generic != null && called.Name != "GetComponent" && (called.Name.EndsWith("Component", StringComparison.Ordinal) || IsGame(called.DeclaringType)))
            foreach (var component in generic.GenericArguments.Select(a => InterfaceText.Element(a) as TypeDefinition).Where(t => t != null)) ConnectEngine(method, component);
        var target = Definition(called);
        if (target == null) return;
        bool pointer = code == Code.Ldftn || code == Code.Ldvirtftn;
        var made = pointer && instruction.Next != null ? instruction.Next.Operand as MethodReference : null;
        if (made != null && made.Name == ".ctor") Note(target, InterfaceText.Of(made.DeclaringType), _delegates);
        Connect(method, target, !pointer && guarded, pointer ? EdgeKind.Delegate : EdgeKind.Call);
        if (target.IsStatic || target.IsConstructor) ConnectSetup(method, target.DeclaringType, guarded);
        if (code == Code.Callvirt || code == Code.Ldvirtftn) ConnectOverrides(method, target, !pointer && guarded, pointer ? EdgeKind.Delegate : EdgeKind.Call, 0);
        if (code != Code.Newobj) return;
        var owner = target.DeclaringType;
        if (IsStateMachine(owner, false)) foreach (var step in owner.Methods.Where(m => !m.IsConstructor)) Connect(method, step, false, EdgeKind.Engine);
        // Somebody outside the plugin may call what a new object implements for them.
        else foreach (var outside in owner.Methods.Where(m => m.IsVirtual && !_overriding.Contains(m))) Connect(method, outside, false, EdgeKind.Engine);
    }

    private void ConnectOverrides(MethodDefinition from, MethodDefinition target, bool guarded, EdgeKind kind, int depth)
    {
        List<MethodDefinition> overrides;
        if (depth > 6 || !Overrides.TryGetValue(target, out overrides)) return;
        foreach (var method in overrides)
        {
            Connect(from, method, guarded, kind);
            ConnectOverrides(from, method, guarded, kind, depth + 1);
        }
    }

    private void ConnectSetup(MethodDefinition from, TypeReference type, bool guarded)
    {
        var definition = InterfaceText.Element(type) as TypeDefinition;
        var setup = definition == null ? null : definition.Methods.FirstOrDefault(m => m.IsConstructor && m.IsStatic);
        if (setup != null && setup != from) Connect(from, setup, guarded, EdgeKind.Static);
    }

    private void ConnectEngine(MethodDefinition from, TypeDefinition component)
    {
        for (; component != null; component = InterfaceText.Element(component.BaseType) as TypeDefinition)
            foreach (var method in component.Methods.Where(m => EngineMessages.Contains(m.Name) || (m.Name == ".ctor" && m.Parameters.Count == 0)))
                Connect(from, method, false, EdgeKind.Engine);
    }
}

// Zero is null, 0 or false. Maybe is a value that can be zero only because the game no longer has the interface.
internal enum Known { Any, Zero, Set, Maybe }

internal sealed class Value
{
    internal Known Known;
    // Zero because an empty stand-in answered, not because the plugin wrote null or 0 itself.
    internal bool Lost;
    internal bool Integer;
    // Set for the result of a comparison with null.
    internal Value Tested;
    internal bool TrueMeansZero;
    // Name of the member it was read from, when only the type of that member is different now.
    internal string Changed;
    internal Instruction MergedAt;
    internal int MergedCell;

    internal bool MayBeLost { get { return Known == Known.Maybe || (Known == Known.Zero && Lost); } }
}

// What follows, inside one method, from interfaces that answer with nothing.
internal sealed class MethodOutcome
{
    internal readonly HashSet<Instruction> Reached = new HashSet<Instruction>();
    // Instruction that would fail -> whether the method catches it.
    internal readonly Dictionary<Instruction, bool> Failures = new Dictionary<Instruction, bool>();
    internal Known Returns = Known.Set;
    internal bool ReturnsSeen;
    // Something that is gone decides what happens in here.
    internal bool DependsOnLost;

    internal bool Fails { get { return Failures.ContainsValue(false); } }
}

// Follows the zeros that empty stand-ins return: which code still runs, and where a null would be used. Stand-ins
// always answer the same, so a check for null in the plugin has a known result.
internal sealed class NullFlow
{
    internal readonly Dictionary<MethodDefinition, MethodOutcome> Outcomes = new Dictionary<MethodDefinition, MethodOutcome>();
    // Members whose type changed and whose value is used as something it no longer is.
    internal readonly HashSet<string> Misused = new HashSet<string>(StringComparer.Ordinal);
    private readonly PluginCode _code;
    private readonly HashSet<string> _members, _types;
    private readonly Dictionary<string, TypeReference> _changed;
    private readonly Func<TypeReference, TypeReference, bool> _assignable;
    private readonly HashSet<MethodDefinition> _emptied, _shielded;
    private readonly HashSet<Instruction> _places = new HashSet<Instruction>();
    private readonly bool _outer;
    private readonly Dictionary<MethodDefinition, Known[]> _arguments = new Dictionary<MethodDefinition, Known[]>();
    // Fields of the plugin that may hold a value that was lost -> what each place puts in.
    private readonly Dictionary<string, Dictionary<Instruction, Known>> _lostFields = new Dictionary<string, Dictionary<Instruction, Known>>(StringComparer.Ordinal);
    private readonly Queue<MethodDefinition> _queue = new Queue<MethodDefinition>();
    private readonly HashSet<MethodDefinition> _waiting = new HashSet<MethodDefinition>();

    private MethodDefinition _method;
    private MethodOutcome _outcome;
    private Dictionary<Instruction, List<Value>> _states;
    private Queue<Instruction> _steps;
    private Dictionary<Instruction, int> _positions;
    // A field of the plugin that is checked once and then read again is the same value both times.
    private Dictionary<string, int> _fields;
    private int _fixed;

    internal NullFlow(PluginCode code, IEnumerable<string> members, IEnumerable<string> types, IEnumerable<MethodDefinition> emptied,
        IEnumerable<MethodDefinition> shielded, IEnumerable<Lookup> lookups, Dictionary<string, TypeReference> changed, Func<TypeReference, TypeReference, bool> assignable)
    {
        _code = code;
        _members = new HashSet<string>(members, StringComparer.Ordinal);
        _types = new HashSet<string>(types, StringComparer.Ordinal);
        _emptied = new HashSet<MethodDefinition>(emptied);
        _shielded = new HashSet<MethodDefinition>(shielded);
        foreach (var place in lookups.SelectMany(l => l.Places))
        {
            _places.Add(place.Key);
            Enqueue(place.Value);
        }
        _outer = _members.Concat(_types).Any(code.OuterUsers.ContainsKey);
        _changed = changed ?? new Dictionary<string, TypeReference>();
        _assignable = assignable;
        foreach (string name in _members.Concat(_types).Concat(_changed.Keys))
        {
            foreach (var method in code.UsersOf(name)) Enqueue(method);
        }
        foreach (var method in _emptied.Concat(_shielded)) foreach (var edge in code.In[method]) Enqueue(edge.From);
        // Every pass can only add knowledge, but a limit keeps a surprise from costing the player minutes.
        for (int left = 20000; _queue.Count > 0 && left > 0; left--)
        {
            var method = _queue.Dequeue();
            _waiting.Remove(method);
            Run(method);
        }
    }

    private void Enqueue(MethodDefinition method)
    {
        if (method.HasBody && !_emptied.Contains(method) && _waiting.Add(method)) _queue.Enqueue(method);
    }

    private static Value New(Known known) { return new Value { Known = known }; }

    private static Value LostValue(TypeReference type)
    {
        string name = type.FullName;
        return new Value { Known = Known.Zero, Lost = true, Integer = name == "System.Int32" || name == "System.Int64" || name == "System.UInt32" };
    }

    private void Run(MethodDefinition method)
    {
        _method = method;
        _outcome = new MethodOutcome();
        _states = new Dictionary<Instruction, List<Value>>();
        _steps = new Queue<Instruction>();
        _positions = new Dictionary<Instruction, int>();
        if (method.Body.HasExceptionHandlers) foreach (var instruction in method.Body.Instructions) _positions[instruction] = _positions.Count;
        Known[] given;
        _arguments.TryGetValue(method, out given);
        var start = new List<Value>();
        int arguments = method.Parameters.Count + (method.HasThis ? 1 : 0);
        for (int i = 0; i < arguments; i++)
            start.Add(i == 0 && method.HasThis ? New(Known.Set) : new Value { Known = given == null ? Known.Any : given[i], Lost = given != null && given[i] == Known.Zero });
        foreach (var variable in method.Body.Variables) start.Add(New(Known.Any));
        _fields = new Dictionary<string, int>(StringComparer.Ordinal);
        foreach (var field in method.Body.Instructions.Select(i => i.Operand as FieldReference).Where(f => f != null && _lostFields.ContainsKey(f.FullName)))
        {
            if (_fields.ContainsKey(field.FullName)) continue;
            _fields[field.FullName] = start.Count;
            start.Add(Held(field.FullName));
        }
        _fixed = start.Count;
        Flow(method.Body.Instructions[0], start);
        while (_steps.Count > 0) Step(_steps.Dequeue());

        MethodOutcome before;
        Outcomes.TryGetValue(method, out before);
        Outcomes[method] = _outcome;
        if (MayBeZero(_outcome.Returns) && (before == null || before.Returns != _outcome.Returns))
            foreach (var edge in _code.In[method]) if (edge.Kind == EdgeKind.Call) Enqueue(edge.From);
    }

    private static bool MayBeZero(Known known) { return known == Known.Zero || known == Known.Maybe; }

    private void Flow(Instruction to, List<Value> state)
    {
        if (to == null) return;
        List<Value> known;
        bool changed = false;
        if (!_states.TryGetValue(to, out known))
        {
            _states[to] = new List<Value>(state);
            changed = true;
        }
        else
            for (int i = 0; i < known.Count && i < state.Count; i++)
            {
                var joined = Join(known[i], state[i], to, i);
                if (ReferenceEquals(joined, known[i])) continue;
                known[i] = joined;
                changed = true;
            }
        if (changed) _steps.Enqueue(to);
    }

    private static Value Join(Value one, Value other, Instruction at, int cell)
    {
        if (ReferenceEquals(one, other)) return one;
        Known known = one.Known == other.Known && one.Lost == other.Lost ? one.Known
            : one.MayBeLost || other.MayBeLost ? (one.Known == Known.Zero && other.Known == Known.Zero ? Known.Zero : Known.Maybe) : Known.Any;
        bool lost = known == Known.Zero && (one.Lost || other.Lost);
        var tested = one.Tested == other.Tested && one.TrueMeansZero == other.TrueMeansZero ? one.Tested : null;
        string changed = one.Changed ?? other.Changed;
        if (one.MergedAt == at && one.MergedCell == cell && one.Known == known && one.Lost == lost && one.Tested == tested && one.Changed == changed) return one;
        return new Value { Known = known, Lost = lost, Integer = one.Integer && other.Integer, Tested = tested, TrueMeansZero = one.TrueMeansZero,
            Changed = changed, MergedAt = at, MergedCell = cell };
    }

    private static List<Value> Replace(List<Value> state, Value old, Known known)
    {
        var fresh = new Value { Known = known, Lost = known == Known.Zero && old.MayBeLost, Changed = old.Changed, Integer = old.Integer };
        return state.Select(v => ReferenceEquals(v, old) ? fresh : v).ToList();
    }

    // Continues where a value is known to be zero or not.
    private void Branch(Instruction to, List<Value> state, Value value, bool zero)
    {
        if (value.MayBeLost || (value.Tested != null && value.Tested.MayBeLost)) _outcome.DependsOnLost = true;
        if (value.Known == (zero ? Known.Set : Known.Zero)) return;
        state = Replace(state, value, zero ? Known.Zero : Known.Set);
        if (value.Tested != null) state = Replace(state, value.Tested, value.TrueMeansZero != zero ? Known.Zero : Known.Set);
        Flow(to, state);
    }

    private bool Fail(Instruction at, List<Value> state, Value value)
    {
        if (!value.MayBeLost) return true;
        bool caught = _method.Body.ExceptionHandlers.Any(h => Covers(h, at) && PluginCode.CatchesAll(h) && !PluginCode.PassesOn(h));
        bool known;
        _outcome.Failures[at] = caught && (!_outcome.Failures.TryGetValue(at, out known) || known);
        return value.Known != Known.Zero;
    }

    private bool Covers(ExceptionHandler handler, Instruction at)
    {
        int position = _positions[at];
        return position >= _positions[handler.TryStart] && (handler.TryEnd == null || position < _positions[handler.TryEnd]);
    }

    private void Step(Instruction at)
    {
        var state = new List<Value>(_states[at]);
        _outcome.Reached.Add(at);
        foreach (var handler in _method.Body.ExceptionHandlers.Where(h => Covers(h, at)))
        {
            var entry = state.Take(_fixed).ToList();
            if (handler.HandlerType == ExceptionHandlerType.Catch || handler.HandlerType == ExceptionHandlerType.Filter) entry.Add(New(Known.Set));
            Flow(handler.HandlerStart, entry);
            if (handler.FilterStart != null) Flow(handler.FilterStart, entry);
        }
        var code = at.OpCode.Code;
        switch (code)
        {
            case Code.Br: case Code.Br_S: Flow((Instruction)at.Operand, state); return;
            case Code.Leave: case Code.Leave_S: Flow((Instruction)at.Operand, state.Take(_fixed).ToList()); return;
            case Code.Brtrue: case Code.Brtrue_S: case Code.Brfalse: case Code.Brfalse_S:
            {
                var value = Pop(state);
                bool jumpOnZero = code == Code.Brfalse || code == Code.Brfalse_S;
                Branch((Instruction)at.Operand, state, value, jumpOnZero);
                Branch(at.Next, state, value, !jumpOnZero);
                return;
            }
            case Code.Beq: case Code.Beq_S: case Code.Bne_Un: case Code.Bne_Un_S:
            {
                var other = Pop(state);
                var value = Compare(Pop(state), other);
                bool jumpWhenEqual = code == Code.Beq || code == Code.Beq_S;
                Branch((Instruction)at.Operand, state, value, !jumpWhenEqual);
                Branch(at.Next, state, value, jumpWhenEqual);
                return;
            }
            case Code.Switch:
            {
                var value = Pop(state);
                var targets = (Instruction[])at.Operand;
                if (value.Known == Known.Zero && targets.Length > 0) { Flow(targets[0], state); return; }
                foreach (var target in targets) Flow(target, state);
                Flow(at.Next, state);
                return;
            }
            case Code.Ret:
                if (_method.ReturnType.FullName != "System.Void") Return(Pop(state));
                return;
            case Code.Throw: case Code.Rethrow: case Code.Endfinally: case Code.Endfilter: return;
        }
        if (at.OpCode.FlowControl == FlowControl.Cond_Branch)
        {
            Pop(state);
            Pop(state);
            Flow((Instruction)at.Operand, state);
            Flow(at.Next, state);
            return;
        }
        if (Execute(at, state)) Flow(at.Next, state);
    }

    private void Return(Value value)
    {
        if (value.Changed != null) Accept(value, _method.ReturnType);
        // A null the plugin itself returns is something its callers already expect.
        Known known = value.Known == Known.Zero && !value.Lost ? Known.Any : value.Known;
        _outcome.Returns = !_outcome.ReturnsSeen || _outcome.Returns == known ? known : MayBeZero(known) || MayBeZero(_outcome.Returns) ? Known.Maybe : Known.Any;
        _outcome.ReturnsSeen = true;
    }

    private Value Pop(List<Value> state)
    {
        if (state.Count <= _fixed) return New(Known.Any);
        var value = state[state.Count - 1];
        state.RemoveAt(state.Count - 1);
        return value;
    }

    private static Value Compare(Value one, Value other)
    {
        if (one.Known == Known.Zero && other.Known == Known.Zero) return new Value { Known = Known.Set, Tested = one.Lost ? one : other, TrueMeansZero = true };
        if ((one.Known == Known.Zero && other.Known == Known.Set) || (one.Known == Known.Set && other.Known == Known.Zero)) return New(Known.Zero);
        if (other.Known == Known.Zero && !other.Lost) return new Value { Tested = one, TrueMeansZero = true };
        if (one.Known == Known.Zero && !one.Lost) return new Value { Tested = other, TrueMeansZero = true };
        return New(Known.Any);
    }

    private static Value Not(Value value)
    {
        return new Value { Known = value.Known == Known.Zero ? Known.Set : value.Known == Known.Set ? Known.Zero : Known.Any, Tested = value.Tested, TrueMeansZero = !value.TrueMeansZero };
    }

    private int Cell(Instruction at, bool argument)
    {
        int index;
        var parameter = at.Operand as ParameterDefinition;
        var variable = at.Operand as VariableDefinition;
        if (parameter != null) index = parameter.Index < 0 ? 0 : parameter.Index + (_method.HasThis ? 1 : 0);
        else if (variable != null) index = variable.Index;
        // ldloc.0 and its like carry the number in their name.
        else index = at.OpCode.Name[at.OpCode.Name.Length - 1] - '0';
        return argument ? index : index + _method.Parameters.Count + (_method.HasThis ? 1 : 0);
    }

    // Returns false when the instruction can only fail.
    private bool Execute(Instruction at, List<Value> state)
    {
        switch (at.OpCode.Code)
        {
            case Code.Ldarg: case Code.Ldarg_S: case Code.Ldarg_0: case Code.Ldarg_1: case Code.Ldarg_2: case Code.Ldarg_3:
                state.Add(state[Cell(at, true)]); return true;
            case Code.Ldloc: case Code.Ldloc_S: case Code.Ldloc_0: case Code.Ldloc_1: case Code.Ldloc_2: case Code.Ldloc_3:
                state.Add(state[Cell(at, false)]); return true;
            case Code.Starg: case Code.Starg_S: state[Cell(at, true)] = Pop(state); return true;
            case Code.Stloc: case Code.Stloc_S: case Code.Stloc_0: case Code.Stloc_1: case Code.Stloc_2: case Code.Stloc_3:
                { var value = Pop(state); state[Cell(at, false)] = value; return true; }
            // Whoever gets the address may write to it.
            case Code.Ldarga: case Code.Ldarga_S: Escape(state[Cell(at, true)]); state[Cell(at, true)] = New(Known.Any); state.Add(New(Known.Set)); return true;
            case Code.Ldloca: case Code.Ldloca_S: Escape(state[Cell(at, false)]); state[Cell(at, false)] = New(Known.Any); state.Add(New(Known.Set)); return true;
            case Code.Ldnull: case Code.Ldc_I4_0: state.Add(New(Known.Zero)); return true;
            case Code.Ldc_I4: case Code.Ldc_I4_S: state.Add(New(Convert.ToInt32(at.Operand) == 0 ? Known.Zero : Known.Set)); return true;
            case Code.Ldc_I4_1: case Code.Ldc_I4_2: case Code.Ldc_I4_3: case Code.Ldc_I4_4: case Code.Ldc_I4_5: case Code.Ldc_I4_6:
            case Code.Ldc_I4_7: case Code.Ldc_I4_8: case Code.Ldc_I4_M1: case Code.Ldstr: case Code.Ldtoken: case Code.Ldftn: case Code.Ldsflda:
                state.Add(New(Known.Set)); return true;
            case Code.Ldvirtftn: case Code.Box: case Code.Newarr: Escape(Pop(state)); state.Add(New(Known.Set)); return true;
            case Code.Dup: state.Add(state[state.Count - 1]); return true;
            case Code.Pop: Pop(state); return true;
            case Code.Conv_I8: case Code.Conv_I4: case Code.Conv_U1: case Code.Conv_U2: case Code.Conv_U4: case Code.Conv_U8: case Code.Conv_I1: case Code.Conv_I2: return true;
            case Code.Ceq: { var other = Pop(state); state.Add(Compare(Pop(state), other)); return true; }
            case Code.Cgt_Un: { var other = Pop(state); state.Add(Not(Compare(Pop(state), other))); return true; }
            case Code.Castclass: Accept(state[state.Count - 1], (TypeReference)at.Operand); return true;
            case Code.Isinst:
            {
                var value = Pop(state);
                bool gone = InterfaceText.Parts((TypeReference)at.Operand).Any(IsGone);
                state.Add(gone ? LostValue((TypeReference)at.Operand) : value.Known == Known.Set ? New(Known.Any) : new Value { Known = value.Known, Lost = value.Lost });
                return true;
            }
            case Code.Unbox: case Code.Unbox_Any: { Escape(state[state.Count - 1]); bool goes = Fail(at, state, Pop(state)); state.Add(New(Known.Any)); return goes; }
            case Code.Ldlen: { Escape(state[state.Count - 1]); bool goes = Fail(at, state, Pop(state)); state.Add(New(Known.Any)); return goes; }
            case Code.Div: case Code.Div_Un: case Code.Rem: case Code.Rem_Un:
            {
                var by = Pop(state);
                Pop(state);
                state.Add(New(Known.Any));
                return !by.Integer || Fail(at, state, by);
            }
            case Code.Ldfld: case Code.Ldflda: case Code.Ldsfld: case Code.Stfld: case Code.Stsfld: return Field(at, (FieldReference)at.Operand, state);
            case Code.Call: case Code.Callvirt: case Code.Newobj: return Call(at, (MethodReference)at.Operand, state);
        }
        if (at.OpCode.Code == Code.Calli)
        {
            var site = (Mono.Cecil.CallSite)at.Operand;
            for (int i = 0; i <= site.Parameters.Count; i++) Pop(state);
            if (site.ReturnType.FullName != "System.Void") state.Add(New(Known.Any));
            return true;
        }
        int pops = Pops(at.OpCode.StackBehaviourPop);
        bool array = at.OpCode.Name.StartsWith("ldelem", StringComparison.Ordinal) || at.OpCode.Name.StartsWith("stelem", StringComparison.Ordinal);
        bool runs = true;
        for (int i = 0; i < pops; i++)
        {
            var value = Pop(state);
            if (value.Changed != null) Misused.Add(value.Changed);
            if (array && i == pops - 1) runs = Fail(at, state, value);
        }
        if (at.OpCode.StackBehaviourPush != StackBehaviour.Push0) state.Add(New(Known.Any));
        return runs;
    }

    internal static int Pops(StackBehaviour behaviour)
    {
        switch (behaviour)
        {
            case StackBehaviour.Pop0: return 0;
            case StackBehaviour.Pop1: case StackBehaviour.Popi: case StackBehaviour.Popref: return 1;
            case StackBehaviour.Popi_popi_popi: case StackBehaviour.Popref_popi_popi: case StackBehaviour.Popref_popi_popi8:
            case StackBehaviour.Popref_popi_popr4: case StackBehaviour.Popref_popi_popr8: case StackBehaviour.Popref_popi_popref: return 3;
            default: return 2;
        }
    }

    private string Name(MemberReference member) { return _outer && _code.Definition(member as MethodReference) == null || _code.IsGame(member.DeclaringType) ? InterfaceText.Of(member) : null; }

    private bool IsGone(TypeReference type) { return !type.IsValueType && _types.Contains(type.FullName); }

    // Nothing in the game creates an object of a type it does not have.
    private bool NeverExists(TypeReference type)
    {
        return type != null && !(type is TypeSpecification && !(type is GenericInstanceType)) && !(type is GenericParameter) && IsGone(InterfaceText.Element(type)) &&
            !_code.Constructed.Contains(InterfaceText.Element(type).FullName);
    }

    private void Escape(Value value) { if (value.Changed != null) Misused.Add(value.Changed); }

    private void Accept(Value value, TypeReference target)
    {
        if (value.Changed == null) return;
        if (target is GenericParameter || !_assignable(_changed[value.Changed], target)) Misused.Add(value.Changed);
    }

    private bool Field(Instruction at, FieldReference field, List<Value> state)
    {
        var code = at.OpCode.Code;
        bool runs = true;
        int cell;
        Value stored = code == Code.Stfld || code == Code.Stsfld ? Pop(state) : null;
        if (!_fields.TryGetValue(field.FullName, out cell) || (code != Code.Ldsfld && code != Code.Stsfld && !(_method.HasThis && state.Count > _fixed && ReferenceEquals(state[state.Count - 1], state[0])))) cell = -1;
        if (code == Code.Ldfld || code == Code.Ldflda || code == Code.Stfld)
        {
            var owner = Pop(state);
            Accept(owner, field.DeclaringType);
            runs = Fail(at, state, owner);
            if (runs && owner.Known == Known.Maybe) state = Overwrite(state, Replace(state, owner, Known.Set));
        }
        string name = Name(field);
        if (stored != null)
        {
            Accept(stored, field.FieldType);
            if (cell >= 0) state[cell] = stored;
            if (name != null && _changed.ContainsKey(name)) Misused.Add(name);
            if (name == null && !field.FieldType.IsValueType) Keep(at, field.FullName, stored);
            return runs;
        }
        if (code == Code.Ldflda)
        {
            if (name != null && _changed.ContainsKey(name)) Misused.Add(name);
            state.Add(New(Known.Set));
        }
        else if (name != null && _members.Contains(name) || NeverExists(field.FieldType)) state.Add(LostValue(field.FieldType));
        else if (name != null && _changed.ContainsKey(name)) state.Add(new Value { Changed = name });
        else if (cell >= 0) state.Add(state[cell]);
        else state.Add(name == null && _lostFields.ContainsKey(field.FullName) ? Held(field.FullName) : New(Known.Any));
        return runs;
    }

    private void Keep(Instruction at, string field, Value stored)
    {
        Dictionary<Instruction, Known> places;
        if (!_lostFields.TryGetValue(field, out places))
        {
            if (!stored.MayBeLost) return;
            _lostFields[field] = places = new Dictionary<Instruction, Known>();
        }
        bool first = places.Count == 0;
        Known before = first ? Known.Any : Held(field).Known, known;
        places[at] = places.TryGetValue(at, out known) && known != stored.Known ? Known.Maybe : stored.Known;
        HashSet<MethodDefinition> readers;
        if (before != Held(field).Known && _code.FieldReaders.TryGetValue(field, out readers)) foreach (var reader in readers) Enqueue(reader);
    }

    // Null for certain only when every place that sets it was looked at and had nothing to put in.
    private Value Held(string field)
    {
        var places = _lostFields[field];
        HashSet<Instruction> all;
        bool nothing = places.Values.All(k => k == Known.Zero) && (!_code.FieldStores.TryGetValue(field, out all) || all.All(places.ContainsKey));
        return nothing ? new Value { Known = Known.Zero, Lost = true } : New(Known.Maybe);
    }

    private static List<Value> Overwrite(List<Value> state, List<Value> values)
    {
        for (int i = 0; i < state.Count; i++) state[i] = values[i];
        return state;
    }

    private bool Call(Instruction at, MethodReference method, List<Value> state)
    {
        bool creates = at.OpCode.Code == Code.Newobj, runs = true;
        var given = new Value[method.Parameters.Count + (method.HasThis && !creates ? 1 : 0)];
        for (int i = given.Length - 1; i >= 0; i--) given[i] = Pop(state);
        int first = given.Length - method.Parameters.Count;
        string name = Name(method);
        if (given.Any(v => v.MayBeLost)) _outcome.DependsOnLost = true;
        if (first == 1)
        {
            Accept(given[0], method.DeclaringType);
            runs = Fail(at, state, given[0]);
            if (runs && given[0].Known == Known.Maybe) Overwrite(state, Replace(state, given[0], Known.Set));
        }
        // Without an answer from the system a check has to say no.
        if (name != null && _members.Contains(name) && !_code.IsGame(method.DeclaringType) && PluginCode.Objects(_method)) return Fail(at, state, LostValue(method.DeclaringType));
        var target = _code.Definition(method);
        // It may have been set in there.
        if (target != null) foreach (int cell in _fields.Values) if (state[cell].Known == Known.Zero && !state[cell].Lost) state[cell] = New(Known.Maybe);
        for (int i = first; i < given.Length; i++)
        {
            var type = method.Parameters[i - first].ParameterType;
            Accept(given[i], type);
            if (!given[i].MayBeLost || type.IsValueType || type.IsPrimitive || type is GenericParameter || type is ByReferenceType) continue;
            if (target != null) Give(target, i + (creates ? 1 : 0), given[i].Known);
            else if (!TakesNull(method)) runs &= Fail(at, state, given[i]);
        }
        if (creates) { state.Add(New(Known.Set)); return runs; }
        if (method.ReturnType.FullName == "System.Void") return runs;
        state.Add(_places.Contains(at) ? LostValue(method.ReturnType) : Result(method, name, target, given));
        return runs;
    }

    private void Give(MethodDefinition target, int index, Known known)
    {
        Known[] all;
        if (!_arguments.TryGetValue(target, out all)) _arguments[target] = all = new Known[target.Parameters.Count + (target.HasThis ? 1 : 0)];
        // Other callers still pass something useful, unless this is the only one.
        Known next = known == Known.Zero && _code.In[target].Count(e => e.Kind == EdgeKind.Call) == 1 ? Known.Zero : Known.Maybe;
        if (all[index] == next || all[index] == Known.Maybe) return;
        all[index] = all[index] == Known.Any ? next : Known.Maybe;
        Enqueue(target);
    }

    private static bool TakesNull(MethodReference method)
    {
        string owner = method.DeclaringType.FullName, name = method.Name;
        return name.StartsWith("set_", StringComparison.Ordinal) || name.StartsWith("op_", StringComparison.Ordinal) || name.StartsWith("Log", StringComparison.Ordinal) ||
            name == "Equals" || name == "ReferenceEquals" || name == "Append" || name == "Combine" && owner == "System.Delegate" || name == "Remove" && owner == "System.Delegate" ||
            name == "CompareExchange" || name.StartsWith("Destroy", StringComparison.Ordinal) ||
            owner == "System.String" && (name == "Concat" || name == "Format" || name.StartsWith("IsNull", StringComparison.Ordinal)) || owner == "System.Convert";
    }

    private Value Result(MethodReference method, string name, MethodDefinition target, Value[] given)
    {
        var type = ReturnType(method);
        if (name != null && _members.Contains(name) || NeverExists(type) && Interfaces.OnlyReads(method)) return LostValue(type);
        if (name != null && _changed.ContainsKey(name)) return new Value { Changed = name };
        string owner = method.DeclaringType.FullName;
        if (owner == "System.String" && (method.Name == "IsNullOrEmpty" || method.Name == "IsNullOrWhiteSpace"))
            return given[0].Known == Known.Zero ? New(Known.Set) : given[0].Known == Known.Maybe ? new Value { Tested = given[0], TrueMeansZero = true } : New(Known.Any);
        if (given.Length == 2 && (method.Name == "op_Equality" || method.Name == "ReferenceEquals")) return Compare(given[0], given[1]);
        if (given.Length == 2 && method.Name == "op_Inequality") return Not(Compare(given[0], given[1]));
        if (method.Name == "op_Implicit" && owner == "UnityEngine.Object") return given[0];
        if (target == null) return New(Known.Any);
        Known known = ReturnOf(target);
        List<MethodDefinition> overrides;
        if (method.HasThis && _code.Overrides.TryGetValue(target, out overrides) && overrides.Any(o => MayBeZero(ReturnOf(o)))) known = Known.Maybe;
        return new Value { Known = known, Lost = known == Known.Zero };
    }

    private Known ReturnOf(MethodDefinition method)
    {
        if (_emptied.Contains(method)) return Known.Zero;
        if (_shielded.Contains(method)) return Known.Maybe;
        MethodOutcome outcome;
        return Outcomes.TryGetValue(method, out outcome) && MayBeZero(outcome.Returns) && outcome.ReturnsSeen ? outcome.Returns : Known.Any;
    }

    private static TypeReference ReturnType(MethodReference method)
    {
        var parameter = method.ReturnType as GenericParameter;
        if (parameter == null) return method.ReturnType;
        var generic = method as GenericInstanceMethod;
        if (parameter.Type == GenericParameterType.Method) return generic != null ? generic.GenericArguments[parameter.Position] : method.ReturnType;
        var owner = method.DeclaringType as GenericInstanceType;
        return owner != null ? owner.GenericArguments[parameter.Position] : method.ReturnType;
    }
}

// What kind of thing an interface of the game does, judged by its name and signature.
internal static class Interfaces
{
    private static readonly string[] Reading = { "get_", "Get", "Is", "Has", "Can", "TryGet", "Find", "Contains", "Check", "Exists", "Equals", "op_", "Compare", "ToString" };

    internal static bool IsDelegateMember(MethodReference method)
    {
        return method.Name == "Invoke" || (method.Name == ".ctor" && method.Parameters.Count == 2 && method.Parameters[1].ParameterType.FullName == "System.IntPtr");
    }

    internal static bool OnlyReads(MethodReference method)
    {
        // Listening to an event nobody raises does no harm.
        if (IsDelegateMember(method) || method.Name.StartsWith("add_", StringComparison.Ordinal) || method.Name.StartsWith("remove_", StringComparison.Ordinal)) return true;
        return method.ReturnType.FullName != "System.Void" && Reading.Any(p => method.Name.StartsWith(p, StringComparison.Ordinal));
    }

    // Builds or sends a message to the server.
    internal static bool IsRequest(MethodReference method)
    {
        string owner = method.DeclaringType.FullName;
        if (owner.StartsWith("party.protocol.", StringComparison.Ordinal) && owner.Split('/')[0].EndsWith("C2S", StringComparison.Ordinal))
            return method.Name == ".ctor" || method.Name.StartsWith("set_", StringComparison.Ordinal);
        return method.Name.EndsWith("C2SCall", StringComparison.Ordinal) || method.ReturnType.FullName == "Core.Net.RPCAsyncResult" ||
            (method.Name.StartsWith("Request", StringComparison.Ordinal) && !method.Name.StartsWith("RequestAnimation", StringComparison.Ordinal));
    }
}


// A name the plugin asks for by reflection. The type is null when the code gives no clue.
internal sealed class Lookup
{
    internal string Type, Name;
    internal readonly HashSet<MethodDefinition> Users = new HashSet<MethodDefinition>();
    // Where the name is handed over, and nothing comes back when it is gone.
    internal readonly Dictionary<Instruction, MethodDefinition> Places = new Dictionary<Instruction, MethodDefinition>();

    public override string ToString() { return "reflection " + (string.IsNullOrEmpty(Type) ? "" : Type + "::") + Name; }
}

// Follows strings and types to the reflection calls they end up in, also through helpers of the plugin.
internal sealed class ReflectionNames
{
    private sealed class Item
    {
        internal string Text;
        internal TypeReference Type;
        internal int Argument = -1;
        internal Lookup Found;
    }

    private sealed class Helper { internal Item Type, Name; }

    private static readonly HashSet<string> Members = new HashSet<string>(("GetField GetMethod GetProperty GetEvent GetMember GetNestedType " +
        "GetRuntimeField GetRuntimeMethod GetRuntimeProperty").Split(' '));

    internal readonly Dictionary<string, Lookup> Lookups = new Dictionary<string, Lookup>(StringComparer.Ordinal);
    private readonly PluginCode _code;
    private readonly Dictionary<MethodDefinition, List<Helper>> _helpers = new Dictionary<MethodDefinition, List<Helper>>();
    private readonly Dictionary<string, HashSet<Lookup>> _stored = new Dictionary<string, HashSet<Lookup>>(StringComparer.Ordinal);
    private readonly Dictionary<string, Item> _constants = new Dictionary<string, Item>(StringComparer.Ordinal);
    private MethodDefinition _method;
    private Instruction _at;
    private Lookup _last;

    internal ReflectionNames(PluginCode code)
    {
        _code = code;
        // Only methods near a lookup matter: the ones that do it and, step by step, the ones that call those with names.
        var near = new HashSet<MethodDefinition>(code.OuterUsers.Where(u => IsLookup(u.Key)).SelectMany(u => u.Value));
        for (int round = 0; round < 4; round++)
        {
            int before = _helpers.Values.Sum(h => h.Count) + _constants.Count;
            foreach (var method in near.ToArray()) Walk(method);
            foreach (var method in _helpers.Where(h => h.Value.Count > 0).SelectMany(h => code.In[h.Key]).Select(e => e.From).ToArray()) near.Add(method);
            // Names kept in static fields are set by the static constructor.
            foreach (var setup in near.Select(m => m.DeclaringType.Methods.FirstOrDefault(c => c.Name == ".cctor")).Where(c => c != null).ToArray()) near.Add(setup);
            if (round > 0 && before == _helpers.Values.Sum(h => h.Count) + _constants.Count) break;
        }
        foreach (var pair in _stored)
        {
            HashSet<MethodDefinition> readers;
            if (!code.FieldReaders.TryGetValue(pair.Key, out readers)) continue;
            foreach (var lookup in pair.Value) lookup.Users.UnionWith(readers.Where(m => !m.IsConstructor));
        }
    }

    private static bool IsLookup(string name)
    {
        return name.StartsWith("System.Type::Get", StringComparison.Ordinal) || name.StartsWith("System.Reflection.", StringComparison.Ordinal) && name.Contains("::Get") ||
            name.StartsWith("System.Enum::", StringComparison.Ordinal);
    }

    private void Walk(MethodDefinition method)
    {
        _method = method;
        var stack = new Stack<Item>();
        var locals = new Dictionary<int, Item>();
        var targets = new HashSet<Instruction>(method.Body.Instructions.Select(i => i.Operand as Instruction).Where(i => i != null)
            .Concat(method.Body.Instructions.Select(i => i.Operand as Instruction[]).Where(t => t != null).SelectMany(t => t)));
        foreach (var at in method.Body.Instructions)
        {
            // After a jump away the stack belongs to another path. Both sides of a conditional value leave one behind.
            if (at.Previous != null && targets.Contains(at))
            {
                var flow = at.Previous.OpCode.FlowControl;
                if (flow == FlowControl.Branch && at.Previous.OpCode.Name.StartsWith("br", StringComparison.Ordinal)) { if (stack.Count > 0) stack.Pop(); }
                else if (flow == FlowControl.Branch || flow == FlowControl.Return || flow == FlowControl.Throw) stack.Clear();
            }
            Step(at, stack, locals);
        }
    }

    private static Item Pop(Stack<Item> stack) { return stack.Count > 0 ? stack.Pop() : new Item(); }

    private void Step(Instruction at, Stack<Item> stack, Dictionary<int, Item> locals)
    {
        string op = at.OpCode.Name;
        Item item;
        if (op.StartsWith("ldarg", StringComparison.Ordinal) && !op.StartsWith("ldarga", StringComparison.Ordinal)) { stack.Push(new Item { Argument = Number(at) }); return; }
        if (op.StartsWith("stloc", StringComparison.Ordinal)) { locals[Number(at)] = Pop(stack); return; }
        if (op.StartsWith("ldloc", StringComparison.Ordinal) && !op.StartsWith("ldloca", StringComparison.Ordinal)) { stack.Push(locals.TryGetValue(Number(at), out item) ? item : new Item()); return; }
        var field = at.Operand as FieldReference;
        switch (at.OpCode.Code)
        {
            case Code.Ldstr: stack.Push(new Item { Text = (string)at.Operand }); return;
            case Code.Ldtoken: stack.Push(new Item { Type = at.Operand as TypeReference }); return;
            case Code.Dup: item = Pop(stack); stack.Push(item); stack.Push(item); return;
            case Code.Castclass: case Code.Isinst: return;
            case Code.Ldsfld: stack.Push(_constants.TryGetValue(field.FullName, out item) ? item : new Item()); return;
            case Code.Stsfld: case Code.Stfld:
                item = Pop(stack);
                if (at.OpCode.Code == Code.Stfld) Pop(stack);
                else if (item.Text != null || item.Type != null) _constants[field.FullName] = item;
                if (item.Found == null) return;
                HashSet<Lookup> kept;
                if (!_stored.TryGetValue(field.FullName, out kept)) _stored[field.FullName] = kept = new HashSet<Lookup>();
                kept.Add(item.Found);
                return;
            case Code.Call: case Code.Callvirt: case Code.Newobj: Call(at, (MethodReference)at.Operand, stack); return;
        }
        if (at.OpCode.StackBehaviourPop == StackBehaviour.PopAll) { stack.Clear(); return; }
        if (at.OpCode.Code == Code.Ret || at.OpCode.Code == Code.Calli) { stack.Clear(); return; }
        for (int i = NullFlow.Pops(at.OpCode.StackBehaviourPop); i > 0; i--) Pop(stack);
        if (at.OpCode.StackBehaviourPush != StackBehaviour.Push0) stack.Push(new Item());
    }

    private int Number(Instruction at)
    {
        var parameter = at.Operand as ParameterDefinition;
        var variable = at.Operand as VariableDefinition;
        if (parameter != null) return parameter.Index < 0 ? 0 : parameter.Index + (_method.HasThis ? 1 : 0);
        return variable != null ? variable.Index : at.OpCode.Name[at.OpCode.Name.Length - 1] - '0';
    }

    private void Call(Instruction at, MethodReference called, Stack<Item> stack)
    {
        var given = new Item[called.Parameters.Count + (called.HasThis && at.OpCode.Code != Code.Newobj ? 1 : 0)];
        for (int i = given.Length - 1; i >= 0; i--) given[i] = Pop(stack);
        string owner = called.DeclaringType.FullName;
        var result = new Item();
        _last = null;
        _at = at;
        if (owner == "System.Type" && called.Name == "GetTypeFromHandle") result = given[0];
        else if (called.Name == "GetType" && called.Parameters.Count == 0)
        {
            // x.GetType() of a parameter: at least what the parameter is declared as.
            int index = given[0].Argument - (_method.HasThis ? 1 : 0);
            if (index >= 0 && index < _method.Parameters.Count && _code.IsGame(_method.Parameters[index].ParameterType)) result = new Item { Type = _method.Parameters[index].ParameterType };
        }
        else if (Members.Contains(called.Name) && (owner == "System.Type" || owner == "System.Reflection.RuntimeReflectionExtensions")) Hit(given[0], given.Length > 1 ? given[1] : null);
        else if (called.Name == "GetType" && (owner == "System.Reflection.Assembly" || owner == "System.Type")) Hit(null, given[called.HasThis ? 1 : 0]);
        else if (owner == "System.Enum" && (called.Name == "Parse" || called.Name == "TryParse" || called.Name == "IsDefined") && !called.HasThis && given.Length > 1) Hit(given[0], given[1]);
        else ThroughHelper(called, given);
        if (_last != null) result.Found = _last;
        if (at.OpCode.Code == Code.Newobj || called.ReturnType.FullName != "System.Void") stack.Push(result);
    }

    private void ThroughHelper(MethodReference called, Item[] given)
    {
        var target = _code.Definition(called);
        List<Helper> helpers;
        if (target == null || !_helpers.TryGetValue(target, out helpers)) return;
        var arguments = called is GenericInstanceMethod ? ((GenericInstanceMethod)called).GenericArguments : null;
        foreach (var helper in helpers.ToArray())
        {
            var generic = helper.Type == null ? null : helper.Type.Type as GenericParameter;
            var type = generic == null ? Given(helper.Type, given)
                : generic.Type == GenericParameterType.Method && arguments != null ? new Item { Type = arguments[generic.Position] } : new Item();
            Hit(type, Given(helper.Name, given));
        }
    }

    private static Item Given(Item wanted, Item[] given)
    {
        return wanted == null || wanted.Argument < 0 ? wanted : wanted.Argument < given.Length ? given[wanted.Argument] : new Item();
    }

    private void Hit(Item type, Item name)
    {
        bool open = (name != null && name.Text == null && name.Argument >= 0) || (type != null && (type.Type == null && type.Argument >= 0 || type.Type is GenericParameter));
        if (open)
        {
            List<Helper> helpers;
            if (!_helpers.TryGetValue(_method, out helpers)) _helpers[_method] = helpers = new List<Helper>();
            if (!helpers.Any(h => Same(h.Type, type) && Same(h.Name, name))) helpers.Add(new Helper { Type = type, Name = name });
        }
        if (name == null || name.Text == null) return;
        string owner = type == null || type.Type == null || type.Type is GenericParameter ? null : InterfaceText.Element(type.Type).FullName;
        string key = (type == null ? "" : (owner ?? "?") + "::") + name.Text;
        if (!Lookups.TryGetValue(key, out _last)) Lookups[key] = _last = new Lookup { Type = type == null ? "" : owner, Name = name.Text };
        if (!_method.IsConstructor) _last.Users.Add(_method);
        _last.Places[_at] = _method;
    }

    private static bool Same(Item one, Item other)
    {
        return one == other || (one != null && other != null && one.Text == other.Text && one.Argument == other.Argument && (one.Type == null) == (other.Type == null));
    }

    // Lookups that found something in the published game program and find nothing in the new one.
    internal IEnumerable<Lookup> Gone(ProgramIndex before, ProgramIndex now)
    {
        var unknown = new HashSet<string>(Lookups.Values.Where(l => l.Type == null).Select(l => l.Name), StringComparer.Ordinal);
        HashSet<string> had = Declared(before, unknown), has = Declared(now, had);
        foreach (var lookup in Lookups.Values)
        {
            if (lookup.Type == "") { if (before.Type(lookup.Name) != null && now.Type(lookup.Name) == null) yield return lookup; }
            else if (lookup.Type == null) { if (had.Contains(lookup.Name) && !has.Contains(lookup.Name)) yield return lookup; }
            else if (Has(before, lookup) && !Has(now, lookup)) yield return lookup;
        }
    }

    private static bool Has(ProgramIndex program, Lookup lookup)
    {
        for (var type = program.Type(lookup.Type); type != null; type = type.BaseType == null ? null : program.Type(InterfaceText.Element(type.BaseType).FullName))
            if (Names(type).Contains(lookup.Name)) return true;
        return false;
    }

    private static IEnumerable<string> Names(TypeDefinition type)
    {
        return type.Fields.Select(f => f.Name).Concat(type.Methods.Select(m => m.Name)).Concat(type.Properties.Select(p => p.Name)).Concat(type.NestedTypes.Select(t => t.Name));
    }

    private static HashSet<string> Declared(ProgramIndex program, HashSet<string> names)
    {
        var found = new HashSet<string>(StringComparer.Ordinal);
        if (names.Count > 0) foreach (var type in program.Types.Values) foreach (string name in Names(type)) if (names.Contains(name)) found.Add(name);
        return found;
    }
}

// Parts of the plugin that belong to no single module, and what is lost when one of them no longer works.
internal sealed class SharedPart
{
    internal string[] Types, Modules;
    // Modules that call it are affected as well.
    internal bool Callers;
    internal bool Core;

    private static SharedPart Of(string types, string modules, bool callers) { return new SharedPart { Types = types.Split(' '), Modules = modules.Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries), Callers = callers }; }

    internal static readonly SharedPart[] All =
    {
        // The settings, the ball, the switches and the clicks of every panel go through these. Parts that panels are drawn
        // with are not listed: they take along the modules that use them, and more than half of all is too much anyway.
        new SharedPart { Core = true, Modules = new string[0], Types = ("XingShuOverlayInput XingShuUICenter XingShuUITheme " +
            "AssistBallGUI UtilityRuntime RuntimeCompatibilityHost XingShuCentralInputManager LauncherModules LauncherModuleCatalog").Split(' ') },
        // Fill the game library, the room page and the watching page of the launcher. No module reads them.
        Of("GameLibraryExporter GameLibraryReplies HubReplayController NativeRoomController NativeRoomAutoEnter NativeSpectatorFollow SnapshotBuilder StarEngineDataService XingShuBridgeClient XingShuRuntimeHost XingShuSceneWatcher", "", false),
        // Loads plugins of other people. The modules are started elsewhere.
        Of("XingShuPluginEngine", "", false),
        // Diagnostics, a repair of the discard window of the game, late loaded letters, the pictures and holiday probes of the ball.
        Of("CharacterAnimProbe LoseCardHitboxGuard LateTextKeeper BallFigures BallGreetingGame CenterHeadView", "", false),
        // Answer "is this window open" or "is the interface hidden" for panels that step aside. Without an answer they stay where they are.
        Of("NativeHideUiHelper ShownNativeWindows HandCardVisibility MonsterHudToggle", "", false),
        Of("MonsterHeadBadgeHost MonsterBadgeView", "monster-status monster-route knockback-preview", true),
        // The questions of the shops, read for these.
        Of("OwnShops", "chip-price action-assist mutator-aid", false),
        Of("PlayerCardBadgeHost", "party-detector", true),
        Of("StatsReportView", "battle-stats", false),
        Of("SideColumn", "battle-stats megath-damage quick-phrases monster-status", false),
        Of("ModImgTextureLoader DynamicCardVideoManager", "static-portraits", true),
        Of("XingShuAutoPraiseView", "auto-praise", true),
        Of("XingShuHandPanelPeek", "hand-monitor", true),
        Of("PingDisplayTiming", "game-speed", true),
        Of("SpeedFollow SpeedEventCard SpeedVideos SpeedClocks SpeedNetwork SpeedStretch SpeedControls SpeedEffects", "game-speed", false),
    };

    // Methods that only look where the game shows something of its own, to keep a panel off it. What is gone is in nobody's way.
    private static readonly HashSet<string> Surroundings = new HashSet<string>(("LandingThreatRuntime::Blocked EventMonsterSpawnRuntime::Opened EventMonsterSpawnRuntime::PresentBar EventMonsterSpawnRuntime::Occupied EventMonsterSpawnRuntime::BarOccupied EventMonsterSpawnRuntime::OpenedByGame LandingThreatRuntime::Occupied " +
        "PlayerCombatStatusHud::CollectHeadCovers ScreenReader::Windows ScreenReader::KeepQuiet InsightView::ListTop RightEdge::Tiles RightEdge::Buttons MonsterOrderRuntime::LookAround MonsterOrderRuntime::Under FriendChatNotice::Look").Split(' '));

    internal static bool OnlyLooksAround(MethodDefinition method) { return Surroundings.Contains(method.DeclaringType.Name + "::" + method.Name); }

    internal static SharedPart Find(string type) { return All.FirstOrDefault(p => p.Types.Contains(type)); }

    // Types that serve several modules at once, each with its own part of the game. What is gone only takes the modules
    // that need that part. The first word found in the name of the interface counts.
    private const string Observer = "MatchProtocolObserver", Choices = "SelectionShowcaseOverlay";
    private static readonly string[][] Topics =
    {
        new[] { Observer, "PredictAction", "shop-tracker chip-tracker skill-choice-showcase megath-damage battle-stats landing-threat-count friend-watch chip-price action-assist mutator-aid bring-to-front" },
        new[] { Observer, "SelectCardC2S", "skill-choice-showcase battle-stats" },
        new[] { Observer, "SelectRewardCard", "skill-choice-showcase" },
        new[] { Observer, "SelectCard", "skill-choice-showcase" },
        new[] { Observer, "SelectEvent", "skill-choice-showcase chip-price" },
        new[] { Observer, "TriggerEvent", "chip-price hero-tools" },
        new[] { Observer, "SelectRelic", "chip-tracker megath-damage" },
        new[] { Observer, "BuyRelic", "chip-tracker megath-damage chip-price" },
        new[] { Observer, "SyncRelics", "chip-tracker megath-damage" },
        new[] { Observer, "PVEShopBuy", "shop-tracker battle-stats" },
        new[] { Observer, "ShopBuy", "shop-tracker" },
        new[] { Observer, "VendorBuyCard", "shop-tracker" },
        new[] { Observer, "BuyPlant", "shop-tracker" },
        new[] { Observer, "SelectPlantCard", "shop-tracker" },
        new[] { Observer, "RoundStart", "shop-tracker chip-tracker megath-damage friend-watch" },
        new[] { Observer, "BattleS2C", "friend-watch" },
        new[] { Observer, "BattleUseCard", "friend-watch" },
        new[] { Observer, "StopOrContinue", "friend-watch" },
        new[] { Observer, "", "shop-tracker chip-tracker skill-choice-showcase megath-damage battle-stats landing-threat-count friend-watch combat-card-points chip-price action-assist mutator-aid hero-tools bring-to-front" },
        new[] { Choices, "LandBuildShop", "shop-tracker" },
        new[] { Choices, "LandRBuildShop", "shop-tracker" },
        new[] { Choices, "LandVendor", "shop-tracker" },
        new[] { Choices, "Card_Building", "shop-tracker" },
        new[] { Choices, "BuildConfigure", "shop-tracker" },
        new[] { Choices, "BuildInfoConfigure", "shop-tracker" },
    };

    // Null when the type has no such list. partStays: only something of a message is gone, not all of it.
    internal static string[] Topic(string type, string gone, bool partStays)
    {
        var topic = Topics.FirstOrDefault(t => t[0] == type && gone.Contains(t[1]));
        if (topic == null) return null;
        // Whose message it was decides whether a watcher may see it.
        bool hides = type == Observer && partStays && gone.Contains("get_PlayerId");
        return (topic[2] + (hides ? " friend-watch" : "")).Split(' ').Distinct().ToArray();
    }
}

// The table of modules compiled into the plugin. Every string that looks like an id starts a module, and what follows
// are its types, however the table is put together.
internal sealed class ModuleTable
{
    internal const string Catalog = "LauncherModuleCatalog", Paused = ".paused";
    // There are 40. With less than half of them this is probably not the whole table.
    private const int Fewest = 20;
    private static readonly Regex Id = new Regex(@"^[a-z0-9-]{1,48}(\.paused)?$", RegexOptions.CultureInvariant);
    // The strings of each module, its id first. Empty when there is a problem.
    internal readonly List<List<Instruction>> Rows = new List<List<Instruction>>();
    // Why the table cannot be relied on, or null.
    internal readonly string Problem;

    internal ModuleTable(ModuleDefinition plugin)
    {
        var names = new HashSet<string>(plugin.Types.Select(t => t.Name), StringComparer.Ordinal);
        Func<List<Instruction>, bool> hasType = row => row.Skip(1).Any(i => names.Contains((string)i.Operand));
        var catalog = plugin.Types.FirstOrDefault(t => t.Name == Catalog);
        if (catalog == null) { Problem = "there is no " + Catalog; return; }
        foreach (var method in Everything(catalog).Where(m => m.HasBody))
        {
            var rows = new List<List<Instruction>>();
            string stray = null;
            foreach (var text in method.Body.Instructions.Where(i => i.OpCode.Code == Code.Ldstr))
            {
                if (Id.IsMatch((string)text.Operand)) rows.Add(new List<Instruction> { text });
                else if (rows.Count > 0) rows[rows.Count - 1].Add(text);
                else stray = (string)text.Operand;
            }
            // Other code of the type.
            if (!rows.Any(hasType)) continue;
            if (stray != null) Problem = stray + " comes before the first id";
            Rows.AddRange(rows);
        }
        var twice = Rows.GroupBy(r => (string)r[0].Operand).FirstOrDefault(g => g.Count() > 1);
        int known = Rows.Count(hasType);
        if (twice != null) Problem = twice.Key + " is in it twice";
        else if (Rows.Count < Fewest) Problem = "it has only " + Rows.Count + " modules";
        else if (known * 2 <= Rows.Count) Problem = "only " + known + " of " + Rows.Count + " modules have a type that exists";
        if (Problem != null) Rows.Clear();
    }

    internal static IEnumerable<MethodDefinition> Everything(TypeDefinition type) { return type.Methods.Concat(type.NestedTypes.SelectMany(Everything)); }
}

// Which launcher module a method of the plugin belongs to, from the table compiled into the plugin.
internal sealed class ModuleMap
{
    internal const string Launcher = "LauncherModules";
    internal readonly ModuleTable Table;
    internal readonly List<string> Ids = new List<string>();
    // Methods run for nobody in particular: the host, and what it starts.
    internal readonly HashSet<MethodDefinition> Shared;
    internal readonly HashSet<string> Foundation = new HashSet<string>(StringComparer.Ordinal);
    private readonly Dictionary<string, HashSet<MethodDefinition>> _reach = new Dictionary<string, HashSet<MethodDefinition>>(StringComparer.Ordinal);
    // What the shared parts use, for helpers that only one of those parts has.
    private readonly Dictionary<SharedPart, HashSet<MethodDefinition>> _partReach = new Dictionary<SharedPart, HashSet<MethodDefinition>>();
    private readonly HashSet<TypeDefinition> _owned = new HashSet<TypeDefinition>();
    private readonly PluginCode _code;

    internal ModuleMap(PluginCode code, IEnumerable<MethodDefinition> calledByGame)
    {
        _code = code;
        var types = code.Module.Types.GroupBy(t => t.Name).ToDictionary(g => g.Key, g => g.First());
        Table = new ModuleTable(code.Module);
        var rows = Table.Rows;
        foreach (var row in rows)
        {
            Ids.Add((string)row[0].Operand);
            foreach (string name in row.Skip(1).Select(i => (string)i.Operand)) if (types.ContainsKey(name)) _owned.Add(types[name]);
        }
        TypeDefinition launcher;
        // The parts that are always on are listed in the type that reads the switches.
        if (types.TryGetValue(Launcher, out launcher))
            foreach (string name in launcher.Methods.Where(m => m.Name == ".cctor").SelectMany(m => m.Body.Instructions).Select(i => i.Operand as string))
                if (name != null && types.ContainsKey(name)) Foundation.Add(name);
        foreach (var row in rows)
            _reach[(string)row[0].Operand] = Walk(row.Skip(1).Select(i => (string)i.Operand).Where(types.ContainsKey).SelectMany(n => Everything(types[n])), true);
        foreach (var part in SharedPart.All.Where(p => p.Modules.Length > 0)) _partReach[part] = Walk(part.Types.Where(types.ContainsKey).SelectMany(n => Everything(types[n])), true);
        Shared = Walk(Foundation.SelectMany(n => Everything(types[n])).Concat(calledByGame.Where(m => !_owned.Contains(InterfaceText.Outermost(m.DeclaringType)))), false);
    }

    private static IEnumerable<MethodDefinition> Everything(TypeDefinition type) { return ModuleTable.Everything(type); }

    private HashSet<MethodDefinition> Walk(IEnumerable<MethodDefinition> from, bool module)
    {
        var seen = new HashSet<MethodDefinition>(from);
        var queue = new Queue<MethodDefinition>(seen);
        while (queue.Count > 0) foreach (var edge in _code.Out[queue.Dequeue()])
        {
            var type = InterfaceText.Outermost(edge.To.DeclaringType);
            if (module)
            {
                var part = SharedPart.Find(type.Name);
                if (part != null ? !part.Callers && !part.Core : Foundation.Contains(type.Name)) continue;
                if (Foundation.Contains(type.Name) && (part.Core || edge.Kind == EdgeKind.Engine)) continue;
            }
            // Other modules install their own components; the host does not run them.
            else if (_owned.Contains(type)) continue;
            if (seen.Add(edge.To)) queue.Enqueue(edge.To);
        }
        return seen;
    }

    internal IEnumerable<string> Reaching(MethodDefinition method) { return Ids.Where(id => _reach[id].Contains(method)); }

    // The modules that lose something when a method cannot do its work any more. Null stands for the whole plugin.
    internal IList<string> Affected(MethodDefinition method, string gone, bool partStays)
    {
        string type = InterfaceText.Outermost(method.DeclaringType).Name;
        var topic = SharedPart.Topic(type, gone, partStays);
        if (topic != null) return topic.Where(Ids.Contains).ToList();
        var part = SharedPart.Find(type);
        if (part == null && Foundation.Contains(type) || part != null && part.Core) return null;
        var modules = part == null ? new List<string>() : part.Modules.Where(Ids.Contains).ToList();
        if (part == null || part.Callers) modules.AddRange(Reaching(method));
        if (part == null && modules.Count == 0) modules.AddRange(_partReach.Where(p => p.Value.Contains(method)).SelectMany(p => p.Key.Modules).Where(Ids.Contains));
        return modules.Distinct().ToList();
    }

    // The modules the type of a member is listed for. For one that is not in the table, the modules that use it.
    internal IEnumerable<string> Using(string member)
    {
        string outer = member.Split('/', ':')[0], name = InterfaceText.Short(outer);
        var listed = Ids.Where((id, i) => Table.Rows[i].Skip(1).Any(t => (string)t.Operand == name)).ToArray();
        var type = listed.Length > 0 ? null : _code.Module.GetType(outer);
        if (type == null) return listed;
        var modules = Everything(type).SelectMany(m => Affected(m, member, false) ?? new string[0]);
        // Reading what it keeps is using it as well.
        foreach (var field in Types(type).SelectMany(t => t.Fields))
        {
            HashSet<MethodDefinition> readers;
            if (_code.FieldReaders.TryGetValue(field.FullName, out readers)) modules = modules.Concat(readers.SelectMany(Reaching));
        }
        return modules.Distinct();
    }

    private static IEnumerable<TypeDefinition> Types(TypeDefinition type) { return new[] { type }.Concat(type.NestedTypes.SelectMany(Types)); }

    internal bool IsHarmless(MethodDefinition method)
    {
        var part = SharedPart.Find(InterfaceText.Outermost(method.DeclaringType).Name);
        return part != null && !part.Core && !part.Callers && part.Modules.Length == 0;
    }
}

// What the plugin needs and the other programs do not have.
internal sealed class Gaps
{
    internal readonly Dictionary<string, TypeReference> Types = new Dictionary<string, TypeReference>(StringComparer.Ordinal);
    internal readonly Dictionary<string, MemberReference> Members = new Dictionary<string, MemberReference>(StringComparer.Ordinal);

    internal int Count { get { return Types.Count + Members.Count; } }

    internal static Gaps Find(ModuleDefinition module, ProgramIndex program)
    {
        var gaps = new Gaps();
        foreach (var type in module.GetTypeReferences())
            if (InterfaceText.Program(type) == program.Name && !program.Fits(type)) gaps.Types[type.FullName] = type;
        foreach (var member in module.GetMemberReferences())
            // Get, Set and Address of arrays belong to no program.
            if (!(member.DeclaringType is ArrayType) && InterfaceText.Program(member.DeclaringType) == program.Name && program.Member(member) == null)
                gaps.Members[InterfaceText.Of(member)] = member;
        return gaps;
    }
}

// Writes references to types of another program into a module, reusing the ones it already has.
internal sealed class Importer
{
    private readonly ModuleDefinition _module;
    private readonly Dictionary<string, TypeReference> _known = new Dictionary<string, TypeReference>(StringComparer.Ordinal);

    internal Importer(ModuleDefinition module)
    {
        _module = module;
        foreach (var type in module.GetTypeReferences()) _known[type.FullName] = type;
        foreach (var type in module.GetTypes()) _known[type.FullName] = type;
    }

    internal void Add(TypeDefinition type) { _known[type.FullName] = type; }

    // False when a type of the module's own program is mentioned that it does not have.
    internal bool Knows(TypeReference type)
    {
        return InterfaceText.Parts(type).All(p => p is GenericParameter || _known.ContainsKey(p.FullName) || InterfaceText.Program(p) != _module.Assembly.Name.Name);
    }

    internal TypeReference Import(TypeReference type) { return Import(type, null, null); }

    // Parameters of generic types and methods are replaced where a replacement is given.
    internal TypeReference Import(TypeReference type, IList<TypeReference> ofType, IList<TypeReference> ofMethod)
    {
        var parameter = type as GenericParameter;
        if (parameter != null)
        {
            var given = parameter.Type == GenericParameterType.Method ? ofMethod : ofType;
            return given != null && parameter.Position < given.Count ? given[parameter.Position] : parameter;
        }
        var generic = type as GenericInstanceType;
        if (generic != null)
        {
            var closed = new GenericInstanceType(Import(generic.ElementType, ofType, ofMethod));
            foreach (var argument in generic.GenericArguments) closed.GenericArguments.Add(Import(argument, ofType, ofMethod));
            return closed;
        }
        var array = type as ArrayType;
        if (array != null) return new ArrayType(Import(array.ElementType, ofType, ofMethod), array.Rank);
        if (type is ByReferenceType) return new ByReferenceType(Import(((ByReferenceType)type).ElementType, ofType, ofMethod));
        if (type is PointerType) return new PointerType(Import(((PointerType)type).ElementType, ofType, ofMethod));
        if (type is TypeSpecification) return Import(((TypeSpecification)type).ElementType, ofType, ofMethod);
        TypeReference known;
        if (_known.TryGetValue(type.FullName, out known)) return known;
        return _known[type.FullName] = _module.ImportReference(type);
    }

    internal static bool IsOpen(TypeReference type)
    {
        if (type is GenericParameter) return true;
        var generic = type as GenericInstanceType;
        return generic != null && generic.GenericArguments.Any(IsOpen) || type is TypeSpecification && IsOpen(((TypeSpecification)type).ElementType);
    }
}

// Finds interfaces that are still there in another shape and points the plugin at them: a member that moved to a base
// type, and a field or result with a type that every use in the plugin still accepts.
internal sealed class Follower
{
    private readonly ProgramIndex _now;
    private readonly PluginCode _code;
    private readonly Importer _importer;
    internal readonly List<string> Followed = new List<string>();

    internal Follower(PluginCode code, ProgramIndex now)
    {
        _code = code;
        _now = now;
        _importer = new Importer(code.Module);
    }

    internal void Follow(Gaps gaps)
    {
        var next = new Dictionary<string, MemberReference>(StringComparer.Ordinal);
        var changed = new Dictionary<string, TypeReference>(StringComparer.Ordinal);
        foreach (var gap in gaps.Members)
        {
            var owner = _now.Type(InterfaceText.Owner(gap.Value));
            if (owner == null || gap.Value.DeclaringType is GenericInstanceType || owner.HasGenericParameters) continue;
            var moved = Moved(owner, gap.Value);
            if (moved != null) { next[gap.Key] = moved; continue; }
            var similar = Similar(owner, gap.Value);
            if (similar == null) continue;
            var type = similar is FieldDefinition ? ((FieldDefinition)similar).FieldType : ((MethodDefinition)similar).ReturnType;
            changed[gap.Key] = type;
            next[gap.Key] = Changed(gap.Value, type);
        }
        if (changed.Count > 0)
            foreach (string name in new NullFlow(_code, new string[0], new string[0], new MethodDefinition[0], new MethodDefinition[0], new Lookup[0], changed, Accepts).Misused) next.Remove(name);
        foreach (var pair in next) Point(pair.Key, pair.Value, gaps);
    }

    private void Point(string name, MemberReference next, Gaps gaps)
    {
        foreach (var method in _code.UsersOf(name))
            foreach (var instruction in method.Body.Instructions)
            {
                var member = instruction.Operand as MemberReference;
                if (member == null || member is TypeReference || !_code.IsGame(member.DeclaringType) || InterfaceText.Of(member) != name) continue;
                var generic = member as GenericInstanceMethod;
                if (generic == null) { instruction.Operand = next; continue; }
                var closed = new GenericInstanceMethod((MethodReference)next);
                foreach (var argument in generic.GenericArguments) closed.GenericArguments.Add(argument);
                instruction.Operand = closed;
            }
        string now = InterfaceText.Of(next);
        _code.Rename(name, now);
        gaps.Members.Remove(name);
        Followed.Add(name + " -> " + now);
    }

    private MemberReference Moved(TypeDefinition owner, MemberReference member)
    {
        if (member.Name == ".ctor") return null;
        string tail = InterfaceText.Tail(member);
        IList<string> names = new string[0];
        IList<TypeReference> arguments = new TypeReference[0];
        for (var parent = owner.BaseType; parent != null; )
        {
            var definition = _now.Type(InterfaceText.Element(parent).FullName);
            if (definition == null || InterfaceText.Program(parent) != _now.Name) return null;
            var generic = parent as GenericInstanceType;
            arguments = generic == null ? new TypeReference[0] : generic.GenericArguments.Select(a => _importer.Import(a, arguments, null)).ToArray();
            names = arguments.Select(InterfaceText.Of).ToArray();
            var found = definition.Fields.Where(f => InterfaceText.Tail(f, names) == tail).Cast<IMemberDefinition>().FirstOrDefault() ??
                definition.Methods.FirstOrDefault(m => InterfaceText.Tail(m, names) == tail);
            if (found != null) return Reference(found, _importer.Import(parent, null, null), arguments);
            parent = definition.BaseType;
        }
        return null;
    }

    private MemberReference Reference(IMemberDefinition found, TypeReference owner, IList<TypeReference> arguments)
    {
        if (owner is GenericInstanceType)
        {
            owner = new GenericInstanceType(((GenericInstanceType)owner).ElementType);
            foreach (var argument in arguments) ((GenericInstanceType)owner).GenericArguments.Add(argument);
        }
        var field = found as FieldDefinition;
        if (field != null) return new FieldReference(field.Name, _importer.Import(field.FieldType), owner);
        return Copy((MethodDefinition)found, owner, _importer.Import(((MethodDefinition)found).ReturnType));
    }

    private MethodReference Copy(MethodReference method, TypeReference owner, TypeReference returns)
    {
        var copy = new MethodReference(method.Name, returns, owner) { HasThis = method.HasThis, ExplicitThis = method.ExplicitThis, CallingConvention = method.CallingConvention };
        foreach (var parameter in method.GenericParameters) copy.GenericParameters.Add(new GenericParameter(parameter.Name, copy));
        foreach (var parameter in method.Parameters) copy.Parameters.Add(new ParameterDefinition(_importer.Import(parameter.ParameterType)));
        return copy;
    }

    private MemberReference Changed(MemberReference member, TypeReference type)
    {
        if (member is FieldReference) return new FieldReference(member.Name, _importer.Import(type), member.DeclaringType);
        return Copy(((MethodReference)member).GetElementMethod(), member.DeclaringType, _importer.Import(type));
    }

    // The same name and parameters with another class as its type.
    private static IMemberDefinition Similar(TypeDefinition owner, MemberReference member)
    {
        var field = member as FieldReference;
        if (field != null) return owner.Fields.FirstOrDefault(f => f.Name == member.Name && IsClass(f.FieldType) && IsClass(field.FieldType));
        var method = ((MethodReference)member).GetElementMethod();
        string start = InterfaceText.Tail(method, null);
        start = start.Substring(0, start.LastIndexOf(") : ", StringComparison.Ordinal) + 4);
        return owner.Methods.FirstOrDefault(m => m.HasThis == method.HasThis && !m.HasGenericParameters && IsClass(m.ReturnType) && IsClass(method.ReturnType) &&
            m.Name == member.Name && InterfaceText.Tail(m, null).StartsWith(start, StringComparison.Ordinal));
    }

    private static bool IsClass(TypeReference type)
    {
        return !type.IsValueType && !(type is GenericParameter) && !(type is ByReferenceType) && !(type is PointerType) && !type.IsPrimitive && type.FullName != "System.Void";
    }

    private bool Accepts(TypeReference from, TypeReference target)
    {
        string wanted = InterfaceText.Of(target);
        if (wanted == "System.Object") return true;
        IList<string> names = null;
        for (var type = from; type != null; )
        {
            if (InterfaceText.Of(type, names) == wanted) return true;
            var generic = type as GenericInstanceType;
            var next = generic == null ? null : generic.GenericArguments.Select(a => InterfaceText.Of(a, names)).ToArray();
            TypeDefinition definition;
            // Climbing is what is asked here, so Resolve() is right.
            try { definition = type is ArrayType ? null : type.Resolve(); }
            catch (AssemblyResolutionException) { return false; }
            if (definition == null) return false;
            names = next;
            if (definition.Interfaces.Any(i => InterfaceText.Of(i.InterfaceType, names) == wanted)) return true;
            type = definition.BaseType;
        }
        return false;
    }
}

// The names in global-metadata.dat, for engine programs that come without a file of their own.
internal sealed class EngineNames
{
    private const uint Magic = 0xFAB11BAF;
    private const int TypeSize = 88;
    private readonly byte[] _data;
    private readonly int _strings, _methods, _methodSize, _fields, _types, _typeCount, _nested, _nestedCount;
    private readonly Dictionary<string, List<int>> _byName = new Dictionary<string, List<int>>(StringComparer.Ordinal);

    // Throws when the file is not one of the known kinds.
    internal EngineNames(byte[] data)
    {
        _data = data;
        int version = Int(4);
        if (BitConverter.ToUInt32(data, 0) != Magic) throw new InvalidDataException("not a metadata file");
        // Version 31 added one field to methods. Everything else read here is the same since 29.
        if (version != 29 && version != 31) throw new InvalidDataException("version " + version);
        _methodSize = version == 31 ? 36 : 32;
        _strings = Section(2);
        _methods = Section(5);
        _fields = Section(11);
        _nested = Section(15);
        _nestedCount = Int(Head(15) + 4) / 4;
        _types = Section(19);
        int size = Int(Head(19) + 4);
        if (size <= 0 || size % TypeSize != 0 || Int(Head(5) + 4) % _methodSize != 0) throw new InvalidDataException("sizes");
        _typeCount = size / TypeSize;
        var parents = new int[_typeCount];
        for (int type = 0; type < _typeCount; type++)
            for (int i = 0, first = Int(Type(type) + 48), count = Short(Type(type) + 72); i < count; i++) parents[Int(_nested + (first + i) * 4)] = type + 1;
        for (int type = 0; type < _typeCount; type++)
        {
            string name = Name(type, parents, 0);
            List<int> same;
            if (!_byName.TryGetValue(name, out same)) _byName[name] = same = new List<int>();
            same.Add(type);
        }
        if (!HasType("System.String") || !HasType("UnityEngine.Object") || !Members("UnityEngine.Object").Contains("Destroy")) throw new InvalidDataException("content");
    }

    private static int Head(int section) { return 8 + section * 8; }
    private int Section(int section) { return Int(Head(section)); }
    private int Int(int at) { return BitConverter.ToInt32(_data, at); }
    private int Short(int at) { return BitConverter.ToUInt16(_data, at); }
    private int Type(int index) { return _types + index * TypeSize; }

    private string Text(int index)
    {
        int start = _strings + index, end = start;
        while (_data[end] != 0) end++;
        return Encoding.UTF8.GetString(_data, start, end - start);
    }

    private string Name(int type, int[] parents, int depth)
    {
        string name = Text(Int(Type(type))), space = Text(Int(Type(type) + 4));
        if (parents[type] != 0 && depth < 16) return Name(parents[type] - 1, parents, depth + 1) + "/" + name;
        return space.Length == 0 ? name : space + "." + name;
    }

    internal bool HasType(string name) { return _byName.ContainsKey(name); }

    // Methods also with the number of their parameters, as Name(2).
    internal HashSet<string> Members(string type)
    {
        var found = new HashSet<string>(StringComparer.Ordinal);
        foreach (int index in _byName[type].Select(Type))
        {
            for (int i = 0, first = Int(index + 36), count = Short(index + 64); i < count; i++)
            {
                int method = _methods + (first + i) * _methodSize;
                string name = Text(Int(method));
                found.Add(name);
                found.Add(name + "(" + Short(method + _methodSize - 2) + ")");
            }
            for (int i = 0, first = Int(index + 32), count = Short(index + 68); i < count; i++) found.Add(Text(Int(_fields + (first + i) * 12)));
        }
        return found;
    }
}

// Checks what a program uses of the engine and the system. These programs belong to the game itself and cannot be added to.
internal sealed class EngineCheck
{
    private readonly string _references, _metadata;
    // The plugin and the game program.
    private readonly HashSet<string> _own;
    private readonly List<string> _warnings;
    private readonly Dictionary<string, ProgramIndex> _programs = new Dictionary<string, ProgramIndex>(StringComparer.Ordinal);
    private EngineNames _names;
    private bool _unknown;

    internal EngineCheck(string references, string metadata, List<string> warnings, params string[] own)
    {
        _references = references;
        _metadata = metadata;
        _warnings = warnings;
        _own = new HashSet<string>(own, StringComparer.Ordinal);
        _unknown = string.IsNullOrEmpty(metadata);
    }

    internal void Find(IEnumerable<TypeReference> types, IEnumerable<MemberReference> members, Gaps gaps)
    {
        var unread = new Gaps();
        foreach (var type in types)
        {
            string name = InterfaceText.Program(type);
            if (name == null || _own.Contains(name)) continue;
            var program = Load(name);
            if (program == null || !Has(program, type.FullName)) (program == null ? unread : gaps).Types[type.FullName] = type;
        }
        foreach (var member in members)
        {
            // Get, Set and Address of arrays belong to no program.
            string name = member.DeclaringType is ArrayType ? null : InterfaceText.Program(member.DeclaringType);
            if (name == null || _own.Contains(name)) continue;
            var program = Load(name);
            if (program == null) { unread.Members[InterfaceText.Of(member)] = member; continue; }
            var home = Home(program, InterfaceText.Owner(member));
            if (home != null && home.Member(member) == null) gaps.Members[InterfaceText.Of(member)] = member;
        }
        if (_unknown || unread.Count == 0) return;
        try { FindNames(unread, _names ?? (_names = new EngineNames(File.ReadAllBytes(_metadata))), gaps); }
        // An unknown layout ends in any of these, and only means that this check is left out.
        catch (Exception ex)
        {
            _unknown = true;
            _warnings.Add("engine names not checked: " + ex.GetType().Name + " " + ex.Message);
        }
    }

    private static void FindNames(Gaps unread, EngineNames names, Gaps gaps)
    {
        var found = new Gaps();
        foreach (var type in unread.Types) if (!names.HasType(type.Key)) found.Types[type.Key] = type.Value;
        var members = new Dictionary<string, HashSet<string>>(StringComparer.Ordinal);
        foreach (var member in unread.Members)
        {
            string owner = InterfaceText.Owner(member.Value);
            // What only the phone version of the plugin uses is stripped from the game for computers.
            if (owner.StartsWith("UnityEngine.AndroidJ", StringComparison.Ordinal)) continue;
            HashSet<string> known;
            if (!names.HasType(owner)) { found.Members[member.Key] = member.Value; continue; }
            if (!members.TryGetValue(owner, out known)) members[owner] = known = names.Members(owner);
            var method = member.Value as MethodReference;
            if (!known.Contains(method == null ? member.Value.Name : method.Name + "(" + method.Parameters.Count + ")")) found.Members[member.Key] = member.Value;
        }
        foreach (var type in found.Types) gaps.Types[type.Key] = type.Value;
        foreach (var member in found.Members) gaps.Members[member.Key] = member.Value;
    }

    private ProgramIndex Load(string name)
    {
        ProgramIndex program;
        if (_programs.TryGetValue(name, out program)) return program;
        string path = string.IsNullOrEmpty(_references) ? null : Path.Combine(_references, name + ".dll");
        return _programs[name] = path != null && File.Exists(path) ? new ProgramIndex(ModuleDefinition.ReadModule(new MemoryStream(File.ReadAllBytes(path)))) : null;
    }

    private bool Has(ProgramIndex program, string type) { return Home(program, type) != null || Forwarded(program, type) != null; }

    private static string Forwarded(ProgramIndex program, string type)
    {
        var forward = program.Module.ExportedTypes.FirstOrDefault(t => t.FullName == type);
        while (forward != null && forward.DeclaringType != null) forward = forward.DeclaringType;
        return forward == null || forward.Scope == null ? null : forward.Scope.Name;
    }

    // The program a type really is in. Null when it is not there, or was sent on to a program without a file.
    private ProgramIndex Home(ProgramIndex program, string type)
    {
        for (int i = 0; program != null && i < 4; i++)
        {
            if (program.Type(type) != null) return program;
            string next = Forwarded(program, type);
            program = next == null ? null : Load(next);
        }
        return null;
    }
}

// Decides what the plugin can still do without the interfaces that are gone. Reads only.
internal sealed class Verdict
{
    internal readonly List<string> Core = new List<string>(), Warnings = new List<string>();
    // Module -> what it misses.
    internal readonly Dictionary<string, List<string>> Paused = new Dictionary<string, List<string>>(StringComparer.Ordinal);
    // Methods that do nothing from now on, and methods that end quietly where they would fail.
    internal readonly HashSet<MethodDefinition> Emptied = new HashSet<MethodDefinition>(), Shielded = new HashSet<MethodDefinition>();
    // Places in a callback of the game that would fail before the game gets its own message.
    internal readonly Dictionary<Instruction, MethodDefinition> Eased = new Dictionary<Instruction, MethodDefinition>();
    internal readonly HashSet<MethodDefinition> Unsafe = new HashSet<MethodDefinition>();
    // What is gone and used by something that belongs to no known module.
    internal readonly List<string> Homeless = new List<string>();

    private readonly PluginCode _code;
    private readonly ModuleMap _map;
    private readonly ProgramIndex _before, _now;
    private readonly HashSet<string> _members, _types;
    private readonly HashSet<MethodDefinition> _calledByGame;
    // Windows of the game that are gone, with the parts only they had.
    private readonly HashSet<string> _windows = new HashSet<string>(StringComparer.Ordinal);
    private NullFlow _flow, _closed;

    // others: methods that are wrong for another reason than a missing interface, with that reason.
    internal Verdict(PluginCode code, ModuleMap map, ProgramIndex before, ProgramIndex now, IEnumerable<string> members, IEnumerable<string> types,
        IList<Lookup> lookups, IEnumerable<KeyValuePair<string, MethodDefinition>> others, HashSet<MethodDefinition> calledByGame)
    {
        _code = code;
        _map = map;
        _before = before;
        _now = now;
        _members = new HashSet<string>(members, StringComparer.Ordinal);
        _types = new HashSet<string>(types, StringComparer.Ordinal);
        _calledByGame = calledByGame;
        FindWindows();

        var direct = new HashSet<MethodDefinition>(_members.Concat(_types).SelectMany(code.UsersOf));
        // Leaving something out can make its callers miss a value, so this goes on until nothing changes.
        for (int round = 0; round < 6; round++)
        {
            _flow = new NullFlow(code, _members, _types, Emptied, Shielded, lookups, null, null);
            int size = Emptied.Count + Shielded.Count;
            foreach (var method in direct) if (!Emptied.Contains(method) && Acts(method)) Empty(method, 0);
            foreach (var outcome in _flow.Outcomes) if (outcome.Value.DependsOnLost && Sends(outcome.Value)) Empty(outcome.Key, 0);
            Shield();
            if (size == Emptied.Count + Shielded.Count) break;
        }

        // What the plugin would still do if only the windows were gone.
        if (_windows.Count > 0) _closed = new NullFlow(code, _members.Where(IsAbsentWindow), _windows, Emptied, Shielded, lookups.Where(l => _windows.Contains(l.Type ?? "")), null, null);

        var harmed = new HashSet<MethodDefinition>();
        foreach (string name in _types.Concat(_members)) Blame(name, code.UsersOf(name), harmed);
        foreach (var lookup in lookups)
        {
            // The plugin was written for several versions of the game and often looks for a name only to see whether it is there.
            var alone = new NullFlow(code, new string[0], new string[0], new MethodDefinition[0], new MethodDefinition[0], new[] { lookup }, null, null);
            if (alone.Outcomes.Values.All(o => o.Failures.Count == 0)) Warnings.Add(lookup + " is gone, which the plugin allows for" + In(lookup.Users));
            else Blame(lookup.ToString(), lookup.Users, harmed);
        }
        foreach (var other in others)
        {
            Blame(other.Key, new[] { other.Value }, harmed);
            direct.Add(other.Value);
        }
        foreach (var outcome in _flow.Outcomes)
        {
            if (code.Callbacks.Contains(outcome.Key) || (PluginCode.IsAsyncStep(outcome.Key) && code.In[outcome.Key].Any(e => code.Callbacks.Contains(e.From))))
                foreach (var failure in outcome.Value.Failures) if (!failure.Value && !IsOfGoneType(failure.Key)) Eased[failure.Key] = outcome.Key;
        }
        foreach (var method in Failing())
        {
            string type = InterfaceText.Outermost(method.DeclaringType).Name;
            if (map.Foundation.Contains(type) && !Shielded.Contains(method) && code.In[method].Any(e => e.Kind == EdgeKind.Engine)) Core.Add(type + "." + method.Name + " cannot run");
        }
        Unsafe.UnionWith(Reach(harmed, false));
        // The game would get the exception, no matter whose method it is.
        Unsafe.UnionWith(Reach(harmed, true).Where(calledByGame.Contains));
    }

    // Uses something that is gone to change the game, or sends a message with it.
    private bool Acts(MethodDefinition method)
    {
        MethodOutcome outcome;
        if (!_flow.Outcomes.TryGetValue(method, out outcome)) return false;
        // The parts that are always on work for every module. A change through an empty stand-in changes nothing.
        bool always = _map.Foundation.Contains(InterfaceText.Outermost(method.DeclaringType).Name);
        return Sends(outcome) || (!always && outcome.Reached.Any(i => i.Operand is MemberReference && !(i.Operand is TypeReference) && Changes(i)));
    }

    private bool Changes(Instruction at)
    {
        var member = (MemberReference)at.Operand;
        var method = member as MethodReference;
        bool changes = method == null ? at.OpCode.Code == Code.Stfld || at.OpCode.Code == Code.Stsfld : !Interfaces.OnlyReads(method);
        return changes && _members.Contains(InterfaceText.Of(member));
    }

    private bool Sends(MethodOutcome outcome)
    {
        return outcome.Reached.Any(i => i.Operand is MethodReference && _code.IsGame(((MethodReference)i.Operand).DeclaringType) && Interfaces.IsRequest((MethodReference)i.Operand));
    }

    private void Empty(MethodDefinition method, int depth)
    {
        if (PluginCode.IsAsyncStep(method))
        {
            // Whoever waits for it would wait for ever, so it is not started in the first place.
            if (depth < 3) foreach (var starter in _code.In[method].Where(e => e.Kind == EdgeKind.State).Select(e => e.From).ToArray()) Empty(starter, depth + 1);
            return;
        }
        if (CanBeEmpty(method)) Emptied.Add(method);
    }

    private bool CanBeEmpty(MethodDefinition method)
    {
        if (!method.HasBody || method.IsConstructor || _code.Callbacks.Contains(method) || PluginCode.Objects(method)) return false;
        string returns = InterfaceText.Element(method.ReturnType).FullName;
        if (returns.StartsWith("System.Threading.Tasks.Task", StringComparison.Ordinal) || returns.StartsWith("System.Collections.IEnumera", StringComparison.Ordinal)) return false;
        if (_map.Foundation.Contains(InterfaceText.Outermost(method.DeclaringType).Name) && _code.In[method].Any(e => e.Kind == EdgeKind.Engine)) return false;
        if (returns == "System.Void") return true;
        // The game or the engine asks for the answer and would act on a wrong one.
        bool iterator = PluginCode.IsStateMachine(method.DeclaringType, false);
        return iterator || !_code.Answers.Contains(method) && !_calledByGame.Contains(method) && !_code.In[method].Any(e => e.Kind == EdgeKind.Engine);
    }

    // Keeps a failure away from code that has nothing to do with it: the parts that are always on, and callbacks of the game.
    private void Shield()
    {
        var failing = Failing();
        // Failures that would get to the engine or the game. The others are caught on the way, by code that knows what to do.
        var exposed = new HashSet<MethodDefinition>(failing.Where(m => _code.Callbacks.Contains(m) || (_map.Shared.Contains(m) && _code.In[m].Any(e => IsEntry(e.Kind)))));
        var queue = new Queue<MethodDefinition>(exposed);
        while (queue.Count > 0)
            foreach (var edge in _code.Out[queue.Dequeue()])
                if (Climbs(edge) && failing.Contains(edge.To) && !Shielded.Contains(edge.To) && exposed.Add(edge.To)) queue.Enqueue(edge.To);
        foreach (var method in exposed)
        {
            if (!method.HasBody || method.IsConstructor || method.Name == "MoveNext" || Emptied.Contains(method) || PluginCode.Objects(method)) continue;
            string type = InterfaceText.Outermost(method.DeclaringType).Name;
            bool fixedPart = _map.Foundation.Contains(type);
            if (_code.In[method].Any(e => IsEntry(e.Kind) ? !fixedPart && _map.Shared.Contains(method)
                : Climbs(e) && exposed.Contains(e.From) && (_code.Callbacks.Contains(e.From) || !fixedPart && _map.Foundation.Contains(InterfaceText.Outermost(e.From.DeclaringType).Name))))
                Shielded.Add(method);
        }
    }

    private static bool IsEntry(EdgeKind kind) { return kind == EdgeKind.Engine || kind == EdgeKind.Delegate; }

    private bool Climbs(Edge edge) { return !edge.Guarded && (edge.Kind == EdgeKind.Call || edge.Kind == EdgeKind.Static) && !Emptied.Contains(edge.From); }

    // Methods an exception gets out of.
    private HashSet<MethodDefinition> Failing()
    {
        var failing = new HashSet<MethodDefinition>(_flow.Outcomes.Where(o => o.Value.Fails).Select(o => o.Key));
        var queue = new Queue<MethodDefinition>(failing);
        while (queue.Count > 0)
        {
            var method = queue.Dequeue();
            if (Shielded.Contains(method)) continue;
            foreach (var edge in _code.In[method]) if (Climbs(edge) && failing.Add(edge.From)) queue.Enqueue(edge.From);
        }
        return failing;
    }

    private void Blame(string gone, IEnumerable<MethodDefinition> users, HashSet<MethodDefinition> harmed)
    {
        users = users.Where(m => m.HasBody).ToArray();
        string excuse = !users.All(OnlyAsks) ? null : IsAbsentWindow(gone) || users.All(m => IsBehindWindow(m, gone)) ? "taken as a window that never opens"
            : _types.Contains(gone) && users.All(m => OnlyCompares(m, gone)) ? "so nothing is one" : users.All(SharedPart.OnlyLooksAround) ? "so nothing has to keep clear of it" : null;
        if (excuse != null)
        {
            Warnings.Add(gone + " is gone, " + excuse + In(users));
            return;
        }
        bool noticed = false;
        foreach (var method in users)
        {
            var modules = _map.Affected(method, gone, !_types.Contains(gone.Split(new[] { "::" }, StringSplitOptions.None)[0]));
            if (modules == null)
            {
                Core.Add(InterfaceText.Outermost(method.DeclaringType).Name + " needs " + gone);
                harmed.Add(method);
                continue;
            }
            harmed.Add(method);
            if (modules.Count == 0 && !_map.IsHarmless(method) && !Homeless.Contains(gone)) Homeless.Add(gone);
            if (modules.Count == 0 && !noticed) { Warnings.Add(InterfaceText.Outermost(method.DeclaringType).Name + " works without " + gone); noticed = true; }
            foreach (string id in modules)
            {
                List<string> reasons;
                if (!Paused.TryGetValue(id, out reasons)) Paused[id] = reasons = new List<string>();
                if (!reasons.Contains(gone)) reasons.Add(gone);
            }
        }
    }

    private string In(IEnumerable<MethodDefinition> methods)
    {
        var modules = methods.SelectMany(m => _map.Reaching(m)).Distinct().ToArray();
        return modules.Length == 0 ? "" : " (" + string.Join(", ", modules) + ")";
    }

    private void FindWindows()
    {
        var queue = new Queue<string>(_types.Where(IsWindow));
        while (queue.Count > 0)
        {
            string name = queue.Dequeue();
            var type = _before.Type(name);
            if (type == null || !_windows.Add(name)) continue;
            foreach (var part in InterfaceText.Parts(type.BaseType).Concat(type.Fields.SelectMany(f => InterfaceText.Parts(f.FieldType))))
                if (_types.Contains(part.FullName) && !_windows.Contains(part.FullName)) queue.Enqueue(part.FullName);
        }
    }

    private bool IsWindow(string name)
    {
        for (var type = _before.Type(name); type != null && type.BaseType != null; type = _before.Type(InterfaceText.Element(type.BaseType).FullName))
            if (InterfaceText.Element(type.BaseType).FullName == "FairyGUI.Window") return true;
        return false;
    }

    // Belongs to a window that is gone, or is the way to get at it. Asking whether such a window is open has a right answer.
    private bool IsAbsentWindow(string gone)
    {
        int member = gone.IndexOf("::", StringComparison.Ordinal), type = gone.LastIndexOf(" : ", StringComparison.Ordinal);
        return _windows.Contains(member < 0 ? gone : gone.Substring(0, member)) || (type > 0 && _windows.Contains(gone.Substring(type + 3)));
    }

    // Only reached with such a window open.
    private bool IsBehindWindow(MethodDefinition method, string gone)
    {
        MethodOutcome outcome;
        return _closed != null && _closed.Outcomes.TryGetValue(method, out outcome) && !outcome.Reached.Any(i => Mentions(i, gone));
    }

    private static bool OnlyCompares(MethodDefinition method, string gone)
    {
        return method.Body.Instructions.All(i => i.OpCode.Code == Code.Isinst || !Mentions(i, gone)) && !method.Body.Variables.Any(v => InterfaceText.Parts(v.VariableType).Any(p => p.FullName == gone));
    }

    // The game has no such message or callback any more, so it never comes here.
    private bool IsOfGoneType(Instruction at)
    {
        var method = at.Operand as MethodReference;
        return method != null && InterfaceText.Parts(method).Any(p => _types.Contains(p.FullName));
    }

    private static bool Mentions(Instruction at, string gone)
    {
        var member = at.Operand as MemberReference;
        if (member == null) return false;
        var type = member as TypeReference;
        return (type != null ? InterfaceText.Parts(type) : InterfaceText.Parts(member)).Any(p => p.FullName == gone) || (type == null && InterfaceText.Of(member) == gone);
    }

    private bool OnlyAsks(MethodDefinition method)
    {
        MethodOutcome outcome;
        return !Emptied.Contains(method) && _flow.Outcomes.TryGetValue(method, out outcome) && !outcome.Fails && !Shielded.Contains(method);
    }

    // The methods and everything that leads to them.
    private HashSet<MethodDefinition> Reach(IEnumerable<MethodDefinition> harmed, bool harmless)
    {
        var reached = new HashSet<MethodDefinition>(harmed.Where(m => harmless || !_map.IsHarmless(m)));
        var queue = new Queue<MethodDefinition>(reached);
        while (queue.Count > 0)
            foreach (var edge in _code.In[queue.Dequeue()])
                if (edge.Kind != EdgeKind.Engine && (harmless || !_map.IsHarmless(edge.From)) && reached.Add(edge.From)) queue.Enqueue(edge.From);
        return reached;
    }
}

// Changes to method bodies.
internal sealed class BodyEditor
{
    private readonly ModuleDefinition _module;
    private readonly Importer _importer;
    private readonly Dictionary<string, MethodDefinition> _stubs = new Dictionary<string, MethodDefinition>(StringComparer.Ordinal);
    private TypeDefinition _home;

    internal BodyEditor(ModuleDefinition module)
    {
        _module = module;
        _importer = new Importer(module);
    }

    // The method returns at once with nothing. A default UniTask counts as finished.
    internal static void Empty(MethodDefinition method)
    {
        method.Body = new MethodBody(method) { InitLocals = true };
        var il = method.Body.GetILProcessor();
        foreach (var parameter in method.Parameters.Where(p => p.IsOut && p.ParameterType is ByReferenceType))
        {
            il.Emit(OpCodes.Ldarg, parameter);
            il.Emit(OpCodes.Initobj, ((ByReferenceType)parameter.ParameterType).ElementType);
        }
        Return(method, il);
    }

    internal static void Return(MethodDefinition method, ILProcessor il)
    {
        if (method.ReturnType.FullName != "System.Void")
        {
            var nothing = new VariableDefinition(method.ReturnType);
            method.Body.Variables.Add(nothing);
            il.Emit(OpCodes.Ldloc, nothing);
        }
        il.Emit(OpCodes.Ret);
        method.Body.Optimize();
    }

    // Puts the whole method in a try. What it did before the failure stays done.
    internal void Shield(MethodDefinition method)
    {
        var body = method.Body;
        body.SimplifyMacros();
        body.InitLocals = true;
        var il = body.GetILProcessor();
        var result = method.ReturnType.FullName == "System.Void" ? null : new VariableDefinition(method.ReturnType);
        if (result != null) body.Variables.Add(result);
        var end = result == null ? il.Create(OpCodes.Ret) : il.Create(OpCodes.Ldloc, result);
        foreach (var exit in body.Instructions.Where(i => i.OpCode.Code == Code.Ret).ToArray())
        {
            // The instruction stays the same object because jumps lead to it.
            exit.OpCode = result == null ? OpCodes.Leave : OpCodes.Stloc;
            exit.Operand = result == null ? (object)end : result;
            if (result != null) il.InsertAfter(exit, il.Create(OpCodes.Leave, end));
        }
        var caught = il.Create(OpCodes.Pop);
        il.Append(caught);
        il.Emit(OpCodes.Leave, end);
        il.Append(end);
        if (result != null) il.Emit(OpCodes.Ret);
        body.ExceptionHandlers.Add(new ExceptionHandler(ExceptionHandlerType.Catch)
        {
            TryStart = body.Instructions[0], TryEnd = caught, HandlerStart = caught, HandlerEnd = end,
            CatchType = new TypeReference("System", "Exception", _module, _module.TypeSystem.CoreLibrary)
        });
        body.OptimizeMacros();
    }

    // Always: gives the default value. WhenFailing: does so only when the original fails. Refuse: always fails.
    internal enum Default { Always, WhenFailing, Refuse }

    // Swaps one instruction for a call to a small method. False when that cannot be written.
    internal bool Replace(Instruction at, Default mode)
    {
        var member = at.Operand as MemberReference;
        if (member == null || member is TypeReference || (at.Previous != null && at.Previous.OpCode.OpCodeType == OpCodeType.Prefix)) return false;
        if (member.DeclaringType is ArrayType) return false;
        var code = at.OpCode.Code;
        var field = member as FieldReference;
        var called = member as MethodReference;
        if (field != null ? code != Code.Ldfld && code != Code.Stfld && code != Code.Ldsfld && code != Code.Stsfld : code != Code.Call && code != Code.Callvirt && code != Code.Newobj) return false;
        var owner = member.DeclaringType as GenericInstanceType;
        var ofType = owner == null ? null : owner.GenericArguments;
        var ofMethod = member is GenericInstanceMethod ? ((GenericInstanceMethod)member).GenericArguments : null;
        bool instance = field != null ? code == Code.Ldfld || code == Code.Stfld : called.HasThis && code != Code.Newobj;
        bool value = instance && IsValue(member.DeclaringType);
        var takes = new List<TypeReference>();
        if (instance) takes.Add(value ? new ByReferenceType(member.DeclaringType) : member.DeclaringType);
        if (field == null) takes.AddRange(called.Parameters.Select(p => _importer.Import(p.ParameterType, ofType, ofMethod)));
        else if (code == Code.Stfld || code == Code.Stsfld) takes.Add(_importer.Import(field.FieldType, ofType, null));
        var gives = code == Code.Newobj ? member.DeclaringType : field == null ? _importer.Import(called.ReturnType, ofType, ofMethod)
            : code == Code.Ldfld || code == Code.Ldsfld ? _importer.Import(field.FieldType, ofType, null) : _module.TypeSystem.Void;
        // Fields of values can be read from the value itself, without an address. What is private to a type cannot be called from outside.
        if (takes.Concat(new[] { gives }).Any(Importer.IsOpen) || (value && field != null) || (mode == Default.WhenFailing && member is IMemberDefinition)) return false;

        string key = at.OpCode.Name + " " + member.FullName + " " + mode;
        MethodDefinition stub;
        if (!_stubs.TryGetValue(key, out stub))
        {
            stub = new MethodDefinition("Without" + _stubs.Count + "_" + (member.Name.StartsWith(".", StringComparison.Ordinal) ? "New" : member.Name),
                MethodAttributes.Assembly | MethodAttributes.Static | MethodAttributes.HideBySig, gives);
            foreach (var type in takes) stub.Parameters.Add(new ParameterDefinition(type));
            stub.Body.InitLocals = true;
            var il = stub.Body.GetILProcessor();
            if (mode == Default.Refuse)
            {
                // Throws a NullReferenceException, without needing one more thing from the system.
                il.Emit(OpCodes.Ldnull);
                il.Emit(OpCodes.Throw);
            }
            else if (mode == Default.WhenFailing)
            {
                foreach (var parameter in stub.Parameters) il.Emit(OpCodes.Ldarg, parameter);
                il.Append(field != null ? il.Create(at.OpCode, field) : il.Create(at.OpCode, called));
                il.Emit(OpCodes.Ret);
                Shield(stub);
            }
            else Return(stub, il);
            Home().Methods.Add(stub);
            _stubs[key] = stub;
        }
        at.OpCode = OpCodes.Call;
        at.Operand = stub;
        return true;
    }

    private static bool IsValue(TypeReference type) { return type.IsValueType || type.IsPrimitive || type is ByReferenceType; }

    private TypeDefinition Home()
    {
        if (_home != null) return _home;
        _home = new TypeDefinition("XingShuRuntime", "GameInterfaceDefaults", TypeAttributes.NotPublic | TypeAttributes.Abstract | TypeAttributes.Sealed | TypeAttributes.BeforeFieldInit,
            _module.TypeSystem.Object);
        _module.Types.Add(_home);
        return _home;
    }
}

// A base type or interface with its type arguments filled in, seen from the type that has it.
internal sealed class Ancestor
{
    internal TypeReference Reference;
    internal TypeDefinition Definition;
    internal IList<TypeReference> Arguments;
    internal IList<string> Names { get { return Arguments.Select(InterfaceText.Of).ToArray(); } }

    // Null when the type is in a program that is not at hand.
    internal static Ancestor Of(TypeReference type, IList<TypeReference> outer, Importer importer, Func<string, TypeDefinition> find)
    {
        var closed = importer.Import(type, outer, null);
        var generic = closed as GenericInstanceType;
        var element = InterfaceText.Element(closed);
        var definition = find(element.FullName);
        try { definition = definition ?? element.Resolve(); }
        catch (AssemblyResolutionException) { return null; }
        return definition == null ? null : new Ancestor { Reference = closed, Definition = definition, Arguments = generic == null ? new TypeReference[0] : generic.GenericArguments.ToArray() };
    }

    internal static List<Ancestor> Bases(TypeReference type, IList<TypeReference> outer, Importer importer, Func<string, TypeDefinition> find)
    {
        var bases = new List<Ancestor>();
        for (var next = type == null ? null : Of(type, outer, importer, find); next != null; next = next.Definition.BaseType == null ? null : Of(next.Definition.BaseType, next.Arguments, importer, find)) bases.Add(next);
        return bases;
    }

    // An interface and everything it extends. Null when one of them is not at hand.
    internal static List<Ancestor> Interfaces(TypeReference type, IList<TypeReference> outer, Importer importer, Func<string, TypeDefinition> find)
    {
        var first = Of(type, outer, importer, find);
        if (first == null) return null;
        var all = new List<Ancestor> { first };
        for (int i = 0; i < all.Count; i++)
            foreach (var face in all[i].Definition.Interfaces)
            {
                var next = Of(face.InterfaceType, all[i].Arguments, importer, find);
                if (next == null) return null;
                if (!all.Any(a => InterfaceText.Of(a.Reference) == InterfaceText.Of(next.Reference))) all.Add(next);
            }
        return all;
    }

    // Methods a class with these bases still has to provide.
    internal static List<KeyValuePair<Ancestor, MethodDefinition>> Abstract(List<Ancestor> bases)
    {
        var open = new List<KeyValuePair<Ancestor, MethodDefinition>>();
        var done = new HashSet<string>(StringComparer.Ordinal);
        foreach (var ancestor in bases)
            foreach (var method in ancestor.Definition.Methods.Where(m => m.IsVirtual))
                if (done.Add(InterfaceText.Tail(method, ancestor.Names)) && method.IsAbstract) open.Add(new KeyValuePair<Ancestor, MethodDefinition>(ancestor, method));
        return open;
    }

    internal MethodReference Method(MethodDefinition method, Importer importer)
    {
        var reference = new MethodReference(method.Name, importer.Import(method.ReturnType), Reference) { HasThis = method.HasThis, CallingConvention = method.CallingConvention };
        foreach (var parameter in method.GenericParameters) reference.GenericParameters.Add(new GenericParameter(parameter.Name, reference));
        foreach (var parameter in method.Parameters) reference.Parameters.Add(new ParameterDefinition(importer.Import(parameter.ParameterType)));
        return reference;
    }

    // Adds a method that answers with nothing: in place of an abstract one, or behind an interface where nobody sees it by name.
    internal void Provide(TypeDefinition type, MethodDefinition wanted, Importer importer)
    {
        bool face = Definition.IsInterface;
        var method = new MethodDefinition(face ? Definition.FullName + "." + wanted.Name : wanted.Name, face
            ? MethodAttributes.Private | MethodAttributes.Virtual | MethodAttributes.Final | MethodAttributes.NewSlot | MethodAttributes.HideBySig
            : wanted.Attributes & MethodAttributes.MemberAccessMask | MethodAttributes.Virtual | MethodAttributes.HideBySig, type.Module.TypeSystem.Void);
        foreach (var parameter in wanted.GenericParameters) method.GenericParameters.Add(new GenericParameter(parameter.Name, method));
        method.ReturnType = importer.Import(wanted.ReturnType, Arguments, method.GenericParameters.ToArray());
        foreach (var parameter in wanted.Parameters) method.Parameters.Add(new ParameterDefinition(parameter.Name, parameter.Attributes, importer.Import(parameter.ParameterType, Arguments, method.GenericParameters.ToArray())));
        type.Methods.Add(method);
        if (face) method.Overrides.Add(Method(wanted, importer));
        BodyEditor.Empty(method);
    }
}

// Types of the plugin that extend types of the game must still fit them.
internal static class Descendants
{
    internal static void Fit(PluginCode code, ProgramIndex before, ProgramIndex now, List<string> core, List<string> warnings, List<KeyValuePair<string, MethodDefinition>> broken)
    {
        var importer = new Importer(code.Module);
        foreach (var type in code.Module.GetTypes().Where(t => t.BaseType != null).ToArray())
        {
            bool fromGame = code.IsGame(type.BaseType);
            if (!fromGame && !type.Interfaces.Any(i => code.IsGame(i.InterfaceType))) continue;
            if (fromGame) Bases(type, before, now, importer, core, warnings, broken);
            foreach (var face in type.Interfaces.Where(i => code.IsGame(i.InterfaceType)).ToArray())
            {
                List<Ancestor> old = Ancestor.Interfaces(face.InterfaceType, null, importer, before.Type), next = Ancestor.Interfaces(face.InterfaceType, null, importer, now.Type);
                if (next == null || now.Type(InterfaceText.Element(face.InterfaceType).FullName) == null) continue;
                var known = new HashSet<string>((old ?? new List<Ancestor>()).SelectMany(a => a.Definition.Methods.Select(m => InterfaceText.Tail(m, a.Names))), StringComparer.Ordinal);
                foreach (var ancestor in next) foreach (var method in ancestor.Definition.Methods.Where(m => m.IsAbstract && !known.Contains(InterfaceText.Tail(m, ancestor.Names))).ToArray())
                {
                    ancestor.Provide(type, method, importer);
                    warnings.Add(type.FullName + " answers the new " + InterfaceText.Of(method) + " with nothing");
                }
            }
        }
    }

    private static void Bases(TypeDefinition type, ProgramIndex before, ProgramIndex now, Importer importer, List<string> core, List<string> warnings, List<KeyValuePair<string, MethodDefinition>> broken)
    {
        var next = Ancestor.Bases(type.BaseType, null, importer, now.Type);
        // The base type itself is gone. Its stand-in is made to fit.
        if (next.Count == 0 || now.Type(next[0].Definition.FullName) == null) return;
        if (next[0].Definition.IsSealed) core.Add(type.FullName + " extends " + next[0].Definition.FullName + ", which is sealed now");
        var old = Ancestor.Bases(type.BaseType, null, importer, before.Type);
        var mine = new HashSet<string>(type.Methods.Select(m => InterfaceText.Tail(m, null)), StringComparer.Ordinal);
        foreach (var open in Ancestor.Abstract(next).Where(o => !mine.Contains(InterfaceText.Tail(o.Value, o.Key.Names))).ToArray())
        {
            if (type.IsAbstract) continue;
            open.Key.Provide(type, open.Value, importer);
            warnings.Add(type.FullName + " answers the new " + InterfaceText.Of(open.Value) + " with nothing");
        }
        foreach (var method in type.Methods.Where(m => m.IsVirtual && !m.IsNewSlot))
        {
            string tail = InterfaceText.Tail(method, null);
            var had = Slot(old, tail);
            var has = Slot(next, tail);
            if (had != null && has == null) broken.Add(new KeyValuePair<string, MethodDefinition>(InterfaceText.Of(had) + " (override)", method));
            if (has != null && has.IsFinal) core.Add(method.FullName + " overrides a method that is final now");
        }
    }

    private static MethodDefinition Slot(List<Ancestor> bases, string tail)
    {
        return bases.SelectMany(a => a.Definition.Methods.Where(m => m.IsVirtual && InterfaceText.Tail(m, a.Names) == tail)).FirstOrDefault();
    }
}

// Empty interfaces with the old names in the new game program. They only have to exist: nothing in the game uses them.
internal sealed class StandIns
{
    private readonly ModuleDefinition _module;
    private readonly ProgramIndex _game, _before;
    private readonly Importer _importer;
    private readonly List<TypeDefinition> _made = new List<TypeDefinition>();

    internal StandIns(ModuleDefinition module, ProgramIndex before)
    {
        _module = module;
        _before = before;
        _game = new ProgramIndex(module);
        _importer = new Importer(module);
    }

    internal void Add(Gaps gaps)
    {
        foreach (var type in gaps.Types.Values) Make(type);
        for (int i = 0; i < _made.Count; i++) Shape(_made[i]);
        foreach (var member in gaps.Members.Values) Add(member);
        foreach (var type in _made.ToArray()) Complete(type);
    }

    private TypeDefinition Make(TypeReference wanted)
    {
        var made = _game.Type(wanted.FullName);
        if (made != null) return made;
        var old = _before.Type(wanted.FullName);
        var outer = wanted.DeclaringType == null ? null : Make(wanted.DeclaringType);
        var kept = TypeAttributes.Interface | TypeAttributes.Sealed | TypeAttributes.SequentialLayout | TypeAttributes.BeforeFieldInit;
        var attributes = old == null ? TypeAttributes.BeforeFieldInit : old.Attributes & kept;
        // A class that only holds static members stays one. Others lose abstract, so that they can be complete.
        if (old != null && (old.IsInterface || (old.IsAbstract && old.IsSealed))) attributes |= TypeAttributes.Abstract;
        made = new TypeDefinition(outer == null ? wanted.Namespace : "", wanted.Name, attributes | (outer == null ? TypeAttributes.Public : TypeAttributes.NestedPublic));
        var parameters = old == null ? wanted.GenericParameters : old.GenericParameters;
        foreach (var parameter in parameters) made.GenericParameters.Add(new GenericParameter(parameter.Name, made));
        if (outer == null) _module.Types.Add(made);
        else outer.NestedTypes.Add(made);
        _game.Types[made.FullName] = made;
        _importer.Add(made);
        _made.Add(made);
        // Before anything mentions it, since that depends on whether it is a value.
        if (made.IsInterface) return made;
        string kind = old == null || old.BaseType == null ? null : old.BaseType.FullName;
        if (old == null && wanted.IsValueType) kind = "System.ValueType";
        made.BaseType = kind == "System.Enum" || kind == "System.ValueType" || kind == "System.MulticastDelegate"
            ? _importer.Import(old == null ? new TypeReference("System", "ValueType", _module, _module.TypeSystem.CoreLibrary) : old.BaseType) : _module.TypeSystem.Object;
        return made;
    }

    // Makes every type of the game that is mentioned, also ones the plugin does not know itself.
    private TypeReference Need(TypeReference type, TypeDefinition owner, MethodDefinition method)
    {
        foreach (var part in InterfaceText.Parts(type)) if (!(part is GenericParameter) && !_importer.Knows(part)) Make(part);
        return _importer.Import(type, owner == null ? null : owner.GenericParameters.ToArray(), method == null ? null : method.GenericParameters.ToArray());
    }

    private void Shape(TypeDefinition type)
    {
        var old = _before.Type(type.FullName);
        if (old == null || old.IsInterface) return;
        if (type.IsEnum)
            foreach (var field in old.Fields)
                type.Fields.Add(new FieldDefinition(field.Name, field.Attributes, field.IsStatic ? type : Need(field.FieldType, type, null)) { Constant = field.HasConstant ? field.Constant : null, HasConstant = field.HasConstant });
        else if (type.BaseType.FullName == "System.MulticastDelegate")
            foreach (var method in old.Methods.Where(m => m.Name == ".ctor" || m.Name == "Invoke"))
            {
                var copy = new MethodDefinition(method.Name, method.Attributes, Need(method.ReturnType, type, null)) { ImplAttributes = MethodImplAttributes.Runtime | MethodImplAttributes.Managed };
                foreach (var parameter in method.Parameters) copy.Parameters.Add(new ParameterDefinition(parameter.Name, parameter.Attributes, Need(parameter.ParameterType, type, null)));
                type.Methods.Add(copy);
            }
        else if (!type.IsValueType && !(type.IsAbstract && type.IsSealed)) type.BaseType = Base(old, type);
    }

    // The nearest base type the new game program still has.
    private TypeReference Base(TypeDefinition old, TypeDefinition type)
    {
        IList<TypeReference> arguments = type.GenericParameters.ToArray();
        for (var next = old.BaseType; next != null; )
        {
            if (_importer.Knows(next) && (!(next is GenericInstanceType) || ((GenericInstanceType)next).GenericArguments.All(_importer.Knows)))
            {
                var found = _game.Type(InterfaceText.Element(next).FullName);
                if (found == null || (!found.IsSealed && !found.IsInterface && found.HasGenericParameters == next is GenericInstanceType)) return _importer.Import(next, arguments, null);
            }
            var definition = _before.Type(InterfaceText.Element(next).FullName);
            if (definition == null) break;
            var generic = next as GenericInstanceType;
            if (generic != null && !generic.GenericArguments.All(_importer.Knows)) break;
            arguments = generic == null ? new TypeReference[0] : generic.GenericArguments.Select(a => _importer.Import(a, arguments, null)).ToArray();
            next = definition.BaseType;
        }
        return _module.TypeSystem.Object;
    }

    private void Add(MemberReference member)
    {
        if (_game.Member(member) != null) return;
        var type = _game.Type(InterfaceText.Owner(member));
        string tail = InterfaceText.Tail(member);
        if (type == null || type.Fields.Any(f => InterfaceText.Tail(f, null) == tail) || type.Methods.Any(m => InterfaceText.Tail(m, null) == tail)) return;
        var old = _before.Member(member);
        var field = member as FieldReference;
        if (field != null)
        {
            // Unity and the savers of the game must not see it as data.
            var attributes = FieldAttributes.Public | FieldAttributes.NotSerialized;
            if (old != null && ((FieldDefinition)old).IsStatic) attributes |= FieldAttributes.Static;
            type.Fields.Add(new FieldDefinition(field.Name, attributes, Need(field.FieldType, type, null)));
            return;
        }
        var wanted = ((MethodReference)member).GetElementMethod();
        var virtualOld = old as MethodDefinition;
        var method = new MethodDefinition(wanted.Name, MethodAttributes.Public | MethodAttributes.HideBySig | (wanted.HasThis ? 0 : MethodAttributes.Static), _module.TypeSystem.Void);
        if (wanted.Name == ".ctor") method.Attributes |= MethodAttributes.SpecialName | MethodAttributes.RTSpecialName;
        if (type.IsInterface) method.Attributes |= MethodAttributes.Abstract | MethodAttributes.Virtual | MethodAttributes.NewSlot;
        else if (virtualOld != null && virtualOld.IsVirtual && _made.Contains(type) && !type.IsValueType) method.Attributes |= MethodAttributes.Virtual | virtualOld.Attributes & MethodAttributes.NewSlot;
        foreach (var parameter in wanted.GenericParameters) method.GenericParameters.Add(new GenericParameter(parameter.Name, method));
        method.ReturnType = Need(wanted.ReturnType, type, method);
        for (int i = 0; i < wanted.Parameters.Count; i++)
        {
            var parameter = virtualOld == null ? wanted.Parameters[i] : virtualOld.Parameters[i];
            method.Parameters.Add(new ParameterDefinition(parameter.Name, parameter.Attributes & (ParameterAttributes.In | ParameterAttributes.Out), Need(wanted.Parameters[i].ParameterType, type, method)));
        }
        type.Methods.Add(method);
        if (type.IsInterface) return;
        if (method.IsConstructor) Construct(method);
        else BodyEditor.Empty(method);
    }

    private void Construct(MethodDefinition method)
    {
        var type = method.DeclaringType;
        method.Body = new MethodBody(method);
        var il = method.Body.GetILProcessor();
        MethodReference first = null;
        if (!type.IsValueType)
        {
            // What the type sets up by itself matters more than going straight to its base.
            first = type.Methods.FirstOrDefault(m => m.IsConstructor && !m.IsStatic && m != method && m.Parameters.Count == 0 && !_made.Contains(type));
            var parent = first != null ? null : Ancestor.Of(type.BaseType, type.GenericParameters.ToArray(), _importer, _game.Type);
            var setup = parent == null ? null : parent.Definition.Methods.FirstOrDefault(m => m.IsConstructor && !m.IsStatic && m.Parameters.Count == 0 && !m.IsPrivate);
            if (setup != null) first = parent.Method(setup, _importer);
        }
        if (first != null)
        {
            il.Emit(OpCodes.Ldarg_0);
            il.Emit(OpCodes.Call, first);
        }
        il.Emit(OpCodes.Ret);
    }

    private void Complete(TypeDefinition type)
    {
        if (type.IsInterface || type.IsEnum || (type.IsAbstract && type.IsSealed) || type.BaseType.FullName == "System.MulticastDelegate") return;
        var old = _before.Type(type.FullName);
        if (!type.IsValueType)
        {
            if (!type.Methods.Any(m => m.Name == ".ctor" && m.Parameters.Count == 0))
            {
                var setup = new MethodDefinition(".ctor", MethodAttributes.Public | MethodAttributes.HideBySig | MethodAttributes.SpecialName | MethodAttributes.RTSpecialName, _module.TypeSystem.Void);
                type.Methods.Add(setup);
                Construct(setup);
            }
            var bases = Ancestor.Bases(type.BaseType, type.GenericParameters.ToArray(), _importer, _game.Type);
            foreach (var open in Ancestor.Abstract(bases))
                if (!type.Methods.Any(m => m.IsVirtual && InterfaceText.Tail(m, null) == InterfaceText.Tail(open.Value, open.Key.Names))) open.Key.Provide(type, open.Value, _importer);
        }
        if (old == null) return;
        foreach (var face in old.Interfaces)
        {
            if (!_importer.Knows(face.InterfaceType)) continue;
            var all = Ancestor.Interfaces(face.InterfaceType, type.GenericParameters.ToArray(), _importer, _game.Type);
            // An interface that cannot be read cannot be provided either.
            if (all == null || type.Interfaces.Any(i => InterfaceText.Of(i.InterfaceType) == InterfaceText.Of(all[0].Reference))) continue;
            foreach (var ancestor in all)
            {
                if (type.Interfaces.Any(i => InterfaceText.Of(i.InterfaceType) == InterfaceText.Of(ancestor.Reference))) continue;
                type.Interfaces.Add(new InterfaceImplementation(ancestor.Reference));
                foreach (var method in ancestor.Definition.Methods.Where(m => m.IsAbstract)) ancestor.Provide(type, method, _importer);
            }
        }
    }
}

}

// Keeps the published plugin working with a game program that no longer has everything it uses.
internal static class RuntimeAdapterCompat
{
    internal sealed class Outcome
    {
        public bool CoreBroken;
        public string Detail;
        public List<string> PausedModules = new List<string>(), Missing = new List<string>(), Neutralized = new List<string>(), Warnings = new List<string>();
        // FullName of the plugin methods that need something that is gone, themselves or through what they call.
        public HashSet<string> Unsafe = new HashSet<string>(StringComparer.Ordinal);
        internal Gaps Gaps;
        internal ProgramIndex Before;
        internal EngineCheck Engine;
        internal ModuleMap Map;
    }

    // Changes only the plugin. AddStandIns has to follow, or the plugin cannot be loaded.
    internal static Outcome Apply(AssemblyDefinition plugin, AssemblyDefinition game, AssemblyDefinition baseGame, string referencesDir, string metadataPath)
    {
        var outcome = new Outcome();
        var enums = RuntimeAdapterEnums.Apply(plugin, game, baseGame);
        outcome.Warnings.AddRange(enums.Warnings);
        var module = plugin.MainModule;
        var now = new ProgramIndex(game.MainModule);
        var before = new ProgramIndex(baseGame.MainModule);
        var gaps = outcome.Gaps = Gaps.Find(module, now);
        outcome.Before = before;
        var outer = new Gaps();
        outcome.Engine = new EngineCheck(referencesDir, metadataPath, outcome.Warnings, now.Name, plugin.Name.Name);
        outcome.Engine.Find(module.GetTypeReferences(), module.GetMemberReferences(), outer);

        var code = new PluginCode(module, now.Name);
        if (gaps.Members.Count > 0)
        {
            var follower = new Follower(code, now);
            follower.Follow(gaps);
            outcome.Warnings.AddRange(follower.Followed.Select(f => "followed " + f));
        }
        var core = new List<string>();
        Retire(gaps, outer, code, before, now, core);
        outcome.Missing.AddRange(gaps.Types.Keys.Concat(gaps.Members.Keys).Concat(outer.Types.Keys).Concat(outer.Members.Keys).OrderBy(n => n, StringComparer.Ordinal));

        var others = new List<KeyValuePair<string, MethodDefinition>>();
        Descendants.Fit(code, before, now, core, outcome.Warnings, others);
        var byName = code.Methods.GroupBy(m => m.FullName).ToDictionary(g => g.Key, g => g.First());
        foreach (var broken in enums.Broken)
        {
            MethodDefinition method;
            if (!byName.TryGetValue(broken.Key, out method)) continue;
            if (IsUnusedNow(broken.Value, method, code, before, now)) outcome.Warnings.Add(broken.Value + ", and nothing else has its number: " + broken.Key);
            else others.Add(new KeyValuePair<string, MethodDefinition>("enum value " + broken.Value, method));
        }
        var lookups = new ReflectionNames(code).Gone(before, now).ToList();
        core.AddRange(Hopeless(gaps, outer, code, before, now));
        var called = new HashSet<MethodDefinition>(baseGame.MainModule.GetMemberReferences().OfType<MethodReference>()
            .Where(m => InterfaceText.Program(m.DeclaringType) == plugin.Name.Name && byName.ContainsKey(m.FullName)).Select(m => byName[m.FullName]));
        var map = outcome.Map = new ModuleMap(code, called);
        if (map.Table.Problem != null) outcome.Warnings.Add(Unrecognised(map.Table));
        WarnAboutNames(code, map, before, now, outcome.Warnings);
        if (gaps.Count + outer.Count + others.Count + lookups.Count + core.Count == 0) return outcome;

        var verdict = new Verdict(code, map, before, now, gaps.Members.Keys.Concat(outer.Members.Keys), gaps.Types.Keys.Concat(outer.Types.Keys), lookups, others, called);
        core.AddRange(verdict.Core);
        outcome.Warnings.AddRange(verdict.Warnings);
        outcome.PausedModules.AddRange(map.Ids.Where(verdict.Paused.ContainsKey));
        if (map.Table.Problem != null && verdict.Homeless.Count > 0) core.Add(Unrecognised(map.Table) + ", and some would have to be paused without " + string.Join(", ", verdict.Homeless.Take(3)));
        outcome.Warnings.AddRange(outcome.PausedModules.Select(id => "paused " + id + ": " + string.Join("; ", verdict.Paused[id])));
        outcome.Unsafe.UnionWith(verdict.Unsafe.Select(m => m.FullName));
        if (outcome.PausedModules.Count * 2 > map.Ids.Count) core.Add(outcome.PausedModules.Count + " of " + map.Ids.Count + " modules would be paused");
        if (core.Count == 0) Commit(code, verdict, outer, outcome, core);
        if (core.Count > 0)
        {
            outcome.CoreBroken = true;
            outcome.Detail = string.Join("; ", core.Distinct().Take(12));
            return outcome;
        }
        PauseModules(plugin, outcome.PausedModules);
        return outcome;
    }

    // An entry that is gone never comes up again. Asking for it does no harm, unless its number stands for another one
    // now or is sent to somebody.
    private static bool IsUnusedNow(string problem, MethodDefinition method, PluginCode code, ProgramIndex before, ProgramIndex now)
    {
        if (method.Body.Instructions.Any(i => i.Operand is MethodReference && code.IsGame(((MethodReference)i.Operand).DeclaringType) && Interfaces.IsRequest((MethodReference)i.Operand))) return false;
        foreach (string part in problem.Split(new[] { "; " }, StringSplitOptions.None))
        {
            const string End = " is gone";
            int dot = part.LastIndexOf('.');
            if (dot < 0 || !part.EndsWith(End, StringComparison.Ordinal)) return false;
            TypeDefinition old = before.Type(part.Substring(0, dot)), next = now.Type(part.Substring(0, dot));
            var entry = old == null || next == null ? null : old.Fields.FirstOrDefault(f => f.Name == part.Substring(dot + 1, part.Length - dot - 1 - End.Length));
            if (entry == null || !entry.HasConstant || next.Fields.Any(f => f.HasConstant && Convert.ToString(f.Constant) == Convert.ToString(entry.Constant))) return false;
        }
        return true;
    }

    // Gaps no stand-in can fill.
    private static IEnumerable<string> Hopeless(Gaps gaps, Gaps outer, PluginCode code, ProgramIndex before, ProgramIndex now)
    {
        foreach (var type in gaps.Types.Values)
        {
            if (now.Type(type.FullName) != null) yield return type.FullName + " is no longer the same kind of type";
            if (code.Module.GetTypes().Any(t => t.Interfaces.Any(i => InterfaceText.Element(i.InterfaceType).FullName == type.FullName))) yield return type.FullName + ", which the plugin implements, is gone";
        }
        foreach (var member in gaps.Members.Values)
        {
            var owner = now.Type(InterfaceText.Owner(member));
            if (owner == null) continue;
            string name = InterfaceText.Of(member);
            if (owner.IsValueType && member is FieldReference) yield return "a value type lost " + name;
            else if (owner.HasGenericParameters) yield return "a generic type lost " + name;
            else if (owner.IsInterface) yield return "an interface lost " + name;
        }
        foreach (string name in code.Module.GetTypeReferences().Where(code.IsGame).Select(t => t.FullName))
        {
            TypeDefinition old = before.Type(name), next = now.Type(name);
            if (old == null || next == null) continue;
            if (old.IsValueType != next.IsValueType) yield return name + " is no longer the same kind of type";
        }
        foreach (string type in outer.Types.Keys) if (code.LoadTypes.ContainsKey(type)) yield return "the engine lost " + type + ", needed by " + code.LoadTypes[type];
    }

    // A callback with the wrong parameters would only fail when the game calls it, so the plugin must not hand one over.
    // It wraps the callbacks it finds, and finds none where the fields seem empty.
    private static void Retire(Gaps gaps, Gaps outer, PluginCode code, ProgramIndex before, ProgramIndex now, List<string> core)
    {
        var members = code.Module.GetMemberReferences().Where(m => code.IsGame(m.DeclaringType)).ToArray();
        foreach (var type in now.Types.Values.Where(t => t.BaseType != null && t.BaseType.FullName == "System.MulticastDelegate"))
        {
            var old = before.Type(type.FullName);
            if (old == null || Invoke(old) == Invoke(type) || !code.Users.ContainsKey(type.FullName)) continue;
            foreach (var member in members)
            {
                string name = InterfaceText.Of(member);
                var field = member as FieldReference;
                if (InterfaceText.Owner(member) == type.FullName) { if (gaps.Members.Remove(name)) outer.Members[name] = member; }
                else if (field != null && InterfaceText.Of(field.FieldType) == type.FullName) { gaps.Members.Remove(name); outer.Members[name] = member; }
                else if (InterfaceText.Parts(member).Any(p => p.FullName == type.FullName)) core.Add("a callback changed: " + type.FullName + ", used by " + name);
            }
        }
    }

    private static string Invoke(TypeDefinition type)
    {
        var invoke = type.Methods.FirstOrDefault(m => m.Name == "Invoke");
        return invoke == null ? null : InterfaceText.Tail(invoke, null);
    }

    // Windows are also told apart by their name as text. That fails silently, so it is only worth a note.
    private static void WarnAboutNames(PluginCode code, ModuleMap map, ProgramIndex before, ProgramIndex now, List<string> warnings)
    {
        var left = new HashSet<string>(now.Types.Values.Select(t => t.Name), StringComparer.Ordinal);
        foreach (string name in before.Types.Values.Select(t => t.Name).Where(n => n.EndsWith("Window", StringComparison.Ordinal) && !left.Contains(n)).Distinct())
        {
            HashSet<MethodDefinition> users;
            if (!code.Texts.TryGetValue(name, out users)) continue;
            var modules = users.SelectMany(map.Reaching).Distinct().ToArray();
            warnings.Add("the name " + name + " no longer means a window" + (modules.Length == 0 ? "" : " (" + string.Join(", ", modules) + ")"));
        }
    }

    private static void Commit(PluginCode code, Verdict verdict, Gaps outer, Outcome outcome, List<string> core)
    {
        var editor = new BodyEditor(code.Module);
        var replaced = new HashSet<Instruction>();
        // What the engine lost cannot be added to it, so the plugin gets the empty version itself.
        foreach (string name in outer.Types.Keys.Concat(outer.Members.Keys))
            foreach (var method in code.UsersOf(name).Where(m => !verdict.Emptied.Contains(m)).ToArray())
            {
                bool fits = !outer.Types.ContainsKey(name);
                if (fits) foreach (var at in method.Body.Instructions.Where(i => i.Operand is MemberReference && !(i.Operand is TypeReference) && InterfaceText.Of((MemberReference)i.Operand) == name).ToArray())
                    if (editor.Replace(at, PluginCode.Objects(method) && at.Operand is MethodReference ? BodyEditor.Default.Refuse : BodyEditor.Default.Always)) replaced.Add(at);
                    else fits = false;
                if (fits) continue;
                if (method.IsConstructor || method.Name == "MoveNext" || code.Callbacks.Contains(method)) core.Add(method.FullName + " cannot do without " + name);
                else verdict.Emptied.Add(method);
            }
        foreach (var eased in verdict.Eased)
            if (!replaced.Contains(eased.Key) && !editor.Replace(eased.Key, BodyEditor.Default.WhenFailing)) core.Add(eased.Value.FullName + " would keep a message from the game");
        if (core.Count > 0) return;
        foreach (var method in verdict.Shielded.Where(m => !verdict.Emptied.Contains(m)))
        {
            editor.Shield(method);
            outcome.Warnings.Add("guarded " + method.FullName);
        }
        foreach (var method in verdict.Emptied)
        {
            BodyEditor.Empty(method);
            outcome.Neutralized.Add(method.FullName);
        }
        outcome.Neutralized.Sort(StringComparer.Ordinal);
    }

    // Fills the gaps in the game program. Comes after every other change to it, so that none of them lands in an empty method.
    internal static void AddStandIns(AssemblyDefinition game, Outcome outcome)
    {
        if (!outcome.CoreBroken && outcome.Gaps != null && outcome.Gaps.Count > 0) new StandIns(game.MainModule, outcome.Before).Add(outcome.Gaps);
    }

    private static string Unrecognised(ModuleTable table) { return "The table of modules in the plugin is not recognised: " + table.Problem; }

    // The launcher switches a module on with a file named after its id. Another id in the plugin's own table makes it
    // look like a module that was never switched on, and its pages stay away by themselves.
    internal static void PauseModules(AssemblyDefinition plugin, IEnumerable<string> ids)
    {
        var wanted = new HashSet<string>(ids, StringComparer.Ordinal);
        foreach (var row in new ModuleTable(plugin.MainModule).Rows) if (wanted.Contains((string)row[0].Operand)) row[0].Operand = (string)row[0].Operand + ModuleTable.Paused;
        CheckPaused(plugin.MainModule, wanted);
    }

    // A module that has to be paused and is not would run on interfaces that do nothing.
    internal static void CheckPaused(ModuleDefinition plugin, IEnumerable<string> ids)
    {
        var table = new ModuleTable(plugin);
        var left = ids.Where(id => !table.Rows.Any(r => (string)r[0].Operand == id + ModuleTable.Paused)).ToArray();
        if (left.Length > 0) throw new RefusedException("core-broken", (table.Problem != null ? Unrecognised(table) + ", so these cannot be paused: " : "The plugin has no module to pause named ") + string.Join(", ", left));
    }

    // The modules that lose something when the game does not call these members of the plugin. listed: what they were
    // when that was written down, or null. The author may have renamed them since.
    internal static string[] Losing(Outcome outcome, string[] members, string[] listed)
    {
        var map = outcome.Map;
        if (listed != null && listed.All(map.Ids.Contains)) return listed;
        if (map.Table.Problem != null) throw new RefusedException("core-broken", Unrecognised(map.Table) + ", so nobody knows what to pause without " + string.Join(", ", members));
        return members.SelectMany(map.Using).Distinct().ToArray();
    }

    // What code that was added to the game program uses of the engine and does not find there.
    internal static List<string> EngineGaps(Outcome outcome, ModuleDefinition game, IEnumerable<MemberReference> used)
    {
        var all = used.ToArray();
        var gaps = new Gaps();
        outcome.Engine.Find(all.SelectMany(u => u is TypeReference ? InterfaceText.Parts((TypeReference)u) : InterfaceText.Parts(u)), all.Where(u => !(u is TypeReference)), gaps);
        if (gaps.Count == 0) return new List<string>();
        // These only list what was there when the program was read. What the game does itself is not the plugin's fault.
        var before = game.GetTypeReferences().Select(t => t.FullName).Concat(game.GetMemberReferences().Where(m => !(m.DeclaringType is ArrayType)).Select(InterfaceText.Of));
        return gaps.Types.Keys.Concat(gaps.Members.Keys).Except(before).OrderBy(n => n, StringComparer.Ordinal).ToList();
    }

    // Everything a program needs from another one and does not find in the very type that is named. For programs read from a file.
    internal static List<string> Unresolved(ModuleDefinition module, ModuleDefinition target)
    {
        var gaps = Gaps.Find(module, new ProgramIndex(target));
        return gaps.Types.Keys.Concat(gaps.Members.Keys).OrderBy(n => n, StringComparer.Ordinal).ToList();
    }
}
