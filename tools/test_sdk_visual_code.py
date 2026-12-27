"""Design contract and generated source checks. No compiler, game or external packages."""
import copy
import re
import unittest

from community_sdk.visual_code import generate, ribbon_text, validate


def rule(**overrides):
    return {"event": "round", "op": "every", "value": 2, "when": "", "action": "info",
            "target": "", "text": "回合 {round}", **overrides}


def design(*controls, rules=()):
    return {"schema": 1, "controls": list(controls), "rules": list(rules)}


TOGGLE = dict(kind="toggle", key="reminder", text="启用提醒", default=True)
QUICK = dict(kind="quick", key="visible", text="显示标记", default=False)
SLIDER = dict(kind="slider", key="amount", text="数量", min=-10, max=20, default=3)
BANNER = dict(kind="banner", text="记得确认地图", scene="HeroSelect", when="reminder")
BADGE = dict(kind="badge", text="队员", scene="Battle", when="visible")
LABEL = dict(kind="label", text="显示设置")
BUTTON = dict(kind="button", text="恢复默认")


class VisualSchemaTests(unittest.TestCase):
    def reject(self, data):
        with self.subTest(data=data), self.assertRaisesRegex(ValueError, "[一-鿿]"):
            generate(data)

    def test_strict_schema_and_row_shapes(self):
        valid = design(QUICK, rules=[rule()])
        for data in (None, {}, [], design(), dict(valid, schema=True), dict(valid, schema=1.0),
                     dict(valid, schema=2), dict(valid, future="field"), dict(valid, rules={}),
                     dict(valid, controls=()), design(None), design({"kind": []}), design(dict(LABEL, key="x")),
                     design(dict(LABEL, kind="missing")), design(rules=[[]]), design(rules=[rule(extra=2)])):
            self.reject(data)
        for row in (TOGGLE, QUICK, SLIDER, LABEL, BUTTON, BADGE, BANNER, rule()):
            for key in row:
                data = {k: v for k, v in row.items() if k != key}
                self.reject(design(rules=[data]) if "event" in row else design(data))

    def test_limits_and_deterministic_generation(self):
        full = design(*([dict(LABEL, text="星" * 80)] * 32), rules=[rule()] * 32)
        expected = copy.deepcopy(full)
        self.assertIsNone(validate(full))
        code = generate(full)
        self.assertEqual(full, expected)
        self.assertEqual(generate(expected), code)
        self.assertEqual(code.count("Host.CreateLabel("), 32)
        self.assertEqual(code.count("context.LogInfo(\"回合"), 32)
        self.reject(design(*([LABEL] * 33)))
        self.reject(design(rules=[rule()] * 33))

    def test_row_issues_keep_existing_diagnostics_and_identify_the_editable_field(self):
        for data, target, message in (
            (design(LABEL, dict(SLIDER, default="-")), ("controls", 1, "default"), "控件 2 的滑条应使用"),
            (design(dict(SLIDER, min=-10001)), ("controls", 0, "min"), "控件 1 的滑条应使用"),
            (design(dict(SLIDER, min=10000)), ("controls", 0, "min"), "控件 1 的滑条应使用"),
            (design(dict(SLIDER, max=-10000)), ("controls", 0, "max"), "控件 1 的滑条应使用"),
            (design(dict(SLIDER, min=20)), ("controls", 0, "max"), "控件 1 的滑条应使用"),
            (design(BANNER), ("controls", 0, "when"), "控件 1 引用的开关不存在"),
            (design(rules=[rule(), rule(text="{skill}")]), ("rules", 1, "text"), "规则 2 的日志仅允许占位符 {round}"),
            (design(rules=[rule(value="-")]), ("rules", 0, "value"), "规则 1 的比较值须为"),
            (design(rules=[rule(action="on", target="absent", text="")]), ("rules", 0, "target"),
             "规则 1 的操作目标引用的开关不存在"),
        ):
            expected = copy.deepcopy(data)
            with self.subTest(target=target), self.assertRaises(ValueError) as caught:
                validate(data)
            exc = caught.exception
            self.assertTrue(str(exc).startswith(message), str(exc))
            self.assertEqual((exc.section, exc.index, exc.field), target)
            self.assertEqual(data, expected)

    def test_keys_are_unique_across_types_and_ascii_only(self):
        for key in ("", "a" * 33, "空", "Ａbc", "a.b", "A", "1a", "_test", "a;}", "a\n", [], None):
            self.reject(design(dict(QUICK, key=key)))
        for other in (QUICK, TOGGLE, SLIDER):
            self.reject(design(TOGGLE, dict(other, key="reminder")))
        code = generate(design(dict(QUICK, key="class"), dict(TOGGLE, key="a" * 32)))
        self.assertIn("option_class", code)

    def test_slider_and_boolean_types(self):
        for v in (1, 0, "true", None, [], {}, 0.1):
            self.reject(design(dict(QUICK, default=v)))
            self.reject(design(dict(TOGGLE, default=v)))
        for key in ("min", "default", "max"):
            for v in (True, 1.0, "1", None, float("nan")):
                self.reject(design({**SLIDER, key: v}))
        for row in (dict(min=20), dict(min=21), dict(min=-10001), dict(max=10001),
                    dict(default=-11), dict(default=21)):
            self.reject(design(dict(SLIDER, **row)))
        for v in (-10000, 10000):
            validate(design(dict(SLIDER, min=-10000, max=10000, default=v)))

    def test_text_validation_never_passes_csharp_line_terminators(self):
        for value in ("", " ", "\0", "x\n", "\r", "\u0085", "\u2028", "\u2029", "\u202e",
                      "\ud800", "\ufffd", "\ufeff", "\ufdd0", "\U0001fffe", "\u200b",
                      "x" * 81, 3, False, [], None):
            self.reject(design(dict(LABEL, text=value)))
            self.reject(design(rules=[rule(text=value)]))

    def test_explicit_emoji_are_readable_on_older_unicode_tables(self):
        text = "🫨🛜🩷🫸"
        code = generate(design(dict(LABEL, text=text), rules=[rule(text=text)]))
        self.assertEqual(code.count(text), 2)

    def test_forward_references_and_scenes(self):
        validate(design(BANNER, BADGE, TOGGLE, QUICK, rules=[rule(when="visible")]))
        for row in (dict(BANNER, scene="Battle"), dict(BADGE, scene=[]), dict(BANNER, scene="RoomWait;"),
                    dict(BADGE, when="amount"), dict(BANNER, when=None), dict(BADGE, when="deleted")):
            self.reject(design(row, QUICK, TOGGLE, SLIDER))

    def test_events_operators_and_bounds(self):
        for invalid in (rule(event="map"), rule(event=[]), rule(op=[]), rule(op="=="),
                        rule(event="turn", op="eq", text="事件"), rule(event="skill", text="技能")):
            self.reject(design(rules=[invalid]))
        for value in (0, -1, 2147483648, 1.0, True, "2", []):
            self.reject(design(rules=[rule(value=value)]))
        for op in ("any", "eq", "lte", "gte"):
            for event in ("round", "skill"):
                validate(design(rules=[rule(event=event, op=op, value=2147483647, text="事件")]))

    def test_explicit_skill_zero_is_not_a_zero_round_interval(self):
        from community_sdk.visual_project import preview_step

        for op, comparison in (("eq", "=="), ("lte", "<="), ("gte", ">=")):
            row = rule(event="skill", op=op, value=0, text="技能 {skill}")
            data = design(rules=[row])
            self.assertIn(f"if (skill {comparison} 0)", generate(data))
            self.assertIn("技能 0", preview_step(data, "skill", 0, {})[1][0])
            self.assertEqual(bool(preview_step(data, "skill", 1, {})[1]), op == "gte")
            for value in (False, -1, 0.0, "0"):
                self.reject(design(rules=[dict(row, value=value)]))
        for op in ("eq", "every", "any", "lte", "gte"):
            self.reject(design(rules=[rule(op=op, value=0)]))

    def test_log_tokens_and_switch_targets(self):
        for invalid in (rule(text="{skill}"), rule(text="{actor}"), rule(text="}"), rule(text="{{round}}"),
                        rule(event="turn", op="any", text="{turn}"), rule(event="skill", op="eq"),
                        rule(action=[]), rule(action="print"), rule(target="visible"), rule(when=[]),
                        rule(when="amount"), rule(action="toggle", target="visible"), rule(action="on", text=""),
                        rule(action="off", text="", target="amount"), rule(action="on", text="", target={})):
            self.reject(design(QUICK, SLIDER, rules=[invalid]))


class GeneratedPluginTests(unittest.TestCase):
    def test_fixed_width_layout_across_unicode_database_versions(self):
        # U+2630 was neutral in Unicode 14, wide in Unicode 16.
        label = dict(LABEL, text="☰" + "设置" * 6 + "常1")
        self.assertIn("Place(label1, 16f, 62f);", generate(design(label)))
        self.assertIn("Place(label1, 16f, 40f);", generate(design(dict(label, text="A" * 28))))
        self.assertIn("Place(label1, 16f, 62f);", generate(design(dict(SLIDER, text="A" * 28))))

    def test_ribbon_plain_text_and_host_specific_single_line_limits(self):
        text = "[b]X[/b]<font>"
        rows = [dict(BANNER, when="", text=text), dict(BADGE, when="", text="队员" * 40),
                dict(BADGE, scene="RoomWait", when="", text="队员" * 40), dict(LABEL, text=text)]
        before = copy.deepcopy(rows)
        code = generate(design(*rows))
        self.assertEqual(rows, before)
        self.assertIn('RoomBannerSpec { Text = "［b］X［/b］＜font＞"', code)
        self.assertIn('PlayerCardBadgeSpec { Text = "队员队…"', code)
        self.assertIn('PlayerCardBadgeSpec { Text = "队员队员队…"', code)
        self.assertIn(f'"Label1", "{text}"', code)
        for kind, scene, width in (("badge", "Battle", 8), ("badge", "HeroSelect", 12),
                                   ("banner", "RoomWait", 64)):
            with self.subTest(scene=scene):
                at_limit = "A" * width
                self.assertEqual(ribbon_text(kind, at_limit, scene), at_limit)
                self.assertEqual(ribbon_text(kind, at_limit + "A", scene), at_limit[:-2] + "…")
                self.assertEqual(ribbon_text(kind, "🚀" * 80, scene), "🚀" * (width // 2 - 1) + "…")

    def test_migration_precedes_cache_and_legacy_on_ready_writes_are_reloaded(self):
        code = generate(design(TOGGLE, QUICK, SLIDER, BANNER))
        init = code.split("public override void Initialize", 1)[1].split("\n    }", 1)[0]
        self.assertIn("partial void OnBeforeSettings();", code)
        self.assertEqual(init.count("LoadOptions();"), 2)
        self.assertLess(init.index("context = value;"), init.index("OnBeforeSettings();"))
        self.assertLess(init.index("OnBeforeSettings();"), init.index("LoadOptions();"))
        self.assertLess(init.index("LoadOptions();"), init.index("RegisterSimplePage"))
        self.assertLess(init.index("OnReady();"), init.rindex("LoadOptions();"))
        self.assertLess(init.rindex("LoadOptions();"), init.index("refreshPage?.Invoke();"))
        self.assertIn('option_reminder = context.Config.GetBool("reminder", true);', code)
        self.assertIn('context.Config.GetInt("amount", 3)', code)
        bare = generate(design(rules=[rule()]))
        self.assertIn("partial void OnBeforeSettings();", bare)
        self.assertNotIn("LoadOptions", bare)

    def test_slider_callbacks_batch_disk_writes_and_release_hooks(self):
        code = generate(design(TOGGLE, SLIDER, dict(SLIDER, key="other"), BUTTON))
        rows = re.findall(r"Host.CreateSlider\(.*?\n            }\);", code, re.S)
        self.assertEqual(len(rows), 2)
        for i, callback in enumerate(rows, 2):
            self.assertIn("ChangeSlider(ref option_", callback)
            self.assertIn(f"label{i}.text =", callback)
            self.assertNotIn("Save", callback)
            self.assertNotIn("refreshPage", callback)
        change = code.split("private bool ChangeSlider", 1)[1].split("\n    }", 1)[0]
        self.assertIn("context.Config.SetInt(key, value);", change)
        self.assertNotIn("Config.Save()", change)
        self.assertLess(change.index("sliderDeadline ="), change.index("if (!sliderPending)"))
        self.assertIn("if (Time.realtimeSinceStartup >= sliderDeadline) FlushSliders();", code)
        for event, handler in (("Canvas.willRenderCanvases", "SaveSlidersWhenIdle"),
                               ("Application.focusChanged", "CheckSliderFocus"),
                               ("Application.quitting", "FlushSliders")):
            self.assertEqual(code.count(f"{event} += {handler};"), 1)
            self.assertEqual(code.count(f"{event} -= {handler};"), 1)
        flush = code.split("private void FlushSliders()", 1)[1].split("\n    }", 1)[0]
        self.assertLess(flush.index("CancelSliderSave();"), flush.index("Config.Save()"))
        self.assertIn("sliderRetry = true;", flush)
        self.assertIn("if (!sliderPending && !sliderRetry) return;", flush)
        save = code.split("private void SaveChanges()", 1)[1].split("\n    }", 1)[0]
        self.assertLess(save.index("Config.Save()"), save.index("CancelSliderSave();"))
        stop = code.split("public override void Shutdown()", 1)[1]
        self.assertLess(stop.index("finally"), stop.index("FlushSliders();"))
        self.assertLess(stop.index("FlushSliders();"), stop.index("context = null;"))
        # The offline stubs have neither the render events nor real Unity sliders.
        simulated = re.sub(r"#if !XINGSHU_SIMULATOR.*?#endif|#else.*?#endif", "", code, flags=re.S)
        for generated in (simulated, generate(design(TOGGLE, BUTTON))):
            for word in ("FlushSliders", "ChangeSlider", "Canvas.", "Application.", "Time."):
                self.assertNotIn(word, generated)

    def test_generated_quotes_are_data_in_all_user_controlled_literals(self):
        payload = '计数"; context.LogError("oops"); // \\u000a 🚀'
        rows = [dict(row, text=payload) for row in (TOGGLE, QUICK, SLIDER, LABEL, BUTTON, BADGE, BANNER)]
        code = generate(design(*rows, rules=[rule(text=payload)]))
        self.assertIn('计数\\"; context.LogError(\\"oops\\"); // \\\\u000a 🚀', code)
        non_literals = re.sub(r'"(?:[^"\\\n]|\\.)*"', "", code)
        self.assertNotIn("context.LogError", non_literals)
        self.assertNotIn('"', non_literals)
        self.assertNotIn("u000a", non_literals)

    def test_only_real_events_subscribed_once_and_unsubscribed(self):
        code = generate(design(rules=[rule(), rule(op="any"), rule(event="turn", op="any", text="行动"),
                                      rule(event="skill", op="gte", value=101, action="warn", text="技能 {skill}")]))
        for event, handler in (("RoundStarted", "OnRound"), ("ActionActorChanged", "OnTurn"), ("SkillUsed", "OnSkill")):
            self.assertEqual(code.count(f"context.Events.{event} += {handler};"), 1)
            self.assertEqual(code.count(f"context.Events.{event} -= {handler};"), 1)
        self.assertIn("round > 0 && round % 2 == 0", code)
        self.assertIn('skill >= 101) context.LogWarn("技能 {skill}".Replace("{skill}"', code)
        self.assertNotIn("MapEventTriggered", code)
        self.assertEqual(code.count("playerId"), 2)  # Only in the method signatures.
        self.assertNotIn("UnityEngine", code)
        self.assertNotIn("SaveChanges", code)

    def test_rule_order_and_one_commit_per_event(self):
        rows = [rule(op="lte", action=op, target="visible", text="") for op in ("on", "toggle", "off")]
        rows.insert(1, rule(op="eq", when="visible", text="{round} / {round}"))
        code = generate(design(QUICK, rules=rows))
        start = code.index("private void OnRound")
        handler = code[start:code.index("public override void Shutdown")]
        snippets = ['round <= 2) Change(ref option_visible, "visible", true)',
                    'round == 2 && option_visible) context.LogInfo("{round} / {round}".Replace',
                    '"visible", !option_visible)', '"visible", false)', "SaveChanges();"]
        offsets = [handler.index(s) for s in snippets]
        self.assertEqual(offsets, sorted(offsets))
        self.assertEqual(handler.count("SaveChanges();"), 1)

    def test_settings_restore_defaults_and_keep_page_synced(self):
        code = generate(design(LABEL, QUICK, TOGGLE, SLIDER, BUTTON, rules=[
            rule(action="toggle", target="reminder", text="")]))
        for key in ("visible", "amount", "reminder"):
            self.assertIn(f'context.Config.ResetKey("{key}")', code)
        for text in ('GetBool("reminder", true)', 'GetBool("visible", false)', 'GetInt("amount", 3)',
                     "SetBool(key, value)", "SetInt(key, value)", "SetIsOnWithoutNotify(option_reminder)",
                     "SetValueWithoutNotify(option_amount)", "context.Config.Save()", "refreshPage = null;",
                     "wholeNumbers = true;", "ResetDefaults);", "refreshPage?.Invoke()"):
            self.assertIn(text, code)
        self.assertIn("#if XINGSHU_SIMULATOR", code)
        self.assertIn("#if !XINGSHU_SIMULATOR", code)
        self.assertNotIn("XingShuUIFactory", code)

    def test_page_layout_fits_all_rows_and_long_text(self):
        code = generate(design(dict(LABEL, text="很长" * 40), SLIDER, TOGGLE, BUTTON))
        positions = [(int(y), int(h)) for y, h in re.findall(r"Place\(\w+, (\d+)f, (\d+)f\);", code)]
        self.assertEqual(len(positions), 5)
        self.assertGreater(positions[0][1], 40)
        bottom = 0
        for y, h in positions:
            self.assertGreaterEqual(y, bottom)
            bottom = y + h
        self.assertIn(f'CreateCard(content, "Options", {bottom + 20}f)', code)

    def test_scoped_bindings_and_extension_hooks(self):
        code = generate(design(dict(BANNER, when="visible"), BADGE, QUICK))
        self.assertNotIn("UnityEngine", code)
        self.assertIn("public sealed partial class Plugin : PluginBase", code)
        self.assertIn("private IXingShuPluginContext context;", code)
        self.assertIn("partial void OnReady();", code)
        self.assertIn("partial void OnStopping();", code)
        self.assertIn("scene == PlayerCardScene.Battle && option_visible", code)
        self.assertIn("scene == PlayerCardScene.HeroSelect && option_visible", code)
        self.assertLess(code.index('GetBool("visible"'), code.index("RegisterRoomBanner"))
        self.assertLess(code.index("RegisterQuickAction"), code.rindex("OnReady();"))
        self.assertIn("try { OnStopping(); }\n        finally", code)
        for name in ("RoomBanner", "PlayerCardBadge"):
            scope = re.search(fr"context.Register{name}\(([^,]+),", code)[1]
            self.assertLess(code.index(f"new {name}Spec"), code.index(f"context.Register{name}"))
            self.assertIn(f"context.Unregister{name}({scope});", code)
        self.assertLess(code.index("UnregisterPlayerCardBadge"), code.index("context = null;"))


if __name__ == "__main__":
    unittest.main()
