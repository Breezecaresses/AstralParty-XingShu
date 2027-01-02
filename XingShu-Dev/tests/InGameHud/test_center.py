import re
import unittest
from pathlib import Path


ROOT = Path(__file__).resolve().parents[2] / "src/XingShu.Runtime/XingShuRuntime"
CENTER = ROOT / "UI/Center"
CATALOG = (CENTER / "CenterCatalog.cs").read_text(encoding="utf-8-sig")
BINDINGS = "\n".join(path.read_text(encoding="utf-8-sig") for path in sorted(CENTER.glob("CenterBindings*.cs")))
BOARD = (ROOT / "UI/XingShuUICenter.Board.cs").read_text(encoding="utf-8-sig")
CENTRE = (ROOT / "UI/XingShuUICenter.cs").read_text(encoding="utf-8-sig")
# What may stand behind a line of the catalogue, by the short name it is written with.
KINDS = {"S": {"Switch"}, "G": {"Choice", "Bind"}, "P": {"Many"}, "R": {"Slide", "Percent"}, "B": {"Press"}, "T": {"Text"}, "N": {"Note"}, "C": {"Choice"}, "H": {"Many"}, "K": {"Many"}}


def features():
    """Each feature of the catalogue: its number of the old page, its lines as (kind, name, text), its places and keys."""
    found = {}
    body = CATALOG.split("internal static readonly CenterFeature[] Features", 1)[1]
    for block in body.split("new CenterFeature\n")[1:]:
        name = re.search(r'\bId = "([^"]+)"', block)[1]
        block = block.split("\n        },", 1)[0]
        lines = re.findall(r'\b([SGPRBTNCHK])\("([^"]+)"', block)
        lines += [("C", item) for item in re.findall(r'Kind = CenterKind\.Swatch, Id = "([^"]+)"', block)]
        places = re.search(r"Places = new\[\] \{([^}]*)\}", block)
        found[name] = {
            "tab": int(re.search(r"\bTab = (-?\d+)", block)[1]),
            "lines": lines,
            "places": re.findall(r'"([^"]+)"', places[1]) if places else [],
            "sum": re.findall(r'"([^"]+)"', (re.search(r"SumOf = new\[\] \{([^}]*)\}", block) or [None, ""])[1]),
            "go": "Go = true" in block,
            "whens": re.findall(r'When\("([^"]+)", (\d+)', block),
        }
    return found


def bound():
    """Every line that something is bound to, with the way it is bound."""
    found = {}
    # These lines are the same for two or three features.
    text = BINDINGS
    for method in ("BindRecordsWindow", "BindTeamPick"):
        shared = re.search(r"static void %s\(CenterStore s, string feature.*?\)\n\{(.*?)\n\}" % method, BINDINGS, re.S)[1]
        text += "".join(shared.replace('feature + "/', '"' + name + "/") for name in re.findall(r'\b%s\(s, "([^"]+)"' % method, BINDINGS))
    for kind, line in re.findall(r'\bs\.(\w+)\(\s*"([^"]+/[^"]+)"', text):
        found.setdefault(line, set()).add(kind)
    # The credit guard keeps its settings in an object of its own.
    for kind, line in re.findall(r'\bRoomCredit(Switch|Choice)\(s, "([^"]+)"', text):
        found.setdefault(line, set()).add(kind)
    # These two cost something.
    for line in re.findall(r'\bLazySwitch\(s, "([^"]+)"', text):
        found.setdefault(line, set()).add("Switch")
    return found


class CenterContracts(unittest.TestCase):
    def test_every_line_of_the_catalogue_does_something(self):
        binds, missing = bound(), []
        for name, feature in features().items():
            for kind, line in feature["lines"]:
                ways = binds.get(name + "/" + line, set())
                if not ways & KINDS[kind] and not (kind == "N" and re.search(r'N\("%s", "' % re.escape(line), CATALOG)):
                    missing.append(f"{name}/{line} ({kind}) is bound as {sorted(ways) or 'nothing'}")
            for place in feature["places"]:
                if "Place" not in binds.get(name + "/" + place, set()):
                    missing.append(f"{name}: no place {place}")
            for line in feature["sum"]:
                if "Switch" not in binds.get(name + "/" + line, set()):
                    missing.append(f"{name}: the switch counts {line}, which is none")
            if not feature["go"] and not feature["sum"] and "Switch" not in binds.get(name + "/on", set()):
                missing.append(f"{name}: no switch")
        self.assertEqual([], missing)

    def test_nothing_is_bound_that_nobody_sees(self):
        there = set()
        for name, feature in features().items():
            there.update(name + "/" + line for _, line in feature["lines"])
            there.update(name + "/" + place for place in feature["places"])
            there.update(name + "/" + line for line in feature["sum"])
            there.add(name + "/on")
        self.assertEqual([], sorted(line for line in bound() if line not in there and not line.startswith("look/")))

    def test_every_old_page_leads_to_a_feature(self):
        tabs = [feature["tab"] for feature in features().values()]
        # 8 and 9 are pages of the window itself. 27 has been empty for a long time.
        numbers = {int(number) for number in re.findall(r"case (\d+): return ", CENTRE.split("static bool TabAvailable(int index)", 1)[1].split("default:", 1)[0])}
        self.assertEqual([], sorted(numbers - {8, 9, 27} - set(tabs)))

    def test_every_full_page_can_be_made(self):
        made = set(re.findall(r"case (\d+):", BOARD.split("private bool BuildBoardPage(int tab)", 1)[1].split("default:", 1)[0]))
        self.assertEqual([], sorted(set(re.findall(r"OpenFullPage\((\d+)\)", BINDINGS)) - made))

    def test_every_key_of_a_feature_is_in_the_list_of_keys(self):
        body, listed = CATALOG.split("internal static readonly string[][] Shortcuts", 1)
        known = re.search(r"enum XingShuShortcut\s*\{(.*?)\}", (ROOT / "Core/XingShuHotkeys.cs").read_text(encoding="utf-8-sig"), re.S)[1]
        asked = set(re.findall(r'new\[\] \{ "[^"]+", "(\w+)" \}', body)) & set(re.findall(r"\w+", known))
        self.assertLessEqual({"SpeedFaster", "SpeedSlower", "SpeedHold", "HandOrganizerToggle"}, asked)
        self.assertEqual(asked - set(re.findall(r'new\[\] \{ "(\w+)", "', listed.split("};", 1)[0])), set())

    def test_a_condition_names_a_choice_of_the_same_feature(self):
        for name, feature in features().items():
            choices = {line for kind, line in feature["lines"] if kind == "G"}
            for choice, _ in feature["whens"]:
                self.assertIn(choice, choices, name)

    def test_what_can_be_shown_without_the_game_does_not_know_unity(self):
        for name in ("CenterCatalog", "CenterBinding", "CenterNode", "CenterGlyphs", "CenterWorld", "CenterWindow", "CenterRows", "CenterLooks",
                     "CenterPicker", "CenterPlacing", "CenterSketch", "CenterPictures", "CenterRaster", "CenterLines", "CenterPortraits", "CenterCardArt",
                     "CenterCredit", "CenterCreditTeams", "CenterCreditSource", "CenterEggs", "CenterMedals"):
            self.assertNotIn("UnityEngine", (CENTER / (name + ".cs")).read_text(encoding="utf-8-sig"), name)

    def test_nothing_is_claimed_or_bought_while_it_is_only_set(self):
        helper = (ROOT / "Utilities/LazyHelperRuntime.cs").read_text(encoding="utf-8-sig")
        body = helper.split("static void SetSubToggle(", 1)[1].split("\n    }\n", 1)[0]
        self.assertIn("if (enabled && run && self._masterEnabled)", body)
        self.assertEqual(1, body.count("_manualRunRequested"))
        self.assertIn("self._manualRunRequested = false;", helper.split("static void SetMasterEnabled(", 1)[1].split("\n    }\n", 1)[0])
        # Putting back the defaults only sets as well.
        self.assertEqual(2, BINDINGS.count("SetSubToggle(part, v > .5f, run: false)"))

    def test_only_what_the_player_can_reach_is_claimed(self):
        helper = (ROOT / "Utilities/LazyHelperRuntime.cs").read_text(encoding="utf-8-sig").replace("\r\n", "\n")
        def body(name):
            return helper.split(" " + name + "(", 1)[1].split("\n    }\n", 1)[0]
        # From the entrances of the game, never from the whole table or from what the server keeps.
        activities = body("static List<ActivityInfoConfigure> OpenActivities")
        self.assertIn("GetActivityHubData()", activities)
        self.assertIn("GetActivityInfos(Lobby)", activities)
        self.assertIn("info.UiType != UIType.Panel", activities)
        self.assertIn("LazyHelperPolicy.IsComebackActivity(info.Id, (int)info.PanelType, comebackActId)) continue;", activities)
        self.assertIn("open.Clear();", activities.split("catch", 1)[1])
        self.assertNotIn("StaticConfigure.Activity", helper)
        # Only on the screens that have the button, and only when it can be pressed.
        claims = body("bool TryDispatchActivityAndSignInClaim")
        self.assertIn("if (!LazyHelperPolicy.HasSignIn(info.PanelType.ToString())) continue;", claims)
        self.assertIn("if (rule == LazyHelperPolicy.ClaimRule.Never) continue;", claims)
        self.assertIn("LazyHelperPolicy.IsMissionClaimable(rule, md.Status, md.AchieveProgress, md.TaskTarget)", claims)
        self.assertIn("!t.ValidityTime()) continue;", claims)
        self.assertIn("var rule = LazyHelperPolicy.RuleOf(info.PanelType.ToString());", claims)
        self.assertIn("if (!ready) continue;", claims)
        self.assertIn("taskData.GetTaskId(false)", claims)
        self.assertIn("IsComebackSignInId(signIn, sid, cbSignInId, cbActId) ||", claims)
        self.assertIn("!signIn.CanSignIn(sid) || !signIn.GetCanSignInToday(sid)) continue;", claims)
        for gone in ("AdjustActivity(", "activityDict", "Activity?.InfoDict", "GetSignInID", "RequestGetDay7RewardC2S",
                     "sevenDayData", "task.taskDataDict", "ActivityPassDictField"):
            self.assertNotIn(gone, helper)
        # The tabs of the task screen that are closed, and the kinds of tasks behind them.
        tasks = body("bool TryDispatchTaskClaim")
        tab = body("static bool TaskTabIsOpen")
        self.assertIn("if (info != null && info.WelfareType == tab) return info.IsShow;", tab)
        self.assertNotIn("return true", tab)
        listed = body("static bool IsAchievementListed")
        for part in ("ConditionType.TotalCharacterWin", "ConditionType.TotalCharacterDone", "shields == null || shields.ContainsKey(config.Ref)",
                     "IsAchievementListed(true, shielded, logic.heroCard?.GetCardData(config.Ref)?.IsHas ?? false)"):
            self.assertIn(part, listed)
        self.assertIn("bool weekly = TaskTabIsOpen(WelfareType.Weekly);", tasks)
        self.assertEqual(2, tasks.count("if (weekly && "))
        self.assertIn("task.achieveDataDict != null && TaskTabIsOpen(WelfareType.Achieve))", tasks)
        self.assertIn("!IsAchievementListed(logic, t._Config)", tasks)
        self.assertEqual(["2", "3", "4"], sorted(re.findall(r"RequestTaskRewardC2S\([^,]+, (\d)\)", helper)))
        # The passes: only while the lobby has the way to them.
        passes = body("bool TryDispatchPassClaim")
        self.assertLess(passes.index("TimeHelper.ValidityTime(bpData.BattlePassInfo.BeginTime"), passes.index("RequestBattlePassTaskRewardC2S"))
        self.assertIn("refresh != TaskRefreshType.Daily && refresh != TaskRefreshType.Weekly) continue;", passes)
        self.assertIn("if (HasPassLevelReward(bpData) && ", passes)
        levels = body("static bool HasPassLevelReward")
        self.assertIn("kv.Value != null && kv.Value.VailReward) return true;", levels)
        self.assertIn("return data.surpassReward != null && data.surpassReward.VailReward;", levels)
        extra = body("bool TryDispatchActivityPassClaim")
        self.assertIn("in OpenActivities(logic, comebackActId))", extra)
        self.assertLess(extra.index("!HasPassItem(logic.task, pass, gear)) continue;"), extra.index("RequestReceiveReward"))
        self.assertIn("LazyHelperPolicy.IsPassItemClaimable(gear, mission.Status)", body("static bool HasPassItem"))
        # The screen of a pass may be open below: what the game had there comes back in any case.
        self.assertIn("ap.ActivityPassData = opened;", extra.split("finally", 1)[1])
        # Nothing while the first steps in the lobby cover the rest of it.
        for window in ("TutorialWindow", "GuideWindow"):
            self.assertIn("ShownNativeWindows.Find<" + window + ">(ui) != null", helper)

    def test_both_styles_of_the_popups_go_back_at_once(self):
        # Only the style that is on has a place in the settings. All three features share the two.
        for feature in ("shop-tracker", "chip-tracker"):
            self.assertRegex(BINDINGS, re.compile(r's\.Also\(\s*"%s"\s*,.{0,200}?popupsBack = TeamPickSettings\.BringBothHome\(\).{0,1800}?popupsBack\?\.Invoke\(\);' % feature, re.S), feature)
        self.assertIn('s.Also("skill-choice-showcase", TeamPickSettings.BringBothHome);', BINDINGS)
        # An arrow starts from where the popup is seen.
        self.assertIn("Step = TeamPickView.Step,", BINDINGS)

    def test_leaving_a_shop_is_noticed(self):
        observer = (ROOT / "MatchPort/MatchProtocolObserver.cs").read_text(encoding="utf-8-sig")
        body = observer.split("static void HandleShopBuy(", 1)[1].split("\n        }\n", 1)[0]
        self.assertIn("bool isClose = SelectionShowcaseStore.LeavesShop(model.BuyCards);", body)
        self.assertEqual(2, len(re.findall(r"^\s+isClose,$", body, re.M)))

    def test_the_versions_of_all_characters_go_back_at_once(self):
        # One by one each of them would be saved on its own, and whoever is not on the page would keep theirs.
        self.assertRegex(BINDINGS, re.compile(r's\.Also\(\s*"portrait-choice"\s*,.{0,400}?\bPortraitChoice\.Text\s*=\s*"".{0,200}?'
                                              r'\breturn\s*\(\)\s*=>[^;]*\bPortraitChoice\.Text\s*=', re.S))

    def test_the_characters_come_to_the_page_once_the_game_has_them(self):
        # Everything is bound long before the game has read its tables. If that was all, the page would stay empty.
        game = (CENTER / "CenterGame.cs").read_text(encoding="utf-8-sig")
        again = re.search(r"\bif\s*\(\s*CenterCast\.Look\(\)\s*\)\s*\{?\s*CenterBindings\.(\w+)\(", game)
        self.assertIsNotNone(again)
        self.assertIn('"portrait-choice/who"', BINDINGS.split("void " + again[1] + "(", 1)[1].split("static void ", 1)[0])

    def test_nobody_is_on_the_page_before_the_game_shows_them(self):
        # Its tables have characters and skins that are not out yet.
        cast = (CENTER / "CenterCast.cs").read_text(encoding="utf-8-sig")
        for asked in ("IsVailItem()", "IsClientShow"):
            self.assertIn(asked, cast)

    def test_a_version_is_kept_for_the_skin_it_was_chosen_for(self):
        # CenterPortraitsTests.cs presses the window with bindings of its own that are like these.
        one = re.sub(r"\s+", "", BINDINGS.split("static CenterBinding PortraitChoiceOf(CenterPortrait who)", 1)[1].split("\n}\n", 1)[0])
        self.assertIn("int[]told=who.Told,none=newint[0];", one)
        self.assertIn("Read=()=>skin.Numbered(PortraitChoice.Choices.Of(who.Id,skin.Id),PortraitChoice.Editions.Of(who.Id,skin.Id)),"
                      "Write=choice=>PortraitChoice.Set(who.Id,skin.Id,(int)Math.Round(choice)%CenterEdition.Step,Array.IndexOf(told,skin.Id)<0?none:told,skin.IdOf((int)Math.Round(choice)))", one)
        # Without a version of its own while the skins differ. To give it one takes theirs away, so that has to be remembered.
        self.assertIn("Read=()=>who.Common(i=>each[i].Read()),"
                      "Write=choice=>{if(choice<CenterEdition.Step)PortraitChoice.Set(who.Id,(int)Math.Round(choice));elseeach[0].Write(choice);}", one)
        self.assertIn("Each=each,Keep=()=>PortraitChoice.Keep(who.Id),", one)

    def test_a_change_of_anything_about_a_skin_is_seen(self):
        # What is not compared stays as it was until the game is started again.
        world = (CENTER / "CenterWorld.cs").read_text(encoding="utf-8-sig")
        cast = (CENTER / "CenterCast.cs").read_text(encoding="utf-8-sig")
        for kind in ("CenterPortrait", "CenterSkin", "CenterEdition"):
            text = re.sub(r"\binternal \w+ \w+(?:\([^)]*\))? =>", "", world.split("class " + kind + "\n", 1)[1].split("\n}\n", 1)[0])
            fields = [re.sub(r" =.*", "", name.strip()) for names in re.findall(r"internal (?:int|string|bool|List<CenterSkin>|List<CenterEdition>) ([^;(]+)", text) for name in names.split(",")]
            self.assertIn("Id", fields)
            same = cast.split("static bool Same(%s a, %s b)" % (kind, kind) if kind != "CenterPortrait" else "static bool Same(List<%s> a, List<%s> b)" % (kind, kind), 1)[1]
            for field in fields:
                self.assertRegex(same, r"\b(?:a|one)\.%s\b(?:\.Count)? [!=]= (?:b|other)\.%s\b" % (field, field), kind)

    def test_the_versions_are_called_what_their_numbers_mean(self):
        # The page does not know the rules and only counts. Two words the wrong way round, and everybody gets the other version.
        rules = (ROOT / "Utilities/PortraitChoicePolicy.cs").read_text(encoding="utf-8-sig")
        page = (CENTER / "CenterPortraits.cs").read_text(encoding="utf-8-sig")
        number = {name: int(value) for name, value in re.findall(r"\b(Follow|Angel|Usual)\s*=\s*(\d+)", rules)}
        words = [re.findall(r'"([^"]*)"', row) for row in re.findall(r"\{([^{}]*)\}", page) if '"纯真天使"' in row]
        self.assertEqual(1, len(words))
        self.assertEqual({"Follow": "跟随游戏", "Angel": "纯真天使", "Usual": "正常版"}, {name: words[0][value] for name, value in number.items()})

    def test_the_window_knows_which_version_the_game_shows(self):
        # What it does with that is looked at in CenterPortraitsTests.cs: the usual pictures wait for a click while others may be watching.
        game = (CENTER / "CenterGame.cs").read_text(encoding="utf-8-sig")
        self.assertIn("internal override bool AngelNow => global::Core.GameSettings.angelMode;", game)

    def test_the_bar_goes_away_when_everything_fits(self):
        # Told that it always stays, the list of Unity switches it on again in every frame.
        canvas = (CENTER / "CenterCanvas.cs").read_text(encoding="utf-8-sig")
        self.assertIn("verticalScrollbarVisibility = ScrollRect.ScrollbarVisibility.AutoHide;", canvas)
        self.assertNotIn("Bar.gameObject.SetActive", canvas)

    def test_an_older_version_finds_its_skin_again(self):
        change = CENTRE.split("internal static void SetCenterStyle(int style)", 1)[1].split("\n        }\n", 1)[0]
        self.assertIn("SetInt(XingShuConfigKeys.UiCenterDesktopStyle, next)", change)
        self.assertNotIn("UiCenterStyle,", change)

    def test_cancelling_lets_go_before_it_puts_anything_back(self):
        """A part that is still being dragged is saved once more when it is let go."""
        placing = (CENTER / "CenterPlacing.cs").read_text(encoding="utf-8-sig")
        cancel = placing.split("internal void CancelPlacing()", 1)[1].split("\n    }\n", 1)[0]
        self.assertIn("Show?.Invoke(false)", cancel)
        self.assertLess(cancel.index("Show?.Invoke(false)"), cancel.index("part.Back()"))
        fight = (ROOT / "Utilities/FightHudPlacing.cs").read_text(encoding="utf-8-sig")
        show = fight.split("internal static void Show(FightPlace place, bool on)", 1)[1].split("\n    }\n", 1)[0]
        self.assertLess(show.index("Handle.LetGoOfAny();"), show.index("_now = place;"))

    def test_a_part_of_a_fight_is_moved_from_where_it_is_seen(self):
        """It stops at the edge of the screen while its numbers go on, and nothing would be seen on the way back."""
        fight = (ROOT / "Utilities/FightHudPlacing.cs").read_text(encoding="utf-8-sig")
        begin = fight.split("_area.onTouchBegin.Add(", 1)[1].split("}));", 1)[0]
        self.assertLess(begin.index("Settle();"), begin.index("_x = FightHudSettings.X(_place);"))
        self.assertIn("Settle();", fight.split("private void LetGo()", 1)[1].split("\n        }\n", 1)[0])
        # The other way round for the one on the right, and kept right away.
        self.assertIn("Step = (x, y) => FightHudPlacing.Step(place, x * right * FightStep, y * FightStep),", BINDINGS)
        press = fight.split("internal static void Step(FightPlace place, float x, float y)", 1)[1].split("\n    }\n", 1)[0]
        self.assertLess(press.index("FightHudSettings.Move(place,"), press.index("FightHudSettings.Save(place);"))
        # Only along the arrow, and only once neither of the two can go on.
        step = fight.split("private static float Stepped(", 1)[1].split("\n    }\n", 1)[0]
        self.assertIn("if (by == 0f || _frames == null) return at + by;", step)
        self.assertIn("if (any && Math.Abs(own) >= Math.Abs(kept)) continue;", step)
        self.assertIn("return Handle.Inside(Handle.Inside(at, edge, kept) + by, edge, kept);", step)
        # The layout holds the board back before the view does.
        view = (ROOT / "Utilities/FightHudView.cs").read_text(encoding="utf-8-sig")
        self.assertIn("Kept = new Vector2(x - piece.X, y - piece.Y + piece.Held);", view)
        # Whatever belongs to the board stops together with it.
        show = view.split("internal void Show(List<FightPiece> pieces, in FightRoom room, float pixel)", 1)[1].split("\n    }\n", 1)[0]
        self.assertIn("Vector2 off = default;", show)
        self.assertIn("if (piece.Part == FightPart.Board && part.Visible) off = new Vector2(part.Kept.x, part.Kept.y - piece.Held);", show)
        along = show.split("if (piece.Along)", 1)[1].split("}", 1)[0]
        self.assertIn("piece.X += off.x;", along)
        self.assertIn("piece.Y += off.y;", along)
        self.assertLess(show.index("if (piece.Along)"), show.index("part.Show(piece, room, pixel);"))
        # The slider for the states goes as far as they can be dragged, or touching it would pull them back.
        far = re.search(r"\bFarY = (\d+)f", (ROOT / "Utilities/FightHudSettings.cs").read_text(encoding="utf-8-sig"))[1]
        self.assertIn(f'R("height", "上下位置", -{far}, {far}, ', CATALOG)

    def test_a_window_that_closed_itself_goes_away(self):
        tick = BOARD.split("private void TickBoard()", 1)[1].split("\n        }\n", 1)[0]
        self.assertLess(tick.index("AssistBallGUI.Instance?.SetMenuOpen(false);"), tick.index("if (!BoardSeen)"))
        self.assertLess(tick.index("if (_canvas.enabled) ShowBoard();"), tick.index("return;"))

    def test_the_panel_for_the_subtitles(self):
        body = lambda name: BOARD.split(name, 1)[1].split("\n        }\n", 1)[0]
        tick = body("private void TickBoard()")
        # It closes itself, and its module can go away.
        self.assertLess(tick.index("LeaveTune(true);"), tick.index("if (!BoardSeen)"))
        self.assertIn("_board.TuneOpen", tick.split("KeyCode.Escape", 1)[1].split("_board.Back();", 1)[0])
        self.assertIn("_board.TuneOpen", BOARD.split("private bool BoardSeen =>", 1)[1].split(";", 1)[0])
        # Never two windows at once.
        self.assertIn("LeaveTune(false);", body("private void SetBoardOpen(bool open)"))
        self.assertIn("LeaveTune(false);", body("internal static void SetQuickOpen(bool open, Rect ball)"))
        opening = body("internal static void OpenTune()")
        self.assertIn("SetBoardOpen(false);", opening)
        self.assertIn("AssistBallGUI.Instance?.SetMenuOpen(false);", opening)
        self.assertIn("StopPreview();", body("private void LeaveTune(bool back)"))
        # Turned off in the launcher, the module is still there but has no page.
        self.assertIn("!CanTune", tick)
        self.assertIn("!Instance.CanTune", opening)
        self.assertIn("_board.Find(CenterWindow.TuneOf) != null", BOARD.split("private bool CanTune =>", 1)[1].split(";", 1)[0])

    def test_a_plugin_that_was_replaced(self):
        mount = (ROOT / "Utilities/UtilityRuntime.cs").read_text(encoding="utf-8-sig").split("internal static bool ReloadAndMountOfficialModules(", 1)[1]
        self.assertLess(mount.index("InstallAllowedBuiltinModules(targetHost);"), mount.index("XingShuPluginEngine.RestReplacedPlugins();"))
        page = (ROOT / "UI/XingShuGlassSkin.cs").read_text(encoding="utf-8-sig")
        self.assertIn('case XingShuPluginState.Stopped: stateLabel = "没有运行"; break;', page)

    def test_the_ball_says_it_in_the_new_window(self):
        ball = (ROOT / "Utilities/AssistBallGUI.cs").read_text(encoding="utf-8-sig").replace("\r\n", "\n")
        toast = ball.split("public void ShowToast(string message, float duration = 2.5f)", 1)[1].split("\n\t}\n", 1)[0]
        self.assertRegex(toast, r"^\s*\{\s*if \(XingShuRuntime\.UI\.XingShuUICenter\.BoardActive\)\s*\{\s*"
                                r"XingShuRuntime\.UI\.XingShuUICenter\.TellAbove\(message, duration\);\s*return;")

    def test_what_has_no_switch_is_in_the_menu_of_the_ball(self):
        menu = (ROOT / "Utilities/PluginQuickMenu.cs").read_text(encoding="utf-8-sig")
        source = "\n".join(path.read_text(encoding="utf-8-sig") for path in ROOT.rglob("*Runtime.cs"))
        names = re.findall(r'"([^"]+)"', menu.split("HashSet<string> Own = new HashSet<string> {", 1)[1].split("}", 1)[0])
        self.assertEqual(names, ["voice_subtitle_adjust", "fps_unlock_cycle"])
        for name in names:
            self.assertIn(f'"{name}"', source)

    def test_the_window_keeps_clicks_from_the_play(self):
        self.assertIn("XingShuOverlayInput.Register(this, () => _board != null ? _boardCovers.width > 0f : _isOpen,", CENTRE)
        self.assertIn("XingShuOverlayInput.Register(this, () => _board != null && _boardNews.width > 0f, () => _boardNews);", CENTRE)
        area = BOARD.split("private static Rect BoardArea(CenterNode tree)", 1)[1].split("\n        }\n", 1)[0]
        self.assertIn('if (child.Key == "shade") return new Rect(0f, 0f, Screen.width, Screen.height);', area)

    def test_audit_hardening_guards(self):
        self.assertIn("XingShuComicSkin.RefreshPaletteFromConfig();", BOARD)
        self.assertIn("_board.Back();", BOARD)
        self.assertIn("XingShuPluginEngine.PluginsChanged += OnExternalPagesChanged;", CENTRE)
        self.assertIn("XingShuPluginEngine.PluginsChanged -= OnExternalPagesChanged;", CENTRE)
        self.assertIn('if (i >= 0 && i < TeamCloseAfter.Length)', BINDINGS)
        self.assertIn("StatsWidgetPcText", BINDINGS)
        showcase = (ROOT / "Utilities/SelectionShowcaseOverlay.cs").read_text(encoding="utf-8-sig")
        self.assertIn("if (!bare) XingShuRuntime.UI.XingShuUICenter.Close();", showcase)
        self.assertIn("_instance._previewBare = false;", showcase)

    def test_mobile_adaptation_guards(self):
        canvas = (CENTER / "CenterCanvas.cs").read_text(encoding="utf-8-sig")
        world = (CENTER / "CenterWorld.cs").read_text(encoding="utf-8-sig")
        game = (CENTER / "CenterGame.cs").read_text(encoding="utf-8-sig")
        looks = (CENTER / "CenterLooks.cs").read_text(encoding="utf-8-sig")
        self.assertIn("XingShuMobileSliderInput.Bind(part.Slider);", canvas)
        self.assertIn("SafeMargins(out float left, out float top, out float right, out float bottom)", world)
        self.assertIn("XingShuMobileUIHelper.SafeScreenRect", game)
        self.assertIn("AndroidCoreHotUpdater.HasUpdateAvailable", game)
        self.assertIn("if (!_world.IsMobile)", looks)
        self.assertIn("XingShuMobilePageLayout.Adapt(", BOARD)
        self.assertIn("case 3:", BOARD)
        self.assertIn("Input.touchCount", BOARD)

    def test_records_auto_hide_supports_custom_1_to_10_seconds(self):
        feats = features()
        binds = bound()
        for feat_id in ("shop-tracker", "chip-tracker"):
            lines = feats[feat_id]["lines"]
            self.assertIn(("R", "after-sec"), lines, feat_id)
            self.assertIn(("after", "0"), feats[feat_id]["whens"], feat_id)
            self.assertIn("Slide", binds.get(feat_id + "/after-sec", set()), feat_id)
        self.assertIn('R("after-sec", "自动收起秒数", 1, 10, 1, " 秒", false)', CATALOG)

    def test_zombie_fairygui_drag_never_locks_free_camera(self):
        overlay_input = (ROOT / "Utilities/XingShuOverlayInput.cs").read_text(encoding="utf-8-sig")
        self.assertIn("internal static void ClearStaleFairyDrag(", overlay_input)
        self.assertIn("internal static bool HasActiveFairyDrag()", overlay_input)
        self.assertIn("private void LateUpdate()", overlay_input)
        self.assertIn("ClearStaleFairyDrag(includeIdlePointer: true)", overlay_input)

        camera_native = (ROOT / "CameraPort/MapCameraNative.cs").read_text(encoding="utf-8-sig")
        self.assertIn("XingShuOverlayInput.HasActiveFairyDrag()", camera_native)
        self.assertNotIn("GObject.draggingObject != null", camera_native)

        self.assertIn("XingShuOverlayInput.ClearStaleFairyDrag(includeIdlePointer: true);", BOARD)

        # The hand has to hear of it: otherwise the drop zone stays lit after a dragged card was taken away.
        self.assertIn("HandCardOrganizerRuntime.NoteStoppedDrag(dragging);", overlay_input)
        organizer = (ROOT / "Utilities/HandCardOrganizerRuntime.cs").read_text(encoding="utf-8-sig")
        self.assertIn("if (card == null) card = _stoppedCard;", organizer)
        self.assertEqual(2, organizer.count("if (table != null) table.showHotZone.selectedIndex = 0;"))

        for rel in (
            "Utilities/InsightView.cs",
            "Utilities/SelectRoleMapNameHint.cs",
        ):
            src = (ROOT / rel).read_text(encoding="utf-8-sig")
            self.assertIn("StopDrag()", src, rel)

    def test_phones_do_not_show_what_only_a_computer_can_do(self):
        """A game in the background stands still on a phone: nothing there can bring it to the front."""
        self.assertRegex(CENTRE, r"#if XINGSHU_ANDROID_PREVIEW\s+case 47: return false;\s+#else\s+case 47: ")
        self.assertEqual(47, features()["bring-to-front"]["tab"])

    def test_speed_keep_readable_is_opt_in_and_wired_cleanly(self):
        """High-speed card/result hold stretching is opt-in (default off) and real-clock throttles avoid Time.unscaledTime."""
        feats = features()
        binds = bound()
        self.assertIn(("S", "keep-readable"), feats["game-speed"]["lines"])
        self.assertIn("Switch", binds.get("game-speed/keep-readable", set()))

        keys = (ROOT / "Core/XingShuConfigKeys.cs").read_text(encoding="utf-8-sig")
        self.assertIn("SpeedKeepReadableDefault = false;", keys)

        effects = (ROOT / "Utilities/SpeedEffects.cs").read_text(encoding="utf-8-sig")
        self.assertIn("Run(Part.EventCard, all > 1f && SpeedSettings.KeepReadable, all, real);", effects)

        videos = (ROOT / "Utilities/SpeedVideos.cs").read_text(encoding="utf-8-sig")
        self.assertNotIn("Time.unscaledTime", videos)
        self.assertIn("ThinkingClock.RealSeconds()", videos)

        watch = (ROOT / "Utilities/SkipAnimationWatch.cs").read_text(encoding="utf-8-sig")
        self.assertNotIn("Time.unscaledTime", watch)
        self.assertIn("SkillVideoSeconds(cfg.Mode, in ctx)", watch)
        self.assertIn("_characterClipDurations", watch)

    def test_pc_defaults_to_system_clock_with_managed_fallback(self):
        """PC defaults to system component (version.dll) while Android stays managed; missing/errored DLL transparently falls back to managed."""
        keys = (ROOT / "Core/XingShuConfigKeys.cs").read_text(encoding="utf-8-sig")
        self.assertRegex(
            keys,
            r"#if XINGSHU_ANDROID_PREVIEW\s+internal const int GameSpeedEngineModeDefault = 0;\s+#else\s+internal const int GameSpeedEngineModeDefault = 1;\s+#endif",
        )

        coord = (ROOT / "Features/XingShuSpeedEngineCoordinator.cs").read_text(encoding="utf-8-sig")
        self.assertIn("SpeedRules.DefaultEngineMode(SupportsNativeEngine)", coord)
        self.assertIn("SpeedRules.ResolveRequestedEngine(SupportsNativeEngine, saved)", coord)
        self.assertIn("SpeedRules.UsesNativeClock(", coord)
        self.assertIn("SpeedRules.FallsBackToManaged(", coord)
        self.assertIn("if (!UsingNative) return;", coord)

        controls = (ROOT / "Utilities/SpeedControls.cs").read_text(encoding="utf-8-sig")
        self.assertIn("internal static bool CanChange => true;", controls)
        self.assertIn("private static bool Component => UsingNative;", controls)

        gui = (ROOT / "Utilities/GameSpeedControllerGUI.cs").read_text(encoding="utf-8-sig")
        self.assertIn("bool usingNative = SpeedControls.UsingNative;", gui)
        self.assertIn("if (usingNative)", gui)
        self.assertIn("_log.Tick(SpeedControls.Applied, usingNative, real);", gui)

        self.assertIn("(int)XingShuSpeedEngineCoordinator.DefaultEngine", BINDINGS)
        self.assertIn("SpeedControls.FallingBackToManaged", BINDINGS)
        self.assertIn("已自动回退为“游戏内”加速", BINDINGS)


if __name__ == "__main__":
    unittest.main()
