"""Source contracts for board-only player HUD wiring. Run without game assemblies.

What a plate looks like is covered by PlayerHeadLayoutTests.cs,
PlayerHeadShapeTests.cs, PlayerHeadFigureTests.cs, PlayerHeadIconsTests.cs and
PlayerHeadViewTests.cs, where it sits by PlayerHeadTopTests.cs,
PlayerHeadSignsTests.cs and PlayerHeadPlacementTests.cs.
"""
from pathlib import Path
import re
import unittest


ROOT = Path(__file__).resolve().parents[2] / "src/XingShu.Runtime/XingShuRuntime"


def read(path):
    return (ROOT / path).read_text(encoding="utf-8-sig")


def code_of(source):
    return "\n".join(line for line in source.splitlines() if not line.lstrip().startswith("//"))


HUD = read("Utilities/PlayerCombatStatusHud.cs")
VIEW = read("Utilities/PlayerHeadView.cs")
MODEL = read("Utilities/PlayerHeadLayout.cs")
SHAPE = read("Utilities/PlayerHeadShape.cs")
ICONS = read("Utilities/PlayerHeadIcons.cs")
FIGURE = read("Utilities/PlayerHeadFigure.cs")
TOP = read("Utilities/PlayerHeadTop.cs")
SIGNS = read("Utilities/PlayerHeadSigns.cs")
PLACE = read("Utilities/PlayerHeadPlacement.cs")
MONSTER = read("Engine/MonsterHeadBadgeHost.cs")
WARN = read("Targeting/EventMonsterSpawnRuntime.cs")
INPUT = read("Utilities/XingShuOverlayInput.cs")
HEAD = HUD.split("void RefreshHead(", 1)[1].split("string ResolveHpShortText(", 1)[0]
TICK = HUD.split("void Tick()", 1)[1].split("void TickHeadLayer(", 1)[0]
STRIP = HUD.split("void TickAvatarLayer(", 1)[1].split("bool ReadCooldown(", 1)[0]
BOARD, ANCHOR = HUD.split("void TickHeadLayer(", 1)[1].split("void TickAvatarLayer(", 1)[0].split(
    "bool TryGetBoardHeadAnchor(", 1)


class PlayerHeadContracts(unittest.TestCase):
    def test_only_the_board_gets_the_new_view(self):
        head_slot = HUD.split("PillSlot EnsureHeadPill(", 1)[1].split("void BeginFrame(", 1)[0]
        self.assertIn("new PlayerHeadView(panel)", head_slot)
        for option in ("touchable = false", "draggable = false", "opaque = false", "sortingOrder = 0"):
            self.assertIn(option, head_slot)
        # The column on the left has its own strips.
        self.assertNotIn("PlayerHeadView", STRIP)
        self.assertIn("_strips.Tick(", STRIP)
        self.assertNotIn("touchable = true", VIEW)
        # Everything on the plate lets clicks through to the board.
        for part in ("GGraph", "GImage", "GTextField"):
            self.assertEqual(VIEW.count("new " + part + " {"), VIEW.count("new " + part + " { touchable = false"))
            self.assertIn("new " + part + " { touchable = false", VIEW)

    def test_fold_hides_heads_before_layout_and_only_heads(self):
        toggle = read("Engine/MonsterHudToggle.cs")
        self.assertIn("PlayerCombatStatusHud.HasBoardHints", toggle)
        self.assertIn("MonsterHeadBadgeHost.Install(host)", HUD)
        eligible = HUD.split("bool HasBoardHints =>", 1)[1].split(";", 1)[0]
        for flag in ("isActiveAndEnabled", "_enabled", "_showHead", "_showCd", "_showHp", "_showAtkDef", "_showMove"):
            self.assertIn("_instance." + flag, eligible)
        self.assertNotIn("_showAvatar", eligible)
        guard = BOARD.split("if (!_showHead || MonsterHeadBadgeHost.HintsCollapsed)", 1)[1].split("}", 1)[0]
        self.assertIn("HidePool(_headPills)", guard)
        self.assertIn("return;", guard)
        self.assertNotIn("_avatarPills", guard)
        self.assertNotIn("SetShowHead", guard)
        self.assertLess(BOARD.index("HintsCollapsed"), BOARD.index("MonsterHeadBadgeHost.BoardPlacement()"))
        self.assertIn("slot.Head.HasContent && !slot.Panel.visible", BOARD)
        self.assertIn("TickAvatarLayer(battleInfoUi, refreshText)", HUD)
        self.assertNotIn("HintsCollapsed", HUD.split("void TickAvatarLayer(", 1)[1])

    def test_readable_values_respect_user_scale_and_clear_the_head(self):
        sizes = MODEL.split("int FontSize(", 1)[1].split("};", 1)[0]
        for label, minimum in (("HeadLabel.Health", 24), ("_", 22), ("HeadLabel.MaxHealth", 18),
                               ("HeadLabel.AttackChange or HeadLabel.DefenseChange", 17)):
            size = int(re.search(re.escape(label) + r" => (\d+)", sizes)[1])
            self.assertGreaterEqual(size, minimum, label)
        self.assertIn("float usual = _scale * PlayerHeadView.DeviceScale, headScale = usual * shrink;", BOARD)
        self.assertIn("isMobilePlatform ? 26f / 24f : 1f", VIEW)
        self.assertIn("(PlayerHeadLayout.HeadGap - _headOffsetY) * shrink * unit.y,", BOARD)

    def test_the_free_camera_makes_plates_smaller_only_if_the_player_wants_it(self):
        self.assertIn("MapLeastHeadDefault = 1f;", read("Core/XingShuConfigKeys.cs"))
        size = HUD.split("private float HeadZoom()", 1)[1].split("\n    }\n", 1)[0]
        # Without the free camera they are as large as ever (short-circuit avoids reading config every frame).
        self.assertIn("float zoom = MapCameraProjection.LabelZoom >= 0.999f ? 1f : MapCameraProjection.HeadSize(MapCameraGUI.LeastHead);", size)
        self.assertIn("LabelZoom >= 0.999f ? 1f : PortMath.LabelSize(LabelZoom, least, _headShare);", read("CameraPort/MapCameraProjection.cs"))
        # While the camera moves they are stretched, and drawn again once it rests. A slow
        # camera moves as well, so it is compared with where it was at first.
        self.assertRegex(size, r"if \(Mathf\.Abs\(zoom - _headZoom\) > \.001f\)\s+\{\s+_headZoom = zoom;\s+_headZoomFrom = now;\s+\}\s+"
                               r"else if \(now - _headZoomFrom >= HeadRestSeconds\) _headDrawnZoom = _headZoom;")
        # One in a frame. A plate that comes into view has to be right at once.
        # Texts keep one plate after the other busy when there are few frames per second. The last
        # plate would never be drawn for its new size if it had to wait for them.
        self.assertIn("if ((!drawn || !slot.Head.Initialized || !slot.Panel.visible) && "
                      "slot.Head.Fit(pixel, font)) busy = drawn = true;", BOARD)
        self.assertLess(BOARD.index("bool busy = false, drawn = false;"), BOARD.index("slot.Head.Fit("))
        camera = read("Utilities/MapCameraGUI.cs")
        self.assertIn("_projection.LeastHead = XingShuConfigService.GetFloat(XingShuConfigKeys.MapLeastHead,", camera.split("private void Awake()", 1)[1].split("\n\t}", 1)[0])
        change = camera.split("internal static float LeastHead", 1)[1].split("internal static void RequestFit()", 1)[0]
        self.assertIn("Instance._projection.LeastHead = clamped;", change)
        self.assertIn("XingShuConfigService.Save();", change)
        self.assertIn('R("head", "角色头顶牌最小缩到", 35, 100, 5,', read("UI/Center/CenterCatalog.cs"))

    def test_one_opaque_plate_with_digits_on_top(self):
        # The game blends in linear light: a translucent plate turns grey on bright tiles.
        # Only the outer end of a soft edge is transparent.
        self.assertIn("(byte)rgb, 255)", VIEW)
        self.assertIn("if (v.Clear) ink.a = 0;", VIEW)
        self.assertNotIn("alpha", code_of(VIEW + "\n" + SHAPE).lower())
        # The plate, its tip and the character on top.
        self.assertEqual(VIEW.count("new GGraph"), 3)
        # Assigning a colour to a graph repaints all of its vertices.
        self.assertNotIn("_plate.color", VIEW)
        self.assertNotRegex(VIEW, r"\b(stroke|outline|shadowOffset)\s*=")
        # Icons go in right above them, below digits that may already exist.
        self.assertIn("_panel.AddChildAt(_icons[i], 3)", VIEW)
        # A batch of its own keeps this order when plates overlap.
        self.assertIn("panel.fairyBatching = true", VIEW)
        self.assertIn("_tip.SetSize(PlayerHeadShape.TipWidth, PlayerHeadShape.TipHeight)", VIEW)

    def test_plates_are_drawn_in_the_frame_that_moves_them(self):
        # FairyGUI has gone through its objects before the camera moves. Every change of a
        # part that is already on the screen has to be drawn by hand.
        draw = VIEW.split("static void Draw(DisplayObject part)", 1)[1].split("static void Draw(GGraph graph)", 1)[0]
        self.assertIn("if (part.renderingOrder == 0) return;", draw)
        self.assertIn("if (part is TextField text) text.Redraw();", draw)
        self.assertIn("else part.graphics.UpdateMesh();", draw)
        # Nothing marks a mesh without drawing it.
        self.assertEqual(VIEW.count("SetMeshDirty("), 1)
        self.assertRegex(VIEW, r"graph\.shape\.graphics\.SetMeshDirty\(\);\s+Draw\(graph\.shape\);")
        for line in ("Draw(_labels[i].displayObject);", "Draw(_icons[i].displayObject);", "Draw(_plate);", "Draw(_figure);", "Draw(_tip);"):
            self.assertEqual(VIEW.count(line), 1, line)

    def test_edges_and_digits_fall_on_whole_screen_pixels(self):
        self.assertIn("float pixel = PlayerHeadLayout.Coarser(1f / (usual * unit.x), _headDrawnZoom);", BOARD)
        # A small plate still goes as far as a large one to keep off the name of a monster.
        self.assertIn("spot.Reach = (spot.Width + spot.Height) / shrink;", BOARD)
        self.assertIn("private const float FigureCell = 2f", MODEL)
        self.assertIn("float left = Mathf.Round(box.X), top = Mathf.Round(box.Y);", BOARD)
        self.assertIn("display.GlobalToLocal(new Vector2(left, top))", BOARD)
        # A different font or window size rebuilds the plate, the same one does not.
        fit = VIEW.split("bool Fit(", 1)[1].split("void Show(", 1)[0]
        self.assertIn("_font == font", fit)
        self.assertLess(fit.index("if (string.IsNullOrEmpty(font)) font = _font;"), fit.index("_font == font"))
        self.assertIn("Rebuild()", fit)
        self.assertLess(BOARD.index("slot.Head.Fit("), BOARD.index("RefreshHead(p, slot.Head)"))

    def test_plate_sits_on_the_measured_hair(self):
        self.assertIn("float normal = animator.defaultAnimationScale;", ANCHOR)
        # No plate until the character stands: its entrance says nothing about its height.
        self.assertIn("if (!top.Track(sr.sprite, normal, Time.unscaledDeltaTime, out Vector2 local)) return false;", ANCHOR)
        # Cheering shrinks the sprite for a second. The plate must not drop onto the face.
        self.assertRegex(ANCHOR, r"head = camera\.WorldToScreenPoint\(sr\.transform\.TransformPoint\(\s+"
                                 r"local\.x \* normal / Mathf\.Abs\(now\.x\), local\.y \* normal / Mathf\.Abs\(now\.y\), 0f\)\);")
        self.assertIn("Vector3 now = sr.transform.localScale;", ANCHOR)
        # That division needs the check for characters that are scaled away.
        self.assertLess(ANCHOR.index("animator.IsHide()"), ANCHOR.index("top.Track("))
        # Neither describes where the drawing ends: the frames are mostly empty.
        self.assertNotIn(".bounds", code_of(ANCHOR + TOP))
        self.assertIn("Top = new PlayerHeadTop()", HUD)
        # What was measured belongs to the pictures of one match.
        clear = HUD.split("void ClearAll()", 1)[1].split("void OnDestroy()", 1)[0]
        self.assertIn("PlayerHeadTop.Forget();", clear)
        self.assertIn("PlayerHeadFigure.Forget();", clear)
        # The sprites come from the game: no references kept, no assets destroyed.
        self.assertNotRegex(TOP, r"(static|private|internal)[^(;=]*\bSprite _")
        self.assertEqual(re.findall(r"Object\.Destroy\((\w+)\)", TOP), ["copy"])
        self.assertIn("RenderTexture.ReleaseTemporary(small)", TOP)

    def test_existing_toggles_and_native_images_stay_connected(self):
        for option, field in (("Cd", "Cooldown"), ("Hp", "Health"), ("AtkDef", "Stats"), ("Move", "Move")):
            self.assertLess(HEAD.index("if (_show" + option), HEAD.index("reading.Has" + field + " = "))
        options = read("UI/XingShuPlayerCombatHudView.cs")
        self.assertIn('"角色攻防", PlayerCombatStatusHud.ShowAtkDef', options)
        self.assertIn("对勾为可用，问号为未知", options)
        self.assertIn("三角旁的数字为攻防增减，已计入前面的数值", options)
        self.assertIn("reading.HasMove = reading.Move != 0", HEAD)
        # The game's own icons, in the order of HeadIcon.
        self.assertRegex(ICONS, r"HpIconUrl, [\w.]*AtkIconUrl,\s+[\w.]*DefIconUrl, [\w.]*FallbackMoveIconUrl")
        self.assertIn("enum HeadIcon { Health, Attack, Defense, Move }", MODEL)
        # The atlas belongs to the game, and names stand in until it has loaded.
        self.assertNotRegex(ICONS, r"Dispose|ReleaseRef|Unload")
        self.assertEqual(re.findall(r"Object\.Destroy\((\w+)\)", ICONS), ["copy"])
        for name in "血攻防速":
            self.assertIn('"' + name + '"', VIEW)
        self.assertNotIn("RequestGetHeroInfoC2S", HEAD + VIEW + MODEL)
        self.assertEqual(HUD.count("battle.RequestGetHeroInfoC2S("), 1)

    def test_cast_marker_is_per_skill_and_not_refreshed_by_snapshots(self):
        use = HUD.split("void ObserveUse(", 1)[1].split("void ObserveRound(", 1)[0]
        self.assertIn("!model.UseSkill", use)
        self.assertRegex(use, r"if \(model\.SkillId == skillId\)\s+EnsureHeroCdEntry\(model.PlayerId, skillId\)\.LastUseRound = currentRound")
        self.assertEqual(HUD.count(".LastUseRound = currentRound"), 1)
        self.assertIn("if (cd == 0) entry.LastUseRound = -1", HUD)
        self.assertIn("entry.SkillId != skillId", HUD)
        self.assertIn("_heroCds.Clear()", HUD)
        self.assertIn("hasTracked ? entry.LastUseRound : -1", HUD)
        self.assertNotIn("curCd == maxCd", HUD)

    def test_cooldown_and_health_have_independent_states(self):
        self.assertIn("PlayerCombatStatusPolicy.ResolveHeroActiveSkillCd(", HUD)
        self.assertIn("PlayerCombatStatusPolicy.ProjectRoundCooldown(", HUD)
        self.assertIn("out reading.Cooldown, out reading.Remaining, out reading.Rounds, head: true)", HEAD)
        resolve = HUD.split("out int remaining, out int total, bool head)", 1)[1].split("void EnsureBuffSignalBound(", 1)[0]
        # Unknown stays unknown: remaining is only filled in after the check.
        self.assertLess(resolve.index('if (!known) return $"?/{maxCd}"'), resolve.index("remaining = curCd"))
        self.assertIn("remaining = -1;", resolve)
        self.assertIn("scfg.SkillType == SkillType.Passive", HUD)
        self.assertIn("reading.HasCooldown = reading.Rounds > 0", HEAD)
        self.assertIn("hp <= 2 ? HeadTone.Danger", MODEL)
        self.assertLess(MODEL.index("remaining == 0"), MODEL.index("round == lastUse"))

    def test_move_speed_is_one_number_wherever_it_is_shown(self):
        # The strip, the plate and the mark beside the move button can be seen at once.
        self.assertEqual(HUD.count("_moveSpeed.Read(p)"), 2)
        self.assertIn("_speedMark.Set(_moveSpeed.Read(self)", read("Utilities/ActionAssistBattleHelpers.cs"))
        working_it_out = sorted(path.name for path in ROOT.rglob("*.cs")
                                if "ResolveExtraMoveSpeed(" in path.read_text(encoding="utf-8-sig"))
        self.assertEqual(working_it_out, ["PlayerCombatStatusPolicy.cs", "PlayerMoveSpeed.cs"])

    def test_change_is_part_of_the_value_and_said_so(self):
        # The value already contains the change, so it is coloured, not added up.
        self.assertIn("Change(reading.Attack, hero.Attack)", HEAD)
        self.assertIn("Change(reading.Defense, hero.Defense)", HEAD)
        self.assertIn("(long)current - basis", MODEL)
        self.assertIn("HeadLabel.Attack => Value(reading.AttackChange)", SHAPE)
        self.assertIn("HeadLabel.Defense => Value(reading.DefenseChange)", SHAPE)
        self.assertNotIn("UBBEnabled = true", VIEW)

    def test_refresh_and_reuse_clear_old_content(self):
        self.assertLess(HEAD.index("var reading = new HeadReading();"), HEAD.index("if (_showCd)"))
        self.assertGreater(HEAD.index("view.Show(reading, "), HEAD.rindex("reading.Has"))
        self.assertIn("reading.Equals(_reading)", VIEW)
        self.assertIn("HasContent => !_reading.Empty", VIEW)
        # An icon that was still loading is tried again on the next refresh.
        self.assertIn("bool same = _complete &&", VIEW)
        self.assertIn("_complete &= Picture(i)", VIEW)
        self.assertIn("if (!slot.Head.HasContent) continue", BOARD)
        self.assertIn("HideInactive(_headPills)", BOARD)
        self.assertIn("DisposePool(_headPills)", BOARD)
        # Plates of the panel before are gone with it. Whoever is not seen in a frame is hidden.
        self.assertRegex(BOARD, r"if \(_attachedHeadLayer != headLayer\)\s+\{\s+DisposePool\(_headPills\);\s+"
                                r"_attachedHeadLayer = headLayer;\s+\}\s+BeginFrame\(_headPills\);")
        self.assertLess(BOARD.index("BeginFrame(_headPills);"), BOARD.index("slot.ActiveInFrame = true;"))
        self.assertEqual(TICK.count("HidePool(_headPills);"), 2)

    def test_an_error_leaves_a_line_in_the_log_but_not_one_per_frame(self):
        for clean_up in (r"ClearAll\(\);", r"DisposePool\(_headPills\);\s+_headsThisFrame\.Clear\(\);\s+_headSpots\.Clear\(\);"):
            self.assertRegex(HUD, r"catch \(Exception ex\)\s+\{\s+(//[^\n]*\n\s+)*" + clean_up + r"\s+LogError\(ex\);\s+\}")
        self.assertEqual(HUD.count("LogError(ex);"), 2)
        self.assertRegex(HUD, r"void LogError\(Exception ex\)\s+\{\s+double now = ThinkingClock\.RealSeconds\(\);\s+"
                              r"if \(now < _nextErrorLog\) return;\s+"
                              r"_nextErrorLog = now \+ 10d;\s+"
                              r'XingShu\.Runtime\.XingShuRuntimeHost\.LogLifecycle\("\[XingShu PlayerHud\] " \+ ex\);')

    def test_seat_pointer_tracks_the_correct_sprite_after_avoidance(self):
        self.assertIn("view.Show(reading, ResolveSlotAccentColor(p), ", HEAD)
        self.assertNotIn("AccentBar", VIEW)
        # Only our own scratch list is sorted, never the players of the game.
        self.assertNotIn("players.Sort(", BOARD)
        self.assertNotIn("Sort(", BOARD)
        self.assertRegex(BOARD, r"_headsThisFrame\.Add\(slot\);\s+_headSpots\.Add\(spot\);")
        for cleared in ("_headsThisFrame.Clear();", "_headSpots.Clear();"):
            self.assertLess(BOARD.index(cleared), BOARD.index("HintsCollapsed"))
        self.assertRegex(BOARD, r"slot\.Head\.PointTo\(\(spot\.X - left\) / \(panel\.scaleX \* unit\.x\),\s+"
                                r"PlayerHeadPlacement\.Pushed\(spot\) / \(panel\.scaleY \* unit\.y\)\);")
        self.assertLess(BOARD.index("_headPlacement.Arrange("), BOARD.index("_headPlacement.Settle("))
        self.assertLess(BOARD.index("_headPlacement.Settle("), BOARD.index("slot.Head.PointTo("))
        self.assertIn("panel.SetScale(scale, scale);", BOARD)

    def test_values_and_positions_are_wired_as_a_whole(self):
        # Whole statements: a swapped value or a flipped sign must not slip through.
        for line in (
            "ResolveHpShortText(p, out _, out reading.Hp, out reading.MaxHp);",
            "reading.Attack = p.Property?.ATK != null ? p.Property.ATK.Value : hero.Attack;",
            "reading.Defense = p.Property?.DEF != null ? p.Property.DEF.Value : hero.Defense;",
        ):
            self.assertIn(line, HEAD)
        for line in (
            "if (slot.ActiveInFrame) continue;",
            "if (!TryGetBoardHeadAnchor(p.CharacterInst, slot.Top, cam, out Vector3 head, out Vector3 feet)) continue;",
            # The camera counts from the bottom of the screen, the display from its top.
            "float headY = Screen.height - head.y, feetY = Screen.height - feet.y;",
            "if (!panel.visible) spot.Settled = false;",
            "spot.Walking = slot.Top.Walking;",
            "spot.X = head.x;",
            "spot.Head = headY;",
            "spot.Body = feetY - headY;",
            "spot.Width = panel.width * scale * unit.x;",
            "spot.Height = panel.height * scale * unit.y;",
            "var box = _headPlacement.Settle(spot, Time.unscaledDeltaTime);",
        ):
            self.assertIn(line, BOARD)
        self.assertRegex(BOARD, r"if \(head\.x < 0f \|\| head\.x > Screen\.width \|\| "
                                r"headY > Screen\.height \+ 24f \* unit\.y \|\|\s+"
                                r"HeadOwnerHidden\(head\.x, headY \+ \.3f \* \(feetY - headY\)\)\)\s+\{\s+"
                                r"slot\.HiddenUntil = now \+ ReturnDelaySeconds;\s+\}\s+"
                                r"if \(now < slot\.HiddenUntil\) continue;")
        self.assertIn("private const float ReturnDelaySeconds = 0.2f;", HUD)
        self.assertEqual(BOARD.count("HiddenUntil"), 2)
        self.assertLess(BOARD.index("slot.HiddenUntil) continue;"), BOARD.index("slot.ActiveInFrame = true;"))
        self.assertRegex(BOARD, r"_headPlacement\.Arrange\(_headSpots, screen, margin, "
                                r"\(PlayerHeadLayout\.HeadGap - _headOffsetY\) \* shrink \* unit\.y,\s+"
                                r"PlayerHeadShape\.TipReach \* headScale \* unit\.y, "
                                r"MonsterHeadBadgeHost\.BoardPlacement\(\), _headCovers\);")
        self.assertRegex(BOARD, r"panel\.SetXY\(pos\.x, pos\.y\);\s+panel\.visible = true;")
        self.assertIn("if (animator == null || animator.IsHide())", ANCHOR)
        self.assertIn("feet = camera.WorldToScreenPoint(sr.transform.position);", ANCHOR)
        self.assertIn("return NativeHeadAnchor.Finite(head) && NativeHeadAnchor.Finite(feet) && "
                      "head.z > camera.nearClipPlane;", ANCHOR)
        self.assertIn("hp = p.Property?.HP != null ? p.Property.HP.Value : hero.Hp;", HUD)
        # The plate and the strip on the left say the same about a cooldown.
        self.assertIn("bool known = ReadCooldown(p, out curCd, out _, out bool sure) && sure;", HUD)
        self.assertIn("!ReadCooldown(p, out reading.Remaining, out reading.Rounds, out bool known)", STRIP)

    def test_plates_take_turns_but_nobody_waits_for_long(self):
        self.assertRegex(BOARD, r"double late = now - slot\.NextText;\s+"
                                r"if \(!slot\.Head\.Initialized \|\| \(slot\.Head\.HasContent && !slot\.Panel\.visible\) \|\|\s+"
                                r"late > TextRefreshIntervalSeconds \|\| \(late >= 0d && !busy\)\)\s+\{\s+"
                                r"RefreshHead\(p, slot\.Head\);\s+"
                                r"slot\.NextText = now \+ TextRefreshIntervalSeconds;\s+busy = true;\s+\}")
        # Once more where a plate is drawn for another size.
        self.assertEqual(BOARD.count("busy"), 4)
        self.assertLess(BOARD.index("bool busy = false, drawn = false;"), BOARD.index("for (int i = 0; i < players.Count; i++)"))

    def test_plates_keep_clear_of_what_the_game_draws_over_them(self):
        covers = BOARD.split("void CollectHeadCovers(", 1)[1].split("bool HeadOwnerHidden(", 1)[0]
        for part in ("btn_ESC", "btn_RoundCondition", "btn_VictoryCondition", "com_MapInfo?.com_Minimap",
                     "com_MapInfo?.btn_ShowMap", "com_GameModeComponent", "btn_WatchFollowSwitch", "com_CampaignTask"):
            self.assertIn("(ui." + part + ", margin);", covers)
        # Older versions of the game do not have these two. A field would be missing there,
        # and with it all the plates.
        self.assertIn('AddHeadCovers((ui.GetChild("com_btns") as GComponent)?.GetChild("list_btns") as GComponent, margin);', covers)
        self.assertIn('AddHeadCovers(ui.GetChild("com_HeroTrial") as GComponent, margin);', covers)
        for part in ("com_btns", "com_HeroTrial"):
            self.assertNotIn("ui." + part, HUD)
        # The bars that tell whose turn begins and who is choosing something, in a window above
        # the whole board.
        self.assertIn("var tips = SimpleSingletonProvider<UIManager>.inst.tips?.contentPane as UITipsWindow;", covers)
        for part in ("com_RoundStart", "com_Thinking"):
            self.assertIn("AddHeadCover(tips?." + part + ", margin);", covers)
        self.assertIn('AddHeadCover(GRoot.inst?.GetChild("__xs_action_nav_bar__"), margin);', covers)
        self.assertIn('name = "__xs_action_nav_bar__",', read("Utilities/ActionAssistRouteNavController.cs"))
        # Parts without a background of their own: only what can be seen in them counts.
        for part in ("com_GameModeComponent", "com_CampaignTask"):
            self.assertIn("AddHeadCovers(ui." + part, covers)
        self.assertLess(covers.index("_headCovers.Clear();"), covers.index("AddHeadCover("))
        # Parts that a mode does not use stay on the stage, but hidden.
        self.assertIn("if (!IsVisibleTree(part)) return default(PlateBox);", covers)
        self.assertIn("if (box.W > 0f) _headCovers.Add(box);", covers)
        self.assertIn("if (refreshText || _headCovers.Count == 0) CollectHeadCovers(battleInfoUi, margin);", BOARD)

    def test_plates_keep_clear_of_the_open_windows_of_this_mod(self):
        covers = BOARD.split("void CollectHeadCovers(", 1)[1].split("bool HeadOwnerHidden(", 1)[0]
        self.assertIn("XingShuOverlayInput.AddOpenWindows(_headCovers, margin);", covers)
        self.assertLess(covers.index("_headCovers.Clear();"), covers.index("AddOpenWindows("))
        # They have canvases of their own, so nothing on the stage tells where they are. The
        # place that keeps clicks from going through them knows all of them.
        windows = INPUT.split("void AddOpenWindows(", 1)[1].split("public static void Protect(", 1)[0]
        self.assertRegex(windows, r"if \(_instance == null\)\s+\{\s+return;")
        self.assertIn("foreach (Surface surface in _instance._surfaces)", windows)
        self.assertRegex(windows, r"if \(surface\.Owner == null \|\| !surface\.Owner\.isActiveAndEnabled \|\| "
                                  r"surface\.Owner is AssistBallGUI\)\s+\{\s+continue;")
        # Plugins register windows, too. One that fails must not take all the plates with it.
        self.assertRegex(windows, r"Rect rect;\s+try\s+\{\s+if \(!surface\.Visible\(\)\)\s+\{\s+continue;\s+\}\s+"
                                  r"rect = surface\.Bounds\(\);\s+\}\s+"
                                  r"catch \(Exception\)\s+\{\s+(?://[^\n]*\s+)?continue;\s+\}")
        # The settings of this mod take the whole screen. With those as an obstacle nobody
        # could see what a setting of the plates does.
        self.assertRegex(windows, r"if \(rect\.width > 0f && rect\.height > 0f && "
                                  r"\(rect\.width < Screen\.width \|\| rect\.height < Screen\.height\)\)\s+\{\s+"
                                  r"boxes\.Add\(new PlateBox\(rect\.x - margin, rect\.y - margin, "
                                  r"rect\.width \+ margin \* 2f, rect\.height \+ margin \* 2f\)\);")
        for name in ("Utilities/MatchEconomyPanel.cs", "Utilities/HandCardDock.cs"):
            self.assertIn("XingShuOverlayInput.Register(this, ", read(name))
        # The panel at the side takes a part of it, and tells which.
        self.assertRegex(read("UI/XingShuUICenter.cs"), r"\(\) => _board != null \? _boardCovers\.width > 0f : _isOpen,\s+"
                                                        r"\(\) => _board != null \? _boardCovers : new Rect\(0f, 0f, Screen\.width, Screen\.height\)\)")
        # This one has no canvas of its own. It is found by the name that it gives itself, right
        # below the display of the game.
        hint = read("Utilities/MegathSkillDamageHint.cs")
        self.assertIn('AddHeadCover(ui.GetChild("XINGSHU_MegathSkillDamagePanel"), margin);', covers)
        self.assertIn("View.Show(battleInfoUi, scene);", hint)
        view = read("Utilities/InsightView.cs")
        self.assertIn('StripName = "XINGSHU_MegathSkillDamagePanel";', view)
        self.assertIn("_side = new Sheet(home, StripName, true);", view)
        self.assertIn("home.AddChild(Root);", view)
        # Neither have the statistics. Both the plates of the players and those of the monsters
        # look for the part that is exactly as large as they are.
        board = read("Utilities/StatsBoardView.cs")
        self.assertIn("AddHeadCover(GRoot.inst?.GetChild(StatsBoardView.CoverName), margin);", covers)
        self.assertIn("GRoot.inst?.GetChild(StatsBoardView.CoverName);", read("Engine/MonsterHeadBadgeHost.cs"))
        self.assertIn("_cover = new GComponent { name = CoverName, ", board)
        self.assertIn("GRoot.inst.AddChild(_cover);", board)

    def test_a_catcher_over_the_whole_screen_leaves_the_map_to_the_camera(self):
        self.assertIn("if (item.rootContainer.hitArea is StatsTouch touch && !touch.Covers(vector)) continue;", INPUT)
        touch = read("Utilities/StatsTouch.cs")
        self.assertIn("_catcher.rootContainer.hitArea = this;", touch)
        self.assertIn("XingShuOverlayInput.Protect(_catcher);", touch)
        find = read("Utilities/StatsBoardView.cs").split("protected override StatsArea Find(")[1].split("protected override")[0]
        self.assertNotIn("_laidOut", find)

    def test_nothing_lies_over_the_report(self):
        economy = read("Utilities/MatchEconomyPanel.cs")
        self.assertEqual(economy.count("&& !BattleStatsOverlay.IsReportOpen;"), 2)

    def test_what_the_game_shows_over_a_head_stays_on_top(self):
        # The layer whose children are the game's own signs and numbers over the heads,
        # below all of them. The other one holds the names and health of monsters.
        self.assertIn("GComponent headLayer = battleInfoUi.com_PlayerAttrInfos ?? battleInfoUi.com_AttrInfos;", BOARD)
        slot = HUD.split("PillSlot EnsureHeadPill(", 1)[1].split("void BeginFrame(", 1)[0]
        self.assertIn("headLayer.AddChildAt(panel, 0);", slot)
        self.assertNotIn("AddChild(panel)", slot)
        mark = BOARD.split("PlateBox HeadMark(", 1)[1].split("void CarrySigns(", 1)[0]
        self.assertIn("var info = owner.window?.Com_PlayerAttrInfo;", mark)
        self.assertIn("if (info == null || info.isDisposed || owner.characterObject == null) return mark;", mark)
        # The game moves it before its camera, so only its place next to the feet is right.
        for line in ("Vector3 at = camera.WorldToScreenPoint(owner.characterObject.position);",
                     "Vector2 before = info.LocalToGlobal(Vector2.zero);",
                     "float dx = at.x - before.x, dy = Screen.height - at.y - before.y;",
                     "box = new PlateBox(box.X + dx, box.Y + dy, box.W, box.H);"):
            self.assertIn(line, mark)
        # Changes fly past in a second and a half, and a plate that jumps each time is worse.
        self.assertIn("if (part == info.list_AttrChange || !part.visible) continue;", mark)
        self.assertRegex(mark, r'GObject contents = \(part as GComponent\)\?\.GetChild\("group_Counter"\);\s+'
                               r"if \(contents != null && !contents\.visible\) continue;")
        self.assertIn("if (box.X < feetX && box.Right > feetX) mark = mark.Union(box);", mark)
        # Relative to this frame's head, so it has to be known by then.
        for carry in ("spot.Carry(ref spot.Mark, HeadMark(p.CharacterInst, cam, feet.x, margin), 1.5f * margin);",
                      "if (refreshText || !spot.Settled) CarrySigns(slot, p.CharacterInst, cam, margin);"):
            self.assertIn(carry, BOARD)
            for known in ("spot.Head = headY;", "spot.X = head.x;", "spot.Width = panel.width * scale * unit.x;",
                          "if (!panel.visible) spot.Settled = false;"):
                self.assertLess(BOARD.index(known), BOARD.index(carry))
            self.assertLess(BOARD.index(carry), BOARD.index("_headPlacement.Arrange("))

    def test_signs_in_the_scene_are_not_hidden_by_the_plate(self):
        # They are behind every plate, so nothing else would make them visible.
        carry = BOARD.split("void CarrySigns(", 1)[1].split("bool HeadOwnerHidden(", 1)[0]
        self.assertIn("PlayerHeadSigns.Find(owner.EffectContainer, camera, spot.X, spot.Width * .5f, margin, "
                      "out PlateBox sign, out PlateBox thought);", carry)
        # Somebody who thinks again right away keeps the plate up there.
        self.assertRegex(carry, r"spot\.Carry\(ref spot\.Sign, sign, 1\.5f \* margin\);\s+"
                                r"double now = ThinkingClock\.RealSeconds\(\);\s+"
                                r"if \(thought\.W > 0f\) slot\.ThoughtUntil = now \+ ThoughtHoldSeconds;\s+"
                                r"else if \(now < slot\.ThoughtUntil\) return;\s+"
                                r"spot\.Carry\(ref spot\.Thought, thought, 1\.5f \* margin\);")
        # The effects belong to the game: only looked at, and without searching the whole scene.
        self.assertNotRegex(code_of(SIGNS), r"Destroy|Instantiate|SetActive|SetParent|\.position = |Find\w*OfType|InChildren|GameObject\.Find")
        self.assertEqual(SIGNS.count("GetComponent<"), 1)

    def test_character_on_top_is_an_option_and_the_picture_stays_the_games(self):
        keys, options = read("Core/XingShuConfigKeys.cs"), read("UI/XingShuPlayerCombatHudView.cs")
        self.assertIn('PlayerCombatHudShowFigure = "XINGSHU_PLAYER_HUD_FIGURE"', keys)
        self.assertIn("PlayerCombatHudShowFigureDefault = true;", keys)
        self.assertRegex(options, r'"头顶头像", PlayerCombatStatusHud\.ShowFigure,\s+'
                                  r"value => \{ if \(!_suppressCallbacks\) PlayerCombatStatusHud\.SetShowFigure\(value\); \}\);")
        self.assertIn("_playerHudFigureToggle.isOn = PlayerCombatStatusHud.ShowFigure;", options)
        # What it is, and why there is none on a stopwatch alone.
        self.assertIn('"PlayerHudFigureHint", "角色的像素头像，便于辨认；头顶只有秒表时不显示"', options)
        self.assertIn("_showFigure ? PlayerHeadFigure.Get(p.GetCharacterHeadUrl()) : null);", HEAD)
        # Loaded when the settings are read, and back to normal when they are reset.
        key = "XingShuConfigKeys.PlayerCombatHudShowFigure"
        self.assertIn(f"_showFigure = XingShuConfigService.GetBool({key}, {key}Default);", HUD)
        self.assertIn(f"XingShuConfigService.SetBool({key}, {key}Default);", HUD)
        self.assertIn(f"_instance._showFigure = {key}Default;", HUD)
        # The texture belongs to the game: it is read once and never released.
        self.assertNotRegex(FIGURE, r"ReleaseRef|AddRef|Dispose\(|Unload")
        self.assertEqual(re.findall(r"Object\.Destroy\((\w+)\)", FIGURE), ["copy"])
        self.assertIn("RenderTexture.ReleaseTemporary(small)", FIGURE)
        self.assertIn("RenderTexture.active = previous;", FIGURE)
        self.assertLess(FIGURE.index("Figures[url] = null;"), FIGURE.index(".AsyncLoad(url"))

    def test_character_on_top_does_not_push_the_plate_around(self):
        self.assertIn("spot.Crest = slot.Head.Crest * scale * unit.y;", BOARD)
        self.assertLess(BOARD.index("spot.Crest = "), BOARD.index("_headPlacement.Arrange("))
        # It hides at the upper edge of the screen and behind the game's display. That is decided
        # by the place the plate is going to, or it would flicker on the way.
        self.assertRegex(BOARD, r"PlateBox figure = slot\.Head\.Figure;\s+float zoom = panel\.scaleX \* unit\.x;\s+"
                                r"slot\.Head\.Crop\(spot\.Crest <= 0f \? 0f : PlayerHeadPlacement\.Seen\(\s+"
                                r"new PlateBox\(spot\.Box\.X \+ figure\.X \* zoom, spot\.Box\.Y, figure\.W \* zoom, spot\.Crest\), "
                                r"_headCovers, margin\)\);")
        self.assertLess(BOARD.index("_headPlacement.Arrange("), BOARD.index("slot.Head.Crop("))

    def test_an_offset_from_older_versions_is_not_added_again(self):
        # It made up for a height that was only guessed.
        keys = read("Core/XingShuConfigKeys.cs")
        self.assertIn('PlayerCombatHudHeadOffsetY = "XINGSHU_PLAYER_HEAD_OFF_Y_V2"', keys)
        self.assertNotIn('"XINGSHU_PLAYER_HEAD_OFF_Y"', keys)

    def test_board_reservation_happens_between_monsters_and_spawn_warnings(self):
        def order(source):
            return int(re.search(r"DefaultExecutionOrder\((\d+)\)", source).group(1))

        self.assertLess(order(MONSTER), order(HUD))
        self.assertLess(order(HUD), order(WARN))
        # The game moves its camera at 100. Plates laid out before that trail behind a walk.
        self.assertGreater(order(HUD), 100)
        self.assertIn("MonsterHeadBadgeHost.BoardPlacement()", BOARD)
        self.assertIn("_board != null && (!_between && _board.InColumn(box) || _board.IntersectsHud(box))", PLACE)
        # Where the plates end up, after the last of them has moved up.
        # A frame in which nothing has moved takes the plates from the last one, and reserves them as well.
        self.assertRegex(PLACE, r"if \(Changed\(\)\) Place\(spots\);\s+"
                                r"foreach \(HeadSpot spot in spots\) _board\?\.Reserve\(spot\.Box\);")
        self.assertIn("MonsterHeadBadgeHost.IntersectsHud(", WARN)
        self.assertIn("_placed.Clear();", PLACE)
        # The column on the left is wider than the game's own.
        rows = MONSTER.split("void ReservePlayerRows(", 1)[1].split("MonsterBadgeView RenderBadge(", 1)[0]
        self.assertIn("PlayerPanelRows.All[i].Taken(_rowParts);", rows)
        self.assertIn("var space = new PlateBox(part.x, part.y, part.width, part.height);", rows)
        self.assertIn("_placement.Reserve(space);", rows)
        self.assertIn("_placement.ReserveRow(whole);", rows)


if __name__ == "__main__":
    unittest.main()
