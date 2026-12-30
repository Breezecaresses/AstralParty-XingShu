"""What the standalone test cannot see: that the switch of the game is left alone, that everything is put back, and that
the launcher, the settings and the check of the game all mean this module and these fields."""
import json
import re
import unittest
from pathlib import Path


ROOT = Path(__file__).resolve().parents[2] / "src/XingShu.Runtime/XingShuRuntime"
REPO = Path(__file__).resolve().parents[3]


def flat(text):
    """Without what only makes it easier to read: blanks and new lines are left where two words would run together."""
    return re.sub(r"\s+", " ", re.sub(r"\s*([^\w\s])\s*", r"\1", text))


def code(name):
    """A file as it is built, without comments. Its texts lose their brackets and semicolons, so that those can be counted."""
    def keep(found):
        return re.sub(r"[(){}\[\];]", " ", found[0]) if found[0][0] in "\"'" else " "
    text = (ROOT / name).read_text(encoding="utf-8-sig")
    return flat(re.sub(r'"(?:\\.|[^"\\\n])*"|\'(?:\\.|[^\'\\\n])\'|//[^\n]*|/\*.*?\*/', keep, text, flags=re.S))


def methods(text):
    """What each method of a file does, by its name, whether it stands in braces or behind an arrow."""
    found = {}
    for start in re.finditer(r"\b(?:private|internal|public|protected)\b[^;={}()]*?\b(\w+)\([^()]*\)(=>|\{)", text):
        depth, end = 0, start.start(2)
        for end in range(end, len(text)):
            depth += (text[end] in "({[") - (text[end] in ")}]")
            if depth == 0 and text[end] == ("}" if start[2] == "{" else ";"):
                break
        found[start[1]] = found.get(start[1], "") + text[start.start(2):end + 1]
    return found


def reach(there, name, before=()):
    """What a method does, and whatever else of its file it uses for that, each of them on a page of its own."""
    text = "\f" + there[name]
    for used in sorted(set(re.findall(r"\w+", there[name])) & set(there) - {name, *before}):
        text += reach(there, used, (*before, name))
    return text


def listed(text, name):
    """What stands in the list that a field is given."""
    return re.search(r"\b%s=(?:new\b[^\[{]*(?:\[\])?)?[\[{](.*?)[\]}];" % name, text)[1]


POLICY = code("Utilities/PortraitChoicePolicy.cs")
STORE = code("Utilities/PortraitChoice.cs")
RECORDS = code("Utilities/PortraitChoiceRecords.cs")
RUNTIME = code("Utilities/PortraitChoiceRuntime.cs")
EDITIONS = code("Utilities/PortraitEditions.cs") + code("Utilities/PortraitEditions.Table.cs")
MODULE = {"PortraitChoicePolicy": POLICY, "PortraitChoice": STORE, "PortraitChoiceRecords": RECORDS, "PortraitChoiceRuntime": RUNTIME, "PortraitEditions": EDITIONS}
# The only one that reads something from outside and keeps it on the disk.
ART = code("Utilities/PortraitEditionArt.cs")
COMPATIBILITY = flat((REPO / "tools/check_runtime_compatibility.ps1").read_text(encoding="utf-8-sig"))
# The places of a skin, each usual one followed by that of its angel version, and the numbers that some of these pairs are known by.
FIELDS = re.findall(r'"(\w+_)"', RECORDS)
NUMBERS = {name: int(number) for constants in re.findall(r"\bconst int ([^;]*);", RECORDS) for name, number in re.findall(r"\b(\w+)=(\d+)", constants)}
# The question whether the launcher has this module, in either way to write its name.
ALLOWED = r'LauncherModules\.CanLoad\((?:nameof\(PortraitChoiceRuntime\)|"PortraitChoiceRuntime")\)'


class PortraitChoiceContracts(unittest.TestCase):
    def test_the_switch_of_the_game_is_only_read(self):
        # Whoever turns it has it saved and told to the server, and it is somebody's shield while they are streaming.
        for name, text in MODULE.items():
            for operation in ("Harmony", r"\bES3", "PlayerPrefs", r"\bSystem\.IO\b"):
                self.assertNotRegex(text, operation, name)
            # By its name it could be written without any of what is asked below.
            self.assertNotRegex(text, r'"[\w.:]*\bangelMode"|\bnameof\([\w.:]*\bangelMode\)', name)
        # The window with the pictures only looks at it as well.
        pages = {path.name: code("UI/Center/" + path.name) for path in sorted((ROOT / "UI/Center").glob("*.cs"))}
        self.assertIn("angelMode", pages["CenterGame.cs"])
        for name, text in {**MODULE, **pages}.items():
            for operation in ("SwitchAdultMode", "UpdateAdultModeState", r"\bangelMode(?:[-+*/%&|^?]{0,2}=(?![=>])|\+\+|--)", r"\b(?:ref|out) [\w.:]*\bangelMode\b"):
                self.assertNotRegex(text, operation, name)

    def test_the_check_of_the_game_asks_for_the_same_fields(self):
        # With one of them missing the module does nothing at all. That has to be known before a version is given out.
        asked = re.findall(r"@\(['\"]SkinStandingPaintingConfigureItem['\"],['\"](\w+)['\"]\)", COMPATIBILITY)
        self.assertEqual(12, len(set(FIELDS)))
        self.assertEqual(sorted(FIELDS), sorted(asked))
        # It also counts all places of an angel version. The busts are read without their field.
        angels = {field for field in FIELDS if "sfw" in field.lower()}
        self.assertEqual(angels | {"sfwBust_"}, set(re.findall(r"\b\w*sfw\w*_\b", COMPATIBILITY, re.I)))
        self.assertRegex(RECORDS, r"\.SfwBust\b")

    def test_a_usual_picture_stands_before_its_angel_version(self):
        # The places are counted, so the wrong way round the versions would change places without any error.
        usual, angel = FIELDS[::2], FIELDS[1::2]
        self.assertEqual([], [field for field in usual if "sfw" in field.lower()])
        self.assertEqual([field.lower() for field in usual], [field.lower().replace("sfw", "") for field in angel])
        # The two to look at on the page, and the busts, which come after all of these.
        known = {usual.index("character_"), usual.index("characterReady_"), len(usual), len(usual) + 1}
        self.assertEqual(set(), known - set(NUMBERS.values()))

    def test_the_rules_and_the_records_can_be_looked_at_without_the_game_running(self):
        for name in ("PortraitChoicePolicy", "PortraitChoiceRecords", "PortraitEditions"):
            self.assertNotIn("UnityEngine", MODULE[name], name)
        # The rules do not even know its tables.
        for used in re.findall(r"\busing (?:static )?([\w.]+);", POLICY):
            self.assertRegex(used, r"^System(\.|$)")
        self.assertNotRegex(POLICY, r"\b(?:Core|GameLogic|Tools|UI|FairyGUI|Google|GameSettings|StaticConfigure|Skin\w*Configure\w*)\b")

    def test_it_only_starts_when_the_launcher_has_it(self):
        self.assertRegex(RUNTIME, r"\bclass PortraitChoiceRuntime\b")
        # Found by its name, with the host or without anything.
        self.assertRegex(RUNTIME, r"\bstatic \w+ Install\((?:[\w.]*\bGameObject \w+)?\)")
        start = methods(RUNTIME)["Install"]
        asked = re.search("!" + ALLOWED + r"[^;]*?\breturn\b", start)
        self.assertIsNotNone(asked, "nobody asks the launcher")
        self.assertLess(asked.end(), start.index("AddComponent"))

    def test_nothing_else_of_it_is_taken_for_a_module(self):
        # Without the launcher everything is started that has such a method.
        for name in ("PortraitChoicePolicy", "PortraitChoice", "PortraitChoiceRecords", "PortraitEditions"):
            self.assertNotRegex(MODULE[name], r"\bInstall\b", name)
        self.assertNotRegex(ART, r"\bInstall\b")

    def test_the_records_are_put_back(self):
        there = methods(RUNTIME)
        # The list with nobody in it, and that this is what is written.
        nobody = re.findall(r"\bstatic readonly PortraitChoiceList (\w+)=new PortraitChoiceList\((?:\"\")?\);", RUNTIME)
        self.assertEqual(1, len(nobody))
        everybody = r"\b%s\b" % nobody[0]
        # It has to stay like this, so it is only ever handed on.
        self.assertEqual([], re.findall(everybody + r"(?:\.\w+|=(?!new ))", RUNTIME))
        back = r"\bPut\(" + everybody
        self.assertIn("OnDestroy", there)
        self.assertRegex(reach(there, "OnDestroy"), back, "not when it is unloaded")
        # What is done after an error does not count here.
        there["Update"] = re.sub(r"\bcatch\b[^{}]*\{(?:[^{}]|\{[^{}]*\})*\}", "", there["Update"])
        looks = reach(there, "Update")
        self.assertRegex(looks, ALLOWED)
        self.assertRegex(looks, back, "not when the launcher does not have it any more")
        on, theirs, between = r"\bPortraitChoice\.Enabled\b", r"\bPortraitChoice\.Choices\b", r"[^\f]{0,99}?"
        self.assertRegex(looks, f"(?<!!){on}{between}{theirs}{between}{everybody}|!{on}{between}{everybody}{between}{theirs}", "not when it is switched off")

    def test_a_game_without_the_redraw_only_loses_the_redraw(self):
        # The compiled module must not refer to it, or keep the panel in a variable of its type. Then the compiler does not
        # notice either that it is gone, so the check of the game has to.
        redraw = methods(RUNTIME)["Redraw"]
        self.assertRegex(redraw, r'\.GetMethod\("AdultMode",new\[\]\{typeof\(bool\)\}\)')
        self.assertNotRegex(RUNTIME, r"\.AdultMode\(")
        self.assertNotRegex(RUNTIME, r"(?<!\")\bBattleInfoPanel\b")
        self.assertNotRegex(RUNTIME, r"=[^;=]*\bbattleInfo;|\bbattleInfo is\b")
        self.assertRegex(COMPATIBILITY, r"-eq'UI\.BattleInfoPanel'.*-eq'AdultMode'.*\bthrow'Missing reflected method:UI\.BattleInfoPanel::AdultMode\(")

    def test_whatever_is_chosen_is_saved(self):
        # The pictures only change with the next version of the choices, and that comes with saving them.
        there = methods(STORE)
        self.assertRegex(there["Save"], r"\bVersion\+\+")
        self.assertRegex(there["Change"], r"\bchange\(\);.*\bSave\(\);")
        # Whatever changes the list does it in there, also when something is put back.
        self.assertRegex(STORE, r"\bset=>Change\(\(\)=>\{[^{}]*\bChoices\.Text=and<0\?value:[^;]*;Editions\.Text=and<0\?\"\":[^;]*;\}\);")
        # Without an edition the skin has the pictures of the game, so choosing a version takes the edition away.
        self.assertRegex(there["Set"], r"^=>Change\(\(\)=>\{Choices\.Set\(character,choice\);Editions\.Clear\(character\);\}\);"
                                       r"=>Change\(\(\)=>\{Choices\.Set\(character,skin,choice,Editions\.Alike\(character,skin,id,seen\)\);Editions\.Set\(character,skin,id\);\}\);$")
        self.assertRegex(there["Keep"], r"\bAction (\w+)=Choices\.Keep\(character\),(\w+)=Editions\.Keep\(character\);return\(\)=>Change\(\(\)=>\{\1\(\);\2\(\);\}\);")
        self.assertEqual(4, len(re.findall(r"(?<!void )\bChange\(", STORE)))
        # The settings of players are read once, and what they say about skins comes from the same text.
        self.assertRegex(there["Save"], r"\bPortraitChoices,_choices\.Text\)")
        self.assertRegex(there["Load"], r"_choices=new PortraitChoiceList\([^;]*\bPortraitChoices\b")
        self.assertRegex(there["Save"], r"\bPortraitEditions,_editions\.Text\)")
        self.assertRegex(there["Load"], r"_editions=new PortraitEditionList\([^;]*\bPortraitEditions\b")

    def test_older_pictures_only_come_from_the_wiki(self):
        # Everything that is asked for begins with one of these two, whatever the wiki answers.
        self.assertRegex(EDITIONS, r'\bSource="https://patchwiki\.biligame\.com/images/starengine/",Wiki="https://wiki\.biligame\.com/starengine/"')
        asked = re.findall(r"(?<!void )\bAsk\(shot,([^,]+),", ART)
        self.assertEqual(3, len(asked))
        for url in asked:
            self.assertRegex(url, r"^PortraitEditions\.(?:Source\+(?:shot\.Picture\.Path|path)|History\(shot\.Picture\))$")
        self.assertEqual(1, len(re.findall(r"\bUnityWebRequest\.\w+\(", ART)))
        self.assertIn("redirectLimit=0", ART)
        # Neither can the wiki send more than there is on the list, nor keep somebody waiting who gets nothing.
        self.assertRegex(ART, r"\bWatch\(shot,now\);if\(shot\.Request\.isDone")
        self.assertRegex(ART, r"\bshot\.Picture\.Bytes\)\|\|now-shot\.Moved>Stall\)shot\.Request\.Abort\(\)")
        # Nothing is shown or kept that is not what the list says.
        there = methods(ART)
        self.assertRegex(there["Came"], r"\bRight\(data,shot\.Picture\)\)\{if\(Decode\(shot,data\)\)\{Save\(")
        self.assertRegex(there["FromDisk"], r"\bRight\(data,shot\.Picture\)&&Decode\(shot,data\)")
        self.assertEqual(2, len(re.findall(r"(?<!bool )\bDecode\(", ART)))
        self.assertRegex(there["Right"], r"data\.Length!=picture\.Bytes.*\bSHA256\.Create\(\)")
        # The files of the game are left alone.
        self.assertEqual(1, len(re.findall(r"\bApplication\.\w+", ART)))
        self.assertIn("Application.persistentDataPath", there["FileOf"])

    def test_an_older_picture_is_there_before_the_game_is_sent_to_it(self):
        # The game does not find it anywhere else, and would show nothing.
        there = methods(RUNTIME)
        self.assertRegex(there["Older"], r"\bPortraitEditionArt\.Want\(one\)\?one:null")
        self.assertRegex(there["Put"], r"^\{PortraitEditionArt\.WantNothing\(\);bool changed=_records\.Put\(")
        want = methods(ART)["Want"]
        self.assertLess(want.index("if(!all)return false;"), want.index("Give("))
        self.assertLess(want.index("Give("), want.index("return true;"))
        # Between two scenes the game forgets it. It is given back in every frame, not only when something is looked at.
        self.assertRegex(there["Update"], r"^\{try\{PortraitEditionArt\.Tick\(\);\}.*\b_next\b")
        for name in ("_cachedTextureDict", "imageName_", "offsetX_", "offsetY_", "characterStateSkinOffsetX_", "characterStateSkinOffsetY_", "characterStateSkinScale_"):
            self.assertIn('"%s"' % name, ART)
            self.assertRegex(COMPATIBILITY, "'%s'" % name)

    def test_a_match_can_always_begin(self):
        # It waits for the skill videos of everybody in it. One that the game does not have must not be put in its place.
        question = re.search(r"\bFunc<string,bool>(\w+)", RECORDS)
        self.assertIsNotNone(question, "nobody asks")
        no = re.search(r"!%s\([^;{}]*\)\{?[^;{}]*\bPortraitChoicePolicy\.Follow\b" % question[1], RECORDS)
        self.assertIsNotNone(no, "the answer makes no difference")
        # What it is asked for is the last thing before that is called by its number.
        named = [word for word in re.findall(r"\w+", RECORDS[:no.start()]) if word in NUMBERS]
        self.assertEqual(FIELDS[::2].index("skillVideo_"), NUMBERS[named[-1]])
        # Whoever is asked must not say yes only because the game cannot be asked.
        asked = [name for name in re.findall(r"\bbool (\w+)\(string \w+\)", RUNTIME) if re.search(r"[(,]%s[,)]|=>%s\(" % (name, name), RUNTIME)]
        self.assertEqual(1, len(asked))
        there, locate = methods(RUNTIME)[asked[0]], methods(RUNTIME)["Locate"]
        self.assertRegex(there, r"\bcatch\b(?:(?!\breturn true\b).)*$")
        # It says yes when it was found, now or before, and in no other place.
        self.assertRegex(there, r"\bif\(Found\.Contains\(address\)\)\{?return true;")
        self.assertRegex(there, r"\bif\(Locate\(address,out _\)\)\{[^{}]*\breturn true;\}")
        self.assertEqual(2, there.count("return true"))
        self.assertRegex(there, r"\breturn false;\}$")
        # One of those that are asked says yes to whatever it is asked, and with nobody to ask there is no answer.
        self.assertRegex(locate, r'\bif\([^{};]*"LegacyResourcesLocator"[^{};]*\)\{?continue;')
        self.assertRegex(locate, r"\bif\(!asked\)\{?throw\b")
        self.assertRegex(locate, r"\bif\(!\(bool\)_locate\.Invoke\([^;]*\)\)continue;found=asks\[2\];return true;")
        self.assertEqual(1, locate.count("return true"))
        self.assertRegex(locate, r"\breturn false;\}$")

    def test_what_was_chosen_is_found_again(self):
        # Under another name, or under one that something else uses as well, the choices of the players would be gone.
        keys = code("Core/XingShuConfigKeys.cs")
        for key in ("XINGSHU_PORTRAIT_CHOICE_ENABLED", "XINGSHU_PORTRAIT_CHOICES", "XINGSHU_PORTRAIT_EDITIONS"):
            self.assertEqual(1, keys.count('"' + key + '"'), key)

    def test_the_launcher_starts_this_class(self):
        modules = json.loads((REPO / "AstralParty-Hub/src/shared/launcherModules.json").read_text(encoding="utf-8-sig"))
        self.assertEqual(["PortraitChoiceRuntime"], {module["id"]: module["types"] for module in modules}.get("portrait-choice"))
        self.assertEqual(["portrait-choice"], [module["id"] for module in modules if "PortraitChoiceRuntime" in module["types"]])

    def test_the_settings_have_its_page(self):
        centre = code("UI/XingShuUICenter.cs")
        order = [int(number) for number in re.findall(r"\d+", listed(centre, "DISPLAY_TAB_ORDER"))]
        names = re.findall(r'"([^"]*)"', listed(centre, "TAB_NAMES"))
        self.assertEqual(sorted(set(order)), sorted(order))
        self.assertIn(44, order)
        # The name of a page is looked up by its number, and one too few would leave the window empty.
        self.assertGreater(len(names), max(order))
        self.assertEqual("立绘版本", names[44])
        page = re.search(r"\bcase 44:(.*?)(?:\bcase\b|\bdefault\b)", methods(centre)["TabAvailable"])
        self.assertIsNotNone(page, "it is always there")
        self.assertRegex(page[1], "return " + ALLOWED)


if __name__ == "__main__":
    unittest.main()
