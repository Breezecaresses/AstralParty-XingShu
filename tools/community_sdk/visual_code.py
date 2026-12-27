"""Validate a declarative studio design and emit one editable API 1 plugin."""
import json
import re
import unicodedata

from .project import require


_FIELDS = {
    "label": (), "button": (),
    "toggle": ("key", "default"), "quick": ("key", "default"),
    "slider": ("key", "min", "max", "default"),
    "banner": ("scene", "when"), "badge": ("scene", "when"),
    "hint": ("when", "tone"),
}
# From PanelInk (PlayerPanelShape.cs). Keep the original API 1 defaults and
# byte-identical generated files for all designs without a colour override.
TONES = {"plain": "原色", "gold": "星金", "mint": "增益绿", "orange": "提醒橙"}
INK = {"plain": "#FFFFFF", "gold": "#FFC83D", "mint": "#92F78C", "orange": "#FFB066"}
PLATE = "#332E46"
TAPE = "#4A4460"
_PAGE = ("label", "button", "toggle", "slider")
_EVENTS = {
    "round": ("RoundStarted", "OnRound", "int round"),
    "turn": ("ActionActorChanged", "OnTurn", "long playerId"),
    "skill": ("SkillUsed", "OnSkill", "long playerId, int skill"),
}
_COMPARISONS = {"eq": "==", "gte": ">=", "lte": "<="}

# The wireless symbol and assigned Symbols and Pictographs Extended-A in Unicode 16.
# Older interpreters mark some of these as unassigned, including U+1FAE8.
_EMOJI = re.compile(r"[\U0001f6dc\U0001fa70-\U0001fa7c\U0001fa80-\U0001fa89"
                    r"\U0001fa8f-\U0001fac6\U0001face-\U0001fadc\U0001fadf-\U0001fae9\U0001faf0-\U0001faf8]")


class _RowIssue(ValueError):
    """Keep the CLI diagnostic intact and let the editor select the offending field."""

    def __init__(self, message, section, index, field, guidance):
        super().__init__(message)
        self.section, self.index, self.field = section, index, field
        self.guidance = guidance or message


def _row_check(section, number):
    def check(ok, message, field="", guidance=""):
        if not ok:
            raise _RowIssue(message, section, number - 1, field, guidance)
    return check


def _fields(row, names, where, check=require):
    check(type(row) is dict and row.keys() == set(names), f"{where}字段缺失或含未知字段，请检查设计文件")


def _text(value, where, check):
    check(type(value) is str and 1 <= len(value) <= 80 and value.strip()
          and all(c.isprintable() or (unicodedata.category(c) == "Cn" and _EMOJI.fullmatch(c)) for c in value)
          and "\ufffd" not in value, f"{where}文字应为 1 至 80 个可显示的单行字符", "text")


def _switch(key, switches, where, check, field="when"):
    check(type(key) is str and key in switches, f"{where}引用的开关不存在，请重新选择设置开关或快捷开关", field)


def validate(design):
    """Validate both item shapes and cross-references, without mutating editor state."""
    _fields(design, ("schema", "controls", "rules"), "可视化设计")
    require(type(design["schema"]) is int and design["schema"] == 1, "不支持该设计版本，请使用对应的 SDK")
    controls, rules = design["controls"], design["rules"]
    require(type(controls) is list and type(rules) is list and max(len(controls), len(rules)) <= 32,
            "控件和规则应为列表，各最多 32 项")
    require(controls or rules, "请至少添加一个控件或一条规则")
    keys, switches = set(), set()
    for i, control in enumerate(controls, 1):
        check = _row_check("controls", i)
        where = f"控件 {i} 的"
        kind = control.get("kind") if type(control) is dict else None
        check(type(kind) is str and kind in _FIELDS, where + "类型无效")
        optional = ("tone",) if kind in ("badge", "banner") and "tone" in control else ()
        _fields(control, ("kind", "text", *_FIELDS[kind], *optional), where, check)
        _text(control["text"], where, check)
        if "tone" in control:
            check(type(control["tone"]) is str and control["tone"] in TONES, where + "配色无效", "tone")
        if "key" in control:
            key = control["key"]
            check(type(key) is str and re.fullmatch("[a-z][a-z0-9_]{0,31}", key),
                  where + "配置键须以小写字母开头，仅用小写字母、数字和下划线，最长 32 位", "key")
            check(key not in keys, f"{where}配置键 {key} 重复", "key")
            keys.add(key)
            if kind == "slider":
                message = where + "滑条应使用 -10000 至 10000 的整数，最小值小于最大值，默认值在范围内"
                for field, name, first, last in (("min", "最小值", -10000, 9999),
                                                 ("max", "最大值", -9999, 10000),
                                                 ("default", "默认值", -10000, 10000)):
                    n = control[field]
                    check(type(n) is int and first <= n <= last, message, field,
                          where + name + f"须为 {first} 至 {last} 的整数")
                low, high = control["min"], control["max"]
                check(low < high, message, "max", where + f"最大值须大于最小值 {low}")
                check(low <= control["default"] <= high, message, "default",
                      where + f"默认值须在 {low} 至 {high} 之间")
            else:
                check(type(control["default"]) is bool, where + "开关默认值应为布尔值", "default")
                switches.add(key)
        if "scene" in control:
            check(control["scene"] in ("RoomWait", "HeroSelect")
                  or (kind == "badge" and control["scene"] == "Battle"), where + "显示场景无效", "scene")
    # Providers may depend on a switch later in the layout.
    for i, control in enumerate(controls, 1):
        if control.get("when", "") != "":
            _switch(control["when"], switches, f"控件 {i} ", _row_check("controls", i))
    for i, rule in enumerate(rules, 1):
        check = _row_check("rules", i)
        where = f"规则 {i} 的"
        _fields(rule, ("event", "op", "value", "when", "action", "target", "text"), where, check)
        event, op, value = rule["event"], rule["op"], rule["value"]
        check(type(event) is str and event in _EVENTS, where + "事件尚不支持", "event")
        check(type(op) is str and (op == "any" or (op in _COMPARISONS and event != "turn")
                                  or (op == "every" and event == "round")), where + "条件与事件不匹配", "op")
        # A raw replay or a live SkillUsed notification may explicitly report skill 0.
        minimum = 0 if event == "skill" and op in _COMPARISONS else 1
        check(type(value) is int and minimum <= value <= 2147483647,
              where + f"比较值须为 {minimum} 至 2147483647 的整数", "value")
        if rule["when"] != "":
            _switch(rule["when"], switches, where + "前置条件", check)
        action, text = rule["action"], rule["text"]
        if action in ("info", "warn"):
            check(rule["target"] == "", where + "日志动作不指定目标开关", "target")
            _text(text, where, check)
            placeholder = "{" + event + "}" if event != "turn" else ""
            message = text.replace(placeholder, "") if placeholder else text
            check("{" not in message and "}" not in message,
                  where + ("日志仅允许占位符 " + placeholder if placeholder else "日志不支持占位符"), "text")
        else:
            check(action in ("on", "off", "toggle") and text == "", where + "开关动作无效或含多余的日志文字", "action")
            _switch(rule["target"], switches, where + "操作目标", check, "target")


def _quote(text):
    # Validated printable text excludes C# line separators and unpaired surrogates.
    return json.dumps(text, ensure_ascii=False)


def _units(char):
    # Keep layout estimates independent of the Python interpreter's Unicode tables.
    # Latin and half-width kana occupy one slot, reserve two for other glyphs.
    n = ord(char)
    return 1 if n < 0x250 or 0xff61 <= n <= 0xff9f else 2


_PLAIN_RIBBON = str.maketrans("[]<>", "［］＜＞")


def ribbon_text(kind, text, scene):
    """Same single-line, plain-text caption for the preview and the UBB-enabled host."""
    limit = 64 if kind == "banner" else 16 if kind == "hint" else 8 if scene == "Battle" else 12
    text = text.translate(_PLAIN_RIBBON)
    if kind == "hint":
        # A trailing escape must not quote the closing colour tag or the next mod's UBB.
        text = text.replace("\\", "＼")
    width = 0
    cut = 0
    for i, char in enumerate(text):
        width += _units(char)
        if width <= limit - _units("…"):
            cut = i + 1
        if width > limit:
            return text[:cut].rstrip() + "…"
    return text


def _action(rule):
    action, event = rule["action"], rule["event"]
    if action in ("info", "warn"):
        text = _quote(rule["text"])
        token = "{" + event + "}"
        if token in rule["text"]:
            text += f'.Replace("{token}", {event}.ToString(System.Globalization.CultureInfo.InvariantCulture))'
        return f"context.Log{action.title()}({text});"
    key = rule["target"]
    updated = {"on": "true", "off": "false", "toggle": "!option_" + key}[action]
    return f'Change(ref option_{key}, "{key}", {updated});'


def _handler(event, rules):
    _, name, parameters = _EVENTS[event]
    lines = [f"    private void {name}({parameters})", "    {", "        if (context == null) return;"]
    # Preserve order even when an earlier rule changes a later rule's switch.
    for rule in rules:
        op, value = rule["op"], rule["value"]
        conditions = []
        if op == "every":
            conditions.append(f"round > 0 && round % {value} == 0")
        elif op != "any":
            conditions.append(f"{event} {_COMPARISONS[op]} {value}")
        if rule["when"]:
            conditions.append("option_" + rule["when"])
        prefix = "if (" + " && ".join(conditions) + ") " if conditions else ""
        lines.append("        " + prefix + _action(rule))
    if any(rule["target"] for rule in rules):
        lines.append("        SaveChanges();")
    return "\n".join([*lines, "    }"])


def _colour(hex_rgb):
    channels = [str(int(hex_rgb[i:i + 2], 16)) + "f / 255f" for i in (1, 3, 5)]
    return "new UnityEngine.Color(" + ", ".join(channels) + ")"


def _colours(control):
    tone = control.get("tone", "plain")
    if tone == "plain":
        return ""
    accent = _colour(INK[tone])
    return f", BackgroundColor = {_colour(PLATE)}, BorderColor = {accent}, TextColor = {accent}"


def _registrations(controls):
    """Yield matching initialization and shutdown snippets in stable visual order."""
    for i, control in enumerate(controls, 1):
        kind = control["kind"]
        if kind in _PAGE:
            continue
        if kind == "quick":
            text = _quote(control["text"])
            key = control["key"]
            yield f"""        context.RegisterQuickAction(new XingShuQuickActionSpec
        {{
            Id = Id + ".quick.{key}", Title = {text}, Order = {100 + i},
            IsActive = () => option_{key},
            OnClick = () => {{ Change(ref option_{key}, "{key}", !option_{key}); SaveChanges(); }}
        }});""", None
        elif kind == "hint":
            # Use the host tape and its placement pass. Only our own markup is
            # trusted. A markup literal is shared across monsters and frames.
            caption = ribbon_text(kind, control["text"], "Battle")
            text = _quote(f'[color={INK[control["tone"]]}]{caption}[/color]')
            scope = f'"xingshu:fold:1:" + Id + ".hint.{i}"'
            when = "context != null"
            if control["when"]:
                when += " && option_" + control["when"]
            yield (f"        context.RegisterMonsterHeadBadge({scope}, {100 + i},\n"
                   f"            monster => {when} ? {text} : null);",
                   f"            context.UnregisterMonsterHeadBadge({scope});")
        else:
            text = _quote(ribbon_text(kind, control["text"], control["scene"]))
            provider, args = ("RoomBanner", "scene") if kind == "banner" else ("PlayerCardBadge", "(playerId, scene)")
            scope = f'Id + ".{kind}.{i}"'
            condition = "scene == PlayerCardScene." + control["scene"]
            if control["when"]:
                condition += " && option_" + control["when"]
            # The host queries the provider periodically for every visible card.
            # Reuse the read-only spec instead of allocating one on every poll.
            register = f"""        var spec{i} = new {provider}Spec {{ Text = {text}, Order = {100 + i}{_colours(control)} }};
        context.Register{provider}({scope}, {100 + i}, {args} =>
            {condition} ? spec{i} : null);"""
            yield register, f"            context.Unregister{provider}({scope});"


_CHANGE = """    private void Change(ref bool current, string key, bool value)
    {
        if (context == null || current == value) return;
        context.Config.SetBool(key, value);
        current = value;
        dirty = true;
    }"""


# The host can rebuild or destroy a page while dragging. Use one temporary main-thread
# callback per plugin, never a timer thread, a component on a row or a per-frame UI sync.
_SLIDER_SAVE = """#if !XINGSHU_SIMULATOR
    private bool sliderPending;
    private bool sliderRetry;
    private float sliderDeadline;

    private bool ChangeSlider(ref int current, string key, int value)
    {
        if (context == null || current == value) return false;
        context.Config.SetInt(key, value);
        current = value;
        sliderDeadline = Time.realtimeSinceStartup + 0.25f;
        if (!sliderPending)
        {
            sliderPending = true;
            Canvas.willRenderCanvases += SaveSlidersWhenIdle;
            Application.focusChanged += CheckSliderFocus;
            Application.quitting += FlushSliders;
        }
        return true;
    }

    private void SaveSlidersWhenIdle()
    {
        if (Time.realtimeSinceStartup >= sliderDeadline) FlushSliders();
    }

    private void CheckSliderFocus(bool focused)
    {
        if (!focused) FlushSliders();
    }

    private void CancelSliderSave()
    {
        sliderRetry = false;
        if (!sliderPending) return;
        sliderPending = false;
        Canvas.willRenderCanvases -= SaveSlidersWhenIdle;
        Application.focusChanged -= CheckSliderFocus;
        Application.quitting -= FlushSliders;
    }

    private void FlushSliders()
    {
        if (!sliderPending && !sliderRetry) return;
        CancelSliderSave();
        if (context == null) return;
        try { context.Config.Save(); }
        catch (System.Exception ex)
        {
            // 下一次更改或停用时重试，避免逐帧写入失败。
            sliderRetry = true;
            context.LogWarn("保存滑条设置失败 " + ex.Message);
        }
    }
#endif"""


def _reset(settings):
    lines = ["    private void ResetDefaults()", "    {", "        if (context == null) return;"]
    for setting in settings:
        key = setting["key"]
        lines.append(f'        context.Config.ResetKey("{key}");')
        lines.append(f'        option_{key} = {json.dumps(setting["default"])};')
    if settings:
        lines.extend(["        dirty = true;", "        SaveChanges();"])
    lines.append("    }")
    return "\n".join(lines)


_LAYOUT = """#if !XINGSHU_SIMULATOR
    // 卡片只负责滚动排列，卡片内每行独立拉伸。长文字可分行并缩小字号。
    private static void Place(Component item, float top, float height)
    {
        var row = item.GetComponent<RectTransform>();
        row.anchorMin = new Vector2(0f, 1f);
        row.anchorMax = new Vector2(1f, 1f);
        row.pivot = new Vector2(0.5f, 1f);
        row.anchoredPosition = new Vector2(0f, -top);
        row.sizeDelta = new Vector2(-40f, height);
        var label = item.GetComponentInChildren<UnityEngine.UI.Text>();
        if (label == null) return;
        label.supportRichText = false;
        label.horizontalOverflow = HorizontalWrapMode.Wrap;
        label.resizeTextMaxSize = label.fontSize;
        label.resizeTextMinSize = 10;
        label.resizeTextForBestFit = true;
    }
#endif"""


def _page(controls):
    rows = []
    refresh = []
    y = 16
    for i, control in enumerate(controls, 1):
        kind, text = control["kind"], _quote(control["text"])
        key = control.get("key")
        # Budget for wide glyphs before applying Unity's final text fitting.
        width = sum(map(_units, control["text"]))
        if kind == "slider":
            width += 2 + max(len(str(control["min"])), len(str(control["max"])))
        height = 40 + 22 * ((width - 1) // 28)
        if kind in ("label", "slider"):
            caption = text if kind == "label" else f'{text} + "  " + option_{key}'
            rows.extend([f'        var label{i} = Host.CreateLabel(card, "Label{i}", {caption}, 16,',
                         "            new Color(0.13f, 0.12f, 0.17f), TextAnchor.MiddleLeft, FontStyle.Bold);",
                         f"        Place(label{i}, {y}f, {height}f);"])
            y += height + 4
            if kind == "label":
                continue
            height = 40
            rows.extend([f'        var row{i} = Host.CreateSlider(card, "Slider{i}", {control["min"]}f, '
                         f'{control["max"]}f, option_{key},',
                         '            value =>',
                         '            {',
                         f'                if (ChangeSlider(ref option_{key}, "{key}", (int)value) && label{i} != null)',
                         f'                    label{i}.text = {caption};',
                         '            });',
                         f"        row{i}.wholeNumbers = true;"])
            refresh.extend([f"            if (row{i} != null) row{i}.SetValueWithoutNotify(option_{key});",
                            f"            if (label{i} != null) label{i}.text = {caption};"])
        elif kind == "toggle":
            rows.extend([f'        var row{i} = Host.CreateToggle(card, "Toggle{i}", {text}, option_{key},',
                         f'            value => {{ Change(ref option_{key}, "{key}", value); SaveChanges(); }});'])
            refresh.append(f"            if (row{i} != null) row{i}.SetIsOnWithoutNotify(option_{key});")
        else:
            rows.append(f'        var row{i} = Host.CreateButton(card, "Button{i}", {text}, ResetDefaults);')
        rows.append(f"        Place(row{i}, {y}f, {height}f);")
        y += height + 8
    lines = ["    private void BuildPage(GameObject parent)", "    {", "        if (context == null) return;",
             "#if XINGSHU_SIMULATOR", '        context.LogInfo("已注册设置页，实际布局请进游戏确认");', "#else",
             '        Host.CreatePageScrollContainer(parent, "Main", out var content);',
             f'        var card = Host.CreateCard(content, "Options", {y + 12}f);', *rows]
    if refresh:
        lines.extend(["        refreshPage = () =>", "        {", *refresh, "        };"])
    return "\n".join([*lines, "#endif", "    }"])


def generate(design):
    """Return UTF-8-ready C# source. No compiler, file access or plugin execution."""
    validate(design)
    controls, rules = design["controls"], design["rules"]
    page = [c for c in controls if c["kind"] in _PAGE]
    sync = any(c["kind"] in ("toggle", "slider") for c in page)
    sliders = any(c["kind"] == "slider" for c in page)
    settings = [c for c in controls if "key" in c]
    imports = ["using XingShuRuntime.Engine;"]
    if page:
        imports.extend(["using UnityEngine;", "#if !XINGSHU_SIMULATOR",
                        "using Host = XingShuRuntime.UI.XingShuCenterPluginHost;", "#endif"])
    fields = ["public sealed partial class Plugin : PluginBase", "{",
              "    private IXingShuPluginContext context;"]
    if sync:
        fields.append("    private System.Action refreshPage;")
    if settings:
        fields.append("    private bool dirty;")
    initialize = ["    public override void Initialize(IXingShuPluginContext value)", "    {",
                  "        context = value;", "        OnBeforeSettings();", "        if (context == null) return;"]
    cleanup, methods, reads = [], [], []
    for setting in settings:
        key, default = setting["key"], json.dumps(setting["default"])
        if setting["kind"] == "slider":
            fields.append(f"    private int option_{key};")
            get = f'context.Config.GetInt("{key}", {default})'
            get = f'System.Math.Max({setting["min"]}, System.Math.Min({setting["max"]}, {get}))'
        else:
            fields.append(f"    private bool option_{key};")
            get = f'context.Config.GetBool("{key}", {default})'
        reads.append(f"        option_{key} = {get};")
    if settings:
        initialize.append("        LoadOptions();")
        fields.extend(["", "    private void LoadOptions()", "    {", *reads, "    }"])
        if any(s["kind"] != "slider" for s in settings):
            methods.append(_CHANGE)
        save = ["    private void SaveChanges()", "    {", "        if (!dirty || context == null) return;",
                "        context.Config.Save();", "        dirty = false;"]
        if sliders:
            methods.append(_SLIDER_SAVE)
            save.extend(["#if !XINGSHU_SIMULATOR", "        CancelSliderSave();", "#endif"])
            cleanup.extend(["#if !XINGSHU_SIMULATOR", "            FlushSliders();", "#endif"])
        if sync:
            save.append("        refreshPage?.Invoke();")
        methods.append("\n".join([*save, "    }"]))
        cleanup.append("            dirty = false;")
    if page:
        # SaveChanges synchronizes the latest live page. No need to redraw every frame via onSync.
        initialize.append('        context.RegisterSimplePage(Id + ".settings", Name, Category, Description, 100, BuildPage);')
        if sync:
            cleanup.append("            refreshPage = null;")
        if any(c["kind"] == "button" for c in page):
            methods.append(_reset(settings))
        methods.extend([_page(page), _LAYOUT])
    for registration, undo in _registrations(controls):
        initialize.append(registration)
        if undo:
            cleanup.append(undo)
    for event, (signal, callback, _) in _EVENTS.items():
        matching = [r for r in rules if r["event"] == event]
        if matching:
            initialize.append(f"        context.Events.{signal} += {callback};")
            cleanup.append(f"            context.Events.{signal} -= {callback};")
            methods.append(_handler(event, matching))
    initialize.append("        OnReady();")
    if settings:
        # Older extensions sometimes migrate preferences inside OnReady.
        initialize.extend(["        if (context == null) return;", "        LoadOptions();"])
        if sync:
            initialize.append("        refreshPage?.Invoke();")
    initialize.append("    }")
    shutdown = ["    public override void Shutdown()", "    {", "        if (context == null) return;",
                "        try { OnStopping(); }", "        finally", "        {", *cleanup,
                "            context = null;", "        }", "    }"]
    hooks = "    partial void OnBeforeSettings();\n    partial void OnReady();\n    partial void OnStopping();"
    return "\n\n".join(["\n".join(imports), "\n".join(fields), hooks, "\n".join(initialize),
                        *methods, "\n".join(shutdown)]) + "\n}\n"
