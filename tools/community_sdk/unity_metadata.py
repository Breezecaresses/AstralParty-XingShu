"""Augment SDK-owned /refonly templates from the selected player's managed references."""
from collections import defaultdict
from dataclasses import dataclass, field
import re

from . import game_references as game, ui_contracts as ui
from .managed_signatures import Metadata, Type
from .project import require, sha
from .visual_store import read


@dataclass
class Plan:
    sources: dict = field(default_factory=dict)
    counts: dict = field(default_factory=dict)
    symbols: dict = field(default_factory=dict)


# These patterns describe the fixed layout of our own templates only. Never parse the user's C#.
_TOP = re.compile(r"^namespace (UnityEngine[\w.]*)$|^    public (?:abstract |sealed |static )*"
                  r"(class|struct|enum) (\w+)\b", re.M)
_CLOSE = re.compile(r"^    }$", re.M)
_MEMBER = re.compile(r"^        (?:public|internal|private|protected) (.*)$", re.M)
_SKIP = {"Awake", "Start", "Update", "LateUpdate", "FixedUpdate", "Reset", "Finalize", "GetType",
         "MemberwiseClone", "Invoke", "BeginInvoke", "EndInvoke", "GetHashCode", "Equals", "ToString",
         "Item", "value__"}
_CORE = "UnityEngine.CoreModule"


def _templates(modules):
    sources, known = {}, {}
    for module in modules:
        text = read(ui.DIRECTORY / (module + ".cs"), 64 << 10).decode("utf-8-sig").replace("\r\n", "\n")
        sources[module] = text
        namespace = None
        for match in _TOP.finditer(text):
            ns, kind, name = match.groups()
            if ns:
                namespace = ns
                continue
            if not namespace:
                continue
            declared = set()
            offset = None
            if kind != "enum":
                end = _CLOSE.search(text, match.end())
                require(end, "无法识别 SDK 类型边界")
                offset = end.start()
                for line in _MEMBER.findall(text, match.end(), offset):
                    head = re.split(r"[(;{=]", line, maxsplit=1)[0].strip()
                    declared.add(head.split()[-1].split("<")[0])
            known[Type(module, namespace+"."+name)] = kind, offset, declared
    return sources, known


def _identifier(name):
    # The reader permits only plain ASCII identifiers. Escape even reserved C# words.
    return "@"+name


def _spell(t):
    name = "global::"+".".join(map(_identifier, t.name.split("."))) if t.assembly else t.name
    return name + ("[]" if t.array else "")


def _members(owner, rows, declared, allowed):
    """Only emit complete, non-conflicting groups. A witnessed setter doesn't imply a getter."""
    groups = defaultdict(list)
    for row in rows:
        # The host references a 3-argument GetRect, but the available independent
        # reference exposes only the overload with an additional GUILayoutOption[].
        if owner.name == "UnityEngine.GUILayoutUtility" and row.name == "GetRect" and len(row.args) == 3:
            continue
        prop = row.name.startswith(("get_", "set_"))
        name = row.name[4:] if prop else row.name
        # A caller may be invoking a protected base implementation of a Unity callback.
        if (not name or name in declared or name in _SKIP or name == owner.name.split(".")[-1]
                or name.startswith(("op_", "add_", "remove_", "raise_", "On"))):
            continue
        groups[name].append((row, prop))
    for name in sorted(groups):
        group = groups[name]
        if len({prop for _, prop in group}) != 1:
            continue
        if group[0][1]:
            types, access = set(), set()
            for row, _ in group:
                if row.name.startswith("get_") and not row.args and row.result.name != "void":
                    types.add((row.static, row.result))
                    access.add("get")
                elif row.name.startswith("set_") and len(row.args) == 1 and row.result.name == "void":
                    types.add((row.static, row.args[0]))
                    access.add("set")
                else:
                    break
            else:
                if len(types) == 1:
                    static, typ = types.pop()
                    if allowed(typ):
                        body = " ".join(a+" => throw null;" for a in sorted(access))
                        yield ("static " if static else "")+f"{_spell(typ)} {_identifier(name)} {{ {body} }}"
            continue
        overloads = defaultdict(set)
        for row, _ in group:
            overloads[tuple(map(_spell, row.args))].add(row)
        for args, choices in sorted(overloads.items()):
            if len(choices) != 1:
                continue
            method = next(iter(choices))
            if all(allowed(t) for t in (method.result, *method.args)):
                params = ", ".join(f"{typ} arg{i}" for i, typ in enumerate(args))
                prefix = "static " if method.static else ""
                yield f"{prefix}{_spell(method.result)} {_identifier(name)}({params}) => throw null;"


def _render(modules, core, calls, fields=()):
    sources, known = _templates(modules)
    owners, kinds, identities = defaultdict(set), defaultdict(set), defaultdict(set)

    def observe(t):
        if t.assembly:
            kinds[Type(t.assembly, t.name)].add(t.value)
            identities[t.name].add(t.assembly)

    for t in fields:
        observe(t)
    for row in calls:
        owners[row.owner].add(row)
        identities[row.owner.name].add(row.owner.assembly)
        for t in (row.result, *row.args):
            observe(t)
    for t in known:
        identities[t.name].add(t.assembly)
    plan = Plan()
    symbols = defaultdict(set)
    for module in modules:
        visible = {module}
        if module in ui.MODULES:
            visible.update(ui.MODULES[:ui.MODULES.index(module)])
        if module == ui._TEXTURE:
            visible.add(ui._REQUEST)

        def allowed(t):
            if not t.assembly:
                return True
            if t.assembly == _CORE:
                return t.name in core
            key = Type(t.assembly, t.name)
            return (t.assembly in visible and key in known and len(identities[t.name]) == 1
                    and t.value == (known[key][0] not in ("class", "opaque")))

        inserts, count = defaultdict(list), 0
        types = sorted((k for k in owners if k.assembly == module and k.name not in core
                        and len(identities[k.name]) == 1), key=lambda k: k.name)
        # A MemberRef owner alone says nothing about class vs struct. For new instance
        # types require an independent CLASS signature. No inferred base or public ctor.
        # Resolve self-returning properties and references between these new classes.
        for owner in types:
            if owner in known or kinds[owner] != {False} or re.match(r"I[A-Z]", owner.name.split(".")[-1]):
                continue
            known[owner] = "opaque", None, set()
            if not any(_members(owner, owners[owner], set(), allowed)):
                del known[owner]
        for owner in types:
            namespace, _, simple = owner.name.rpartition(".")
            kind, offset, declared = known.get(owner, (None, None, set()))
            if kind == "enum":
                continue
            rows = owners[owner]
            if kind is None and (re.match(r"I[A-Z]", simple) or kinds[owner]
                                 or not all(row.static for row in rows)):
                continue
            members = ["        public "+m+"\n" for m in _members(owner, rows, declared, allowed)]
            if not members:
                continue
            count += len(members)
            if offset is not None:
                inserts[offset].extend(members)
            else:
                ns = ".".join(map(_identifier, namespace.split(".")))
                modifier = "static " if kind is None else ""
                ctor = "" if kind is None else f"        internal @{simple}() {{ }}\n"
                inserts[len(sources[module])].append(
                    f"\nnamespace {ns}\n{{\n    public {modifier}class @{simple}\n    {{\n"
                    + ctor + "".join(members) + "    }\n}\n")
                symbols[simple].add(module)
        if count:
            source = sources[module]
            for offset, lines in sorted(inserts.items(), reverse=True):
                source = source[:offset]+"".join(lines)+source[offset:]
            require(len(source) <= 256 << 10, "本机声明过大")
            plan.sources[module] = source
            plan.counts[module] = count
    plan.symbols = {name: next(iter(matches)) for name, matches in symbols.items() if len(matches) == 1}
    return plan


def project(selected):
    """Best effort, only for the automatic, version-matched snapshot. No global or disk cache."""
    if not ui._matches(selected) or sha(selected.images[game._ADDRESS]) != ui._GAME:
        return Plan()
    modules = (ui.MODULES if ui.available(selected) else ()) + ui.extensions(selected)
    if not modules:
        return Plan()
    try:
        core = set(Metadata(selected.images[_CORE+".dll"], _CORE).public_types())
        calls, fields = set(), set()
        for filename, image in selected.images.items():
            if filename not in game._ALLOWED or filename.startswith(("System.", "UnityEngine.", "netstandard.",
                                                                    "mscorlib.")):
                continue
            try:
                md = Metadata(image, filename[:-4])
                refs = md.references(modules)
                local = set()
                for call in md.calls(modules, refs):
                    local.add(call)
                    require(len(local) <= 4096, "本机调用记录过多")
                local_fields = set()
                for typ in md.field_types(refs):
                    local_fields.add(typ)
                    require(len(local_fields) <= 4096, "本机字段类型过多")
            except ValueError:
                continue
            calls.update(local)
            fields.update(local_fields)
            require(len(calls) <= 8192 and len(fields) <= 8192, "本机调用记录过多")
        return _render(modules, core, calls, fields) if calls else Plan()
    except (ValueError, OSError):
        return Plan()
