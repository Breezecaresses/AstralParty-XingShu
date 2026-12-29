using System;
using System.Collections.Generic;
using System.Linq;
using Mono.Cecil;
using Mono.Cecil.Cil;
using Mono.Cecil.Rocks;

// The compiler copies the numbers of the game's enums into the plugin. When the game puts an entry in between,
// the later ones get other numbers and the plugin quietly goes on with the old ones. This finds the numbers that
// stand for an entry and gives them the value that entry has in the installed game.
internal static class RuntimeAdapterEnums
{
    internal sealed class Result
    {
        // Method.FullName -> what could not be corrected in it.
        public Dictionary<string, string> Broken = new Dictionary<string, string>();
        public List<string> Rewritten = new List<string>(), Warnings = new List<string>();
    }

    internal static Result Apply(AssemblyDefinition plugin, AssemblyDefinition game, AssemblyDefinition baseGame)
    {
        var result = new Result();
        var enums = GameEnum.Changed(plugin.MainModule, game.MainModule, baseGame.MainModule);
        // Cecil writes a method body it has read anew, so without a change none is even looked at.
        if (enums.Count == 0) return result;
        new EnumPass(plugin.MainModule, baseGame.Name.Name, enums, result).Run();
        return result;
    }
}

internal enum EnumFate { Same, Moved, Lost }

// One enum of the game as the plugin knows it and as it is now.
internal sealed class GameEnum
{
    internal readonly string Name;
    // Combined with | and &, so a number may stand for several entries at once.
    internal readonly bool Flags;
    // What cannot be corrected is only noted and does not count as broken.
    internal readonly bool Harmless;
    private readonly string _number, _problem;
    private readonly Dictionary<long, List<string>> _old = new Dictionary<long, List<string>>();
    private readonly Dictionary<string, long> _now = new Dictionary<string, long>(StringComparer.Ordinal);

    private GameEnum(TypeDefinition old, TypeDefinition now)
    {
        Name = old.FullName;
        // Picks the table a text comes from. A wrong number shows a wrong text and nothing else.
        Harmless = Name == "UI.UIStringType";
        Flags = old.CustomAttributes.Any(a => a.AttributeType.FullName == "System.FlagsAttribute");
        _number = NumberType(old);
        foreach (var field in old.Fields.Where(f => f.HasConstant))
        {
            List<string> names;
            if (!_old.TryGetValue(Number(field.Constant), out names)) _old[Number(field.Constant)] = names = new List<string>();
            names.Add(field.Name);
        }
        if (now == null) _problem = "is gone";
        else if (!now.IsEnum) _problem = "is no enum any more";
        else if (NumberType(now) != _number) _problem = "is now stored as " + NumberType(now);
        else foreach (var field in now.Fields.Where(f => f.HasConstant)) _now[field.Name] = Number(field.Constant);
        WrittenOut = new GameEnum(this);
    }

    private GameEnum(GameEnum same)
    {
        Name = same.Name;
        Flags = same.Flags;
        _number = same._number;
        _problem = same._problem;
        _old = same._old;
        _now = same._now;
        Harmless = true;
        WrittenOut = this;
    }

    // The same enum where the plugin only has the bare number. The author typed what it is compared with, so
    // even a plugin built for this game would have the old one.
    internal readonly GameEnum WrittenOut;

    internal static Dictionary<string, GameEnum> Changed(ModuleDefinition plugin, ModuleDefinition game, ModuleDefinition baseGame)
    {
        var result = new Dictionary<string, GameEnum>(StringComparer.Ordinal);
        string scope = baseGame.Assembly.Name.Name;
        var names = plugin.GetTypeReferences().Where(t => t.Scope.Name == scope).Select(t => t.FullName);
        foreach (string name in names.Distinct())
        {
            var old = baseGame.GetType(name);
            if (old == null || !old.IsEnum) continue;
            var item = new GameEnum(old, game.GetType(name));
            if (item._problem != null || item._old.Any(o => o.Value.Any(n => !item._now.ContainsKey(n) || item._now[n] != o.Key))) result[name] = item;
        }
        return result;
    }

    private static string NumberType(TypeDefinition type)
    {
        var field = type.Fields.FirstOrDefault(f => !f.IsStatic);
        return field == null ? null : field.FieldType.FullName;
    }

    // As the instruction that loads it has it: 32 bits are always signed there.
    private static long Number(object value)
    {
        if (value is uint) return (int)(uint)value;
        if (value is ulong) return (long)(ulong)value;
        return Convert.ToInt64(value);
    }

    internal bool Wide { get { return Size == 8; } }

    internal int Size
    {
        get
        {
            switch (_number)
            {
                case "System.SByte": case "System.Byte": return 1;
                case "System.Int16": case "System.UInt16": return 2;
                case "System.Int64": case "System.UInt64": return 8;
                default: return 4;
            }
        }
    }

    internal long ReadNumber(byte[] data, int at)
    {
        switch (_number)
        {
            case "System.SByte": return (sbyte)data[at];
            case "System.Byte": return data[at];
            case "System.Int16": return BitConverter.ToInt16(data, at);
            case "System.UInt16": return BitConverter.ToUInt16(data, at);
            case "System.Int64": case "System.UInt64": return BitConverter.ToInt64(data, at);
            default: return BitConverter.ToInt32(data, at);
        }
    }

    internal IEnumerable<long> OldValues { get { return _old.Keys; } }

    internal bool HasMoved { get { return _problem == null && _old.Any(o => o.Value.Any(n => _now.ContainsKey(n) && _now[n] != o.Key)); } }

    // Names what the number stands for, or says in the same place why it has no new value.
    internal EnumFate Find(long value, out long now, out string text)
    {
        now = value;
        text = Name;
        List<string> names;
        bool named = _old.TryGetValue(value, out names);
        if (named) text = Name + "." + string.Join("/", names);
        if (_problem != null) { text += " " + _problem; return EnumFate.Lost; }
        // In a combination nothing is nothing, whatever it is called.
        if (Flags && value == 0) return EnumFate.Same;

        var values = named ? names.Where(_now.ContainsKey).Select(n => _now[n]).Distinct().ToList() : new List<long>();
        if (named && values.Count == 0) { text += " is gone"; return EnumFate.Lost; }
        if (Flags && !FindParts(value, named, values, ref text)) return EnumFate.Lost;
        if (values.Distinct().Count() > 1) { text += " has several new values"; return EnumFate.Lost; }
        // A number without a name was written as a number.
        if (values.Count == 0) return EnumFate.Same;
        now = values[0];
        return now == value ? EnumFate.Same : EnumFate.Moved;
    }

    // Adds what the number becomes when it was written as one entry | another, or as everything but them.
    private bool FindParts(long value, bool named, List<long> values, ref string text)
    {
        if (!named && value < 0)
        {
            long rest;
            var fate = Find(~value, out rest, out text);
            if (fate == EnumFate.Lost) return false;
            values.Add(~rest);
            return true;
        }
        var parts = Enumerable.Range(0, 63).Select(b => 1L << b).Where(b => (value & b) != 0).ToArray();
        if (parts.Length < 2) return true;
        long sum = 0;
        var labels = new List<string>();
        bool complete = true, changed = false;
        foreach (long part in parts)
        {
            long now = part;
            string label = null;
            var fate = _old.ContainsKey(part) ? Find(part, out now, out label) : EnumFate.Same;
            if (label == null || fate == EnumFate.Lost) complete = false;
            else labels.Add(label);
            changed |= fate != EnumFate.Same;
            sum |= now;
        }
        if (complete) values.Add(sum);
        if (named) return true;
        if (labels.Count > 0) text = string.Join(" | ", labels);
        if (changed && !complete) text += " cannot be put together from the new values of " + Name;
        return complete || !changed;
    }

    // Whether a comparison decides the same for every entry after the change.
    internal bool Agrees(Func<long, object> before, Func<long, object> after)
    {
        long now;
        string text;
        return _old.Keys.All(v => Find(v, out now, out text) == EnumFate.Lost || Equals(before(v), after(now)));
    }

    // New value -> old value of everything that is still there; null when two entries now share a value.
    internal Dictionary<long, long> Back()
    {
        var result = new Dictionary<long, long>();
        foreach (var item in _old)
            foreach (long now in item.Value.Where(_now.ContainsKey).Select(n => _now[n]).Distinct())
            {
                if (result.ContainsKey(now)) return null;
                result[now] = item.Key;
            }
        return result;
    }
}

// What an instruction leaves on the stack, and what it took from there. A set of these is every instruction
// that may have produced a value.
internal sealed class FlowNode
{
    internal Instruction At;
    internal FlowNode[][] Inputs = new FlowNode[0][];
    internal bool IsNumber { get { return At != null && (At.OpCode.Code == Code.Ldc_I8 || (At.OpCode.Code >= Code.Ldc_I4_M1 && At.OpCode.Code <= Code.Ldc_I4)); } }

    internal long Number
    {
        get
        {
            var code = At.OpCode.Code;
            if (At.Operand != null) return Convert.ToInt64(At.Operand);
            return code == Code.Ldc_I4_M1 ? -1 : code - Code.Ldc_I4_0;
        }
    }
}

// Follows values through the stack and through local variables that are plain numbers. Copies and conversions
// are not steps of their own: an enum stays one when it is stored as int, because no instruction does that.
internal sealed class MethodFlow
{
    private sealed class State
    {
        internal List<FlowNode[]> Stack = new List<FlowNode[]>();
        internal FlowNode[][] Locals;
        internal State Copy() { return new State { Stack = new List<FlowNode[]>(Stack), Locals = (FlowNode[][])Locals.Clone() }; }
        internal FlowNode[] Pop()
        {
            if (Stack.Count == 0) throw new NotSupportedException("Takes more from the stack than there is");
            var top = Stack[Stack.Count - 1];
            Stack.RemoveAt(Stack.Count - 1);
            return top;
        }
    }

    internal static readonly FlowNode[] Unknown = { new FlowNode() };
    private static readonly FlowNode[] Nothing = new FlowNode[0];
    private readonly MethodDefinition _method;
    private readonly Dictionary<Instruction, FlowNode> _nodes = new Dictionary<Instruction, FlowNode>();
    private readonly Dictionary<Instruction, int> _order = new Dictionary<Instruction, int>();
    private readonly HashSet<Instruction> _joins = new HashSet<Instruction>();
    private readonly Dictionary<Instruction, State> _states = new Dictionary<Instruction, State>();
    private readonly Queue<Instruction> _pending = new Queue<Instruction>();
    private readonly bool[] _plain;

    internal IEnumerable<FlowNode> Nodes { get { return _nodes.Values; } }

    internal MethodFlow(MethodDefinition method)
    {
        _method = method;
        var body = method.Body;
        _plain = body.Variables.Select(v => IsPlain(v.VariableType)).ToArray();
        foreach (var instruction in body.Instructions)
        {
            _order[instruction] = _order.Count;
            if (instruction.Operand is Instruction) _joins.Add((Instruction)instruction.Operand);
            var targets = instruction.Operand as Instruction[];
            if (targets != null) _joins.UnionWith(targets);
        }
        foreach (var handler in body.ExceptionHandlers)
        {
            _joins.Add(handler.TryStart);
            _joins.Add(handler.HandlerStart);
            if (handler.FilterStart != null) _joins.Add(handler.FilterStart);
        }
        _joins.Add(body.Instructions[0]);
        Enter(body.Instructions[0], new State { Locals = _plain.Select(p => Nothing).ToArray() });
        while (_pending.Count > 0) Follow(_pending.Dequeue());
    }

    private static bool IsPlain(TypeReference type)
    {
        return type.IsPrimitive && type.MetadataType != MetadataType.Single && type.MetadataType != MetadataType.Double;
    }

    private static FlowNode[] Union(FlowNode[] a, FlowNode[] b)
    {
        if (ReferenceEquals(a, b) || b.All(a.Contains)) return a;
        return a.Union(b).ToArray();
    }

    private void Enter(Instruction target, State state)
    {
        State known;
        if (!_states.TryGetValue(target, out known))
        {
            _states[target] = state.Copy();
            _pending.Enqueue(target);
            return;
        }
        if (known.Stack.Count != state.Stack.Count) throw new NotSupportedException("Two ways lead to one place with different stacks");
        bool changed = false;
        for (int i = 0; i < known.Stack.Count; i++) known.Stack[i] = Join(known.Stack[i], state.Stack[i], ref changed);
        for (int i = 0; i < known.Locals.Length; i++) known.Locals[i] = Join(known.Locals[i], state.Locals[i], ref changed);
        if (changed && !_pending.Contains(target)) _pending.Enqueue(target);
    }

    private static FlowNode[] Join(FlowNode[] a, FlowNode[] b, ref bool changed)
    {
        var joined = Union(a, b);
        changed |= !ReferenceEquals(joined, a);
        return joined;
    }

    private void Follow(Instruction instruction)
    {
        var state = _states[instruction].Copy();
        EnterHandlers(instruction, state);
        while (true)
        {
            if (Step(instruction, state)) EnterHandlers(instruction, state);
            switch (instruction.OpCode.FlowControl)
            {
                case FlowControl.Branch:
                    if (instruction.OpCode.Code == Code.Leave || instruction.OpCode.Code == Code.Leave_S) state.Stack.Clear();
                    if (instruction.Operand is Instruction) Enter((Instruction)instruction.Operand, state);
                    return;
                case FlowControl.Cond_Branch:
                    var targets = instruction.Operand as Instruction[] ?? new[] { (Instruction)instruction.Operand };
                    foreach (var target in targets) Enter(target, state);
                    break;
                case FlowControl.Return:
                case FlowControl.Throw:
                    if (instruction.OpCode.Code == Code.Endfinally) LeaveFinally(instruction, state);
                    return;
            }
            instruction = instruction.Next;
            if (instruction == null) throw new NotSupportedException("Runs past its end");
            if (!_joins.Contains(instruction)) continue;
            Enter(instruction, state);
            return;
        }
    }

    private bool Within(Instruction instruction, Instruction start, Instruction end)
    {
        return _order[instruction] >= _order[start] && (end == null || _order[instruction] < _order[end]);
    }

    // An exception may come at any point, so a handler sees whatever a variable held anywhere in the block.
    private void EnterHandlers(Instruction instruction, State state)
    {
        foreach (var handler in _method.Body.ExceptionHandlers.Where(h => Within(instruction, h.TryStart, h.TryEnd)))
        {
            var entry = new State { Locals = state.Locals };
            if (handler.HandlerType == ExceptionHandlerType.Catch || handler.HandlerType == ExceptionHandlerType.Filter) entry.Stack.Add(Unknown);
            Enter(handler.HandlerStart, entry);
            if (handler.FilterStart != null) Enter(handler.FilterStart, entry);
        }
    }

    private void LeaveFinally(Instruction instruction, State state)
    {
        var after = new State { Locals = state.Locals };
        foreach (var handler in _method.Body.ExceptionHandlers.Where(h => Within(instruction, h.HandlerStart, h.HandlerEnd)))
            foreach (var leave in _method.Body.Instructions.Where(i => (i.OpCode.Code == Code.Leave || i.OpCode.Code == Code.Leave_S)
                && Within(i, handler.TryStart, handler.TryEnd))) Enter((Instruction)leave.Operand, after);
    }

    // Whether a variable may hold something else afterwards.
    private bool Step(Instruction instruction, State state)
    {
        var variable = Variable(_method, instruction);
        bool plain = variable != null && _plain[variable.Index];
        switch (instruction.OpCode.Code)
        {
            case Code.Dup:
                var top = state.Pop();
                state.Stack.Add(top);
                state.Stack.Add(top);
                return false;
            case Code.Conv_I1: case Code.Conv_I2: case Code.Conv_I4: case Code.Conv_I8:
            case Code.Conv_U1: case Code.Conv_U2: case Code.Conv_U4: case Code.Conv_U8:
                return false;
            case Code.Ldloc: case Code.Ldloc_S: case Code.Ldloc_0: case Code.Ldloc_1: case Code.Ldloc_2: case Code.Ldloc_3:
                if (!plain) break;
                state.Stack.Add(state.Locals[variable.Index].Length == 0 ? Unknown : state.Locals[variable.Index]);
                return false;
            case Code.Stloc: case Code.Stloc_S: case Code.Stloc_0: case Code.Stloc_1: case Code.Stloc_2: case Code.Stloc_3:
                if (!plain) break;
                state.Locals[variable.Index] = state.Pop();
                return true;
            case Code.Ldloca: case Code.Ldloca_S:
                if (!plain) break;
                // Whoever gets the address reads the variable, and may write anything to it.
                Take(instruction, new[] { state.Locals[variable.Index] });
                state.Locals[variable.Index] = Union(state.Locals[variable.Index], Unknown);
                state.Stack.Add(new[] { _nodes[instruction] });
                return true;
        }
        int count = Pops(instruction);
        var inputs = new FlowNode[count][];
        while (count-- > 0) inputs[count] = state.Pop();
        Take(instruction, inputs);
        for (int i = Pushes(instruction); i > 0; i--) state.Stack.Add(new[] { _nodes[instruction] });
        return false;
    }

    private void Take(Instruction instruction, FlowNode[][] inputs)
    {
        FlowNode node;
        if (!_nodes.TryGetValue(instruction, out node)) _nodes[instruction] = node = new FlowNode { At = instruction, Inputs = inputs };
        else for (int i = 0; i < inputs.Length; i++) node.Inputs[i] = Union(node.Inputs[i], inputs[i]);
    }

    private int Pops(Instruction instruction)
    {
        if (instruction.OpCode.Code == Code.Ret) return IsVoid(_method.ReturnType) ? 0 : 1;
        var call = instruction.Operand as IMethodSignature;
        if (instruction.OpCode.StackBehaviourPop == StackBehaviour.Varpop)
            return call.Parameters.Count + (call.HasThis && !call.ExplicitThis && instruction.OpCode.Code != Code.Newobj ? 1 : 0)
                + (instruction.OpCode.Code == Code.Calli ? 1 : 0);
        return Count(instruction.OpCode.StackBehaviourPop);
    }

    private static int Pushes(Instruction instruction)
    {
        if (instruction.OpCode.StackBehaviourPush == StackBehaviour.Varpush) return IsVoid(((IMethodSignature)instruction.Operand).ReturnType) ? 0 : 1;
        return Count(instruction.OpCode.StackBehaviourPush);
    }

    private static int Count(StackBehaviour behaviour)
    {
        switch (behaviour)
        {
            case StackBehaviour.Pop0: case StackBehaviour.Push0: case StackBehaviour.PopAll: return 0;
            case StackBehaviour.Pop1: case StackBehaviour.Popi: case StackBehaviour.Popref:
            case StackBehaviour.Push1: case StackBehaviour.Pushi: case StackBehaviour.Pushi8: case StackBehaviour.Pushr4:
            case StackBehaviour.Pushr8: case StackBehaviour.Pushref: return 1;
            case StackBehaviour.Popi_popi_popi: case StackBehaviour.Popref_popi_popi: case StackBehaviour.Popref_popi_popi8:
            case StackBehaviour.Popref_popi_popr4: case StackBehaviour.Popref_popi_popr8: case StackBehaviour.Popref_popi_popref: return 3;
            default: return 2;
        }
    }

    private static bool IsVoid(TypeReference type)
    {
        while (type is IModifierType) type = ((TypeSpecification)type).ElementType;
        return type.MetadataType == MetadataType.Void;
    }

    internal static VariableDefinition Variable(MethodDefinition method, Instruction instruction)
    {
        var code = instruction.OpCode.Code;
        if (code >= Code.Ldloc_0 && code <= Code.Ldloc_3) return method.Body.Variables[code - Code.Ldloc_0];
        if (code >= Code.Stloc_0 && code <= Code.Stloc_3) return method.Body.Variables[code - Code.Stloc_0];
        return instruction.Operand as VariableDefinition;
    }
}

// Finds out what every number in the plugin stands for and corrects those that stand for a changed entry.
internal sealed class EnumPass
{
    private sealed class Use
    {
        // The changed enum the number stands for here; null when it is anything else.
        internal GameEnum Enum;
        internal FlowNode By;
    }

    private readonly ModuleDefinition _plugin;
    private readonly string _scope;
    private readonly Dictionary<string, GameEnum> _enums;
    private readonly RuntimeAdapterEnums.Result _result;
    private readonly Dictionary<MemberReference, bool> _mentions = new Dictionary<MemberReference, bool>();
    private readonly Dictionary<string, MethodDefinition> _translators = new Dictionary<string, MethodDefinition>();

    private readonly MethodDefinition[] _methods;
    private readonly Dictionary<MethodDefinition, MethodFlow> _flows = new Dictionary<MethodDefinition, MethodFlow>();
    private readonly Dictionary<MethodDefinition, string> _unreadable = new Dictionary<MethodDefinition, string>();
    // The plugin's own fields, parameters and results that are plain numbers but hold nothing except one enum.
    private readonly Dictionary<object, GameEnum> _carriers = new Dictionary<object, GameEnum>();
    private readonly Dictionary<object, GameEnum> _mixed = new Dictionary<object, GameEnum>();
    private readonly Dictionary<MemberReference, List<MethodDefinition>> _users = new Dictionary<MemberReference, List<MethodDefinition>>();

    private MethodDefinition _method;
    private MethodFlow _flow;
    private Dictionary<FlowNode, List<Use>> _uses;
    private List<Action> _edits;
    private List<string> _done, _wrong, _wrongTexts;

    internal EnumPass(ModuleDefinition plugin, string scope, Dictionary<string, GameEnum> enums, RuntimeAdapterEnums.Result result)
    {
        _plugin = plugin;
        _scope = scope;
        _enums = enums;
        _result = result;
        _methods = RuntimeAdapter.AllTypes(plugin.Types).SelectMany(t => t.Methods).Where(m => m.HasBody).ToArray();
    }

    internal void Run()
    {
        var concerned = new HashSet<MethodDefinition>(_methods.Where(Concerns));
        try { FindCarriers(concerned); }
        catch (Exception ex)
        {
            // Without it only numbers typed out by the author are missed, all others say which enum they belong to.
            _carriers.Clear();
            _mixed.Clear();
            _result.Warnings.Add("Enums passed on as plain numbers are left as they are: " + ex.Message);
        }
        foreach (var method in _methods.Where(concerned.Contains)) Correct(method);
        long now;
        string text;
        foreach (var item in _enums.Values.Where(e => e.Find(0, out now, out text) == EnumFate.Moved))
            _result.Warnings.Add(item.Name + ": 0 has another meaning now, but what the plugin has not set yet is still 0");
        foreach (var item in _mixed.Where(m => m.Value.HasMoved))
            _result.Warnings.Add(item.Value.Name + " is passed on as a plain number: " + (item.Key is ParameterDefinition
                ? ((ParameterDefinition)item.Key).Name + " of " + ((MemberReference)((ParameterDefinition)item.Key).Method).FullName : ((MemberReference)item.Key).FullName));
    }

    private void Correct(MethodDefinition method)
    {
        _uses = new Dictionary<FlowNode, List<Use>>();
        _edits = new List<Action>();
        _done = new List<string>();
        _wrong = new List<string>();
        _wrongTexts = new List<string>();
        try
        {
            if (!Enter(method)) throw new NotSupportedException(_unreadable[method]);
            foreach (var node in _flow.Nodes.ToArray()) Read(node);
            foreach (var item in _uses) Decide(item.Key, item.Value);
        }
        catch (Exception ex)
        {
            // One method in an unknown shape must not stop the whole plugin from being adapted.
            _edits.Clear();
            _done.Clear();
            foreach (var item in _enums.Values.Where(e => HoldsNumberOf(method, e))) Report(item, item.Name + " cannot be followed: " + ex.Message);
        }
        if (_edits.Count > 0)
        {
            method.Body.SimplifyMacros();
            foreach (var edit in _edits) edit();
            method.Body.OptimizeMacros();
        }
        _result.Rewritten.AddRange(_done.Select(d => d + ": " + method.FullName));
        if (_wrong.Count > 0) _result.Broken[method.FullName] = string.Join("; ", _wrong.Distinct());
        _result.Warnings.AddRange(_wrongTexts.Distinct().Select(w => w + ": " + method.FullName));
    }

    private void Report(GameEnum about, string text) { (about.Harmless ? _wrongTexts : _wrong).Add(text); }

    // Makes a method the current one. False when its instructions cannot be followed.
    private bool Enter(MethodDefinition method)
    {
        _method = method;
        if (_unreadable.ContainsKey(method)) return false;
        if (_flows.TryGetValue(method, out _flow)) return true;
        try { _flow = _flows[method] = new MethodFlow(method); }
        catch (Exception ex) { _unreadable[method] = ex.Message; }
        return _flow != null;
    }

    // ---- Enums the plugin keeps as plain numbers ----

    // The plugin hands some entries on as int and compares them with a number written out where they arrive. That
    // number is one of the enum as well, as long as nothing else ever gets there.
    private void FindCarriers(HashSet<MethodDefinition> concerned)
    {
        foreach (var method in _methods)
            foreach (var member in method.Body.Instructions.Select(i => i.Operand).Where(o => o is FieldDefinition || o is MethodDefinition).Cast<MemberReference>().Concat(new[] { method }))
            {
                List<MethodDefinition> users;
                if (!_users.TryGetValue(member, out users)) _users[member] = users = new List<MethodDefinition>();
                if (users.Count == 0 || users[users.Count - 1] != method) users.Add(method);
            }
        var open = new Queue<MethodDefinition>(_methods.Where(concerned.Contains));
        while (open.Count > 0)
        {
            if (!Enter(open.Dequeue())) continue;
            foreach (var node in _flow.Nodes)
                foreach (var passed in Passed(node))
                {
                    var item = EnumIn(passed.Value);
                    if (item == null || _carriers.ContainsKey(passed.Key)) continue;
                    _carriers[passed.Key] = item.WrittenOut;
                    foreach (var user in _users[Owner(passed.Key)])
                    {
                        concerned.Add(user);
                        if (!open.Contains(user)) open.Enqueue(user);
                    }
                }
        }
        for (int before = -1; before != _carriers.Count;)
        {
            before = _carriers.Count;
            foreach (var method in _carriers.Keys.SelectMany(k => _users[Owner(k)]).Distinct().ToArray())
            {
                bool readable = Enter(method);
                foreach (var item in _carriers.Where(c => !readable && _users[Owner(c.Key)].Contains(method)).ToArray()) Refuse(item.Key);
                if (!readable) continue;
                foreach (var passed in _flow.Nodes.SelectMany(Passed).ToArray())
                {
                    GameEnum item;
                    if (_carriers.TryGetValue(passed.Key, out item) && passed.Value.Any(n => !n.IsNumber && !IsSame(EnumOf(n), item))) Refuse(passed.Key);
                }
            }
        }
    }

    private static bool IsSame(GameEnum one, GameEnum other) { return one != null && one.WrittenOut == other.WrittenOut; }

    private void Refuse(object carrier)
    {
        _mixed[carrier] = _carriers[carrier];
        _carriers.Remove(carrier);
    }

    private static MemberReference Owner(object carrier)
    {
        var parameter = carrier as ParameterDefinition;
        return parameter == null ? (MemberReference)carrier : (MethodDefinition)parameter.Method;
    }

    // The plain numbers of the plugin an instruction writes to, each with what it may write there.
    private IEnumerable<KeyValuePair<object, FlowNode[]>> Passed(FlowNode node)
    {
        var code = node.At.OpCode.Code;
        var method = node.At.Operand as MethodDefinition;
        var field = node.At.Operand as FieldDefinition;
        if (method != null && code == Code.Ldftn)
            foreach (var parameter in method.Parameters.Where(p => IsCount(p.ParameterType))) yield return Pair(parameter, MethodFlow.Unknown);
        if (code == Code.Call || code == Code.Callvirt || code == Code.Newobj)
        {
            var parameters = ((MethodReference)node.At.Operand).Parameters;
            int first = node.Inputs.Length - parameters.Count;
            for (int i = 0; i < parameters.Count; i++)
            {
                if (method != null && !method.IsVirtual && IsCount(parameters[i].ParameterType)) yield return Pair(method.Parameters[i], node.Inputs[first + i]);
                // Whoever gets the address may write anything.
                foreach (var address in node.Inputs[first + i].Where(n => n.At != null))
                {
                    if (address.At.OpCode.Code == Code.Ldflda || address.At.OpCode.Code == Code.Ldsflda)
                    {
                        if (address.At.Operand is FieldDefinition) yield return Pair(address.At.Operand, MethodFlow.Unknown);
                    }
                    else if (address.At.OpCode.Code == Code.Ldarga || address.At.OpCode.Code == Code.Ldarga_S) yield return Pair(address.At.Operand, MethodFlow.Unknown);
                }
            }
        }
        if (field != null && (code == Code.Stfld || code == Code.Stsfld) && IsCount(field.FieldType)) yield return Pair(field, node.Inputs[node.Inputs.Length - 1]);
        if ((code == Code.Starg || code == Code.Starg_S) && IsCount(((ParameterDefinition)node.At.Operand).ParameterType)) yield return Pair(node.At.Operand, node.Inputs[0]);
        if (code == Code.Ret && node.Inputs.Length == 1 && !_method.IsVirtual && IsCount(_method.ReturnType)) yield return Pair(_method, node.Inputs[0]);
    }

    private static KeyValuePair<object, FlowNode[]> Pair(object target, FlowNode[] nodes) { return new KeyValuePair<object, FlowNode[]>(target, nodes); }

    private static bool IsCount(TypeReference type)
    {
        return type.MetadataType >= MetadataType.SByte && type.MetadataType <= MetadataType.UInt64;
    }

    private GameEnum Carried(object target)
    {
        GameEnum item;
        return target != null && _carriers.TryGetValue(target, out item) ? item : null;
    }

    // ---- Which methods have anything to do with a changed enum ----

    private bool Concerns(MethodDefinition method)
    {
        return Mentions(method) || method.Body.Variables.Any(v => Mentions(v.VariableType))
            || method.Body.Instructions.Any(i => i.Operand is MemberReference && Mentions((MemberReference)i.Operand));
    }

    private bool Mentions(MemberReference member)
    {
        bool result;
        if (member == null) return false;
        if (!_mentions.TryGetValue(member, out result)) _mentions[member] = result = Known(member as TypeReference) != null || Parts(member).Any(Mentions);
        return result;
    }

    private static IEnumerable<MemberReference> Parts(MemberReference member)
    {
        var generic = member as IGenericInstance;
        var arguments = generic == null ? new TypeReference[0] : generic.GenericArguments.ToArray();
        var type = member as TypeReference;
        if (type != null) return type is TypeSpecification ? arguments.Concat(new[] { ((TypeSpecification)type).ElementType }) : arguments;
        var field = member as FieldReference;
        if (field != null) return new[] { field.DeclaringType, field.FieldType };
        var method = member as MethodReference;
        return method == null ? arguments : arguments.Concat(method.Parameters.Select(p => p.ParameterType)).Concat(new[] { method.DeclaringType, method.ReturnType });
    }

    private bool HoldsNumberOf(MethodDefinition method, GameEnum item)
    {
        var mentioned = method.Body.Variables.Select(v => (MemberReference)v.VariableType).Concat(method.Body.Instructions.Select(i => i.Operand as MemberReference)).Concat(new[] { method });
        long now;
        string text;
        return mentioned.Any(m => Names(m, item)) && method.Body.Instructions.Select(i => new FlowNode { At = i })
            .Any(n => item.Find(n.IsNumber ? n.Number : 0, out now, out text) != EnumFate.Same);
    }

    private bool Names(MemberReference member, GameEnum item)
    {
        return Mentions(member) && (Known(member as TypeReference) == item || Parts(member).Any(p => Names(p, item)));
    }

    // ---- Types ----

    private static TypeReference Bare(TypeReference type)
    {
        while (type is IModifierType) type = ((TypeSpecification)type).ElementType;
        return type;
    }

    private GameEnum Known(TypeReference type)
    {
        type = Bare(type);
        GameEnum found;
        if (type == null || type is TypeSpecification || type is GenericParameter || !_enums.TryGetValue(type.FullName, out found)) return null;
        return type.Scope.Name == _scope ? found : null;
    }

    // The type written in a member of a generic type or method, with what the T stands for here.
    private static TypeReference Close(TypeReference type, MemberReference member)
    {
        type = Bare(type);
        var parameter = type as GenericParameter;
        if (parameter != null)
        {
            var owner = (parameter.Type == GenericParameterType.Method ? member : member.DeclaringType) as IGenericInstance;
            return owner != null && parameter.Position < owner.GenericArguments.Count ? owner.GenericArguments[parameter.Position] : type;
        }
        if (type is ByReferenceType) return new ByReferenceType(Close(((ByReferenceType)type).ElementType, member));
        if (type is ArrayType) return new ArrayType(Close(((ArrayType)type).ElementType, member));
        return type;
    }

    private GameEnum EnumOf(FlowNode node)
    {
        if (node.At == null) return null;
        switch (node.At.OpCode.Code)
        {
            case Code.And: case Code.Or: case Code.Xor: case Code.Not: return Combined(node);
            case Code.Ldarg: case Code.Ldarg_S: case Code.Ldarg_0: case Code.Ldarg_1: case Code.Ldarg_2: case Code.Ldarg_3:
                return Carried(Argument(node.At)) ?? Known(TypeOf(node));
            default: return Carried(node.At.Operand) ?? Known(TypeOf(node));
        }
    }

    private TypeReference TypeOf(FlowNode node)
    {
        if (node.At == null) return null;
        var type = node.At.Operand as TypeReference;
        var field = node.At.Operand as FieldReference;
        switch (node.At.OpCode.Code)
        {
            case Code.Ldfld: case Code.Ldsfld: return Close(field.FieldType, field);
            case Code.Ldflda: case Code.Ldsflda: return new ByReferenceType(Close(field.FieldType, field));
            case Code.Call: case Code.Callvirt: return Close(((MethodReference)node.At.Operand).ReturnType, (MethodReference)node.At.Operand);
            case Code.Newobj: return ((MethodReference)node.At.Operand).DeclaringType;
            case Code.Ldarg: case Code.Ldarg_S: case Code.Ldarg_0: case Code.Ldarg_1: case Code.Ldarg_2: case Code.Ldarg_3: return ArgumentType(node.At);
            case Code.Ldarga: case Code.Ldarga_S: return new ByReferenceType(ArgumentType(node.At));
            case Code.Ldloc: case Code.Ldloc_S: case Code.Ldloc_0: case Code.Ldloc_1: case Code.Ldloc_2: case Code.Ldloc_3:
                return MethodFlow.Variable(_method, node.At).VariableType;
            case Code.Ldloca: case Code.Ldloca_S: return new ByReferenceType(MethodFlow.Variable(_method, node.At).VariableType);
            case Code.Newarr: return new ArrayType(type);
            case Code.Ldelema: case Code.Unbox: return new ByReferenceType(type);
            case Code.Unbox_Any: case Code.Ldobj: case Code.Ldelem_Any: case Code.Castclass: case Code.Isinst: return type;
            case Code.Ldelem_I1: case Code.Ldelem_U1: case Code.Ldelem_I2: case Code.Ldelem_U2: case Code.Ldelem_I4: case Code.Ldelem_U4: case Code.Ldelem_I8:
            case Code.Ldind_I1: case Code.Ldind_U1: case Code.Ldind_I2: case Code.Ldind_U2: case Code.Ldind_I4: case Code.Ldind_U4: case Code.Ldind_I8:
            case Code.Ldelem_Ref: case Code.Ldind_Ref:
                return Element(node.Inputs[0]);
            default: return null;
        }
    }

    // Entries put together stay the same enum. In a loop a value may well be made from itself.
    private GameEnum Combined(FlowNode node)
    {
        var seen = new HashSet<FlowNode> { node };
        var open = new Queue<FlowNode>(seen);
        while (open.Count > 0)
            foreach (var part in open.Dequeue().Inputs.SelectMany(i => i).Where(n => !n.IsNumber && n.At != null && seen.Add(n)))
            {
                var code = part.At.OpCode.Code;
                if (code == Code.And || code == Code.Or || code == Code.Xor || code == Code.Not) { open.Enqueue(part); continue; }
                var item = EnumOf(part);
                if (item != null && item.Flags) return item;
            }
        return null;
    }

    // null for the object a method belongs to.
    private ParameterDefinition Argument(Instruction instruction)
    {
        var code = instruction.OpCode.Code;
        if (code < Code.Ldarg_0 || code > Code.Ldarg_3) return instruction.Operand == _method.Body.ThisParameter ? null : (ParameterDefinition)instruction.Operand;
        int index = code - Code.Ldarg_0 - (_method.HasThis ? 1 : 0);
        return index < 0 ? null : _method.Parameters[index];
    }

    private TypeReference ArgumentType(Instruction instruction)
    {
        var parameter = Argument(instruction);
        return parameter == null ? _method.DeclaringType : parameter.ParameterType;
    }

    // What an array holds, or what is behind an address.
    private TypeReference Element(FlowNode[] nodes)
    {
        foreach (var node in nodes)
        {
            var type = Bare(TypeOf(node));
            if (type is ArrayType || type is ByReferenceType || type is PointerType) return ((TypeSpecification)type).ElementType;
        }
        return null;
    }

    private GameEnum EnumIn(FlowNode[] nodes)
    {
        return nodes.Where(n => !n.IsNumber).Select(EnumOf).FirstOrDefault(e => e != null);
    }

    // Every enum the values may be of; null among them for anything else.
    private List<GameEnum> EnumsIn(FlowNode[] nodes) { return nodes.Where(n => !n.IsNumber).Select(EnumOf).Distinct().ToList(); }

    // ---- What every number is used for ----

    private void Read(FlowNode node)
    {
        var inputs = node.Inputs;
        if (inputs.Length == 0) return;
        var at = node.At;
        var code = at.OpCode.Code;
        switch (code)
        {
            case Code.Call: case Code.Callvirt: case Code.Newobj:
                var method = (MethodReference)at.Operand;
                int first = inputs.Length - method.Parameters.Count;
                if (first > 0) Add(inputs[0], null, node);
                for (int i = 0; i < method.Parameters.Count; i++) 
                    Add(inputs[first + i], Known(Close(method.Parameters[i].ParameterType, method)) ?? (method is MethodDefinition ? Carried(method.Parameters[i]) : null), node);
                if (method.Name == "InitializeArray" && inputs.Length == 2) ReadArrayData(inputs[0], inputs[1]);
                return;
            case Code.Stfld: case Code.Stsfld:
                var field = (FieldReference)at.Operand;
                Add(inputs[inputs.Length - 1], Known(Close(field.FieldType, field)) ?? Carried(field), node);
                return;
            case Code.Stloc: case Code.Stloc_S: case Code.Stloc_0: case Code.Stloc_1: case Code.Stloc_2: case Code.Stloc_3:
                Add(inputs[0], Known(MethodFlow.Variable(_method, at).VariableType), node);
                return;
            case Code.Starg: case Code.Starg_S:
                Add(inputs[0], Known(((ParameterDefinition)at.Operand).ParameterType) ?? Carried(at.Operand), node);
                return;
            case Code.Ret:
                Add(inputs[0], Known(_method.ReturnType) ?? Carried(_method), node);
                return;
            case Code.Box:
                Add(inputs[0], Known((TypeReference)at.Operand), node);
                return;
            case Code.Stelem_I1: case Code.Stelem_I2: case Code.Stelem_I4: case Code.Stelem_I8: case Code.Stelem_Any:
                Add(inputs[1], null, node);
                Add(inputs[2], Known(Element(inputs[0])), node);
                return;
            case Code.Stind_I1: case Code.Stind_I2: case Code.Stind_I4: case Code.Stind_I8: case Code.Stobj:
                Add(inputs[1], Known(Element(inputs[0])), node);
                return;
            case Code.And: case Code.Or: case Code.Xor:
                var flags = EnumIn(inputs[0]) ?? EnumIn(inputs[1]);
                foreach (var input in inputs) Add(input, flags != null && flags.Flags ? flags : null, node);
                return;
            case Code.Pop:
                return;
            case Code.Sub:
                // Tells how far an enum is from the first of several entries. What takes the result decides.
                if (EnumIn(inputs[0]) == null) break;
                Add(inputs[0], EnumIn(inputs[0]), node);
                return;
            case Code.Brtrue: case Code.Brtrue_S: case Code.Brfalse: case Code.Brfalse_S:
                var tested = EnumsIn(inputs[0]);
                Add(inputs[0], tested.FirstOrDefault(e => e != null), node);
                if (tested.Any(e => e != null)) CompareWithZero(node, tested);
                return;
            case Code.Switch:
                ReadSwitch(node);
                return;
        }
        if (inputs.Length == 2 && Relation(code) != null) ReadComparison(node);
        else foreach (var input in inputs) Add(input, null, node);
    }

    private void Add(FlowNode[] nodes, GameEnum item, FlowNode by)
    {
        foreach (var node in nodes.Where(n => n.IsNumber))
        {
            List<Use> uses;
            if (!_uses.TryGetValue(node, out uses)) _uses[node] = uses = new List<Use>();
            uses.Add(new Use { Enum = item, By = by });
        }
    }

    // Numbers are held with their sign, so 32 bits without one compare just like 64.
    private static Func<long, long, bool> Relation(Code code)
    {
        switch (code)
        {
            case Code.Beq: case Code.Beq_S: case Code.Ceq: return (a, b) => a == b;
            case Code.Bne_Un: case Code.Bne_Un_S: return (a, b) => a != b;
            case Code.Bgt: case Code.Bgt_S: case Code.Cgt: return (a, b) => a > b;
            case Code.Bgt_Un: case Code.Bgt_Un_S: case Code.Cgt_Un: return (a, b) => (ulong)a > (ulong)b;
            case Code.Bge: case Code.Bge_S: return (a, b) => a >= b;
            case Code.Bge_Un: case Code.Bge_Un_S: return (a, b) => (ulong)a >= (ulong)b;
            case Code.Blt: case Code.Blt_S: case Code.Clt: return (a, b) => a < b;
            case Code.Blt_Un: case Code.Blt_Un_S: case Code.Clt_Un: return (a, b) => (ulong)a < (ulong)b;
            case Code.Ble: case Code.Ble_S: return (a, b) => a <= b;
            case Code.Ble_Un: case Code.Ble_Un_S: return (a, b) => (ulong)a <= (ulong)b;
            default: return null;
        }
    }

    private void ReadComparison(FlowNode node)
    {
        var inputs = node.Inputs;
        var item = EnumIn(inputs[0]) ?? EnumIn(inputs[1]);
        var distance = Distance(inputs[0]);
        if (item == null && distance != null && inputs[1].Length == 1 && inputs[1][0].IsNumber)
        {
            // Several entries in a row: x - first <= count.
            var relation = Relation(node.At.OpCode.Code);
            long limit = inputs[1][0].Number;
            MoveStart(node, distance, EnumIn(distance.Inputs[0]), n => relation(n, limit));
        }
        for (int side = 0; side < 2; side++)
        {
            // A number stands for what it is compared with, or else for what it may be used instead of.
            var others = EnumsIn(inputs[1 - side]);
            if (others.All(e => e == null)) others = EnumsIn(inputs[side]);
            if (others.All(e => e == null)) Add(inputs[side], null, node);
            else foreach (var other in others) Add(inputs[side], other, node);
        }
    }

    // The subtraction, when the nodes are nothing but "an enum minus a number".
    private FlowNode Distance(FlowNode[] nodes)
    {
        var node = nodes.Length == 1 ? nodes[0] : null;
        if (node == null || node.At == null || node.At.OpCode.Code != Code.Sub || EnumIn(node.Inputs[0]) == null) return null;
        return node.Inputs[1].Length == 1 && node.Inputs[1][0].IsNumber ? node : null;
    }

    private void ReadSwitch(FlowNode node)
    {
        var distance = Distance(node.Inputs[0]);
        var item = EnumIn(distance == null ? node.Inputs[0] : distance.Inputs[0]);
        Add(node.Inputs[0], item, node);
        if (item == null) return;
        var targets = ((Instruction[])node.At.Operand).Select(Landing).ToArray();
        var other = Landing(node.At.Next);
        MoveStart(node, distance, item, n => n >= 0 && n < targets.Length ? targets[n] : other);
    }

    private static Instruction Landing(Instruction instruction)
    {
        for (int i = 0; i < 20 && (instruction.OpCode.Code == Code.Br || instruction.OpCode.Code == Code.Br_S); i++) instruction = (Instruction)instruction.Operand;
        return instruction;
    }

    // ---- Changes ----

    private void Decide(FlowNode node, List<Use> uses)
    {
        if (uses.All(u => u.Enum == null)) return;
        long value = node.Number, now = value;
        string text = null;
        var wanted = new HashSet<long>();
        foreach (var item in uses.Select(u => u.Enum).Distinct())
        {
            now = value;
            if (item != null && item.Find(value, out now, out text) == EnumFate.Lost) { Report(item, text); return; }
            wanted.Add(now);
        }
        var known = uses.Select(u => u.Enum).First(e => e != null);
        known.Find(value, out now, out text);
        if (wanted.Count > 1) { Report(known, text + " is also used as another number"); return; }

        var edits = new List<Action>();
        foreach (var use in uses)
        {
            var relation = Relation(use.By.At.OpCode.Code);
            if (relation == null || use.Enum == null) continue;
            bool right = use.By.Inputs[1].Contains(node);
            var other = use.By.Inputs[right ? 0 : 1];
            // For the compiler "> 0" without a sign is the short way to say "not 0".
            if (value == 0 && now != 0 && use.By.At.OpCode.Code == Code.Cgt_Un && right && use.By.Inputs[1].Length == 1)
                edits.Add(() => Differs(use.By.At));
            else if (!use.Enum.Agrees(v => right ? relation(v, value) : relation(value, v), v => right ? relation(v, now) : relation(now, v)))
            {
                // The entries are in another order now. Compare in the old one.
                if (!right || use.By.Inputs[1].Length > 1 || uses.Count > 1) { Report(use.Enum, text + " is compared by an order that has changed"); return; }
                Translate(use.Enum, node.At, use.By.At);
                return;
            }
            // Without an entry of its own a missing value counts as 0. The compiler only checks for it where it compares with 0.
            if (now == 0 && value != 0 && other.Any(IsValueOrDefault)) { Report(use.Enum, text + " is 0 now, like a value that is missing"); return; }
        }
        if (now == value) return;
        _edits.AddRange(edits);
        _edits.Add(() => Load(node.At, now));
        _done.Add(text + " " + value + " -> " + now);
    }

    private static bool IsValueOrDefault(FlowNode node)
    {
        var method = node.At == null ? null : node.At.Operand as MethodReference;
        return method != null && method.Name == "GetValueOrDefault" && method.Parameters.Count == 0;
    }

    private void CompareWithZero(FlowNode node, List<GameEnum> tested)
    {
        long now = 0;
        string text = null;
        var item = tested.First(e => e != null);
        var wanted = new HashSet<long>();
        foreach (var one in tested)
        {
            now = 0;
            if (one != null && one.Find(0, out now, out text) == EnumFate.Lost) { Report(one, text); return; }
            wanted.Add(now);
        }
        item.Find(0, out now, out text);
        if (wanted.Count > 1) { Report(item, text + " is also used as another number"); return; }
        if (now == 0) return;
        var at = node.At;
        bool jumpsWhenEqual = at.OpCode.Code == Code.Brfalse || at.OpCode.Code == Code.Brfalse_S;
        _edits.Add(() =>
        {
            InsertAfter(at, Instruction.Create(jumpsWhenEqual ? OpCodes.Beq : OpCodes.Bne_Un, (Instruction)at.Operand));
            at.OpCode = item.Wide ? OpCodes.Ldc_I8 : OpCodes.Ldc_I4;
            Load(at, now);
        });
        _done.Add(text + " 0 -> " + now);
    }

    // For code that takes several entries at once by their distance from the first one.
    private void MoveStart(FlowNode by, FlowNode distance, GameEnum item, Func<long, object> outcome)
    {
        var start = distance == null ? null : distance.Inputs[1][0];
        long from = start == null ? 0 : start.Number, now;
        string text;
        Func<long, long, object> at = (value, first) => outcome(item.Wide ? value - first : (int)(value - first));
        var taken = item.OldValues.Where(v => !Equals(at(v, from), outcome(-1))).ToArray();
        foreach (long value in taken) if (item.Find(value, out now, out text) == EnumFate.Lost) Report(item, text);
        if (item.Agrees(v => at(v, from), v => at(v, from))) return;
        if (EnumsIn(distance == null ? by.Inputs[0] : distance.Inputs[0]).Count > 1) { Report(item, item.Name + " is compared together with other numbers"); return; }

        bool alone = start != null && _flow.Nodes.Count(n => n.Inputs.Any(i => i.Contains(distance) || i.Contains(start))) == 2;
        foreach (long value in taken)
        {
            item.Find(value, out now, out text);
            long moved = from + now - value;
            if (!alone || !item.Agrees(v => at(v, from), v => at(v, moved))) continue;
            _edits.Add(() => Load(start.At, moved));
            _done.Add(item.Name + " from " + from + " -> from " + moved);
            return;
        }
        if (start != null && !alone) Report(item, item.Name + " is taken apart in an unknown way");
        else Translate(item, start == null ? by.At : start.At, start == null ? null : distance.At);
    }

    private static void Load(Instruction instruction, long value)
    {
        if (instruction.OpCode.Code == Code.Ldc_I8) { instruction.Operand = value; return; }
        instruction.OpCode = OpCodes.Ldc_I4;
        instruction.Operand = (int)value;
    }

    private void InsertAfter(Instruction instruction, Instruction added) { _method.Body.GetILProcessor().InsertAfter(instruction, added); }

    private void Differs(Instruction instruction)
    {
        if (instruction.OpCode.Code == Code.Ceq) return;
        instruction.OpCode = OpCodes.Ceq;
        InsertAfter(instruction, Instruction.Create(OpCodes.Ceq));
        InsertAfter(instruction, Instruction.Create(OpCodes.Ldc_I4_0));
    }

    // Turns the enum on top of the stack back into its old number, so that the code after it can stay as it is.
    private void Translate(GameEnum item, Instruction before, Instruction expectedNext)
    {
        var back = item.Back();
        if (back == null || item.Wide || (expectedNext != null && before.Next != expectedNext))
        {
            Report(item, item.Name + " is compared in a way that cannot be changed");
            return;
        }
        _edits.Add(() =>
        {
            var moved = Instruction.Create(OpCodes.Nop);
            moved.OpCode = before.OpCode;
            moved.Operand = before.Operand;
            InsertAfter(before, moved);
            // Jumps to this place have to go through the translation as well.
            before.OpCode = OpCodes.Call;
            before.Operand = Translator(item, back);
        });
        _done.Add(item.Name + " through its old numbers");
    }

    private MethodDefinition Translator(GameEnum item, Dictionary<long, long> back)
    {
        MethodDefinition method;
        if (_translators.TryGetValue(item.Name, out method)) return method;
        const string space = "XingShu.Runtime", name = "OldEnumNumbers";
        var type = _plugin.GetType(space, name);
        if (type == null)
        {
            type = new TypeDefinition(space, name, TypeAttributes.NotPublic | TypeAttributes.Abstract | TypeAttributes.Sealed | TypeAttributes.BeforeFieldInit, _plugin.TypeSystem.Object);
            _plugin.Types.Add(type);
        }
        method = new MethodDefinition(item.Name.Replace('.', '_').Replace('/', '_'), MethodAttributes.Assembly | MethodAttributes.Static | MethodAttributes.HideBySig, _plugin.TypeSystem.Int32);
        method.Parameters.Add(new ParameterDefinition("value", ParameterAttributes.None, _plugin.TypeSystem.Int32));
        var il = method.Body.GetILProcessor();
        foreach (var pair in back.OrderBy(b => b.Key))
        {
            var next = Instruction.Create(OpCodes.Nop);
            il.Emit(OpCodes.Ldarg_0);
            il.Emit(OpCodes.Ldc_I4, (int)pair.Key);
            il.Emit(OpCodes.Bne_Un, next);
            il.Emit(OpCodes.Ldc_I4, (int)pair.Value);
            il.Emit(OpCodes.Ret);
            il.Append(next);
        }
        // An entry the plugin does not know must not look like one it knows.
        il.Emit(OpCodes.Ldc_I4, int.MinValue);
        il.Emit(OpCodes.Ret);
        method.Body.OptimizeMacros();
        type.Methods.Add(method);
        return _translators[item.Name] = method;
    }

    // Longer arrays of numbers are copied from a block of data in the file.
    private void ReadArrayData(FlowNode[] array, FlowNode[] data)
    {
        var item = Known(Element(array));
        if (item == null) return;
        var field = data.Length == 1 && data[0].At != null ? data[0].At.Operand as FieldDefinition : null;
        if (field == null || field.InitialValue.Length % item.Size != 0) throw new NotSupportedException("Unknown array data");
        var bytes = (byte[])field.InitialValue.Clone();
        int before = _done.Count;
        for (int at = 0; at < bytes.Length; at += item.Size)
        {
            long value = item.ReadNumber(bytes, at), now;
            string text;
            var fate = item.Find(value, out now, out text);
            if (fate == EnumFate.Lost) Report(item, text);
            if (fate != EnumFate.Moved) continue;
            Array.Copy(BitConverter.GetBytes(now), 0, bytes, at, item.Size);
            _done.Add(text + " " + value + " -> " + now);
        }
        if (_done.Count == before) return;
        // Arrays that happen to hold the same bytes share one block, so this one gets its own.
        var token = data[0].At;
        _edits.Add(() =>
        {
            var copy = new FieldDefinition(field.Name + "_" + field.DeclaringType.Fields.Count, field.Attributes, field.FieldType) { InitialValue = bytes };
            field.DeclaringType.Fields.Add(copy);
            token.Operand = copy;
        });
    }
}
