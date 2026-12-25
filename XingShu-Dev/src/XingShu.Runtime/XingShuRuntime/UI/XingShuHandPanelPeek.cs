using System;
using UnityEngine;
using UnityEngine.UI;
using XingShuRuntime.Utilities;

namespace XingShuRuntime.UI
{
    /// <summary>
    /// The settings window covers the panel above the hand, and the statistics. Each time those have been changed there the
    /// window steps back for a moment, all but the controls that have been used, so that they can be seen.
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

        private static bool IsDown => Input.GetMouseButton(0) || Input.touchCount > 0;

        /// <summary>What to do after each change that has been made with these controls.</summary>
        internal Action After(params Component[] controls)
        {
            Transform card = controls[0].transform.parent;
            CanvasGroup[] groups = null;
            return () =>
            {
                if (groups == null)
                {
                    groups = new CanvasGroup[controls.Length];
                    for (int i = 0; i < groups.Length; i++) groups[i] = StaysOf(controls[i], card);
                }
                StepBack(groups);
            };
        }

        // The look of the window may have put a slider into a row of its own by now, with its name, its value and further
        // buttons. Then the whole row stays.
        private static CanvasGroup StaysOf(Component control, Transform card)
        {
            Transform row = control.transform.parent;
            GameObject stays = control is Slider && row != card ? row.gameObject : control.gameObject;
            return stays.TryGetComponent(out CanvasGroup group) ? group : stays.AddComponent<CanvasGroup>();
        }

        private void StepBack(CanvasGroup[] used)
        {
            if (!InSight()) return;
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

        private void ComeBack()
        {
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
