using System;
using System.Collections.Generic;
using Core.Scene;
using FairyGUI;
using GameLogic;
using Tools;
using UI;
using UnityEngine;
using XingShu.Runtime;
using XingShuRuntime.CameraPort;
using XingShuRuntime.Targeting;
using XingShuRuntime.UI;

namespace XingShuRuntime.Utilities;

// Shows what the four features for fights know, in one of three styles. Each of them leaves it here for as long as it knows
// something. When that is shown, and beside which native part, is decided in this one place.
public sealed class FightHudRuntime : MonoBehaviour
{
    // A fight opens with a film of one second. Should there be none, it is not waited for any longer than this.
    private const float NoFilm = .85f;
    private const float FadeSeconds = .12f;
    private const string WatchBarLayer = "__xs_battle_watch_bar_layer__";

    // Says what one spot of a part stands for. The spot stays the same while what it stands for may change.
    private sealed class Spot
    {
        internal readonly Func<string> Say;

        internal Spot(FightHudRuntime owner, int part, int index) => Say = () => owner.Tell(part, index);
    }

    // Where the game has put the two fighters, and what it shows beside them.
    private struct Plates
    {
        // Landed: the die of the attacker has stopped, and everybody can see it. Rolls: it has been thrown, and has not.
        internal bool There, Gone, Landed, Rolls, AttackerReady, DefenderReady;
        internal float AttackerX, AttackerY, DefenderX, DefenderY, Scale;
    }

    // Whatever has not been left again for a moment is not true any more.
    private static readonly PanelNote Wanted = new PanelNote(), PointsLeft = new PanelNote(), StatesLeft = new PanelNote(), OddsLeft = new PanelNote(), AdviceLeft = new PanelNote(), CourseLeft = new PanelNote();
    // What has been left last, what it was before the choice, and what is shown.
    private static readonly FightFacts Left = new FightFacts(), Known = new FightFacts(), Facts = new FightFacts();
    private static FightStatesPlace _statesPlace;
    private static FightHudRuntime _instance;

    private readonly PanelGuard _guard = new PanelGuard("fight");
    private readonly List<FightPiece> _pieces = new List<FightPiece>();
    private readonly List<Spot>[] _spots = new List<Spot>[(int)FightPart.Count];
    private readonly FightHudPlacing _placing = new FightHudPlacing();
    private FightWindow _window;
    private FightHudView _view;
    private FightRoom _room;
    private Plates _plates;
    private FightStage _stage;
    private FightSeat _seat;
    private Signal<bool, UIPanelType> _signal;
    // A fight has been announced and its film has not ended. The defender has made his choice. Its last blow has been decided.
    private bool _announced, _coming, _film, _chosen, _over;
    private bool _noPlates, _noSeat, _pictures, _told;
    private float _since, _lookAgain, _alpha, _top, _topAgain;

    // As long as any of the features is switched on in a match, so that no beginning of a fight is missed.
    internal static void Want()
    {
        Wanted.Leave(1f);
        if (_instance != null) return;
        GameObject host = XSRuntimeBridge.GetCanonicalHostObject();
        if (host != null) _instance = host.AddComponent<FightHudRuntime>();
    }

    // The features come here several times a second. As long as nothing has changed they have to bring the very same objects:
    // whether anything is drawn anew depends on that. Null is for what they do not know.
    internal static void LeavePoints(FightPoints attack, FightPoints defense, float size)
    {
        Left.Attack = attack;
        Left.Defense = defense;
        Left.PointsSize = size;
        PointsLeft.Leave(1f);
        Want();
    }

    internal static void LeaveStates(List<FightState> attacker, List<FightState> defender, bool detailed, bool named, FightStatesPlace place, float size)
    {
        Left.AttackerStates = attacker;
        Left.DefenderStates = defender;
        Left.Detailed = detailed;
        Left.Named = named;
        Left.StatesSize = size;
        _statesPlace = place;
        StatesLeft.Leave(1f);
        Want();
    }

    internal static void LeaveOdds(FightOdds odds, float size)
    {
        Left.Odds = odds;
        Left.OddsSize = size;
        OddsLeft.Leave(1f);
        Want();
    }

    // Also without any advice during the whole fight in which one defends: then the odds are left out. The one who attacks has both.
    internal static void LeaveAdvice(FightAdvice advice, float size)
    {
        Left.Advice = advice;
        Left.AdviceSize = size;
        AdviceLeft.Leave(1f);
        Want();
    }

    internal static void LeaveCourse(FightCourse course, float size)
    {
        Left.Course = course;
        Left.CourseSize = size;
        CourseLeft.Leave(1f);
        Want();
    }

    internal static void ClearCourse()
    {
        Left.Course = Known.Course = Facts.Course = null;
        CourseLeft.Drop();
    }

    // The shelf, in units of the screen, for whoever wants to stay clear of it.
    internal static bool TryGetShelf(out PanelBox box)
    {
        box = default;
        FightHudView view = _instance != null ? _instance._view : null;
        if (view == null || view.Root.isDisposed || !view.Root.visible || FightHudSettings.Style != FightHudStyle.Shelf || _instance._stage == FightStage.Challenge) return false;
        FightHudView.Part shelf = view.Parts[(int)FightPart.Board];
        box = shelf.Box;
        return shelf.Visible;
    }

    private void LateUpdate()
    {
        if (Wanted.Value <= 0f && !FightHudPlacing.Open)
        {
            Close();
            // Whatever else shows the same pictures goes on with them until the match is over.
            if (_pictures && !PlayerPanelRows.InMatch) DropPictures();
            return;
        }
        if (!_guard.Ready) return;
        try
        {
            Run(Time.unscaledTime);
        }
        catch (Exception ex)
        {
            Close();
            _guard.Report(ex);
        }
    }

    private void Run(float now)
    {
        UIFightWindow view = null;
        if (PlayerPanelRows.InMatch)
        {
            Listen();
            view = Look(now);
        }
        bool shown = false, ahead = false;
        if (view == null) _coming = _over = _told = false;
        else
        {
            shown = Follow(view, now);
            // What there is to draw is drawn while the film hides it.
            ahead = _coming && view.step.selectedIndex >= 2;
            if (shown || ahead) Show(view);
        }
        _alpha = view == null || ahead ? 0f : Mathf.MoveTowards(_alpha, shown ? 1f : 0f, Time.unscaledDeltaTime / FadeSeconds);
        if (_view != null && !_view.Root.isDisposed)
        {
            _view.Root.alpha = _alpha;
            PanelParts.Show(_view.Root, _alpha > 0f || ahead);
        }
        _placing.Tick(shown ? _view : null, view != null, view != null && view.step.selectedIndex != 1);
        if (shown) Point();
        PlayerPanelArt.Pump();
        PanelTip.TickWindow();
    }

    // ── What is going on ──

    private UIFightWindow Look(float now)
    {
        if (_window == null || _window.isDisposed || !_window.isShowing || _window.contentPane == null || _window.contentPane.isDisposed)
        {
            _window = null;
            if (now < _lookAgain || !SimpleSingletonProvider<UIManager>.hasInstance) return null;
            _lookAgain = now + .1f;
            _window = ShownNativeWindows.Find<FightWindow>(SimpleSingletonProvider<UIManager>.inst);
        }
        return _window != null ? _window.contentPane as UIFightWindow : null;
    }

    private void Listen()
    {
        Signal<bool, UIPanelType> signal = SimpleSingletonProvider<GameLogicManager>.inst.fight?.signal?.readyFight;
        if (signal == _signal) return;
        StopListening();
        _signal = signal;
        if (signal != null) signal.AddListener(OnReady);
    }

    private void StopListening()
    {
        if (_signal != null) _signal.RemoveListener(OnReady);
        _signal = null;
    }

    // The game waits for whoever listens. Other windows use the same signal under their own names.
    private void OnReady(bool begins, UIPanelType window)
    {
        if (begins && window == UIPanelType.None) _announced = true;
    }

    // Another fight than the one before, even if the window has never been closed: somebody strikes back.
    private void Announce(float now)
    {
        _announced = _over = _film = _told = false;
        _coming = true;
        _since = now;
        Left.Attack = Left.Defense = Known.Attack = Known.Defense = Facts.Attack = Facts.Defense = null;
        Left.AttackerStates = Left.DefenderStates = Known.AttackerStates = Known.DefenderStates = Facts.AttackerStates = Facts.DefenderStates = null;
        Left.Odds = Known.Odds = Facts.Odds = null;
        Left.Advice = Facts.Advice = null;
        Left.Course = Known.Course = Facts.Course = null;
        _view?.Forget();
    }

    // Returns whether there is anything to show.
    private bool Follow(UIFightWindow view, float now)
    {
        int step = view.step.selectedIndex;
        bool film = view.com_Show != null && view.com_Show.loader_Movie != null && view.com_Show.loader_Movie.visible;
        if (_announced || !_coming && (step < 2 || step == 2 && film)) Announce(now);
        if (step < 2) _since = now;
        else if (_coming)
        {
            // While one fight follows the other, the film is not there yet for a moment.
            if (film) _film = true;
            if (!film && (_film || now - _since >= NoFilm) || step > 2) _coming = false;
        }
        Look(view, step);
        if (step == 1)
        {
            _stage = FightStage.Challenge;
            return !NativeHideUiHelper.IsWindowInHideUi(_window);
        }
        if (step < 2 || step > 5)
        {
            _over |= step > 5;
            return false;
        }
        // Whoever only watches is not told that cards are being played.
        _stage = step < 4 ? FightStage.Cards : step == 4 ? FightStage.AttackDie : FightStage.Answer;
        FightLogic logic = SimpleSingletonProvider<GameLogicManager>.inst.fight;
        if (logic == null || !logic.fightStatus) return false;
        Measure();
        if (_coming) return false;
        // From here on the game shows the numbers itself.
        if (step == 5 && _plates.Gone || view.com_Show != null && view.com_Show.fightOver != null && view.com_Show.fightOver.playing) _over = true;
        return !_over && !_plates.Gone && logic.battleFightData != null && !(step < 5 && logic.battleFightData.isEnd);
    }

    // Not every version of the game has all that is asked for in the following. A method that asks for something that is not
    // there fails as a whole, so these stand by themselves.
    private void Look(UIFightWindow view, int step)
    {
        _seat = FightSeat.Watcher;
        _chosen = false;
        if (_noSeat) return;
        try
        {
            LookAt(view, step);
        }
        catch (Exception ex)
        {
            _noSeat = true;
            XingShuRuntimeHost.LogLifecycle("[FightHud] seat: " + ex.GetType().Name);
        }
    }

    private void LookAt(UIFightWindow view, int step)
    {
        _seat = view.playerState.selectedIndex == 0 ? FightSeat.Attacker : view.playerState.selectedIndex == 1 ? FightSeat.Defender : FightSeat.Watcher;
        _chosen = step == 5 && !view.group__audienceChoice.visible;
    }

    private void Measure()
    {
        _plates = default;
        if (_noPlates) return;
        try
        {
            MeasurePlates();
        }
        catch (Exception ex)
        {
            // They are where they usually are.
            _noPlates = true;
            _plates = default;
            XingShuRuntimeHost.LogLifecycle("[FightHud] plates: " + ex.GetType().Name);
        }
    }

    private void MeasurePlates()
    {
        BattleSceneController scene = BattleSceneController.inst;
        BattleShowDirector director = scene != null ? scene.directorManager : null;
        if (director == null || director.PKCamera == null || director.attacker == null || director.victim == null) return;
        UIFight_PlayerInfo first = director.attacker._UI, second = director.victim._UI;
        if (first == null || first.isDisposed || second == null || second.isDisposed) return;
        GComponent attack = first.com_Attack, defend = second.com_Defend;
        _plates.Gone = first.com_Attack.ShowUp.selectedIndex == 1;
        _plates.Landed = first.com_Attack.showPoint.selectedIndex > 0 && first.com_Attack.com_Point.group_Point.visible;
        // One that was put away before it had stopped goes on playing, unseen, until the next throw.
        _plates.Rolls = first.com_Attack.showPoint.selectedIndex > 0 && first.com_Attack.com_Point.aMovie_Dice.playing;
        _plates.AttackerReady = first.com_Attack.showReady.selectedIndex == 1;
        _plates.DefenderReady = second.com_Defend.showReady.selectedIndex == 1;
        Camera camera = director.PKCamera.PKMainCamera;
        if (camera == null || !On(camera, attack, 0f, out Vector2 a) || !On(camera, attack, 400f, out Vector2 b) || !On(camera, defend, 0f, out Vector2 c)) return;
        float scale = (b.x - a.x) / 400f;
        if (scale < .4f || scale > 2.5f) return;
        // What the camera adds to it by trembling is no other size.
        _plates.Scale = Math.Abs(scale - 1f) < .02f ? 1f : (float)Math.Round(scale * 50f) / 50f;
        _plates.AttackerX = a.x;
        _plates.AttackerY = a.y;
        _plates.DefenderX = c.x;
        _plates.DefenderY = c.y;
        _plates.There = true;
    }

    // They stand in the scene, in front of a camera of their own, so FairyGUI cannot tell where they are on the screen.
    private static bool On(Camera camera, GComponent part, float x, out Vector2 at)
    {
        Vector3 seen = camera.WorldToScreenPoint(part.displayObject.cachedTransform.TransformPoint(x, 0f, 0f));
        at = GRoot.inst.GlobalToLocal(new Vector2(seen.x, Screen.height - seen.y));
        return PortMath.Finite(at.x) && PortMath.Finite(at.y) && Math.Abs(at.x) < 9999f && Math.Abs(at.y) < 9999f;
    }

    // ── Showing it ──

    private void Show(UIFightWindow view)
    {
        if (_view == null || _view.Root.isDisposed || _view.Root.parent != view)
        {
            _view?.Dispose();
            // Over what the challenge shows, and under the cards, the buttons and the film.
            _view = new FightHudView(view, 1);
            _alpha = 0f;
        }
        _pictures = true;
        _room = Room(view.width, view.height);
        FightHudStyle style = FightHudSettings.Style;
        FightHudLayout.Place(style, Gather(view), _room, FightHudSettings.Moves(_statesPlace), _pieces);
        _view.Show(_pieces, _room, PlayerPanelRows.Pixel);
        if (_told || _coming) return;
        _told = true;
        XingShuRuntimeHost.LogLifecycle("[FightHud] style=" + style + "; stage=" + _stage + "; seat=" + _seat + "; window=" + Math.Round(_room.Wide) + "x" + Math.Round(_room.High) +
            "; plates=" + (_plates.There ? Math.Round(_room.AttackerX) + "," + Math.Round(_room.AttackerY) + " " + Math.Round(_room.DefenderX) + "," + Math.Round(_room.DefenderY) + " x" + _room.Plate : "unknown") + "; parts=" + _pieces.Count);
    }

    private FightRoom Room(float wide, float high)
    {
        FightRoom room = FightRoom.Usual(wide, high, _stage);
        room.Seat = _seat;
        Margins(ref room);
        room.Top = Top(Time.unscaledTime);
        if (!_plates.There || _stage == FightStage.Challenge) return room;
        room.AttackerX = _plates.AttackerX;
        room.AttackerY = _plates.AttackerY;
        room.DefenderX = _plates.DefenderX;
        room.DefenderY = _plates.DefenderY;
        room.Plate = _plates.Scale;
        room.AttackerReady = _plates.AttackerReady;
        room.DefenderReady = _plates.DefenderReady;
        return room;
    }

    // What is different on a phone.
    internal static void Margins(ref FightRoom room)
    {
        if (!XingShuMobileUIHelper.IsMobile) return;
        Rect safe = XingShuMobileUIHelper.SafeScreenRect;
        float unit = PlayerPanelRows.Pixel, right = Math.Max(0f, Screen.width - safe.xMax) * unit;
        room.Grow = 1.2f;
        room.Hold = true;
        room.Left = FightHudLayout.Edge + Math.Max(0f, safe.xMin) * unit;
        room.Right = FightHudLayout.Edge + right;
        room.Corner = 120f + right;
    }

    // Our own bar for those who watch a match lies over the window.
    private float Top(float now)
    {
        if (now < _topAgain) return _top;
        _topAgain = now + .3f;
        GObject bar = GRoot.inst.GetChild(WatchBarLayer);
        _top = bar == null || bar.isDisposed || !bar.visible ? 0f : XingShuMobileUIHelper.IsMobile ? 58f : 48f;
        return _top;
    }

    private FightFacts Gather(UIFightWindow view)
    {
        // The features are told at once how the die falls, and what comes of the choice. Nothing here gives it away: not while
        // the die still rolls on the screen, and not after the choice.
        if (!_chosen)
        {
            Known.Attack = Left.Attack;
            Known.Odds = Left.Odds;
            Known.Defense = Left.Defense;
            Known.AttackerStates = Left.AttackerStates;
            Known.DefenderStates = Left.DefenderStates;
        }
        // The progress is told at once as well, and it only goes up in a fight when somebody has fallen.
        // Keep the final step frozen too: at now == limit - 1, falling pushes progress to limit and makes Left.Course null.
        bool sameStep = Known.Course == null || (Left.Course == null ? !Known.Course.Next.End : Left.Course.Now == Known.Course.Now);
        if (_stage == FightStage.Challenge || !_chosen && sameStep) Known.Course = Left.Course;
        // Another style gives nothing away.
        else if (Known.Course != null && Left.Course != null && Left.Course.Style != Known.Course.Style) Known.Course = Known.Course.In(Left.Course.Style);
        // It is thrown in a step of its own. With the animations skipped the choice comes, and may be made, before it has stopped.
        bool rolls = _plates.There && (_stage == FightStage.AttackDie ? !_plates.Landed : _stage == FightStage.Answer && _plates.Rolls);
        if (!rolls || Known.Attack == null || Known.Attack.Rolled < 0) Facts.Attack = Known.Attack;
        if (!rolls || Known.Odds == null || !Known.Odds.Rolled) Facts.Odds = Known.Odds;
        Facts.Defense = Known.Defense;
        Facts.AttackerStates = Known.AttackerStates;
        Facts.DefenderStates = Known.DefenderStates;
        if (PointsLeft.Value <= 0f) Facts.Attack = Facts.Defense = null;
        if (StatesLeft.Value <= 0f) Facts.AttackerStates = Facts.DefenderStates = null;
        if (OddsLeft.Value <= 0f) Facts.Odds = null;
        Facts.Advised = AdviceLeft.Value > 0f && _seat == FightSeat.Defender;
        // It is about the seat he sits in now, and not about the fight before this one.
        bool his = AdviceLeft.Value > 0f && Left.Advice != null && _seat == (Left.Advice.Attacking ? FightSeat.Attacker : FightSeat.Defender);
        Facts.Advice = his && !rolls && Left.Advice.Choosing == (_stage == FightStage.Answer) && Asked(view) ? Left.Advice : null;
        Facts.Course = CourseLeft.Value > 0f ? Known.Course : null;
        Facts.CourseSize = Left.CourseSize;
        Facts.Detailed = Left.Detailed;
        Facts.Named = Left.Named;
        Facts.PointsSize = Left.PointsSize;
        Facts.StatesSize = Left.StatesSize;
        Facts.OddsSize = Left.OddsSize;
        Facts.AdviceSize = Left.AdviceSize;
        return Facts;
    }

    // It is still open what he will do. The buttons go before the game has moved on.
    private bool Asked(UIFightWindow view)
    {
        if (_stage == FightStage.Answer) return view.btn_Defend != null && view.btn_Defend.visible;
        return view.step.selectedIndex == 3 && view.com_Card != null && view.com_Card.btn_FinishPkCard != null && view.com_Card.btn_FinishPkCard.visible;
    }

    // ── Saying what something is ──

    private void Point()
    {
        Stage stage = Stage.inst;
        if (Stage.touchScreen && stage.touchCount == 0 || GObject.draggingObject != null || FightHudPlacing.Open || XingShuUICenter.Covers || Covered()) return;
        Vector2 at = GRoot.inst.GlobalToLocal(stage.touchPosition);
        for (int i = _view.Parts.Length - 1; i >= 0; i--)
        {
            FightHudView.Part part = _view.Parts[i];
            if (!part.Visible || !part.Find(at, out int index, out PanelBox box)) continue;
            Spot spot = SpotOf(i, index);
            // Above it, where the buttons and the cards are below. It goes there when there is no room below.
            if (box.Y > GRoot.inst.height * .5f) box = new PanelBox(box.X, box.Y, box.W, GRoot.inst.height);
            if (PanelTip.Free(spot)) PanelTip.Rest(spot, box, spot.Say, null, true);
            return;
        }
    }

    // The pointer is on a hand card, or on a window that lies over this one.
    private bool Covered()
    {
        GObject top = null;
        for (GObject at = GRoot.inst.touchTarget; at != null && at != GRoot.inst; at = at.parent)
        {
            if (at is UIHandCard_Button_Card) return true;
            top = at;
        }
        return top != null && top != _window && top.parent == GRoot.inst && GRoot.inst.GetChildIndex(top) > GRoot.inst.GetChildIndex(_window);
    }

    private Spot SpotOf(int part, int index)
    {
        List<Spot> spots = _spots[part] ?? (_spots[part] = new List<Spot>());
        while (spots.Count <= index) spots.Add(new Spot(this, part, spots.Count));
        return spots[index];
    }

    private string Tell(int part, int index)
    {
        if (_view == null || _view.Root.isDisposed) return null;
        object what = _view.Parts[part].What(index, out int number);
        if (what is FightState state) return Tell(state);
        if (what is List<FightState> states) return Tell(states, number);
        if (what is CourseStep step) return Tell(step);
        if (what is FightCourse course) return Tell(course);
        return what is FightPoints points && number < points.Cards.Count ? Tell(points.Cards[number]) : null;
    }

    private static string Tell(FightState state)
    {
        string rules = PanelTip.Body(state.Rules), body = "";
        if (state.Meaning.Length > 0) body = "[color=#" + PanelInk.Lit.ToString("X6") + "]" + PanelTip.Plain(state.Meaning) + "[/color]";
        if (rules.Length > 0) body += (body.Length > 0 ? "\n" : "") + rules;
        return PanelTip.Compose(PanelTip.Plain(state.Title), state.Lit ? state.Ink : PanelInk.Soft, PanelTip.Plain(state.Note), body, state.Lit || state.Mark != FightMark.Chip ? null : "当前充能或触发条件尚未满足");
    }

    // Those that have found no room.
    private static string Tell(List<FightState> states, int from)
    {
        const int Most = 10;
        string text = "";
        for (int i = from; i < states.Count; i++)
        {
            if (i - from == Most) return text + "\n还有 " + (states.Count - i) + " 个";
            FightState state = states[i];
            text += (text.Length > 0 ? "\n" : "") + PanelTip.Line(PanelTip.Plain(state.Title), state.Lit ? state.Ink : PanelInk.Soft, PanelTip.Plain(state.Note));
        }
        return text;
    }

    private static string Tell(FightCard card)
    {
        if (card.Id <= 0) return PanelTip.Line("盖着的牌", PanelInk.Text, "已经打出，还没翻开");
        string text = "";
        try
        {
            CardInfoConfigure cfg = card.Id.GetCardConfigure();
            if (cfg != null && cfg.DescId > 0) text = PanelTip.Body(cfg.DescId.GetLocal(UIStringType.Card));
        }
        catch
        {
            // Its name will do.
        }
        return PanelTip.Compose(PanelTip.Plain(card.Name), PanelInk.Text, card.Sign, text);
    }

    private static string Tell(CourseStep step)
    {
        string body = "";
        if (step.End) body = "进度到这里，本局失败。";
        else if (step.Turns == 0) body = "全队目前的进度。每轮开始时加 1，有玩家倒下时立即再加 1。";
        else if (!step.Comes) body = "没有已排定的刷怪。";
        foreach (SpawnWave wave in step.Waves)
        {
            string who = "";
            foreach (SpawnFace face in wave.Faces) who += (who.Length > 0 ? "、" : "") + face.Caption;
            body += (body.Length > 0 ? "\n" : "") + PanelTip.Plain(wave.Event + (who.Length > 0 ? "：" + who : wave.Brief.Length > 0 ? "：" + wave.Brief : ""));
        }
        return PanelTip.Compose("进度 " + step.At, PanelInk.Lit, step.Turns == 0 ? "现在" : "还差 " + step.Turns, body, null);
    }

    private static string Tell(FightCourse course)
    {
        string body = course.Stays ? "这次倒下不加进度。" : course.Next.End ? "进度会立即到 " + course.Next.At + "，本局失败。" : "进度会立即到 " + course.Next.At + (course.Next.Comes ? "，这一格的怪物随即出现。" : "，那里没有已排定的刷怪。");
        // When the match is lost nobody gets up any more.
        if (course.Stays || !course.Next.End) body += course.Returns ? "\n“从头开始”已就绪：下个自己的回合开始时起身，进度减 1。已经出现的怪物不会消失。" : "\n“从头开始”未就绪，起身时进度不会减少。";
        return PanelTip.Compose("在这场战斗中倒下", course.Harms ? PanelInk.Down : PanelInk.Up, "", body, null);
    }

    // ── The end of it ──

    private void Close()
    {
        StopListening();
        _placing.Close();
        if (_view == null) return;
        _view.Dispose();
        _view = null;
        _window = null;
        _alpha = 0f;
        _announced = _coming = _over = _told = false;
        PanelTip.Reset();
    }

    private void DropPictures()
    {
        _pictures = false;
        PlayerPanelArt.Reset();
    }

    private void OnDestroy()
    {
        Close();
        if (_pictures) DropPictures();
        if (_instance == this) _instance = null;
    }
}
