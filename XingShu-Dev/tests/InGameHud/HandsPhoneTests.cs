using System;
using System.Collections.Generic;
using System.Linq;
using XingShu.Runtime;
using XingShuRuntime.Utilities;

// The page a phone has in place of the guide in the launcher: what it offers in which state, and that all of it fits on the screen.
internal static class HandsPhoneTests
{
    private static int _checks;

    private static void Check(bool condition, string message)
    {
        if (!condition) throw new Exception("FAIL: " + message);
        _checks++;
    }

    private static float Width(string words, bool digits, float size)
    {
        float width = 0f;
        foreach (char letter in words) width += letter < 128 ? .58f : 1f;
        return width * size;
    }

    private static HandsPhoneLook Lay(HandsPhoneScene scene)
    {
        var look = new HandsPhoneLook(Width);
        look.Tell(scene);
        look.Lay(new StatsScene { Data = new StatsBoardData(), Finger = true }, 1f);
        return look;
    }

    private static HandsPhoneKey[] Keys(HandsPhoneLook look) =>
        look.Areas.Where(a => a.Hit == StatsHit.Open).Select(a => (HandsPhoneKey)a.Index).Where(k => k != HandsPhoneKey.Close).ToArray();

    private static string Words(HandsPhoneLook look) => string.Join("|", look.Parts.SelectMany(p => p.Texts).Select(t => t.Words));

    // Without the breaks between the lines.
    private static string Plain(HandsPhoneLook look) => Words(look).Replace("|", "");

    private static bool Has(HandsPhoneLook look, params HandsPhoneKey[] keys) => Keys(look).SequenceEqual(keys);

    private static int Main()
    {
        const string code = "趴绑定 12345678", note = "没有绑定成功。请回到手机助手再点一次“启动游戏并同步当前账号”，或改用 QQ 绑定码";
        foreach (CloudHandDiagnosticState state in Enum.GetValues(typeof(CloudHandDiagnosticState)))
        foreach (bool bound in new[] { false, true })
        foreach (bool match in new[] { false, true })
        foreach (bool steps in new[] { false, true })
        foreach (string sent in new[] { null, code })
        foreach (string said in new[] { "", note })
        foreach (bool late in new[] { false, true })
            Fits(Lay(new HandsPhoneScene { State = state, Bound = bound, Match = match, Steps = steps, Code = sent, Seconds = 117, Note = said, Expired = late }),
                state + (bound ? ", bound" : "") + (match ? ", in a match" : "") + (steps ? ", steps" : "") + (sent != null ? ", code" : "") + (said.Length > 0 ? ", note" : "") + (late ? ", expired" : ""));

        var scene = new HandsPhoneScene { State = CloudHandDiagnosticState.Unbound };
        Check(Has(Lay(scene), HandsPhoneKey.Helper, HandsPhoneKey.Group, HandsPhoneKey.Code) && Words(Lay(scene)).Contains("1080908767"), "two ways to bind it, and where the bot is");
        scene.Expired = true;
        Check(Has(Lay(scene), HandsPhoneKey.Helper, HandsPhoneKey.Group, HandsPhoneKey.Code) && Plain(Lay(scene)).Contains("绑定码过期了，请重新获取") && !Words(Lay(scene)).Contains("趴绑定"), "a code that is too old makes way for a new one");
        scene.Expired = false;
        scene.Code = code;
        scene.Seconds = 80;
        HandsPhoneLook look = Lay(scene);
        Check(Has(look, HandsPhoneKey.Helper, HandsPhoneKey.Group, HandsPhoneKey.Copy) && Words(look).Contains(code) && Words(look).Contains("1 分 20 秒"), "the code, how long it is good for, and a key to copy it");
        foreach (CloudHandDiagnosticState state in new[] { CloudHandDiagnosticState.LoginExpired, CloudHandDiagnosticState.AccountMismatch })
        {
            look = Lay(new HandsPhoneScene { State = state, Bound = state == CloudHandDiagnosticState.AccountMismatch, Match = true });
            Check(Has(look, HandsPhoneKey.Helper, HandsPhoneKey.Group, HandsPhoneKey.Code) && Words(look).Contains(HandsHelp.For(state, true).Title), state + ": bind it once more, and why");
        }
        // Whatever is known about the match before does not matter without a binding.
        Check(Words(Lay(new HandsPhoneScene { State = CloudHandDiagnosticState.Busy })).Contains("还没绑定账号"), "it says that nothing is bound");

        scene = new HandsPhoneScene { State = CloudHandDiagnosticState.Busy, Bound = true, Match = true };
        look = Lay(scene);
        Check(Has(look, HandsPhoneKey.Steps, HandsPhoneKey.Group, HandsPhoneKey.CopyHands) && Words(look).Contains("不用重新绑定"), "with all accounts in use there are two ways, and none of them is to bind it again");
        Check(Words(look).Contains("1080908767") && Plain(look).Contains("“uid”加你的游戏 UID"), "it says where the bot is, and what to send first");
        scene.Steps = true;
        look = Lay(scene);
        Check(Has(look, HandsPhoneKey.Back), "the steps have a way back");
        foreach (string word in new[] { "手牌监视", "一步步设置", "我只在手机上玩", "扫码登录", "手机上玩的这个号", "准备观战号", "交给星枢云端", "电脑可以关掉" })
            Check(Plain(look).Contains(word), "the steps are those of the launcher: " + word);
        foreach (CloudHandDiagnosticState state in Enum.GetValues(typeof(CloudHandDiagnosticState)))
        foreach (bool match in new[] { false, true })
            Check(Has(Lay(new HandsPhoneScene { State = state, Bound = true, Match = match, Steps = true }), HandsPhoneKey.Back), state + ": whoever reads the steps goes on reading");
        foreach (CloudHandDiagnosticState state in new[] { CloudHandDiagnosticState.Ready, CloudHandDiagnosticState.WaitingCards, CloudHandDiagnosticState.NoObserverInRoom, CloudHandDiagnosticState.Connecting })
            Check(Has(Lay(new HandsPhoneScene { State = state, Bound = true, Match = true }), HandsPhoneKey.Steps, HandsPhoneKey.Again), state + ": how it is, the steps, and a key to try again");
        foreach (CloudHandDiagnosticState state in new[] { CloudHandDiagnosticState.ServerUnavailable, CloudHandDiagnosticState.UnsupportedMode })
            Check(Has(Lay(new HandsPhoneScene { State = state, Bound = true, Match = true }), HandsPhoneKey.Again), state + ": nothing that would not help");
        foreach (CloudHandDiagnosticState state in new[] { CloudHandDiagnosticState.None, CloudHandDiagnosticState.Ready })
            Check(Plain(Lay(new HandsPhoneScene { State = state, Bound = true, Match = state != CloudHandDiagnosticState.None })).Contains("点队友头像旁的卡背就能看"), "it says that the hands have to be opened");
        Check(Has(Lay(new HandsPhoneScene { State = CloudHandDiagnosticState.None, Bound = true }), HandsPhoneKey.Steps, HandsPhoneKey.Again), "outside of a match as well");
        Console.WriteLine("Hands page on a phone: " + _checks + " checks passed");
        return 0;
    }

    private static void Fits(HandsPhoneLook look, string where)
    {
        float unit = Math.Min(1f, (1080f - 2f * HandsPhoneLook.Edge) / look.High);
        Check(look.High * unit <= 1080f, where + ": it is no higher than the screen");
        // The smallest texts of the design are 14 units high.
        Check(unit > .8f, where + ": and does not have to be much smaller for that: " + look.High);
        var sheet = new PanelBox(-HandsPhoneLook.Wide * .5f, -look.High * .5f, HandsPhoneLook.Wide, look.High);
        PanelBox[] keys = look.Areas.Where(a => a.Hit == StatsHit.Open).Select(a => a.Box).ToArray();
        Check(look.Areas.Count(a => a.Hit == StatsHit.Open && a.Index == (int)HandsPhoneKey.Close) == 1, where + ": it can be closed");
        for (int i = 0; i < keys.Length; i++)
        {
            Check(keys[i].X >= sheet.X && keys[i].Right <= sheet.Right && keys[i].Y >= sheet.Y && keys[i].Bottom <= sheet.Bottom, where + ": the keys are on the sheet");
            Check(keys[i].H * unit >= 48f && keys[i].W * unit >= 48f, where + ": a finger can hit them");
            for (int k = 0; k < i; k++) Check(!keys[i].Meets(keys[k]), where + ": they do not touch");
        }
        List<StatsText> texts = look.Parts.SelectMany(p => p.Texts).ToList();
        var lines = new List<PanelBox>();
        foreach (StatsText text in texts)
        {
            float width = Width(text.Words, text.Digits, text.Size), left = text.Align == StatsAlign.Left ? text.X : text.X - width * .5f;
            var line = new PanelBox(left, text.Middle - text.Size * .5f, width, text.Size);
            Check(line.X >= sheet.X + 10f && line.Right <= sheet.Right - 10f && line.Y > sheet.Y && line.Bottom < sheet.Bottom, where + ": the text stays on it: " + text.Words);
            foreach (PanelBox other in lines) Check(!line.Meets(other), where + ": no text lies on another: " + text.Words);
            lines.Add(line);
        }
        foreach (string word in new[] { "租约", "池", "快照", "桥接", "云端手牌", "优先", "封号", "官方", "无需", "不需要小号", "自动显示", "机器人", "允许观战", "。。" })
            Check(!Words(look).Contains(word), where + ": does not say " + word);
    }
}
