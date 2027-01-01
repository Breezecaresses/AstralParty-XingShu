using System.Collections.Generic;
using XingShu.Runtime;
using XingShuRuntime.UI.Center;

namespace XingShuRuntime.Utilities;

// What can be pressed on the page. Kept as the index of an area.
internal enum HandsPhoneKey { None, Close, Helper, Code, Copy, Steps, Back, CopyHands, Again, Group }

// What there is to say on the page about the hands of the others.
internal struct HandsPhoneScene
{
    internal CloudHandDiagnosticState State;
    // Bound: the server knows this account. Match: a cooperative one is going on. Steps: somebody has asked for them, and
    // reads them however the match goes on. Expired: there was a code, and it is too late to send it.
    internal bool Bound, Match, Steps, Expired;
    // What has to be sent to the bot, or null, and how long it can still be sent.
    internal string Code;
    internal int Seconds;
    // How the last press went. Empty when there is nothing to say.
    internal string Note;
    // The key that has just done something, which it says itself.
    internal HandsPhoneKey Done;

    // It has to be bound first, or once more.
    internal bool Binds => !Bound || State == CloudHandDiagnosticState.AccountMismatch || State == CloudHandDiagnosticState.LoginExpired;

    internal bool Same(in HandsPhoneScene other) => State == other.State && Bound == other.Bound && Match == other.Match && Steps == other.Steps && Expired == other.Expired
        && Code == other.Code && Seconds == other.Seconds && Note == other.Note && Done == other.Done;
}

// The page that a phone has in place of the guide in the launcher: binding the account, and what can be done while all
// public accounts are in use. The middle of the sheet is the origin.
internal sealed class HandsPhoneLook : StatsBoardLook
{
    internal const float Wide = 780f;
    // What is kept free around it on the screen.
    internal const float Edge = 20f;
    internal const string HandsWords = "趴手牌";
    // Where the bot is. The launcher and the web page name the same one, in shared/contact.ts.
    internal const string QqGroup = "1080908767";
    private const float Side = 30f, Inside = 24f, Corner = 20f, Line = 4f, KeyHigh = 66f, CloseSide = 60f;
    private const float TitleSize = 34f, TextSize = 22f, HeadSize = 24f, KeySize = 27f, CodeSize = 38f, Leading = 1.42f, Between = 14f;
    private const int Lit = 0x3A3115, LitText = 0xFFE7A3, Plain = 0x302A42, PlainLine = 0x6E6787, Quiet = 0x3D3654, Sheet = 0x262133;

    private struct Way
    {
        internal bool First;
        internal string Head, Text, Big, Key;
        internal HandsPhoneKey Hit;
        // Whoever is not in the group yet has to copy its number first.
        internal bool Group;
    }

    private readonly List<Way> _ways = new List<Way>();
    private HandsPhoneScene _now;
    // Goes down the sheet. Nothing is added while it is only measured.
    private float _y;
    private bool _measuring;
    private StatsPart _part;

    internal HandsPhoneLook(Ruler ruler) : base(ruler)
    {
    }

    internal float High { get; private set; }

    internal void Tell(in HandsPhoneScene scene) => _now = scene;

    protected override void Lay()
    {
        _y = 0f;
        _measuring = true;
        Content();
        High = _y;
        _measuring = false;
        _part = Part();
        var sheet = new PanelBox(-Wide * .5f, -High * .5f, Wide, High);
        _part.Round(sheet.Grow(Line), Corner + Line, PanelInk.Ink);
        _part.Round(sheet, Corner, Sheet);
        Area(StatsHit.Block, sheet.Grow(Line));
        _y = sheet.Y;
        Content();
    }

    private void Content()
    {
        _ways.Clear();
        string title, text;
        HandsHelp help = HandsHelp.For(_now.State, true);
        if (_now.Steps)
        {
            Head("在电脑上设置一次");
            Steps();
            Gap(20f);
            Key(HandsPhoneKey.Back, "返回", false, -Wide * .5f + Side, Wide - 2f * Side);
            Gap(Side);
            return;
        }
        if (_now.Binds)
        {
            // Without a binding of its own the state says nothing about this account.
            if (!_now.Bound && _now.State != CloudHandDiagnosticState.LoginExpired) help = HandsHelp.For(CloudHandDiagnosticState.Unbound, true);
            title = help.Title;
            text = help.Text;
            _ways.Add(new Way
            {
                First = true, Head = "装了星枢手机助手", Text = "会打开手机助手，用那里登录的账号绑定。", Key = "用手机助手绑定", Hit = HandsPhoneKey.Helper
            });
            _ways.Add(_now.Code == null
                ? new Way
                {
                    Head = "没装手机助手：用 QQ 绑定", Text = (_now.Expired ? "绑定码过期了，请重新获取。" : "") + "先加入 QQ 群 " + QqGroup + "，再获取绑定码，发到群里。",
                    Key = _now.Expired ? "重新获取绑定码" : "获取绑定码", Hit = HandsPhoneKey.Code, Group = true
                }
                : new Way
                {
                    Group = true, Head = "把这句话发到 QQ 群 " + QqGroup, Text = "还剩 " + Left(_now.Seconds) + "，发出后回到游戏等几秒。", Big = _now.Code,
                    Key = _now.Done == HandsPhoneKey.Copy ? "已复制" : "复制这句话", Hit = HandsPhoneKey.Copy
                });
        }
        else if (!_now.Match)
        {
            title = "账号已经绑好了";
            text = "进合作局后，" + HandsHelp.Press + "手牌";
            Setups();
        }
        else if (_now.State == CloudHandDiagnosticState.Busy)
        {
            title = help.Title;
            text = "你的账号已经绑好了，不用重新绑定。有空位时会自动接上，到时" + HandsHelp.Press;
            _ways.Add(new Way
            {
                First = true, Head = "有电脑：接上自己的小号", Text = "在电脑的星枢启动器里设置一次，登录的要是手机上玩的这个号。",
                Key = "看设置步骤", Hit = HandsPhoneKey.Steps
            });
            _ways.Add(new Way
            {
                Head = "没有电脑：在 QQ 群 " + QqGroup + " 里看文字版",
                Text = "在群里发“" + HandsWords + "”，会用文字回复队友的手牌。第一次用先发“uid”加你的游戏 UID，中间不用空格。忙的时候也可能要等。",
                Group = true,
                Key = _now.Done == HandsPhoneKey.CopyHands ? "已复制" : "复制“" + HandsWords + "”", Hit = HandsPhoneKey.CopyHands
            });
        }
        else if (_now.State == CloudHandDiagnosticState.Ready)
        {
            title = "已经连上";
            text = HandsHelp.Press + "手牌";
            Setups();
        }
        else
        {
            title = help.Title;
            text = help.Text;
            // An account of one's own changes nothing about these two.
            if (_now.State != CloudHandDiagnosticState.UnsupportedMode && _now.State != CloudHandDiagnosticState.ServerUnavailable) Setups();
        }
        Head(title);
        if (text.Length > 0) Words(text + "。", TextSize, PanelInk.Soft, -Wide * .5f + Side, Wide - 2f * Side);
        foreach (Way way in _ways)
        {
            Gap(18f);
            Box(way);
        }
        if (!_now.Binds && (!_now.Match || _now.State != CloudHandDiagnosticState.Busy))
        {
            Gap(20f);
            Key(HandsPhoneKey.Again, _now.Done == HandsPhoneKey.Again ? "正在连接…" : "重新连接", false, -Wide * .5f + Side, Wide - 2f * Side);
        }
        if (!string.IsNullOrEmpty(_now.Note))
        {
            Gap(14f);
            Words(_now.Note, TextSize, PanelInk.Notice, -Wide * .5f + Side, Wide - 2f * Side);
        }
        Gap(Side - 4f);
    }

    // While nothing is wrong as well: the next time all accounts may be in use.
    private void Setups() => _ways.Add(new Way
    {
        Head = "不想排队：接上自己的小号", Text = "要借电脑设置一次。", Key = "看设置步骤", Hit = HandsPhoneKey.Steps
    });

    private static string Left(int seconds) => seconds >= 60 ? seconds / 60 + " 分 " + seconds % 60 + " 秒" : seconds + " 秒";

    private void Steps()
    {
        float x = -Wide * .5f + Side, wide = Wide - 2f * Side;
        for (int i = 0; i < Setup.Length; i++)
        {
            Gap(i == 0 ? 6f : 14f);
            float from = _y, number = 40f;
            if (!_measuring)
            {
                _part.Round(new PanelBox(x, from - 1f, number, number), 9f, PanelInk.Lit);
                _part.Text((i + 1).ToString(), true, x + number * .5f, from - 1f + number * .5f, 26f, PickInk.OnLit, 0f, StatsAlign.Middle);
            }
            Gap(3f);
            Words(Setup[i], TextSize, PanelInk.Text, x + number + 16f, wide - number - 16f);
            if (_y < from + number) _y = from + number;
        }
        Gap(14f);
        Words("选了“交给星枢云端”以后，电脑可以关掉。", TextSize, PanelInk.Soft, x, wide);
    }

    // In the words of the guide in the launcher. The small account has to be handed over to the cloud: the other kind only
    // works for a game on the same computer.
    internal static readonly string[] Setup =
    {
        "在电脑上打开星枢启动器，点“模组”里的“手牌监视”，再点“一步步设置”，选“我只在手机上玩”。电脑也装了游戏的人，同样可以选这一项。",
        "选“扫码登录”，登录手机上玩的这个号。",
        "在“准备观战号”里接上小号，选“交给星枢云端”。",
        "回到手机，开一局合作局看看。",
    };

    private void Gap(float by) => _y += by;

    private void Head(string words)
    {
        Gap(Side - 4f);
        float middle = _y + TitleSize * .6f, right = Wide * .5f;
        if (!_measuring)
        {
            Word(_part, words, -Wide * .5f + Side, middle, TitleSize, PanelInk.Text, false, Wide - 2f * Side - CloseSide);
            var close = new PanelBox(right - CloseSide - 14f, middle - CloseSide * .5f, CloseSide, CloseSide);
            _part.Round(close.Grow(-6f), 10f, Over(StatsHit.Open, (int)HandsPhoneKey.Close) ? PlainLine : Quiet);
            _part.Text("×", false, close.MiddleX, close.MiddleY, 34f, PanelInk.Text, 0f, StatsAlign.Middle);
            Area(StatsHit.Open, close, (int)HandsPhoneKey.Close);
        }
        Gap(TitleSize * 1.2f + 14f);
    }

    private void Words(string words, float size, int ink, float x, float wide)
    {
        foreach (string line in CenterLines.Break(words, wide, letter => Measure(letter.ToString(), false, size)))
        {
            if (!_measuring) Word(_part, line, x, _y + size * Leading * .5f, size, ink, false);
            _y += size * Leading;
        }
    }

    private void Box(Way way)
    {
        float x = -Wide * .5f + Side, wide = Wide - 2f * Side, top = _y;
        if (!_measuring)
        {
            // Measured once more by itself: its ground lies below what is in it.
            _measuring = true;
            Inner(way, x, wide);
            var box = new PanelBox(x, top, wide, _y - top);
            _measuring = false;
            _y = top;
            _part.Round(box, 14f, way.First ? PanelInk.Lit : PlainLine);
            _part.Round(box.Grow(-2.5f), 11.5f, way.First ? Lit : Plain);
        }
        Inner(way, x, wide);
    }

    private void Inner(Way way, float x, float wide)
    {
        Gap(Inside - 4f);
        Words(way.Head, HeadSize, way.First ? LitText : PanelInk.Text, x + Inside, wide - 2f * Inside);
        Gap(2f);
        if (way.Big != null)
        {
            if (!_measuring) Word(_part, way.Big, 0f, _y + CodeSize * .8f, CodeSize, PanelInk.Lit, false, wide - 2f * Inside, StatsAlign.Middle);
            Gap(CodeSize * 1.6f);
        }
        Words(way.Text, TextSize, way.First ? LitText : PanelInk.Soft, x + Inside, wide - 2f * Inside);
        Gap(14f);
        x += Inside;
        wide -= 2f * Inside;
        if (way.Group)
        {
            float half = (wide - Between) * .5f, top = _y;
            Key(HandsPhoneKey.Group, _now.Done == HandsPhoneKey.Group ? "已复制" : "复制群号", false, x, half);
            _y = top;
            x += half + Between;
            wide = half;
        }
        Key(way.Hit, way.Key, way.First, x, wide);
        Gap(Inside);
    }

    private void Key(HandsPhoneKey key, string words, bool first, float x, float wide)
    {
        if (!_measuring)
        {
            var box = new PanelBox(x, _y, wide, KeyHigh);
            int face = first ? PanelInk.Lit : Quiet;
            _part.Round(box, 12f, Over(StatsHit.Open, (int)key) ? StatsInk.Mix(face, PanelInk.Edge, .2f) : face);
            Word(_part, words, box.MiddleX, box.MiddleY, KeySize, first ? PickInk.OnLit : PanelInk.Text, false, wide - 20f, StatsAlign.Middle);
            Area(StatsHit.Open, box, (int)key);
        }
        Gap(KeyHigh);
    }
}
