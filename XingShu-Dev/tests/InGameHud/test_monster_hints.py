"""Contracts for the HUD paths shared by both players' game clients. No SDK or game process."""
import itertools
from pathlib import Path
import re
import unittest

ROOT = Path(__file__).resolve().parents[2] / "src/XingShu.Runtime/XingShuRuntime"


def read(path):
    return (ROOT / path).read_text(encoding="utf-8-sig")


MODEL = read("Engine/MonsterBadgeModel.cs")
VIEW = read("Engine/MonsterBadgeView.cs")
LAYOUT = read("Engine/MonsterBadgeLayout.cs")
HOST = read("Engine/MonsterHeadBadgeHost.cs")
WORDS = read("Engine/MonsterBadgeWords.cs")
TARGET = read("Targeting/MonsterTargetRuntime.cs")
HIT = read("Utilities/MonsterHitRules.cs")
KILL = read("Utilities/MonsterKillProbability.cs")


class RoutePaperTests(unittest.TestCase):
    def test_target_only_can_render_without_any_neighbour(self):
        self.assertIn("Hint.Visible || !string.IsNullOrEmpty(Route)", MODEL)
        self.assertIn("badge.Hint = row.Hint", TARGET)
        self.assertIn("badge.Route = row.Action", TARGET)
        self.assertIn("badge.Walk = row.Walk", TARGET)
        self.assertIn("!model.Hint.SameAs(last.Hint)", VIEW)
        self.assertIn("!model.Walk.SameAs(last.Walk)", VIEW)
        for key in ("Kind", "Count", "Distance"):
            self.assertIn(key + " != other." + key, MODEL)
        self.assertIn("this[i].SameAs(other[i])", MODEL)
        for key in ("Avatar", "Tile", "Me"):
            self.assertIn(key + " == other." + key, MODEL)

    def test_in_game_help_explains_the_live_indicators(self):
        primary = read("UI/XingShuMonsterActionView.cs")
        for page in [primary, read("UI/XingShuMonsterTargetView.cs")]:
            self.assertNotIn("最大10格", page)
            self.assertIn("投骰后按剩余步数更新", page)
            self.assertNotIn("席位号", page)
            self.assertIn("头像表示索敌目标", page)
            self.assertNotIn("靠近只表示方向", page)
        # The strip shows a head as well: that of the monster itself.
        for term in ("怪物名右侧的头像表示索敌目标", "红底表示对你有威胁", "同格头像并排", "不同候选分格排列", "“提示”按钮", "收起", "恢复"):
            self.assertIn(term, primary)

    def test_portrait_loading_waits_for_all_candidates_without_seat_fallback(self):
        self.assertIn("GetCharacterHeadUrl()", TARGET)
        self.assertNotIn("new GLoader(", VIEW)
        self.assertNotIn("GetNick(", VIEW + LAYOUT)
        self.assertIn("string.IsNullOrEmpty(this[i].Avatar)", MODEL)
        # While one of them is on its way there is no paper with targets at all.
        missing = VIEW.split("private int Missing(", 1)[1].split("private static bool SameFaces(", 1)[0]
        self.assertIn("if (PlayerHeadFigure.Get(hint[i].Avatar) == null) missing++", missing)
        self.assertIn("Time.unscaledTime - _facesFrom < PatientSeconds ? -1 : missing", missing)
        self.assertIn("bool shows = _model.Hint.Visible && missing >= 0;", VIEW)
        self.assertIn("missing != _missing", VIEW)

    def test_action_words_remain_exclusively_in_the_detail_view(self):
        labels = dict(re.findall(r'MonsterRouteKind\.(\w+) => "([^"]+)"', MODEL))
        self.assertEqual(labels, {
            "Approach": "靠近", "Reachable": "挑战", "Together": "挑战", "PassBy": "途经",
            "AfterBattle": "战后移动", "Candidates": "候选", "Random": "随机选路",
        })
        self.assertIn('hint.CanChallenge ? "预计挑战" : hint.Label', TARGET)
        for obsolete in ("hint.Label", "hint.CanChallenge"):
            self.assertNotIn(obsolete, VIEW + LAYOUT)
        drawn = LAYOUT + VIEW.split("---- how it is drawn", 1)[1].split("---- what it says under the pointer", 1)[0]
        for word in labels.values():
            self.assertNotIn(word, drawn)
        # What the paper means is said under the pointer. Names come from other players: no markup.
        self.assertIn("badge.Outlook = row.Outlook", TARGET)
        self.assertIn("PanelTip.Plain(_model.Outlook)", VIEW)
        self.assertIn("PanelTip.Plain(BadgeWords.Target(hint))", VIEW)
        for kind in ("Candidates", "Approach", "PassBy", "AfterBattle"):
            self.assertIn("MonsterRouteKind." + kind + " =>", WORDS)

    def test_a_strip_begins_with_whose_it_is(self):
        # On top of each other all plates look alike. The number is the one of the game, which
        # counts every kind on its own and shows none for a boss.
        self.assertIn("model.Number = Shown(Info.txt_Number) ? Info.txt_Number.text : null;", VIEW)
        self.assertNotIn("MonsterIndex", VIEW + HOST + LAYOUT)
        self.assertIn("model.Avatar != last.Avatar || model.Number != last.Number", VIEW)
        # Everything else is there before the head has been loaded, and stays in its place then.
        look = VIEW.split("private Face Look(string last)", 1)[1].split("private int Missing(", 1)[0]
        self.assertIn("Time.unscaledTime - _faceFrom < PatientSeconds ? Face.None : Face.Nobody", look)
        self.assertIn("|| face != _face)) _stripPiece.Due = true;", VIEW)
        self.assertNotIn("_face", VIEW.split("private void FitStrip()", 1)[1].split("private Face Look(", 1)[0])
        # The plate itself is drawn between the dark line around the head and the head.
        draw = VIEW.split("private int DrawStrip()", 1)[1].split("private void WriteOdds()", 1)[0]
        order = [draw.index(name) for name in ("_shade = new PanelCanvas(", "_plate = new PanelCanvas(", "_head = new PanelCanvas(", "_index = new PanelLabel(")]
        self.assertEqual(order, sorted(order))
        self.assertIn("_faded ? null : avatar", draw)
        self.assertIn("PanelTip.Plain(Info.txt_Name.text)", VIEW)
        # The tape goes beside the head, also if that comes or goes later.
        self.assertIn("BadgeTape.Place(size.x, _tapeLines, _values.Any, _strip.HeadEnd)", VIEW)
        self.assertIn("if (hadStrip != _values.Any || hadHead != _values.Head) FitTape();", VIEW)

    def test_portrait_has_no_seat_label(self):
        for old in ("_seat", "_tag", "target.Slot", "target.Corner", "target.Fallback", "CornerBox"):
            self.assertNotIn(old, VIEW + LAYOUT + MODEL)
        self.assertNotIn("Slot", MODEL)
        # Nobody else is shown in the place of a head that cannot be read.
        self.assertIn("ink ??= Nobody();", VIEW)

    def test_distinct_tiles_are_separated_and_ambiguous_distances_hidden(self):
        self.assertIn("this[index - 1].Tile != this[index].Tile", MODEL)
        self.assertIn("Visible && !MultipleTiles && Distance > 0", MODEL)
        self.assertIn("!hint.StartsGroup(to)", LAYOUT)
        self.assertIn("MonsterRouteKind.Candidates && !MultipleTiles", MODEL)
        self.assertIn("Count == 0 || Kind == MonsterRouteKind.None || Kind == MonsterRouteKind.Random", MODEL)
        self.assertIn("hint.Visible || !string.IsNullOrEmpty(action)", TARGET)

    def test_red_paper_is_only_for_the_player_at_this_screen(self):
        self.assertIn("bool mine = self != 0L && target.TargetPlayerId == self;", TARGET)
        # And only if there is something to warn of.
        self.assertIn("bool threat = mine && !preview.AlreadyAttacked && !MonsterTargetPreview.LeavesAlone(", TARGET)
        own = TARGET.split("private static long SelfId()", 1)[1].split("private static MonsterRouteHint", 1)[0]
        self.assertIn("IsReplay == true", own)
        self.assertIn("PlayerIsWatcher() == true", own)
        self.assertLess(own.index("return 0L;"), own.index("GetSelfPlayerData()"))

    def test_shrinking_target_set_clears_surplus_portraits(self):
        draw = VIEW.split("private int DrawPaper()", 1)[1].split("private int DrawTape()", 1)[0]
        self.assertIn("i < Math.Max(count, _rims.Count)", draw)
        self.assertIn("string avatar = i < count ? _model.Hint[_paper.Who[i]].Avatar : null;", draw)
        self.assertIn("PanelParts.Show(canvas.Graph, false);", draw)
        self.assertIn("i < Math.Max(_paper.Dice.Count, _dice.Count)", draw)

    def test_the_hp_line_stays_native(self):
        body = HOST.split("void ReserveNativePlate(", 1)[1].split("void ReservePlayerRows(", 1)[0]
        self.assertIn("Displayed(info.txt_HP) ? Bounds(info.txt_HP)", body)
        self.assertIn("info.ShowInfo?.selectedIndex == 1", body)
        for field in ("txt_ATK", "txt_DEF", "txt_Move"):
            self.assertIn("band.Union(Bounds(info." + field + "))", body)
        self.assertNotIn("info.txt_HP.x =", HOST)
        # Attack, defense and movement come up beside it while the map is held. Nothing of ours
        # stands there: all of it ends above the line under the name.
        self.assertIn("new PanelBox(0f, top, _right, BadgePlate.Split - top)", VIEW)
        self.assertRegex(LAYOUT, r"Split = 56\.5f")

    def test_correction_is_visual_only_and_reversible(self):
        self.assertIn("obj.pivotAsAnchor ? -obj.pivotX * obj.width", HOST)
        restore = HOST.split("private void RestoreEdges()", 1)[1].split("private bool Inset(", 1)[0]
        self.assertIn("display.x != shift.After.x || display.y != shift.After.y", restore)
        self.assertIn("display.SetXY(shift.Before.x, shift.Before.y)", restore)
        self.assertIn("shift.Panel.UpdateGuideLine(shift.Target)", restore)
        inset = HOST.split("private bool Inset(", 1)[1].split("private void Arrange()", 1)[0]
        self.assertIn("display.SetXY(before.x + by.x, before.y + by.y)", inset)
        self.assertIn("target.x -= by.x / panel.scaleX", inset)
        self.assertIn("target.y -= by.y / panel.scaleY", inset)
        self.assertIn("panel.UpdateGuideLine(target)", inset)
        # The game's own coordinates are never written to.
        self.assertNotRegex(HOST, r"(panel|Panel|info|Info)\.(x|y|xy) = ")
        self.assertNotRegex(HOST, r"(panel|Panel|info|Info)\.Set(XY|Position)\(")
        def body(name):
            return HOST.split("void " + name + "()", 1)[1].split("        private ", 1)[0]

        for hook in ("OnDisable", "Update", "BeforeStage", "DisposeAllVisuals"):
            self.assertIn("PutBack()", body(hook))
        self.assertIn("RestoreEdges()", body("PutBack"))
        self.assertIn("_edgeShifts.Clear()", body("PutBack"))
        self.assertLess(body("Tick").index("RestoreEdges()"), body("Tick").index("Arrange()"))
        # Clicks are looked for with the plates where they are seen, the game measures without us.
        self.assertIn("stage.beforeUpdate += BeforeStage", HOST)
        self.assertIn("_stage.beforeUpdate -= BeforeStage", HOST)

    def test_everything_is_placed_after_the_game_has_placed_its_part(self):
        def order(source):
            return int(re.search(r"DefaultExecutionOrder\((\d+)\)", source).group(1))

        # StageEngine and the camera are both at 100.
        self.assertGreater(order(HOST), 100)
        self.assertGreater(order(TARGET), 100)
        # And if that order is not respected, right after the stage is done.
        self.assertIn("stage.afterUpdate += AfterStage", HOST)
        self.assertIn("_stage.afterUpdate -= AfterStage", HOST)
        self.assertIn("_early = _stage != null && _stageFrame != Time.frameCount;", HOST)
        self.assertIn("if (!_early) Tick();", HOST)
        after = HOST.split("private void AfterStage()", 1)[1].split("        private ", 1)[0]
        self.assertLess(after.index("if (!_early) return;"), after.index("Tick();"))

    def test_a_monster_that_has_not_set_out_goes_for_nobody(self):
        self.assertIn("bool rests = remaining < 0 && Rests(monster, data);", TARGET)
        self.assertIn("int budget = rests ? 0 : MonsterTargetPreview.Budget(", TARGET)
        self.assertIn('rests ? "尚未开始行动"', TARGET)
        # The same condition as the game has, so both of them see it wake up at once.
        sleeps = TARGET.split("private static bool Sleeps(int hero)", 1)[1].split("\n        }\n", 1)[0]
        self.assertIn("alarm.Triggerparams[0] > logic.battle.CurMaxGameProgress", sleeps)
        self.assertIn("return Sleeps(hero);", TARGET.split("internal static bool Rests(", 1)[1].split("catch", 1)[0])

    def test_plates_at_the_edges_of_the_screen_stay_calm(self):
        read_plate = HOST.split("private static bool ReadNativePlate(", 1)[1].split("return true;", 1)[0]
        self.assertIn("if (!Displayed(anchor) || anchor.parent == null) return false;", read_plate)
        self.assertIn("if (!OnScreen(info, slack)) return false;", read_plate)
        self.assertLess(read_plate.index("float slack ="), read_plate.index("OnScreen(info, slack)"))

    def test_a_smaller_plate_stays_as_long_as_there_is_room(self):
        compact = read("CameraPort/MapCameraProjection.cs").split("private void CompactLabels(", 1)[1].split("internal string Status", 1)[0]
        back, rest = compact.split("if (!label.visible)\n", 1)[1].split("var character =", 1)
        self.assertLess(back.index("if (!PortMath.LabelFits(position.x, position.y, rise, GRoot.inst.width, GRoot.inst.height)) continue;"),
                        back.index("label.visible = true;"))
        # It has its own place at once, and is kept apart from the others like everybody else.
        self.assertLess(rest.index("label.xy = position;"), rest.index("_compactLabels.Add(label);"))
        # Whom the game hides for another reason stays hidden.
        before = compact.split("if (!label.visible)\n", 1)[0]
        for reason in ("if (zoom >= 0.999f ||", "if (owner == Vector3.zero) continue;", "if (screen.z <= 0f) continue;"):
            self.assertIn(reason, before)

    def test_plates_can_be_read_from_far_away(self):
        # They shrink with the map only down to a size at which they can be read.
        compact = read("CameraPort/MapCameraProjection.cs").split("private void CompactLabels(", 1)[1].split("internal string Status", 1)[0]
        self.assertIn("PortMath.LabelSize(zoom, LeastLabel, WhenCrowded ? _crowd.Share : 1f)", compact)
        self.assertIn("label.SetScale(nativeScale.x * size, nativeScale.y * size);", compact)
        # The distance to the monster still goes with the map.
        self.assertIn("PortMath.LabelRise(zoom, size)", compact)
        self.assertIn("PortMath.LabelSide(label.width, zoom, size)", compact)
        # Kept apart, but not off the screen: the badges skip a plate that is outside as a whole.
        self.assertIn("GRoot.inst.height - 4f", compact)
        self.assertRegex(compact, r"_apart\.Add\(new PanelBox\(.*\), floor\);")
        # Whoever takes back what the free camera has pushed has to know the same distance.
        arrange = HOST.split("private void Arrange()", 1)[1].split("private void Hover()", 1)[0]
        self.assertIn("* info.scaleY - PortMath.LabelRise(stand.Zoom, stand.Size);", arrange)

    def test_plates_can_wait_with_that_until_they_crowd_each_other(self):
        self.assertIn("MapPlatesWhenCrowdedDefault = false;", read("Core/XingShuConfigKeys.cs"))
        camera = read("Utilities/MapCameraGUI.cs")
        self.assertIn("_projection.WhenCrowded = XingShuConfigService.GetBool(XingShuConfigKeys.MapPlatesWhenCrowded,", camera.split("private void Awake()", 1)[1].split("\n\t}", 1)[0])
        change = camera.split("internal static bool PlatesWhenCrowded", 1)[1].split("internal static void RequestFit()", 1)[0]
        for line in ("Instance._projection.WhenCrowded = value;", "XingShuConfigService.SetBool(XingShuConfigKeys.MapPlatesWhenCrowded, value);", "XingShuConfigService.Save();"):
            self.assertIn(line, change)
        self.assertIn('S("crowd", "名牌挤在一起时才缩小",', read("UI/Center/CenterCatalog.cs"))
        self.assertIn('s.Switch("free-camera/crowd", () => MapCameraGUI.PlatesWhenCrowded,', read("UI/Center/CenterBindings.View.cs"))
        projection = read("CameraPort/MapCameraProjection.cs")
        compact = projection.split("private void CompactLabels(", 1)[1].split("internal string Status", 1)[0]
        # The place of the monster is looked at, not where its plate has been pushed to.
        self.assertRegex(compact, r"if \(WhenCrowded\) _crowd\.AddMonster\(position\.x, position\.y, label\.width, right, zoom\);\s+position\.x \+=")
        # All monsters first, then the players, then the size for the next frame.
        order = [compact.index(part) for part in ("_crowd.Share : 1f", "_crowd.Clear();", "_crowd.AddMonster(", "if (zoom < 0.999f) PlayerCombatStatusHud.AddTo(_crowd, container);", "_crowd.Tick(")]
        self.assertEqual(sorted(order), order)
        # Neither the next match nor the option when it comes back starts with an old size.
        self.assertRegex(projection, r"LabelZoom = 1f;\s+_crowd\.Forget\(\);")
        self.assertIn("if (!WhenCrowded) _crowd.Forget();", compact)
        # Players on their way are left out, and so are plates from an earlier frame.
        players = read("Utilities/PlayerCombatStatusHud.cs").split("internal static void AddTo(PlateCrowd crowd, GComponent layer)", 1)[1].split("\n    }\n", 1)[0]
        self.assertIn("if (spot.Walking) continue;", players)
        self.assertIn("Time.frameCount - _instance._headFrame > 1) return;", players)

    def test_how_small_a_plate_gets_is_up_to_the_player(self):
        camera = read("Utilities/MapCameraGUI.cs")
        # Kept for the next start, and read before the first match.
        self.assertIn("_projection.LeastLabel = XingShuConfigService.GetFloat(XingShuConfigKeys.MapLeastLabel,", camera.split("private void Awake()", 1)[1].split("\n\t}", 1)[0])
        change = camera.split("internal static float LeastLabel", 1)[1].split("internal static void RequestFit()", 1)[0]
        self.assertIn("Instance._projection.LeastLabel = clamped;", change)
        self.assertIn("XingShuConfigService.Save();", change)
        # The slider goes as far as the setting does, and that is as far as the map gets smaller.
        keys = read("Core/XingShuConfigKeys.cs")
        self.assertIn("MapLeastLabelMin = 0.35f;", keys)
        self.assertIn("MapLeastLabelMax = 1f;", keys)
        self.assertIn("Mathf.Clamp(AnnotationScale, 0.35f, 1f)", read("CameraPort/MapCameraProjection.cs"))
        self.assertIn('R("plate", "怪物名牌最小缩到", 35, 100, 5,', read("UI/Center/CenterCatalog.cs"))

    def test_the_other_camera_is_a_cut(self):
        # Told by how large the map is, which changes together with the picture. A switch would not
        # do: windows of the game borrow the picture while the free camera stays switched on.
        arrange = HOST.split("private void Arrange()", 1)[1].split("private void Hover()", 1)[0]
        self.assertIn("stand.Size = info.scaleY;", arrange)
        self.assertIn("stand.Zoom = MapCameraProjection.LabelZoom;", arrange)
        self.assertIn("Time.deltaTime, Time.unscaledDeltaTime", arrange)
        self.assertIn("_push.Step(Line, Away, Zoom, Fresh, seconds)", LAYOUT)
        self.assertNotIn("IsCameraEnabled", HOST)
        self.assertIn("Math.Max(0f, floor - lower.Bottom)", LAYOUT)

    def test_a_plate_never_goes_where_there_is_no_place(self):
        # The interpreter of the game takes "a < b" for true if one of them is NaN and a jump
        # depends on it, so what works in a test can put a plate nowhere there. It is gone then,
        # without a word in any log.
        ours = [path for folder, pattern in (("Engine", "Monster*.cs"), ("Engine", "LateTextKeeper.cs"), ("Utilities", "Monster*.cs"),
                                             ("Utilities", "PlayerPanel*.cs"), ("Targeting", "Monster*.cs"))
                for path in sorted((ROOT / folder).glob(pattern))]
        self.assertGreater(len(ours), 20)
        for path in ours:
            self.assertNotRegex(path.read_text(encoding="utf-8-sig"), r"\b(float|double|Single|Double)\.NaN\b", path.name)
        inset = HOST.split("private bool Inset(", 1)[1].split("private void Arrange()", 1)[0]
        self.assertLess(inset.index("if (!BadgePlate.Real(by.x) || !BadgePlate.Real(by.y)) return false;"), inset.index("display.SetXY("))
        self.assertEqual(HOST.count("display.SetXY("), 2)
        read_plate = HOST.split("private static bool ReadNativePlate(", 1)[1].split("return true;", 1)[0]
        self.assertIn("if (!BadgePlate.Real(origin.x + origin.y + scale.x + scale.y)", read_plate)
        # And if it happens all the same, the log has to say so.
        arrange = HOST.split("private void Arrange()", 1)[1].split("private void Hover()", 1)[0]
        self.assertIn("if (lost > 0) _plateGuard.Report(", arrange)

    def test_what_goes_wrong_is_written_down(self):
        # Otherwise the log of a match says that all was fine while a mark is missing.
        ask = HOST.split("private void RenderBadge(", 1)[1].split("view.Bind(", 1)[0]
        self.assertRegex(ask, r"catch \(Exception ex\)\s+\{\s+(?://[^\n]*\s+)*_markGuard\.Report\(ex\);")
        self.assertNotRegex(ask, r"catch\s*\{")
        # After its pause a plate starts anew, instead of making up for all it has missed.
        self.assertRegex(HOST, r"if \(Time\.unscaledTime < view\.Paused\)\s+\{\s+(?://[^\n]*\s+)*"
                               r"view\.SeenInFrame = -1;\s+continue;")

    def test_texts_written_late_do_not_spoil_the_others(self):
        keeper = read("Engine/LateTextKeeper.cs")
        late = [int(re.search(r"DefaultExecutionOrder\((\d+)\)", source).group(1)) for source in
                (keeper, HOST, TARGET, read("Targeting/EventMonsterSpawnRuntime.cs"), read("Utilities/PlayerCombatStatusHud.cs"))]
        self.assertEqual(late[0], max(late))
        self.assertEqual(late.count(late[0]), 1)
        self.assertIn("gameObject.AddComponent<LateTextKeeper>()", HOST)
        moved = keeper.split("private static bool Moved()", 1)[1].split("private static void WriteAgain", 1)[0]
        self.assertLess(moved.index("if (!FontMark.Set) return false;"), moved.index("FontMark.Set = false;"))
        # That would let the game place its plates once more, without what we have moved.
        self.assertNotIn("ForceUpdate", keeper)
        # And a text without a material would show itself in pink.
        self.assertIn("graphics.mesh.vertexCount > 0) text.Redraw();", keeper)

    def test_a_finger_that_reads_does_not_click(self):
        tip = read("Utilities/PlayerPanelTip.cs")
        tick = tip.split("internal static void Tick()", 1)[1].split("private static void KeepClick()", 1)[0]
        self.assertIn("if (_said == null && _spot != null && Stage.touchScreen) KeepClick();", tick)
        self.assertLess(tick.index("KeepClick();"), tick.index("_said = text;"))
        self.assertIn("Stage.inst.CancelClick(Input.GetTouch(i).fingerId)", tip)

    def test_shared_pictures_stay_until_the_match_is_over(self):
        rows = read("Utilities/PlayerPanelRows.cs")
        restore = rows.split("private void Restore()", 1)[1].split("private void DropPictures()", 1)[0]
        self.assertNotIn("PlayerPanelArt", restore)
        self.assertIn("if (_pictures && !PlayerPanelRows.InMatch) DropPictures();", rows)
        self.assertIn("DropPictures();", rows.split("private void OnDestroy()", 1)[1])

    def test_cooldown_disabled_and_native_exclusions(self):
        self.assertIn("SkillBlocked ? CooldownState.Blocked", MODEL)
        self.assertIn("StripDial.Blocked", LAYOUT)
        self.assertIn("if (_placementFrame != Time.frameCount)", HOST)
        self.assertIn("ReserveNativePlate(players[i]", HOST)
        self.assertIn("root.LocalToGlobal", HOST)



class HitRuleTests(unittest.TestCase):
    def test_distribution_reference_cases(self):
        # Independent 36-outcome reference for the deterministic C# fixtures.
        def wins(hp=5, defense=5, stacks=0, cap=999, mark=0):
            return sum(min(cap, max(1, 10 + a - defense - d) + mark - stacks) >= hp
                       for a, d in itertools.product(range(1, 7), repeat=2))
        self.assertEqual([wins(defense=i) for i in (5, 7, 8)], [21, 10, 6])
        self.assertEqual([wins(stacks=i) for i in (-1, 1, 2, 6)], [26, 15, 10, 0])
        self.assertEqual(wins(stacks=2, mark=1), 15)
        self.assertEqual([wins(hp=i, defense=0, cap=1, mark=1) for i in (4, 2, 1)], [0, 0, 36])

    def test_dodge_reference_cases(self):
        # A dodge is higher than the die of the attacker, or a six. What gets through does the
        # whole of its damage, and the defense makes no difference.
        def wins(hp, fixed=None, mark=0):
            return sum(not (d > a or d == 6) and 10 + a + mark >= hp
                       for a, d in itertools.product(range(1, 7), [fixed] * 6 if fixed else range(1, 7)))
        self.assertEqual([wins(5), wins(13), wins(12, mark=1)], [20, 17, 20])
        self.assertEqual([wins(5, 4), wins(16, 4)], [18, 6])
        self.assertIn("Math.Min(die, 5) / 6d", HIT)
        self.assertIn("if (monster == 1030 || monster == 3051) Dodge = AnyPoint;", HIT)
        self.assertIn("if (monster == 1040) Dodge = 4;", HIT)
        self.assertLess(HIT.index("if (Dodge != 0) return Dodged("), HIT.index("if (threshold <= 0) return"))
        # Said where the number is shown.
        self.assertIn("badge.OddsNote = pred.Note", KILL)
        self.assertIn("badge.Dodge = pred.Dodge", KILL)
        self.assertIn("BadgeWords.Odds(_model.Dodge)", VIEW)
        self.assertIn("_model.OddsNote", VIEW)

    def test_shared_detail_and_overlay_use_same_hit_result(self):
        self.assertIn("GetBattlePassiveSkills()", KILL)
        self.assertIn("ReadMonsterRules(attacker, defender, fight != null)", KILL)
        self.assertIn("if (inFight || !passiveActive) return", HIT)
        self.assertIn("result2 = rules.Evaluate", KILL)
        self.assertIn('Prefix = "", Percent = null', KILL)
        self.assertIn("badge.Knockback = pred.Percent", KILL)
        for buff in [20002, 20000, 20004, 10331101, 10591101, 10261101, 10531201, 10551101, 10141101]:
            self.assertIn(f"case {buff}:", HIT)
        self.assertIn("PairDebuff = 10470101", HIT)
        self.assertIn("_capOne && hp > 1", HIT)

    def test_states_are_known_by_their_number(self):
        hint = read("Utilities/DefensePointHint.cs")
        # Names differ between languages, and what is called poison is not always the poison.
        self.assertNotIn("GetBuffName", hint)
        self.assertNotIn("IndexOf(", hint)
        # One table for both: what is said about defending, and how likely a knock-out is.
        self.assertIn("MonsterKillProbability.ReadMonsterRules(attacker, defender, true)", hint)
        self.assertNotRegex(hint, r"case \d{5,}:")
        self.assertIn("ctx.ObservePoison(b.BuffId)", hint)
        self.assertIn("DefensePointMath.AirbagReady(defender.GetRelicIds(), defender.Property.EnergyNum?.property?.Value ?? 0)", hint)
        rules = KILL.split("MonsterHitRules ReadMonsterRules(", 1)[1].split("private static void ReadEntry(", 1)[0]
        self.assertIn("if (IsPveAttack(attacker, defender)) ReadEntry(", rules)
        self.assertIn("rules.Observe(buff.BuffId, buff.Progress, bySykes)", rules)
        self.assertIn("rules.OnMark()", rules)

    def test_the_limit_of_the_bosses_comes_from_the_tables(self):
        lock = KILL.split("static void ReadLock(", 1)[1].split("static IReadOnlyList<int> PassiveParams(", 1)[0]
        self.assertIn("_met.Contains(values[2])", lock)
        for number in ("700", "600", "1077", "1078"):
            self.assertNotIn(number, lock + HIT.split("void OnLock(", 1)[1].split("internal void OnChallenge(", 1)[0])
        # A deputy that came and went between two fights has been seen by either of them.
        hint = read("Utilities/DefensePointHint.cs")
        tick = hint.split("private void Tick()", 1)[1]
        self.assertLess(tick.index("MonsterKillProbability.WatchMonsters(logic);"), tick.index("logic.fight?.battleFightData"))
        self.assertIn("a.Held != b.Held", hint)
        self.assertIn("rules.LockPercent);", hint)
        self.assertIn("CarriesPassive(defender, skill)", lock)
        # Nobody can say who came and went in the rounds that were skipped.
        self.assertIn("room.Round > _metRound + 1) _metFrom = room.Round", KILL)
        # It cannot be knocked out for as long.
        self.assertIn("LockPercent > 0", HIT.split("KillProbabilityMath.Result Evaluate(", 1)[1].split("internal bool TryDamage(", 1)[0])

    def test_the_window_of_the_election_covers_the_match(self):
        self.assertIn('"ElectionWindow"', read("Utilities/HandCardVisibility.cs"))

    def test_layers_come_from_the_properties(self):
        insight = read("Utilities/MegathSkillDamageHint.cs")
        self.assertIn("starlightStacks = ReadLayers(self.Property?.SalaryCount)", insight)
        self.assertIn("energyStacks = ReadLayers(self.Property?.EnergyNum)", insight)
        self.assertNotIn("电流", insight)
        # No layers are none.
        self.assertNotIn("Math.Max(1, b.Progress)", insight)


if __name__ == "__main__":
    unittest.main()
