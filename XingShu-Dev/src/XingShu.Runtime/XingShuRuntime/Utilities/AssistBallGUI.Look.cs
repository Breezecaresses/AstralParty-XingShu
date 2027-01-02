using System;
using System.Collections.Generic;
using System.Globalization;
using UnityEngine;
using UnityEngine.UI;
using XingShu.Runtime;
using XingShuRuntime.Core;
using XingShuRuntime.UI;
using XingShuRuntime.UI.Ball;
using XingShuRuntime.UI.Center;

namespace XingShuRuntime.Utilities;

/// <summary>What the ball looks like, and what it says when the mouse rests on it.</summary>
internal sealed partial class AssistBallGUI
{
	// Resting at an edge, it still has a little air there.
	private const float EdgeGap = 6f;
	// The picture is a little larger or smaller than the size that was asked for. This is about the mouse only.
	private const float TipWait = .35f, SpeedReadAgain = .2f, FadeTime = .12f;
	// How long the ball is shown as faint as it was just set, and how far a look goes beyond its size while it is open.
	private const float SolidSeen = 1.5f, OpenOver = .1f;

	private BallView _ballView;

	private RectTransform _ballTouchRt;

	private BallLook _ballLook;

	private string _ballSpeed = "";

	private float _ballSpeedRead = -1f, _ballSolidUntil;

	private Image _tipImage;

	private Text _tipTitle;

	private readonly List<Text> _tipLines = new List<Text>();

	private string _tipSays, _tipKeyNews, _tipKeySpeed;

	private bool _greetBroken;
	private double _greetFailLoggedAt = -1;

	private void BuildBall()
	{
		RectTransform canvas = _ballRootObj.GetComponent<RectTransform>();
		// Where the ball stands. What is seen of it, and what takes the mouse, can be somewhere else.
		GameObject stand = XingShuUIFactory.CreateUIObject("BallButton", _ballRootObj);
		_ballButtonRt = stand.GetComponent<RectTransform>();
		_ballButtonRt.anchorMin = _ballButtonRt.anchorMax = Vector2.one;
		_ballButtonRt.pivot = new Vector2(0.5f, 0.5f);
		_ballButtonRt.anchoredPosition = _ballPos;
		_ballButtonRt.sizeDelta = new Vector2(_ballSize, _ballSize);

		GameObject touch = XingShuUIFactory.CreateUIObject("BallTouch", _ballRootObj);
		_ballTouchRt = touch.GetComponent<RectTransform>();
		touch.AddComponent<Image>().color = Color.clear;
		AssistBallPointer pointer = touch.AddComponent<AssistBallPointer>();
		pointer.Owner = this;
		pointer.BindEvents();

		_ballView = new BallView(canvas, _ballTouchRt);
		_ballLook = null;
	}

	internal static void RefreshLook()
	{
		if (Instance == null) return;
		Instance._ballLook = null;
		Instance._greetRead = false;
		Instance._greetBroken = false;
	}

	private float EdgeX(AssistDockSide side)
	{
		float screenW = Screen.width / EffectiveScale;
		if (XingShuMobileUIHelper.IsMobile)
		{
			Rect safe = LayoutBounds;
			return side == AssistDockSide.Left
				? safe.xMin - screenW + _ballSize * 0.5f + EdgeGap
				: safe.xMax - screenW - _ballSize * 0.5f - EdgeGap;
		}
		return side == AssistDockSide.Left ? -screenW + _ballSize * 0.5f + EdgeGap : -_ballSize * 0.5f - EdgeGap;
	}

	private AssistDockSide NearestEdge(float x)
	{
		return Mathf.Abs(x - EdgeX(AssistDockSide.Left)) <= Mathf.Abs(x - EdgeX(AssistDockSide.Right)) ? AssistDockSide.Left : AssistDockSide.Right;
	}

	// Something that belongs to it is open.
	private bool BallOpen => _menuOpen || XingShuUICenter.IsOpen;

	private void TickBall()
	{
		if (_ballView == null) return;
		if (!_ballRootObj.activeInHierarchy)
		{
			_ballView.Miss();
			_onlookers.Ended(_ballView.Greeting);
			_ballView.Greeting = null;
			// Nobody tells it that the mouse has left meanwhile.
			_isHoveringUGUI = false;
			return;
		}
		if (!_isDragging)
		{
			if (_autoHide && _dockSide == AssistDockSide.None) _dockSide = NearestEdge(_ballPos.x);
			float half = _ballSize * 0.5f, scale = EffectiveScale;
			float minX = -Screen.width / scale + half, maxX = -half;
			float minY = -Screen.height / scale + half, maxY = -half - _ballSize * OpenOver;
			if (XingShuMobileUIHelper.IsMobile)
			{
				Rect safe = LayoutBounds;
				float screenW = Screen.width / scale;
				minX = safe.xMin - screenW + half;
				maxX = safe.xMax - screenW - half;
				minY = -safe.yMax + half;
				maxY = -safe.yMin - half - _ballSize * OpenOver;
				if (minX > maxX) minX = maxX = (safe.center.x - screenW);
				if (minY > maxY) minY = maxY = -safe.center.y;
			}
			float x = _dockSide != AssistDockSide.None ? EdgeX(_dockSide) : Mathf.Clamp(_ballPos.x, minX, maxX);
			// Some looks stand a little higher while something is open.
			float y = Mathf.Clamp(_ballPos.y, minY, maxY);
			_ballButtonRt.anchoredPosition = Vector2.Lerp(_ballButtonRt.anchoredPosition, new Vector2(x, y), Time.unscaledDeltaTime * 15f);
		}
		if (!_greetBroken)
		{
			try
			{
				TickGreeting();
			}
			catch (Exception ex)
			{
				_greetBroken = true;
				_onlookers.Ended(_ballView.Greeting);
				_ballView.Greeting = null;
				double realNow = ThinkingClock.RealSeconds();
				if (_greetFailLoggedAt < 0 || Math.Abs(realNow - _greetFailLoggedAt) >= 60.0)
				{
					_greetFailLoggedAt = realNow;
					XingShuRuntimeHost.LogLifecycle("[XingShu AssistBall] 节日动画异常，已自动停用: " + ex);
				}
			}
		}
		DrawBall();

		bool greets = _ballView.Greeting != null && (!_ballView.Greeting.Small || _ballView.Greeting.Rare), lit = (_isDragging || _isHoveringUGUI || BallOpen || greets) && Time.unscaledTime >= _ballSolidUntil;
		float solid = lit ? 1f : _ballAlpha;
		if (_ballCg.alpha != solid) _ballCg.alpha = Mathf.MoveTowards(_ballCg.alpha, solid, Time.unscaledDeltaTime / FadeTime);

		// A medal hops out to where the tip would be.
		if (_isHoveringUGUI && !_isDragging && !BallOpen && !greets && _parade == null) _uguiHoverTimer += Time.unscaledDeltaTime;
		else _uguiHoverTimer = 0f;
		if (_uguiHoverTimer >= TipWait) ShowTip();
		else if (_uguiTooltipObj != null && _uguiTooltipObj.activeSelf) _uguiTooltipObj.SetActive(false);
	}

	// Something is open while it is set, and the ball would be shown as a whole.
	private void ShowSolid()
	{
		_ballCg.alpha = _ballAlpha;
		_ballSolidUntil = Time.unscaledTime + SolidSeen;
	}

	/// <summary>How much larger it has to be set for the ball to grow: each of its cells has to be a pixel larger.</summary>
	internal static float SizeStep => BallLook.Parts / (Instance != null ? Instance.EffectiveScale : XingShuMobileUIHelper.IsMobile ? XingShuMobileUIHelper.ScaleFactor : 1f);

	// Only a part of it looks out from the edge.
	private bool BallAway => AssistBallPolicy.ShouldHide(_autoHide, _autoHide && _dockSide != AssistDockSide.None, XingShuMobileUIHelper.IsMobile,
		_isDragging, _isHoveringUGUI, BallOpen, Time.unscaledTime, _lastBallInteraction);

	/// <summary>It is drawn, or would be if the player had not hidden it.</summary>
	internal bool IsReady => _isUGUIMode ? _ballRootObj != null && _ballView != null && _ballView.Stands.width > 0f : _hasLoggedFallback;

	internal float Size => _ballSize;

	internal float Alpha => _ballAlpha;

	internal BallLook LookNow => _ballLook ??= BallLook.Find(XingShuConfigService.GetString(XingShuConfigKeys.AssistLook, XingShuConfigKeys.AssistLookDefault));

	/// <summary>The number on the ball, or nothing at the usual speed.</summary>
	internal static string SpeedNow()
	{
		float speed = SpeedControls.Applied;
		return SpeedRules.IsNormal(speed) ? "" : SpeedOnBall(speed);
	}

	private void DrawBall()
	{
		if (_ballSpeedRead < 0f || Mathf.Abs(Time.unscaledTime - _ballSpeedRead) >= SpeedReadAgain)
		{
			_ballSpeedRead = Time.unscaledTime;
			_ballSpeed = SpeedNow();
		}
		float scale = EffectiveScale;
		Vector2 stands = _ballButtonRt.anchoredPosition;
		bool docked = _autoHide && _dockSide != AssistDockSide.None;
		_ballView.Tick(new BallMotion.State
		{
			Look = LookNow,
			Open = BallOpen,
			Press = _isDragging,
			Drag = _isDragging && _hasMoved,
			Hover = _isHoveringUGUI,
			Dock = BallAway,
			News = _coreUpdateShortVersion.Length > 0,
			Speed = _ballSpeed,
		}, BallFigures.Now, new BallView.Place
		{
			Middle = new Vector2(Screen.width + stands.x * scale, Screen.height + stands.y * scale),
			Size = _ballSize,
			Scale = scale,
			Edge = !docked ? 0 : _dockSide == AssistDockSide.Left ? -1 : 1,
		});
	}

	// There is room for three digits.
	internal static string SpeedOnBall(float speed) => (speed < 9.95f ? speed.ToString("0.0", CultureInfo.InvariantCulture) : speed.ToString("0", CultureInfo.InvariantCulture)) + "x";

	// ── What it says ──

	private static readonly CenterPlate TipPlate = new CenterPlate(CenterInk.Plate, 9f, 0f, CenterPlate.All, CenterInk.Ink, 3f);
	private const float TipSide = 13f, TipTop = 10f, TipTitleHigh = 21f, TipLineHigh = 19f, TipAway = 10f;

#if XINGSHU_ANDROID_PREVIEW
	private const string NewsSays = "有新版本，在功能中心更新";
#else
	private const string NewsSays = "有新版本，退出后在启动器更新";
#endif

	private void ShowTip()
	{
		if (_uguiTooltipObj == null)
		{
			_uguiTooltipObj = XingShuUIFactory.CreateUIObject("BallTip", _ballRootObj);
			_tipImage = _uguiTooltipObj.AddComponent<Image>();
			_tipImage.sprite = CenterPaint.Plate(TipPlate);
			_tipImage.type = Image.Type.Sliced;
			_tipImage.raycastTarget = false;
			RectTransform rt = _tipImage.rectTransform;
			rt.anchorMin = rt.anchorMax = rt.pivot = Vector2.zero;
			_tipTitle = TipText(16);
			_tipSays = null;
			_tipKeyNews = null;
			_tipKeySpeed = null;
			_tipLines.Clear();
		}
		RectTransform tip = _tipImage.rectTransform;
		if (_tipSays == null || _tipKeyNews != _coreUpdateShortVersion || _tipKeySpeed != _ballSpeed)
		{
			_tipKeyNews = _coreUpdateShortVersion;
			_tipKeySpeed = _ballSpeed;
			var lines = new List<string>(4);
			if (_coreUpdateShortVersion.Length > 0) lines.Add(NewsSays);
			if (_ballSpeed.Length > 0) lines.Add("加速 " + _ballSpeed.Replace("x", "") + " 倍");
			lines.Add("左键：常用开关");
			lines.Add("右键：功能中心");
			_tipSays = string.Join("\n", lines.ToArray());
			TipLine(_tipTitle, "星枢", 0f, TipTitleHigh, CenterInk.White);
			float wide = _tipTitle.preferredWidth;
			for (int i = 0; i < Mathf.Max(lines.Count, _tipLines.Count); i++)
			{
				if (i == _tipLines.Count) _tipLines.Add(TipText(13));
				Text line = _tipLines[i];
				line.gameObject.SetActive(i < lines.Count);
				if (i >= lines.Count) continue;
				TipLine(line, lines[i], TipTitleHigh + i * TipLineHigh, TipLineHigh, i == 0 && _coreUpdateShortVersion.Length > 0 ? CenterInk.Yellow : CenterInk.Soft);
				wide = Mathf.Max(wide, line.preferredWidth);
			}
			tip.sizeDelta = new Vector2(Mathf.Ceil(wide) + 2f * TipSide, TipTitleHigh + lines.Count * TipLineHigh + 2f * TipTop);
		}
		// Beside the ball, on the side where there is more room.
		float scale = EffectiveScale, width = Screen.width / scale, height = Screen.height / scale;
		Rect ball = _ballView.Stands;
		float w = tip.sizeDelta.x, h = tip.sizeDelta.y, left = ball.xMin / scale - TipAway - w;
		float x = left >= 6f ? left : ball.xMax / scale + TipAway, y = height - ball.center.y / scale - h * 0.5f;
		tip.anchoredPosition = new Vector2(Mathf.Round(Mathf.Clamp(x, 6f, Mathf.Max(6f, width - w - 6f))), Mathf.Round(Mathf.Clamp(y, 6f, Mathf.Max(6f, height - h - 6f))));
		if (!_uguiTooltipObj.activeSelf) _uguiTooltipObj.SetActive(true);
	}

	private Text TipText(int size)
	{
		Text text = XingShuUIFactory.CreateText(_uguiTooltipObj, "Line", "", size, Color.white, TextAnchor.MiddleLeft, FontStyle.Normal);
		text.raycastTarget = false;
		text.horizontalOverflow = HorizontalWrapMode.Overflow;
		text.verticalOverflow = VerticalWrapMode.Overflow;
		RectTransform rt = text.rectTransform;
		rt.anchorMin = new Vector2(0f, 1f);
		rt.anchorMax = Vector2.one;
		rt.pivot = new Vector2(0f, 1f);
		return text;
	}

	private static void TipLine(Text text, string says, float top, float high, int color)
	{
		text.text = says;
		text.color = CenterPaint.Of(color, 1f);
		XingShuUITheme.ApplyCrispFont(text, true);
		text.rectTransform.anchoredPosition = new Vector2(TipSide, -TipTop - top);
		text.rectTransform.sizeDelta = new Vector2(-2f * TipSide, high);
	}
}
