using System;
using System.Collections.Generic;
using Core.Scene;
using Tools;
using UnityEngine;
using UnityEngine.UI;
using XingShuRuntime.Utilities;

namespace XingShuRuntime.UI
{
    /// <summary>
    /// The settings window covers in-game HUD overlays, board badges, and lobby backgrounds. Each time a position,
    /// size, scale, or opacity control is adjusted, the window steps back to translucent (<see cref="Faint"/>) while
    /// keeping only the active control row bright so live visual changes behind the window stay clearly visible.
    /// </summary>
    internal sealed class XingShuHandPanelPeek : MonoBehaviour
    {
        private const float Faint = 0.15f, StepBackSeconds = 0.12f, ComeBackSeconds = 0.25f, StaySeconds = 1.2f;

        /// <summary>Whether there is anything to be seen behind the window.</summary>
        internal Func<bool> InSight = () => HandCardOrganizerRuntime.IsPanelInSight;

        private CanvasGroup _window;
        private CanvasGroup[] _used;
        private float _stay;
        private bool _down;
        private bool _peekingActive;
        private static int _activePeekers;

        /// <summary>True while any page slider is actively stepping the F1 center back to peek at live board HUDs.</summary>
        internal static bool IsPeeking => _activePeekers > 0;

        private static bool IsDown => Input.GetMouseButton(0) || Input.touchCount > 0;

        /// <summary>Attaches or reuses a peek controller on a page root with the given visibility predicate.</summary>
        internal static XingShuHandPanelPeek Attach(GameObject pageRoot, Func<bool> inSight)
        {
            if (pageRoot == null) return null;
            XingShuHandPanelPeek peek = pageRoot.TryGetComponent(out XingShuHandPanelPeek existing)
                ? existing
                : pageRoot.AddComponent<XingShuHandPanelPeek>();
            peek.InSight = inSight ?? (() => true);
            return peek;
        }

        /// <summary>Finds an ancestor peek controller even while the page hierarchy is inactive during build.</summary>
        internal static XingShuHandPanelPeek FindFor(GameObject node)
        {
            if (node == null) return null;
            Transform cur = node.transform;
            while (cur != null)
            {
                if (cur.TryGetComponent(out XingShuHandPanelPeek peek)) return peek;
                cur = cur.parent;
            }
            return null;
        }

        /// <summary>Returns true while an active battle/spectator board scene is loaded behind the F1 window.</summary>
        internal static bool IsInBattleScene()
        {
            if (BattleSceneController.inst == null) return false;
            if (!SimpleSingletonProvider<SceneManager>.hasInstance) return false;
            SceneManager sm = SimpleSingletonProvider<SceneManager>.inst;
            return sm != null && sm.currentType != null && sm.currentType.Value == SceneType.Battle;
        }

        /// <summary>What to do after each change that has been made with these controls.</summary>
        internal Action After(params Component[] controls) => AfterWhen(null, controls);

        /// <summary>Same as <see cref="After"/>, with an optional per-control visibility predicate override.</summary>
        internal Action AfterWhen(Func<bool> condition, params Component[] controls)
        {
            if (controls == null || controls.Length == 0) return () => { };
            Transform card = null;
            for (int i = 0; i < controls.Length; i++)
            {
                if (controls[i] != null)
                {
                    card = controls[i].transform.parent;
                    break;
                }
            }
            CanvasGroup[] groups = null;
            return () =>
            {
                if (groups == null)
                {
                    var list = new List<CanvasGroup>(controls.Length);
                    for (int i = 0; i < controls.Length; i++)
                    {
                        if (controls[i] != null) list.Add(StaysOf(controls[i], card));
                    }
                    groups = list.ToArray();
                }
                if (groups.Length > 0) StepBack(groups, condition);
            };
        }

        // The look of the window may have put a slider into a row of its own by now, with its name, its value and further
        // buttons. Then the whole row stays.
        private static CanvasGroup StaysOf(Component control, Transform card)
        {
            Transform row = control.transform.parent;
            GameObject stays = control is Slider && row != null && row != card ? row.gameObject : control.gameObject;
            return stays.TryGetComponent(out CanvasGroup group) ? group : stays.AddComponent<CanvasGroup>();
        }

        private void StepBack(CanvasGroup[] used, Func<bool> condition = null)
        {
            Func<bool> check = condition ?? InSight;
            if (check != null && !check()) return;
            if (_window == null)
            {
                Canvas canvas = GetComponentInParent<Canvas>();
                _window = canvas != null ? canvas.rootCanvas.GetComponent<CanvasGroup>() : null;
                if (_window == null) return;
            }
            if (_used != used)
            {
                KeepBright(false);
                _used = used;
                KeepBright(true);
            }
            _stay = StaySeconds;
            _down = IsDown;
            if (!_peekingActive)
            {
                _peekingActive = true;
                _activePeekers++;
            }
        }

        private void Update()
        {
            if (_used == null) return;
            if (!XingShuUICenter.IsOpen)
            {
                ComeBack();
                return;
            }

            float seconds = Time.unscaledDeltaTime;
            bool down = IsDown;
            if (down && _down)
            {
                // A slider that is held still counts as being used.
                if (_stay > 0f) _stay = StaySeconds;
            }
            else
            {
                // Pressing anything else brings the window back at once.
                _stay = down && !IsOnUsed() ? 0f : _stay - seconds;
            }
            _down = down;

            bool back = _stay > 0f;
            _window.alpha = Mathf.MoveTowards(_window.alpha, back ? Faint : 1f, (1f - Faint) * seconds / (back ? StepBackSeconds : ComeBackSeconds));
            if (!back && _window.alpha >= 1f) ComeBack();
        }

        // Another page has been opened, or the window is built anew.
        private void OnDisable() => ComeBack();

        private void OnDestroy() => ComeBack();

        private void ComeBack()
        {
            if (_peekingActive)
            {
                _peekingActive = false;
                if (_activePeekers > 0) _activePeekers--;
            }
            if (_used == null) return;
            KeepBright(false);
            _used = null;
            _stay = 0f;
            if (_window != null) _window.alpha = 1f;
        }

        private void KeepBright(bool bright)
        {
            if (_used == null) return;
            foreach (CanvasGroup group in _used)
            {
                if (group != null) group.ignoreParentGroups = bright;
            }
        }

        private bool IsOnUsed()
        {
            Vector2 at = Input.touchCount > 0 ? Input.GetTouch(0).position : (Vector2)Input.mousePosition;
            foreach (CanvasGroup group in _used)
            {
                if (group != null && group.isActiveAndEnabled && RectTransformUtility.RectangleContainsScreenPoint((RectTransform)group.transform, at, null)) return true;
            }
            return false;
        }
    }
}
