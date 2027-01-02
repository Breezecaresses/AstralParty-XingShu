using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Threading;
using FairyGUI;
using Tools;
using UI;
using UnityEngine;
using XingShu.Runtime;
using XingShuRuntime.Engine;
using XingShuRuntime.MatchPort;

namespace XingShuRuntime.Utilities;

// The report after a match: a button on the pages of the game, and the sheet it opens. The
// sheet is drawn as soon as the button can be seen, so it is there when somebody asks for it.
internal sealed class StatsReportView : StatsTouch
{
    // Above the end of a match, below the tips.
    private const int ButtonOrder = 330, SheetOrder = 340;
    private const int ResultPage = 2, Outside = 1;
    private const string SpeedStrip = "XINGSHU_SpeedPad";
    private const float Edge = 24f, Dim = .68f, FadeSeconds = .14f, SavedSeconds = 2.5f;

    private readonly StatsReportButton _button = new StatsReportButton(StatsRuler.Measure);
    private readonly StatsReport _report = new StatsReport(StatsRuler.Measure);
    private readonly List<PanelBox> _over = new List<PanelBox>(), _taken = new List<PanelBox>();
    private readonly List<PlateBox> _windows = new List<PlateBox>();
    private readonly StepAside _aside = new StepAside();
    private GComponent _corner, _table;
    // Where the button belongs, and where it is or is about to be.
    private PanelBox _home, _place;
    private GGraph _dim, _behind;
    private StatsPainter _buttonPainter, _sheetPainter;
    private StatsBoardData _data;
    private StatsScene _buttonLaid, _sheetLaid;
    private string _note, _written, _failed;
    private float _pixel, _unit = 1f, _shown, _savedUntil;
    private bool _open, _figures, _nameless, _saving, _laidOut, _covered;

    // The sheet lies over everything of the game.
    internal bool Open => _open;

    // In every frame of a match.
    internal void Tick(StatsBoardData numbers, long finished)
    {
        Tell();
        UIBattleSettlementPanel pages = numbers.Settled && StatsBoardSettings.Report ? StatsBoardSource.Settlement : null;
        if (pages == null || pages.step == null || pages.step.selectedIndex < ResultPage)
        {
            Hide();
            return;
        }
        Build();
        if (_note == null) _note = StatsBoardSource.Note(finished);
        if (_data == null || !_data.Same(numbers))
        {
            _data = numbers;
            _laidOut = false;
        }
        bool there = !SettlementScreenshot.Capturing;
        Locate();
        Point(there && (_open || !_covered));
        Lay();
        // One after the other: there is only one drawing in a frame.
        _buttonPainter.AskAgain();
        _sheetPainter.AskAgain();
        if (PlayerPanelRows.MayDraw())
        {
            if (_buttonPainter.Due) _buttonPainter.Work();
            else if (_sheetPainter.Due) _sheetPainter.Work();
        }
        _buttonPainter.Move(1f);
        _sheetPainter.Move(1f);
        Arrange(there);
    }

    private void Hide()
    {
        if (_corner == null) return;
        _open = false;
        _shown = 0f;
        _aside.Leave();
        Point(false);
        PanelParts.Show(_corner, false);
        PanelParts.Show(_table, false);
    }

    internal void Clear()
    {
        Remove();
        _aside.Leave();
        PanelParts.Drop(ref _corner);
        PanelParts.Drop(ref _table);
        _dim = _behind = null;
        _buttonPainter = _sheetPainter = null;
        _data = null;
        _note = null;
        _open = _figures = _nameless = _saving = _laidOut = _covered = false;
        _shown = _savedUntil = 0f;
        _buttonLaid = _sheetLaid = default;
    }

    private void Build()
    {
        if (_corner != null && !_corner.isDisposed && _corner.parent == GRoot.inst) return;
        Clear();
        _corner = new GComponent { name = "XINGSHU_StatsReportButton", touchable = false, opaque = false, sortingOrder = ButtonOrder };
        _table = new GComponent { name = "XINGSHU_StatsReport", touchable = false, opaque = false, sortingOrder = SheetOrder };
        GRoot.inst.AddChild(_corner);
        GRoot.inst.AddChild(_table);
        _table.AddChild(_dim = new GGraph { touchable = false, alpha = 0f });
        _table.AddChild(_behind = new GGraph { touchable = false, visible = false });
        _buttonPainter = new StatsPainter(_corner);
        _sheetPainter = new StatsPainter(_table);
        Build("XINGSHU_StatsReportTouch", SheetOrder);
    }

    private void Lay()
    {
        GRoot root = GRoot.inst;
        float pixel = PlayerPanelRows.Pixel, unit = Math.Min(StatsBoardLook.Unit, Math.Min((root.height - Edge) / StatsReport.Total, (root.width - Edge) / StatsReport.Width));
        if (_pixel != pixel || _unit != unit) _laidOut = false;
        _pixel = pixel;
        _unit = unit;
        var scene = new StatsScene { Data = _data, Finger = Stage.touchScreen, Hover = _open ? StatsHit.None : Hover };
        if (!_laidOut || !scene.Same(_buttonLaid))
        {
            _buttonLaid = scene;
            _button.Lay(scene, StatsBoardLook.Unit / pixel);
            _buttonPainter.Take(_button, _data, StatsBoardLook.Unit, pixel);
        }
        scene.Hover = _open && HoverIndex != Outside ? Hover : StatsHit.None;
        scene.Open = true;
        scene.Note = _note;
        scene.Figures = _figures;
        scene.Nameless = _nameless;
        scene.Keep = _saving ? "正在保存" : Time.unscaledTime < _savedUntil ? "已保存" : null;
        if (!_laidOut || !scene.Same(_sheetLaid))
        {
            _sheetLaid = scene;
            _report.Lay(scene, unit / pixel);
            _sheetPainter.Take(_report, _data, unit, pixel);
        }
        _laidOut = true;
    }

    private void Locate()
    {
        GRoot root = GRoot.inst;
        // Clear of a notch, like the windows of the game.
        float right = Mathf.Min(root.width, (root.width + Mathf.Ceil(Screen.safeArea.width / GRoot.contentScaleFactor)) * .5f);
        RightEdge.Buttons(out PanelBox column);
        _home = StatsReportButton.Place(right, column);
        MakeRoom(column);
        // What the players choose something to say from opens over it, and so does what they have said.
        _over.Clear();
        RightEdge.Lists(_over);
        RightEdge.Messages(_over);
        _covered = false;
        foreach (PanelBox box in _over) _covered |= box.Meets(_place);
    }

    // The ball and the windows of ours that stand on their own lie over it and take the pointer. They stay for
    // as long as somebody wants them, so the button has to go somewhere else.
    private void MakeRoom(PanelBox column)
    {
        GRoot root = GRoot.inst;
        _taken.Clear();
        if (column.W > 0f) _taken.Add(column);
        Rect ball = AssistBallGUI.BallShare;
        if (ball.width > 0f) _taken.Add(new PanelBox(ball.x * root.width, ball.y * root.height, ball.width * root.width, ball.height * root.height));
        _windows.Clear();
        XingShuOverlayInput.AddOpenWindows(_windows, 0f);
        float unit = 1f / GRoot.contentScaleFactor;
        foreach (PlateBox box in _windows) _taken.Add(new PanelBox(box.X * unit, box.Y * unit, box.W * unit, box.H * unit));
        // Without a size it is gone in a moment.
        GObject speed = root.GetChild(SpeedStrip);
        if (speed != null && speed.visible && speed.width > 0f) _taken.Add(new PanelBox(speed.x, speed.y, speed.width, speed.height));
        StatsReportButton.MakeRoom(_aside, _home, _taken, root.width, Time.unscaledTime);
        _aside.Move(Time.unscaledDeltaTime);
        _place = new PanelBox(_home.X + _aside.ToX, _home.Y + _aside.ToY, _home.W, _home.H);
    }

    private void Arrange(bool there)
    {
        GRoot root = GRoot.inst;
        _corner.SetXY(PanelGrid.Snap(_home.Right + _aside.X, _pixel), PanelGrid.Snap(_home.Y + _aside.Y, _pixel));
        PanelParts.Show(_corner, there && _buttonPainter.Ready && !_covered);

        // The dark comes at once. The sheet has to wait if somebody is faster than the drawing.
        PanelParts.Show(_table, there);
        if (_dim.width != root.width || _dim.height != root.height) _dim.DrawRect(root.width, root.height, 0, Color.clear, PanelParts.Color(PanelInk.Black));
        float step = Time.unscaledDeltaTime / FadeSeconds;
        _dim.alpha = PanelGrid.Clamp(_dim.alpha + (_open ? step : -step) * Dim, 0f, Dim);
        _shown = PanelGrid.Clamp(_shown + (_open && (_shown > 0f || _sheetPainter.Ready) ? step : -step), 0f, 1f);
        Vector2 middle = Middle;
        _sheetPainter.Root.SetXY(middle.x, middle.y);
        _sheetPainter.Root.alpha = _shown;
        // The corners of the sheet are round, and a picture has no holes.
        PanelBox sheet = StatsReport.Sheet;
        if (_behind.width != sheet.W * _unit || _behind.height != sheet.H * _unit)
            _behind.DrawRect(sheet.W * _unit, sheet.H * _unit, 0, Color.clear, PanelParts.Color(PanelInk.Ink));
        _behind.SetXY(middle.x + sheet.X * _unit, middle.y + sheet.Y * _unit);
        PanelParts.Show(_behind, _saving);
    }

    private Vector2 Middle => new Vector2(PanelGrid.Snap(GRoot.inst.width * .5f, _pixel), PanelGrid.Snap(GRoot.inst.height * .5f, _pixel));

    protected override StatsArea Find(Vector2 at)
    {
        if (!_laidOut || _corner == null) return default;
        if (!_open)
        {
            return _button.At((at.x - _corner.x) / StatsBoardLook.Unit, (at.y - _corner.y) / StatsBoardLook.Unit);
        }
        Vector2 middle = Middle;
        StatsArea area = _report.At((at.x - middle.x) / _unit, (at.y - middle.y) / _unit);
        // Beside it there is only the way back.
        return area.Hit != StatsHit.None ? area : new StatsArea { Hit = StatsHit.Close, Index = Outside };
    }

    protected override void Click(StatsArea area)
    {
        switch (area.Hit)
        {
            case StatsHit.Open:
                _open = true;
                break;
            case StatsHit.Close:
                if (!_saving) _open = false;
                break;
            case StatsHit.Numbers:
                if (!_saving) _figures = !_figures;
                break;
            case StatsHit.Names:
                if (!_saving) _nameless = !_nameless;
                break;
            case StatsHit.Save:
                if (_saving || Time.unscaledTime < _savedUntil || _shown < 1f || BattleStatsOverlay.Instance == null) break;
                _saving = true;
                BattleStatsOverlay.Instance.StartCoroutine(Save());
                break;
        }
    }

    private IEnumerator Save()
    {
        // Whatever has just been changed has to be on the screen, and the ground behind it.
        yield return null;
        for (int i = 0; i < 60 && _sheetPainter != null && !_sheetPainter.Ready; i++) yield return null;
        yield return null;
        yield return new WaitForEndOfFrame();
        try
        {
            Take();
        }
        catch (Exception ex)
        {
            Fail(ex.Message);
        }
        _saving = false;
    }

    private void Take()
    {
        if (_table == null || _table.isDisposed || !_open) return;
        PanelBox sheet = StatsReport.Sheet;
        Vector2 middle = Middle, from = GRoot.inst.LocalToGlobal(new Vector2(middle.x + sheet.X * _unit, middle.y + sheet.Y * _unit)),
            to = GRoot.inst.LocalToGlobal(new Vector2(middle.x + sheet.Right * _unit, middle.y + sheet.Bottom * _unit));
        int left = Math.Max(0, (int)Math.Ceiling(from.x)), right = Math.Min(Screen.width, (int)Math.Floor(to.x));
        int top = Math.Max(0, (int)Math.Ceiling(from.y)), bottom = Math.Min(Screen.height, (int)Math.Floor(to.y));
        if (right - left < 16 || bottom - top < 16) return;
        string folder = SettlementScreenshot.EnsureOutputFolder();
        if (string.IsNullOrEmpty(folder))
        {
            Fail("没有可以写入的目录");
            return;
        }
        byte[] png;
        var picture = new Texture2D(right - left, bottom - top, TextureFormat.RGB24, false);
        try
        {
            // The screen counts from below.
            picture.ReadPixels(new Rect(left, Screen.height - bottom, right - left, bottom - top), 0, 0, false);
            picture.Apply(false, false);
            png = ImageConversion.EncodeToPNG(picture);
        }
        finally
        {
            UnityEngine.Object.Destroy(picture);
        }
        if (!SettlementScreenshotPolicy.IsValidPng(png))
        {
            Fail("图片编码失败");
            return;
        }
        string path = Path.Combine(folder, "XingShu_Report_" + DateTime.Now.ToString("yyyyMMdd_HHmmss", CultureInfo.InvariantCulture) + ".png");
        _savedUntil = Time.unscaledTime + SavedSeconds;
        ThreadPool.QueueUserWorkItem(_ =>
        {
            try
            {
                File.WriteAllBytes(path, png);
                Interlocked.Exchange(ref _written, path);
            }
            catch (Exception ex)
            {
                Interlocked.Exchange(ref _failed, ex.Message);
            }
        });
    }

    private void Fail(string why) => Interlocked.Exchange(ref _failed, why ?? "");

    // Says how it went. Not the whole path: it has the name of the user in it, and matches are streamed.
    private void Tell()
    {
        string written = Interlocked.Exchange(ref _written, null), failed = Interlocked.Exchange(ref _failed, null);
        if (written != null)
        {
            string pictures = null;
#if !XINGSHU_ANDROID_PREVIEW
            pictures = Environment.GetFolderPath(Environment.SpecialFolder.MyPictures);
#endif
            bool usual = !string.IsNullOrEmpty(pictures) && written.StartsWith(pictures, StringComparison.OrdinalIgnoreCase);
            Tip("战报已保存到" + (usual ? "“图片”文件夹" : "游戏数据目录") + "的 XingShu/Settlements");
        }
        if (failed == null) return;
        _savedUntil = 0f;
        Tip("战报保存失败，请检查磁盘空间后重试");
        XingShuRuntimeHost.LogLifecycle("[XingShu StatsReport] " + failed);
    }

    private static void Tip(string words)
    {
        if (SimpleSingletonProvider<UIManager>.hasInstance) SimpleSingletonProvider<UIManager>.inst.systemTips?.ShowTips(words);
    }
}
