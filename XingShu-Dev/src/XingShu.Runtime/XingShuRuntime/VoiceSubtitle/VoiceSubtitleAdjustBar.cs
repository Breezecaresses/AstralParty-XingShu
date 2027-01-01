using System;
using FairyGUI;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;
using XingShuRuntime.UI;

namespace XingShuRuntime.VoiceSubtitle
{
    /// <summary>
    /// Opens the small panel in which the subtitles are set (F6, the ball or the settings page) and keeps a line on the
    /// screen as long as it is open. The panel itself is drawn by CenterWindow, like the menu of the ball.
    /// </summary>
    internal sealed class VoiceSubtitleAdjustBar : MonoBehaviour
    {
        private const float HoldSeconds = 1f;

        internal ISubtitleControl Control;

        private readonly UiErrors _errors = new UiErrors();

        internal bool Showing => XingShuUICenter.TuneOpen;

        internal void Toggle()
        {
            if (Showing) XingShuUICenter.CloseTune();
            else Open();
        }

        internal void Open()
        {
            if (Showing || Control == null || Control.Settings == null) return;
            XingShuUICenter.OpenTune();
        }

        private void Update()
        {
            if (Control == null || Control.Settings == null) return;
            try
            {
                if (Input.GetKeyDown(KeyCode.F6) && !Typing()) Toggle();
                if (Showing) Control.Preview(HoldSeconds);
            }
            catch (Exception ex)
            {
                _errors.Write(Control, "更新调整面板", ex);
            }
        }

        private bool Typing()
        {
            try
            {
                if (Stage.inst != null && Stage.inst.focus is InputTextField) return true;
                EventSystem current = EventSystem.current;
                GameObject go = current == null ? null : current.currentSelectedGameObject;
                InputField field = go == null ? null : go.GetComponent<InputField>();
                return field != null && field.isFocused;
            }
            catch
            {
                return false;
            }
        }
    }
}
