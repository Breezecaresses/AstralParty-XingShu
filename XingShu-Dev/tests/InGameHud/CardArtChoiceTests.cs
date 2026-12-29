using System;
using System.Collections.Generic;
using System.Linq;
using XingShuRuntime.UI.Ball;
using XingShuRuntime.UI.Center;
using XingShuRuntime.Utilities;

/// <summary>
/// Standalone tests for <see cref="CardArtChoicePolicy"/>, <see cref="CardArtChoiceList"/>, and
/// <see cref="CenterWindow"/>'s card-art picker (<c>CenterCardArt.cs</c>) — zero UnityEngine dependency.
/// </summary>
internal static class CardArtChoiceTests
{
    private const float Wide = 1920f, High = 1080f;
    private static int _checks;

    private static void Check(bool cond, string msg)
    {
        if (!cond) throw new Exception(msg);
        _checks++;
    }

    public static void Main()
    {
        TestCanonicalKeysAndSecurity();
        TestResampleMath();
        TestAutoBindMatching();
        TestChoiceListSerializationAndUndo();
        TestDesktopFolderOpenerPolicy();
        TestCenterCardArtWindowInteractions();
        Console.WriteLine("PASS: " + _checks + " card-art-choice policy & CenterCardArt window checks");
    }

    private static void TestDesktopFolderOpenerPolicy()
    {
        Check(
            DesktopFolderOpenerPolicy.PrepareOpenTarget("E:/Steam/steamapps/common/Astral Party/8vJXn6CN/xingshu/custom_cards/", true)
            == @"E:\Steam\steamapps\common\Astral Party\8vJXn6CN\xingshu\custom_cards",
            "Windows target preserves spaces as native backslash path without broken file:// prefix");
        Check(
            DesktopFolderOpenerPolicy.PrepareOpenTarget("D:/Games/吉星派对/modimg/", true)
            == @"D:\Games\吉星派对\modimg",
            "Windows target preserves Chinese path cleanly");
        Check(
            DesktopFolderOpenerPolicy.PrepareOpenTarget("E:/", true) == @"E:\",
            "Windows drive root preserves trailing backslash");
        Check(
            DesktopFolderOpenerPolicy.PrepareOpenTarget("E:", true) == @"E:\",
            "Windows bare drive letter gets trailing backslash");
        Check(
            DesktopFolderOpenerPolicy.PrepareOpenTarget("", true) == "",
            "Empty path rejected");
        string posix = DesktopFolderOpenerPolicy.PrepareOpenTarget("/tmp/xing shu", false);
        Check(posix.StartsWith("file://", StringComparison.OrdinalIgnoreCase), "Non-Windows target uses file URI");
    }

    private static void TestCanonicalKeysAndSecurity()
    {
        Check(CardArtChoicePolicy.CanonicalKey("UT_HandCard_10001") == "UT_HandCard_10001", "plain key");
        Check(CardArtChoicePolicy.CanonicalKey("UT_HandCard_10001_sfw") == "UT_HandCard_10001", "strip _sfw");
        Check(CardArtChoicePolicy.CanonicalKey("cards/UT_Event_30005_SFW.png?v=1") == "UT_Event_30005", "strip path/ext/query/sfw");
        Check(CardArtChoicePolicy.IsCardOrEventKey("UT_HandCard_10002"), "handcard recognized");
        Check(CardArtChoicePolicy.IsCardOrEventKey("UT_Event_30001_sfw"), "event sfw recognized");
        Check(!CardArtChoicePolicy.IsCardOrEventKey("UT_Hero_Card_101"), "portrait not treated as card");

        // Path traversal / absolute path rejection
        Check(CardArtChoicePolicy.SanitizeRelativeFile("../secret.png") == "", "reject parent traversal");
        Check(CardArtChoicePolicy.SanitizeRelativeFile("a/../../b.png") == "", "reject nested traversal");
        Check(CardArtChoicePolicy.SanitizeRelativeFile("C:\\Windows\\a.png") == "", "reject drive path");
        Check(CardArtChoicePolicy.SanitizeRelativeFile("pack1\\中文 (1).png") == "pack1/中文 (1).png", "normalize valid subfolder");
        Check(CardArtChoicePolicy.SanitizeRelativeFile("/leading/slash.jpg") == "leading/slash.jpg", "strip leading slash");

        // Round-trip encoding for Chinese + delimiters + spaces + parentheses
        string tricky = "合集/攻击 (大)=1;2%3.png";
        string enc = CardArtChoicePolicy.EncodeToken(tricky);
        Check(!enc.Contains("=") && !enc.Contains(";") && !enc.Contains(" "), "encoded token delimiter-safe");
        Check(CardArtChoicePolicy.DecodeToken(enc) == tricky, "decoded token exact match");
    }

    private static void TestResampleMath()
    {
        // 1920x1080 Cover -> centered 1080x1080 crop clamped to 512x512
        CardArtChoicePolicy.ComputeSquareResample(1920, 1080, CardArtChoicePolicy.CropCover, 512,
            out int outSide, out int cx, out int cy, out int cw, out int ch, out int dx, out int dy, out int dw, out int dh);
        Check(outSide == 512 && cx == 420 && cy == 0 && cw == 1080 && ch == 1080, "landscape cover crop");
        Check(dx == 0 && dy == 0 && dw == 512 && dh == 512, "landscape cover fills square");

        // 1920x1080 Fit -> 512x288 centered vertically in 512x512
        CardArtChoicePolicy.ComputeSquareResample(1920, 1080, CardArtChoicePolicy.CropFit, 512,
            out outSide, out cx, out cy, out cw, out ch, out dx, out dy, out dw, out dh);
        Check(outSide == 512 && cx == 0 && cy == 0 && cw == 1920 && ch == 1080, "landscape fit keeps full source");
        Check(dw == 512 && dh == 288 && dx == 0 && dy == 112, "landscape fit letterboxed cleanly");

        // 300x500 Portrait Fit -> 500x500 with horizontal padding
        CardArtChoicePolicy.ComputeSquareResample(300, 500, CardArtChoicePolicy.CropFit, 512,
            out outSide, out cx, out cy, out cw, out ch, out dx, out dy, out dw, out dh);
        Check(outSide == 500 && dw == 300 && dh == 500 && dx == 100 && dy == 0, "portrait fit pillarboxed cleanly");
    }

    private static void TestAutoBindMatching()
    {
        Check(CardArtChoicePolicy.MatchesAutoBind("UT_HandCard_10002.png", "UT_HandCard_10002", 10002, "攻击(大)"), "match by image key");
        Check(CardArtChoicePolicy.MatchesAutoBind("nunnan/UT_HandCard_10002_sfw.png", "UT_HandCard_10002", 10002, "攻击(大)"), "match by sfw key in subfolder");
        Check(CardArtChoicePolicy.MatchesAutoBind("10002.jpg", "UT_HandCard_10002", 10002, "攻击(大)"), "match by card id");
        Check(CardArtChoicePolicy.MatchesAutoBind("攻击（大）.png", "UT_HandCard_10002", 10002, "攻击(大)"), "match by fullwidth/halfwidth name");
        Check(!CardArtChoicePolicy.MatchesAutoBind("防御(中).png", "UT_HandCard_10002", 10002, "攻击(大)"), "reject unrelated name");
    }

    private static void TestChoiceListSerializationAndUndo()
    {
        var list = new CardArtChoiceList();
        list.SetVanilla("UT_HandCard_10001");
        list.SetCustom("UT_HandCard_10002", "表情包/猫猫 (1).png", CardArtChoicePolicy.CropFit);
        list.SetCustom("UT_Future_99999", "future.png", CardArtChoicePolicy.CropFollow);

        string saved = list.Text;
        var reloaded = new CardArtChoiceList(saved);
        Check(reloaded.Count == 3, "reloaded count 3");
        Check(reloaded.ModeOf("UT_HandCard_10001") == CardArtChoicePolicy.Vanilla, "vanilla round-trip");
        Check(reloaded.ModeOf("UT_HandCard_10001_sfw") == CardArtChoicePolicy.Vanilla, "sfw key resolves same entry");
        Check(reloaded.ModeOf("UT_HandCard_10002") == CardArtChoicePolicy.Custom, "custom round-trip");
        Check(reloaded.FileOf("UT_HandCard_10002") == "表情包/猫猫 (1).png", "chinese file path round-trip");
        Check(reloaded.CropOf("UT_HandCard_10002") == CardArtChoicePolicy.CropFit, "crop round-trip");
        Check(reloaded.FileOf("UT_Future_99999") == "future.png", "unknown future key preserved");

        Action undo = reloaded.Keep("UT_HandCard_10002");
        reloaded.SetFollow("UT_HandCard_10002");
        Check(reloaded.ModeOf("UT_HandCard_10002") == CardArtChoicePolicy.Follow, "set follow removes override");
        undo();
        Check(reloaded.ModeOf("UT_HandCard_10002") == CardArtChoicePolicy.Custom
            && reloaded.FileOf("UT_HandCard_10002") == "表情包/猫猫 (1).png", "undo restores custom file");

        reloaded.SetCrop("UT_HandCard_10002", CardArtChoicePolicy.CropCover);
        Check(reloaded.CropOf("UT_HandCard_10002") == CardArtChoicePolicy.CropCover, "set crop updates custom entry");

        // Malicious file path ignored
        reloaded.SetCustom("UT_HandCard_10003", "../hack.png");
        Check(reloaded.ModeOf("UT_HandCard_10003") == CardArtChoicePolicy.Follow, "path traversal ignored");
    }

    private sealed class FakeWorld : CenterWorld
    {
        internal bool FeatureOn = true;
        internal int Crop;
        internal readonly CardArtChoiceList List = new CardArtChoiceList();
        internal readonly List<CenterCard> CardData = new List<CenterCard>();
        internal readonly List<string> Files = new List<string>();
        internal int RefreshCount;
        internal int OpenFolderCount;

        internal FakeWorld()
        {
            Store.Switch("card-art-choice/on", () => FeatureOn, v => FeatureOn = v, true);
            Store.Many("card-art-choice/cards", new CenterBinding[0]);
            Store.Choice("card-art-choice/crop", () => Crop, v => Crop = v, 0);
            Store.Note("card-art-choice/where", () => "自定义图片文件夹：C:/Game/xingshu/custom_cards");
            Store.Press("card-art-choice/folder", () => OpenFolderCount++);
            Store.Press("card-art-choice/refresh", () => RefreshCount++);
            Store.Also("card-art-choice", () =>
            {
                string was = List.Text;
                if (was.Length == 0) return null;
                List.ClearAll();
                return () => List.Text = was;
            });
        }

        internal override bool Available(CenterFeature feature) => feature.Id == "card-art-choice";
        internal override List<CenterFeature> Plugins() => new List<CenterFeature>();
        internal override bool InMatch => false;
        internal override string KeyText(string shortcut) => "";
        internal override string KeyWaiting => null;
        internal override string KeyNews => null;
        internal override void ChangeKey(string shortcut) { }
        internal override void ClearKey(string shortcut) { }
        internal override void ResetKey(string shortcut) { }
        internal override void ResetKeys() { }
        internal override void CancelKey() { }
        internal override void OpenPage(int tab, object external) { }
        internal override void Close() { }
        internal override void OpenCenter() { }
        internal override void Placing(bool placing) { }
        internal override int Look { get; set; }
        internal override int Side { get; set; }
        internal override string Quick { get; set; } = "";
        internal override List<CenterDeed> QuickDeeds() => new List<CenterDeed>();
        internal override List<BallSitter> Sitters => new List<BallSitter>();
        internal override int UsualSitter => 0;
        internal override bool UsualKnown => false;
        internal override bool UsualAsked => false;
        internal override float BallStep => 1f;
        internal override string About => "test";
        internal override float WordsWidth(string text, float size, bool plain) => (text?.Length ?? 0) * size * 0.65f;
        internal override float WordsHeight(string text, float size, bool plain, float width) => size * 1.4f;

        internal override List<CenterCard> Cards => CardData;
        internal override List<string> CardCustomFiles => Files;
        internal override string CardCustomDir => "C:/Game/xingshu/custom_cards";
        internal override CardArtChoiceList CardChoices => List;
        internal override int CardCropMode => Crop;
        internal override void SetCardChoiceFollow(string imageKey) => List.SetFollow(imageKey);
        internal override void SetCardChoiceVanilla(string imageKey) => List.SetVanilla(imageKey);
        internal override void SetCardChoiceCustom(string imageKey, string relativeFile, int crop) => List.SetCustom(imageKey, relativeFile, crop);
        internal override void SetCardChoiceCrop(string imageKey, int crop) => List.SetCrop(imageKey, crop);
        internal override Action KeepCardChoice(string imageKey) => List.Keep(imageKey);
        internal override Action KeepAllCardChoices()
        {
            string snap = List.Text;
            return () => List.Text = snap;
        }
        internal override void RefreshCardFiles() => RefreshCount++;
        internal override string OpenCardFolder() { OpenFolderCount++; return "已打开素材文件夹"; }
    }

    private static List<CenterNode> Flatten(CenterNode root)
    {
        var all = new List<CenterNode> { root };
        for (int i = 0; i < all.Count; i++) all.AddRange(all[i].Children);
        return all;
    }

    private static void Press(CenterWindow w, string saysPrefix)
    {
        CenterNode hit = Flatten(w.Draw(Wide, High)).FirstOrDefault(n => n.Press != null && n.Says != null && n.Says.StartsWith(saysPrefix, StringComparison.Ordinal));
        Check(hit != null, "expected clickable button starting with: " + saysPrefix);
        hit.Press();
    }

    private static void TestCenterCardArtWindowInteractions()
    {
        var world = new FakeWorld();
        world.CardData.Add(new CenterCard { Id = 10001, ImageKey = "UT_HandCard_10001", Name = "攻击(小)", Desc = "造成基础伤害", Kind = CenterCard.Attack, Cost = 1, HasModImg = true });
        world.CardData.Add(new CenterCard { Id = 10002, ImageKey = "UT_HandCard_10002", Name = "攻击(大)", Desc = "造成高额伤害", Kind = CenterCard.Attack, Cost = 2, HasModImg = false });
        world.CardData.Add(new CenterCard { Id = 10003, ImageKey = "UT_HandCard_10003", Name = "防御(中)", Desc = "格挡伤害", Kind = CenterCard.Defense, Cost = 1, HasModImg = false });
        world.CardData.Add(new CenterCard { Id = 30001, ImageKey = "UT_Event_30001", Name = "好运降临", Desc = "获得星币", Kind = CenterCard.Event, Cost = -1, HasModImg = false });
        world.Files.Add("cat_meme.png");
        world.Files.Add("攻击(大).png");
        world.Files.Add("UT_Event_30001.jpg");

        var win = new CenterWindow(world) { Open = true };
        win.Choose("card-art-choice");

        // Detail panel shows 0 custom initially and opens visual modal
        List<CenterNode> detail = Flatten(win.Draw(Wide, High));
        Check(detail.Any(n => n.Text != null && n.Text.Contains("全部跟随默认")), "detail shows all default initially");
        Press(win, "看图自定义手牌");
        Check(win.Picking, "modal active");
        Check(world.RefreshCount >= 1, "opening modal refreshes custom files");

        // Modal shows vanilla art on left compare box and local gallery thumbnails
        List<CenterNode> modal = Flatten(win.Draw(Wide, High));
        Check(modal.Any(n => n.Shape == CenterShape.Art && n.Text == "vanilla:UT_HandCard_10001"), "vanilla preview address");
        Check(modal.Any(n => n.Shape == CenterShape.Art && n.Text == "cardthumb:1:cat_meme.png"), "local thumbnail rendered");

        // Click thumbnail to assign cat_meme.png to 攻击(小)
        Press(win, "cat_meme");
        Check(world.List.ModeOf("UT_HandCard_10001") == CardArtChoicePolicy.Custom, "thumbnail assigns custom mode");
        Check(world.List.FileOf("UT_HandCard_10001") == "cat_meme.png", "thumbnail assigns file");

        // Undo toast restores Follow
        Press(win, "撤销");
        Check(world.List.ModeOf("UT_HandCard_10001") == CardArtChoicePolicy.Follow, "undo restores follow");

        // Force vanilla on 攻击(小) (which has HasModImg=true)
        Press(win, "强制使用游戏原版");
        Check(world.List.ModeOf("UT_HandCard_10001") == CardArtChoicePolicy.Vanilla, "force vanilla works");

        // Auto-match binds 攻击(大) and 好运降临 by filename
        Press(win, "自动匹配");
        Check(world.List.FileOf("UT_HandCard_10002") == "攻击(大).png", "auto-match binds by Chinese name");
        Check(world.List.FileOf("UT_Event_30001") == "UT_Event_30001.jpg", "auto-match binds event by image key");

        // Filter to 事件 tab shows only event cards
        Press(win, "事件");
        List<CenterNode> evModal = Flatten(win.Draw(Wide, High));
        Check(evModal.Any(n => n.Key == "UT_Event_30001"), "event filter shows event card");
        Check(!evModal.Any(n => n.Key == "UT_HandCard_10002"), "event filter hides hand card");

        // Toggle crop mode updates custom crop
        Press(win, "裁剪：");
        Check(world.List.CropOf("UT_Event_30001") == CardArtChoicePolicy.CropFit, "crop button switches to fit");

        // Back closes modal cleanly
        win.Back();
        Check(!win.Picking, "Back closes card-art modal");
    }
}
