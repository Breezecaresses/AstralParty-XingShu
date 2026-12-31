using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using FairyGUI;
using Tools;
using UI;
using UnityEngine;
using XingShuRuntime.Utilities;

namespace XingShuRuntime.VoiceSubtitle;

internal sealed class SubtitleStage
{
	private sealed class Card
	{
		public Drawing Drawing;

		public SubtitleSheet Sheet;

		public GComponent Body;

		public Line Line;

		public Plan Plan;

		public NTexture Face;

		public float Scale;

		public float TipX;

		public float TipY;

		public float At;

		public bool Again;
	}

	private const int Top = 2000;

	private const int SampleTop = 10100;

	private const float FaceWidth = 96f;

	private const float TipSlack = 16f;

	private const float TipPause = 0.25f;

	private const string SampleZh = "有钱可以为所欲为！";

	private const string SampleJa = "金がものを言うんや、何でもな？";

	private const string SampleName = "帕露南";

	private const string SampleFace = "UT_Hero_ProfilePhoto_101";

	private readonly SubtitleSettings _settings;

	private readonly Action<string> _log;

	private readonly Action<string> _trace;

	private readonly ScreenReader _reader = new ScreenReader();

	private readonly Cast _cast = new Cast();

	private readonly FontMeasure _measure = new FontMeasure();

	private readonly Director _director;

	private readonly List<Card> _cards = new List<Card>();

	private GComponent _layer;

	private Line _sample;

	private TextureLoader _sampleFace;

	private bool _inBattle;

	private bool _direct;

	private float _nextCheck;

	private float _opacity;

	private float _wide;

	private float _high;

	private readonly Stopwatch _clock = Stopwatch.StartNew();

	private int _frames;

	private double _frame;

	private double _spent;

	private double _slowest;

	public bool Broken { get; private set; }

	public SubtitleStage(SubtitleSettings settings, Action<string> log)
	{
		_settings = settings;
		_log = log;
		_trace = (VoiceTap.Trace ? log : new Action<string>(Nothing));
		_director = new Director(new Placer(_measure), _cast, _trace);
	}

	private static void Nothing(string text)
	{
	}

	public void Hear(VoicePlay play, VoiceRecording rec)
	{
		if (Broken)
		{
			return;
		}
		try
		{
			Say(play, rec);
		}
		catch (Exception ex)
		{
			Fail("安排字幕", ex);
		}
	}

	public void Update()
	{
		if (!Broken)
		{
			Count();
			double totalMilliseconds = _clock.Elapsed.TotalMilliseconds;
			try
			{
				Step();
			}
			catch (Exception ex)
			{
				Fail("显示字幕", ex);
			}
			if (_director.Busy)
			{
				_frame = _clock.Elapsed.TotalMilliseconds - totalMilliseconds;
			}
		}
	}

	public void LateUpdate()
	{
		if (!Broken && _layer != null)
		{
			double totalMilliseconds = _clock.Elapsed.TotalMilliseconds;
			try
			{
				Follow();
			}
			catch (Exception ex)
			{
				Fail("移动字幕", ex);
			}
			if (_frame > 0.0)
			{
				_frame += _clock.Elapsed.TotalMilliseconds - totalMilliseconds;
			}
		}
	}

	private void Count()
	{
		if (!(_frame <= 0.0))
		{
			_frames++;
			_spent += _frame;
			_slowest = Math.Max(_slowest, _frame);
			_frame = 0.0;
		}
	}

	public void Report()
	{
		if (_inBattle)
		{
			_inBattle = false;
			Count();
			_log("离开对局，" + _director.Total() + "，" + _reader.Cost() + "，头顶位置取自" + ((_cast.PlateFrom.Length > 0) ? _cast.PlateFrom : "（没有用到）") + "，备了 " + _cards.Count + " 份部件，有字幕时每帧平均 " + Num((_frames == 0) ? 0.0 : (_spent / (double)_frames)) + " 毫秒，最慢 " + Num(_slowest) + " 毫秒，共 " + _frames + " 帧");
			_frames = 0;
			_spent = (_slowest = 0.0);
		}
	}

	private static string Num(double value)
	{
		return value.ToString("0.0", CultureInfo.InvariantCulture);
	}

	public bool Preview(float seconds)
	{
		if (Broken)
		{
			return false;
		}
		try
		{
			return Show(seconds);
		}
		catch (Exception ex)
		{
			Fail("显示示例", ex);
			return false;
		}
	}

	public void StopPreview()
	{
		_director.Remove(samples: true, "");
	}

	public void Silence()
	{
		_director.Remove(samples: false, "“显示字幕”关掉了");
	}

	public void Retry()
	{
		Broken = false;
	}

	public void Dispose()
	{
		Broken = true;
		try
		{
			Report();
			Clear();
		}
		catch (Exception ex)
		{
			_log("收起字幕时出错：" + VoiceTap.OneLine(ex));
		}
	}

	private void Fail(string what, Exception ex)
	{
		_log(what + "时出错，已停止显示字幕：" + VoiceTap.OneLine(ex));
		Dispose();
	}

	private void Say(VoicePlay play, VoiceRecording rec)
	{
		VoiceLine line = rec.Line;
		if (line == null || line.Zh.Length == 0)
		{
			return;
		}
		string text = ((!_settings.Show) ? "“显示字幕”关着" : (play.Unheard ? "游戏静音了" : ((!ScreenReader.InBattle()) ? "不在对局里" : ((!FontReady()) ? "字体还没有载好" : null))));
		if (text != null)
		{
			if (ScreenReader.InBattle())
			{
				_director.Skip(text, line.Zh);
			}
			else
			{
				_trace("不显示|" + text + "|" + line.Zh);
			}
			return;
		}
		string name = play.Voice.Name;
		string text2 = LineTable.SceneOf(name);
		Speaker speaker = _cast.Of(name);
		Line line2 = new Line();
		line2.Words = new Words();
		line2.Words.Zh = line.Zh;
		line2.Words.Ja = ((_settings.Bilingual && !line.Cry) ? line.Ja : "");
		line2.Words.Name = line.Name;
		line2.Words.Sub = Cast.SubOf(speaker);
		line2.Look = _settings.Look;
		line2.Paired = _settings.Bilingual;
		line2.Owner = ((speaker != null) ? speaker : ((object)LineTable.VoiceOf(name)));
		line2.Seat = Cast.SeatOf(speaker);
		line2.Corner = Cast.CornerOf(speaker);
		line2.FaceWidth = ((speaker != null) ? 96f : 0f);
		line2.Voice = rec.Seconds;
		int grounded;
		switch (text2)
		{
		default:
			grounded = ((text2 == "event") ? 1 : 0);
			break;
		case "kill":
		case "dead":
		case "heavyhurt":
		case "lighthurt":
		case "shop":
			grounded = 1;
			break;
		}
		line2.Grounded = (byte)grounded != 0;
		line2.Dice = text2 == "move";
		line2.Brief = text2 == "event";
		_director.Say(line2, Time.unscaledTime);
	}

	private bool Show(float seconds)
	{
		if (!SimpleSingletonProvider<UIManager>.hasInstance || !FontReady())
		{
			return false;
		}
		float until = Time.unscaledTime + seconds;
		if (_sample != null && _sample.Look == _settings.Look && _sample.Words.Ja.Length > 0 == _settings.Bilingual && _director.Has(_sample))
		{
			_director.Hold(_sample, until);
			return true;
		}
		if (_director.Speaking(_settings.Look, _settings.Bilingual))
		{
			return true;
		}
		_director.Remove(samples: false, "换了样式，先给示例让位");
		if (_sampleFace == null || _sampleFace.isDisposed)
		{
			_sampleFace = new TextureLoader();
			_sampleFace.url = "UT_Hero_ProfilePhoto_101";
		}
		_sample = new Line();
		_sample.Sample = true;
		_sample.Words = new Words();
		_sample.Words.Zh = "有钱可以为所欲为！";
		_sample.Words.Ja = (_settings.Bilingual ? "金がものを言うんや、何でもな？" : "");
		_sample.Words.Name = "帕露南";
		_sample.Look = _settings.Look;
		_sample.Paired = _settings.Bilingual;
		_sample.Owner = "帕露南";
		_sample.FaceWidth = 96f;
		_director.Say(_sample, Time.unscaledTime);
		_director.Hold(_sample, until);
		return true;
	}

	private static bool FontReady()
	{
		if (!FontManager.sFontFactory.TryGetValue("JingNanBoBoHei", out var value))
		{
			return false;
		}
		if (value is DynamicFont dynamicFont)
		{
			return dynamicFont.nativeFont != null;
		}
		return true;
	}

	private void Step()
	{
		float unscaledTime = Time.unscaledTime;
		if (unscaledTime >= _nextCheck)
		{
			_nextCheck = unscaledTime + 1f;
			CheckBattle();
		}
		if (_wide != GRoot.inst.width || _high != GRoot.inst.height)
		{
			if (_wide > 0f)
			{
				_director.Clear("窗口大小变了");
			}
			_wide = GRoot.inst.width;
			_high = GRoot.inst.height;
		}
		if (!_director.Busy)
		{
			Recycle();
			return;
		}
		Prepare();
		bool fresh = _reader.Read(unscaledTime, _director.Ready(unscaledTime));
		_director.Tick(unscaledTime, Time.unscaledDeltaTime, _reader.Facts, fresh);
		Recycle();
		bool flag = _opacity != _settings.Opacity;
		bool flag2 = true;
		bool flag3 = false;
		_opacity = _settings.Opacity;
		for (int i = 0; i < _director.Lines.Count; i++)
		{
			Line line = _director.Lines[i];
			Card card = CardOf(line);
			if (Outdated(card, unscaledTime))
			{
				Draw(card, unscaledTime);
			}
			else if (card.Again)
			{
				card.Again = false;
				card.Sheet.Rewrite();
			}
			if (flag)
			{
				Fade(card);
			}
			Place(card);
			if (line.Home != Home.Side)
			{
				flag2 = false;
			}
			if (line.Sample)
			{
				flag3 = true;
			}
		}
		int num = (flag2 ? 2000 : _reader.Facts.Layer);
		if (flag3 && num == 2000)
		{
			num = 10100;
		}
		if (_layer.sortingOrder != num)
		{
			_layer.sortingOrder = num;
		}
	}

	private void Follow()
	{
		_director.Follow(_reader.Facts);
		for (int i = 0; i < _cards.Count; i++)
		{
			Card card = _cards[i];
			if (card.Line != null && card.Line.Home == Home.Head)
			{
				Place(card);
			}
		}
	}

	private void CheckBattle()
	{
		bool flag = ScreenReader.InBattle();
		if (flag && _settings.Show)
		{
			_cast.Prepare();
			if (_cards.Count == 0 && FontReady())
			{
				Prepare();
				_cards.Add(NewCard());
			}
		}
		if (_inBattle && !flag)
		{
			Report();
			Clear();
		}
		_inBattle = flag;
	}

	private void Prepare()
	{
		if (_layer != null && _layer.isDisposed)
		{
			Clear();
		}
		if (_layer == null)
		{
			_layer = new GComponent();
			_layer.name = "VoiceSubtitle";
			_layer.touchable = false;
			_layer.sortingOrder = 2000;
			_reader.Mine = _layer;
			_direct = !SubtitleSheet.Usable;
			if (_direct)
			{
				_log("字幕画法：直接显示，自测 " + SubtitleSheet.Report);
			}
			else
			{
				_trace("字幕画法：先做成图片，自测 " + SubtitleSheet.Report);
			}
		}
		if (_layer.parent == null)
		{
			GRoot.inst.AddChild(_layer);
		}
	}

	private Card NewCard()
	{
		Card card = new Card();
		card.Drawing = new Drawing(_measure);
		card.Sheet = (_direct ? null : new SubtitleSheet());
		card.Body = (_direct ? card.Drawing.Root : card.Sheet.View);
		card.Body.visible = false;
		_layer.AddChild(card.Body);
		return card;
	}

	private Card CardOf(Line line)
	{
		Card card = null;
		for (int i = 0; i < _cards.Count; i++)
		{
			if (_cards[i].Line == line)
			{
				return _cards[i];
			}
			if (_cards[i].Line == null)
			{
				card = _cards[i];
			}
		}
		if (card == null)
		{
			_cards.Add(card = NewCard());
		}
		card.Line = line;
		card.Plan = null;
		card.Face = null;
		return card;
	}

	private void Recycle()
	{
		for (int i = 0; i < _cards.Count; i++)
		{
			Card card = _cards[i];
			if (card.Line != null && !_director.Lines.Contains(card.Line))
			{
				card.Line = null;
				card.Again = false;
				card.Body.visible = false;
				card.Drawing.Release();
			}
		}
	}

	private void Clear()
	{
		_director.Clear();
		_sample = null;
		GComponent layer = _layer;
		_layer = null;
		_reader.Mine = null;
		if (layer != null && !layer.isDisposed)
		{
			layer.RemoveFromParent();
		}
		for (int i = 0; i < _cards.Count; i++)
		{
			_cards[i].Drawing.Dispose();
			if (_cards[i].Sheet != null)
			{
				_cards[i].Sheet.Dispose();
			}
		}
		_cards.Clear();
		layer?.Dispose();
		if (_sampleFace != null)
		{
			_sampleFace.Dispose();
		}
		_sampleFace = null;
		_cast.Clear();
	}

	private NTexture FaceOf(Line line)
	{
		if (line.Spot.Plan.FaceWidth <= 0f)
		{
			return null;
		}
		if (line.Sample)
		{
			return Cast.Alive(_sampleFace);
		}
		if (line.Owner is Speaker speaker)
		{
			return speaker.FaceTexture;
		}
		return null;
	}

	private bool Outdated(Card card, float now)
	{
		Line line = card.Line;
		Plan plan = line.Spot.Plan;
		if (card.Plan != plan || card.Scale != UIContentScaler.scaleFactor || (card.Sheet != null && card.Sheet.Stale))
		{
			return true;
		}
		NTexture nTexture = FaceOf(line);
		if (nTexture != null && nTexture != card.Face)
		{
			return true;
		}
		if ((plan.Shape != Shape.Bubble && plan.Shape != Shape.Duel) || now - card.At < 0.25f)
		{
			return false;
		}
		if (!(Math.Abs(line.TipX - card.TipX) > 16f))
		{
			return Math.Abs(line.TipY - card.TipY) > 16f;
		}
		return true;
	}

	private void Draw(Card card, float now)
	{
		Stopwatch stopwatch = Stopwatch.StartNew();
		Line line = card.Line;
		Plan plan = line.Spot.Plan;
		NTexture nTexture = FaceOf(line);
		card.Drawing.Draw(plan, line.Seat, line.TipX, line.TipY, nTexture);
		double totalMilliseconds = stopwatch.Elapsed.TotalMilliseconds;
		if (card.Sheet != null)
		{
			card.Sheet.Bake(card.Drawing.Root, plan.Width, plan.Height, Drawing.Margin(plan));
			if (card.Sheet.Stale)
			{
				throw new InvalidOperationException("贴图建不出来");
			}
			card.Drawing.Release();
			card.Again = true;
		}
		card.Plan = plan;
		card.Face = nTexture;
		card.Scale = UIContentScaler.scaleFactor;
		card.TipX = line.TipX;
		card.TipY = line.TipY;
		card.At = now;
		Fade(card);
		_trace(string.Concat("画字幕|", line.Sample ? "示例 " : "", plan.Shape, " ", (int)plan.Width, "×", (int)plan.Height, "|排 ", Num(totalMilliseconds), " 毫秒，共 ", Num(stopwatch.Elapsed.TotalMilliseconds), " 毫秒", (plan.FaceWidth > 0f && nTexture == null) ? "|头像还没有取来" : ""));
	}

	private void Fade(Card card)
	{
		float opacity = _settings.Opacity;
		if (card.Sheet != null)
		{
			card.Sheet.SetFade(opacity, Mathf.Pow(opacity, 0.55f));
		}
		else
		{
			card.Drawing.Fade(opacity);
		}
	}

	// Where lines are on the screen now, in units of GRoot.
	internal void Occupied(List<PanelBox> boxes)
	{
		if (_layer == null || _layer.isDisposed || !_layer.visible) return;
		for (int i = 0; i < _cards.Count; i++)
		{
			Card card = _cards[i];
			if (card.Line == null || card.Plan == null || !card.Body.visible) continue;
			Rect at = card.Body.displayObject.TransformRect(new Rect(0f, 0f, card.Plan.Width, card.Plan.Height), GRoot.inst.displayObject);
			// Its rim and its slanted ends reach a little further.
			boxes.Add(new PanelBox(at.x, at.y, at.width, at.height).Grow(14f));
		}
	}

	private static void Place(Card card)
	{
		Line line = card.Line;
		float x = line.X;
		float y = line.Y;
		if (line.ScaleX == 1f && line.ScaleY == 1f && line.Turn == 0f)
		{
			float scaleFactor = UIContentScaler.scaleFactor;
			x = Mathf.Round(x * scaleFactor) / scaleFactor;
			y = Mathf.Round(y * scaleFactor) / scaleFactor;
		}
		else
		{
			float f = line.Turn * ((float)Math.PI / 180f);
			float num = Mathf.Cos(f);
			float num2 = Mathf.Sin(f);
			float num3 = line.PivotX * line.ScaleX;
			float num4 = line.PivotY * line.ScaleY;
			x += line.PivotX - (num * num3 - num2 * num4);
			y += line.PivotY - (num2 * num3 + num * num4);
		}
		card.Body.SetScale(line.ScaleX, line.ScaleY);
		card.Body.rotation = line.Turn;
		card.Body.SetXY(x, y);
		card.Body.visible = true;
	}
}
