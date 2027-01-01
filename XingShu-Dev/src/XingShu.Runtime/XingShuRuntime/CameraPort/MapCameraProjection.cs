using System;
using System.Collections.Generic;
using Core.Scene;
using FairyGUI;
using GameLogic;
using Tools;
using UI;
using UnityEngine;
using XingShuRuntime.Engine;
using XingShuRuntime.Utilities;

namespace XingShuRuntime.CameraPort;

internal sealed class MapCameraProjection
{
	private readonly MapNativeHeadTips _headTips = new MapNativeHeadTips();

	private UIBattleInfoPanel _panel;

	private Container _root;

	private int _corrected;

	private int _anchored;

	private int _playerAnchors;

	private float _maxError;

	private bool _logged;

	private string _failure;

	private sealed class SavedOverheadCounter
	{
		internal Vector2 NativeScale;
		internal Vector2 NativePos;
		internal Vector2 LastAppliedPos;
		internal bool HasApplied;
	}

	private readonly Dictionary<UICom_AttrInfo, Vector2> _nativeScales = new Dictionary<UICom_AttrInfo, Vector2>();
	private readonly Dictionary<GComponent, SavedOverheadCounter> _nativeCounters = new Dictionary<GComponent, SavedOverheadCounter>();
	private readonly List<UICom_AttrInfo> _compactLabels = new List<UICom_AttrInfo>();
	private readonly BadgeSpread _apart = new BadgeSpread();
	private readonly List<GComponent> _staleCounters = new List<GComponent>();
	// How large the map was when the plates of the monsters got their places, 1 without the free camera.
	internal static float LabelZoom { get; private set; } = 1f;
	internal float AnnotationScale = 1f;
	internal float OverheadIconScale = 1f;
	// How small the plates of the monsters can get, and ours over the players.
	internal float LeastLabel = PortMath.LeastLabel;
	internal float LeastHead = 1f;
	// They only get as small as it takes to keep them off each other.
	internal bool WhenCrowded;
	private readonly PlateCrowd _crowd = new PlateCrowd();
	private static float _headShare = 1f;

	// For our plates over the players, which are not a part of the game. See PlayerCombatStatusHud.
	internal static float HeadSize(float least) => LabelZoom >= 0.999f ? 1f : PortMath.LabelSize(LabelZoom, least, _headShare);

	private void RestoreLabelScales()
	{
		LabelZoom = 1f;
		_crowd.Forget();
		foreach (var entry in _nativeScales)
		{
			try
			{
				if (entry.Key != null && !entry.Key.isDisposed && entry.Key.displayObject != null)
					entry.Key.SetScale(entry.Value.x, entry.Value.y);
			}
			catch { }
		}
		_nativeScales.Clear();
		foreach (var entry in _nativeCounters)
		{
			try
			{
				if (entry.Key != null && !entry.Key.isDisposed && entry.Key.displayObject != null)
				{
					entry.Key.SetScale(entry.Value.NativeScale.x, entry.Value.NativeScale.y);
					entry.Key.xy = entry.Value.NativePos;
				}
			}
			catch { }
		}
		_nativeCounters.Clear();
		_staleCounters.Clear();
		_compactLabels.Clear();
	}

	private static bool IsScalableOverheadCounter(GObject child, UICom_PlayerAttrInfo owner)
	{
		if (!(child is GComponent) || child == owner.list_AttrChange || child == owner.loader_State)
		{
			return false;
		}
		string typeName = child.GetType().Name;
		return typeName == "UICom_CrimeNum"
			|| typeName == "UICom_UniqueNum"
			|| typeName == "UICom_ModifyCounter"
			|| typeName == "UICom_NGOCounter"
			|| (typeName.StartsWith("UICom_", StringComparison.Ordinal)
				&& (typeName.EndsWith("Num", StringComparison.Ordinal) || typeName.EndsWith("Counter", StringComparison.Ordinal)));
	}

	internal static Vector2 ComputeScaledChildPosition(
		Vector2 nativePos,
		Vector2 anchorLocal,
		float width,
		float height,
		float pivotX,
		float pivotY,
		bool pivotAsAnchor,
		float scale)
	{
		if (pivotAsAnchor)
		{
			return anchorLocal + (nativePos - anchorLocal) * scale;
		}
		Vector2 pivotOffset = new Vector2(pivotX * width, pivotY * height);
		return anchorLocal + (nativePos + pivotOffset - anchorLocal) * scale - pivotOffset;
	}

	private void ScaleOverheadCounters(UICom_PlayerAttrInfo info, Vector2 screenFeet, float iconScale)
	{
		if (info == null || info.isDisposed || info.displayObject == null) return;
		Vector2 feetLocal = info.displayObject.GlobalToLocal(screenFeet);
		if (!PortMath.Finite(feetLocal.x) || !PortMath.Finite(feetLocal.y)) return;

		for (int i = 0; i < info.numChildren; i++)
		{
			GObject childObj = info.GetChildAt(i);
			if (!IsScalableOverheadCounter(childObj, info)) continue;
			var counter = (GComponent)childObj;
			if (counter.isDisposed || counter.displayObject == null) continue;

			if (!_nativeCounters.TryGetValue(counter, out var saved))
			{
				saved = new SavedOverheadCounter
				{
					NativeScale = new Vector2(counter.scaleX, counter.scaleY),
					NativePos = counter.xy,
				};
				_nativeCounters.Add(counter, saved);
			}
			else if (saved.HasApplied
				&& (Mathf.Abs(counter.x - saved.LastAppliedPos.x) > 0.5f || Mathf.Abs(counter.y - saved.LastAppliedPos.y) > 0.5f))
			{
				// Native code (e.g. OnCharacterScaleChange / RefreshPos) updated its unscaled position.
				saved.NativePos = counter.xy;
			}

			counter.SetScale(saved.NativeScale.x * iconScale, saved.NativeScale.y * iconScale);
			Vector2 nextPos = ComputeScaledChildPosition(
				saved.NativePos,
				feetLocal,
				counter.width,
				counter.height,
				counter.pivotX,
				counter.pivotY,
				counter.pivotAsAnchor,
				iconScale);
			if (PortMath.Finite(nextPos.x) && PortMath.Finite(nextPos.y))
			{
				counter.xy = nextPos;
				saved.LastAppliedPos = nextPos;
				saved.HasApplied = true;
			}
		}
	}

	private void PruneDisposedCounters()
	{
		if (_nativeCounters.Count == 0) return;
		_staleCounters.Clear();
		foreach (var kv in _nativeCounters)
		{
			if (kv.Key == null || kv.Key.isDisposed || kv.Key.displayObject == null)
				_staleCounters.Add(kv.Key);
		}
		for (int i = 0; i < _staleCounters.Count; i++)
			_nativeCounters.Remove(_staleCounters[i]);
	}

	private void CompactLabels(GComponent container, Camera camera)
	{
		_compactLabels.Clear();
		float zoom = Mathf.Clamp(AnnotationScale, 0.35f, 1f);
		float size = PortMath.LabelSize(zoom, LeastLabel, WhenCrowded ? _crowd.Share : 1f);
		_headShare = WhenCrowded ? _crowd.Share : 1f;
		_crowd.Clear();
		float rise = PortMath.LabelRise(zoom, size);
		LabelZoom = zoom;
		for (int i = 0; i < container.numChildren; i++)
		{
			if (!(container.GetChildAt(i) is UICom_AttrInfo label) || label.isDisposed) continue;
			if (!_nativeScales.TryGetValue(label, out var nativeScale))
			{
				nativeScale = new Vector2(label.scaleX, label.scaleY);
				_nativeScales.Add(label, nativeScale);
			}
			label.SetScale(nativeScale.x * size, nativeScale.y * size);
			if (zoom >= 0.999f || label.parent?.displayObject == null) continue;
			Vector3 owner = label.GetOwnerPos();
			if (owner == Vector3.zero) continue;
			Vector3 screen = camera.WorldToScreenPoint(owner);
			if (screen.z <= 0f) continue;
			Vector2 position = label.parent.displayObject.GlobalToLocal(new Vector2(screen.x, Screen.height - screen.y));
			if (!label.visible)
			{
				if (GRoot.inst == null) continue;
				if (!PortMath.LabelFits(position.x, position.y, rise, GRoot.inst.width, GRoot.inst.height)) continue;
				// Whom the game hides, it does not tell on which side the leader line starts.
				label.UpdateOffset(position);
				label.visible = true;
			}
			var character = label.PlayerData?.CharacterInst;
			bool right = character != null && character.standLand != null && character.canStep == 0
				&& (character.transform.localPosition - character.standLand.transform.localPosition).x > 0.1f;
			// The native layout uses a fixed 200px rise and 0.8 * width side offset. The gap to the
			// monster shrinks with the map, so the leader line also gets shorter.
			if (WhenCrowded) _crowd.AddMonster(position.x, position.y, label.width, right, zoom);
			position.x += (right ? 1f : -1f) * PortMath.LabelSide(label.width, zoom, size);
			position.y -= rise;
			label.xy = position;
			_compactLabels.Add(label);
		}
		// For the next frame. Another window may show the game's own picture in between, and the
		// plates have the same size again if that was short.
		if (!WhenCrowded) _crowd.Forget();
		else
		{
			if (zoom < 0.999f) PlayerCombatStatusHud.AddTo(_crowd, container);
			_crowd.Tick(PortMath.LabelSize(zoom, LeastLabel), PortMath.LabelSize(zoom, LeastHead), Time.unscaledDeltaTime);
		}
		// The native collision pass moves every pair once and for its full size. A small map brings
		// many monsters together, so all plates are set apart at once, by the size they really have.
		// Whoever is pushed off the screen as a whole would be lost there, with all that is on it.
		float floor = GRoot.inst != null ? GRoot.inst.height - 4f : float.MaxValue;
		_apart.Clear();
		foreach (UICom_AttrInfo label in _compactLabels)
		{
			float wide = label.width * Math.Abs(label.scaleX), high = label.height * Math.Abs(label.scaleY);
			_apart.Add(new PanelBox(label.x - wide * 0.5f, label.y - high * 0.5f, wide, high), floor);
		}
		_apart.Solve();
		for (int i = 0; i < _compactLabels.Count; i++) _compactLabels[i].y += _apart[i];
	}

	internal string Status => "头顶定位 v7 / 标注投影 v2 · " + ((_failure != null) ? ("异常：" + _failure) : ((_panel == null) ? "等待有效面板" : ("已校正 " + _corrected + "，锚点组件 " + _anchored + "，原生飘字锚点 " + _playerAnchors + "，坐标回算误差 " + _maxError.ToString("0.00") + " px")));

	internal void Bind(bool active)
	{
		UIBattleInfoPanel uIBattleInfoPanel = null;
		if (active && SimpleSingletonProvider<GameLogicManager>.hasInstance)
		{
			uIBattleInfoPanel = SimpleSingletonProvider<GameLogicManager>.inst.battle?.battleInfo?.UIObject;
		}
		if (uIBattleInfoPanel != null && uIBattleInfoPanel.isDisposed)
		{
			uIBattleInfoPanel = null;
		}
		if (uIBattleInfoPanel != _panel)
		{
			_headTips.Restore();
			RestoreLabelScales();
			if (_root != null)
			{
				_root.onUpdate -= CorrectGuideLines;
			}
			_panel = uIBattleInfoPanel;
			_corrected = (_anchored = (_playerAnchors = 0));
			_maxError = 0f;
			_root = uIBattleInfoPanel?.rootContainer;
			if (_root != null)
			{
				_root.onUpdate += CorrectGuideLines;
			}
		}
	}

	private void CorrectPlayerAnchors(UIBattleInfoPanel panel, Camera camera)
	{
		GComponent com_PlayerAttrInfos = panel.com_PlayerAttrInfos;
		if (com_PlayerAttrInfos == null || com_PlayerAttrInfos.isDisposed)
		{
			return;
		}
		float iconScale = Mathf.Clamp(OverheadIconScale, 0.35f, 2.0f);
		for (int i = 0; i < com_PlayerAttrInfos.numChildren; i++)
		{
			if (!(com_PlayerAttrInfos.GetChildAt(i) is UICom_PlayerAttrInfo { isDisposed: false, visible: not false, parent: { isDisposed: false, displayObject: not null } parent } uICom_PlayerAttrInfo))
			{
				continue;
			}
			Vector3 ownerPos = uICom_PlayerAttrInfo.GetOwnerPos();
			if (ownerPos == Vector3.zero)
			{
				continue;
			}
			Vector3 vector = camera.WorldToScreenPoint(ownerPos);
			if (!PortMath.Finite(vector.x) || !PortMath.Finite(vector.y) || !PortMath.Finite(vector.z))
			{
				continue;
			}
			if (vector.z <= 0f)
			{
				uICom_PlayerAttrInfo.visible = false;
				continue;
			}
			Vector2 point = new Vector2(vector.x, (float)Screen.height - vector.y);
			Vector2 xy = parent.displayObject.GlobalToLocal(point);
			if (PortMath.Finite(xy.x) && PortMath.Finite(xy.y))
			{
				uICom_PlayerAttrInfo.xy = xy;
				ScaleOverheadCounters(uICom_PlayerAttrInfo, point, iconScale);
				_playerAnchors++;
			}
		}
		PruneDisposedCounters();
	}

	private void CorrectGuideLines()
	{
		try
		{
			UIBattleInfoPanel panel = _panel;
			Camera camera = ((BattleSceneController.inst == null) ? null : BattleSceneController.inst.mainCamera);
			if (panel == null || panel.isDisposed || camera == null || camera.targetTexture != null)
			{
				return;
			}
			_corrected = (_anchored = (_playerAnchors = 0));
			_maxError = 0f;
			CorrectPlayerAnchors(panel, camera);
			_headTips.Tick(panel, camera);
			GComponent com_AttrInfos = panel.com_AttrInfos;
			if (com_AttrInfos == null || com_AttrInfos.isDisposed)
			{
				return;
			}
			CompactLabels(com_AttrInfos, camera);
			for (int i = 0; i < com_AttrInfos.numChildren; i++)
			{
				if (!(com_AttrInfos.GetChildAt(i) is UICom_AttrInfo { isDisposed: false, visible: not false, displayObject: not null, graph_Sign: not null } uICom_AttrInfo))
				{
					continue;
				}
				Vector3 ownerPos = uICom_AttrInfo.GetOwnerPos();
				if (ownerPos == Vector3.zero)
				{
					continue;
				}
				Vector3 vector = camera.WorldToScreenPoint(ownerPos);
				if (!PortMath.Finite(vector.x) || !PortMath.Finite(vector.y) || !PortMath.Finite(vector.z) || vector.z <= 0f)
				{
					uICom_AttrInfo.visible = false;
					continue;
				}
				Vector2 vector2 = new Vector2(vector.x, (float)Screen.height - vector.y);
				Vector2 targetPos = uICom_AttrInfo.displayObject.GlobalToLocal(vector2);
				if (PortMath.Finite(targetPos.x) && PortMath.Finite(targetPos.y))
				{
					uICom_AttrInfo.UpdateGuideLine(targetPos);
					_corrected++;
					if (uICom_AttrInfo.pivotAsAnchor)
					{
						_anchored++;
					}
					float num = (float)Math.Sqrt((uICom_AttrInfo.displayObject.LocalToGlobal(uICom_AttrInfo.graph_Sign.xy) - vector2).sqrMagnitude);
					if (PortMath.Finite(num))
					{
						_maxError = Math.Max(_maxError, num);
					}
					if (!_logged)
					{
						_logged = true;
						Debug.Log("[XingShu MapCamera] guide projection v2 active; pivotAsAnchor=" + uICom_AttrInfo.pivotAsAnchor + "; size=" + uICom_AttrInfo.width + "x" + uICom_AttrInfo.height + "; pivot=" + uICom_AttrInfo.pivotX + "," + uICom_AttrInfo.pivotY);
					}
				}
			}
			_failure = null;
		}
		catch (Exception ex)
		{
			Bind(active: false);
			string text = ex.GetType().Name + ": " + ex.Message;
			if (_failure != text)
			{
				Debug.LogWarning("[XingShu MapCamera] guide projection v2: " + ex);
			}
			_failure = text;
		}
	}
}
