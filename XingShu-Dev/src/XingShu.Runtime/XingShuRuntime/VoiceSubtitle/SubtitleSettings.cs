using System;
using XingShuRuntime.Core;

namespace XingShuRuntime.VoiceSubtitle
{
    /// <summary>
    /// Persistent user settings for the official Voice Subtitle module (<c>voice-subtitle</c>),
    /// backed by <see cref="XingShuConfigService"/>.
    /// </summary>
    internal sealed class SubtitleSettings
    {
        internal const float MinOpacity = 0.3f;
        internal const float MaxOpacity = 1.0f;
        internal const Look DefaultLook = Look.Bar;

        internal bool Show { get; private set; }
        internal Look Look { get; private set; }
        internal float Opacity { get; private set; }
        internal bool Bilingual { get; private set; }
        internal int Changes { get; private set; }

        internal SubtitleSettings() => Read();

        internal void Read()
        {
            Show = XingShuConfigService.GetBool(XingShuConfigKeys.VoiceSubtitleEnabled, XingShuConfigKeys.VoiceSubtitleEnabledDefault);
            Look = Valid(XingShuConfigService.GetInt(XingShuConfigKeys.VoiceSubtitleLook, XingShuConfigKeys.VoiceSubtitleLookDefault));
            Opacity = Step(XingShuConfigService.GetFloat(XingShuConfigKeys.VoiceSubtitleOpacity, XingShuConfigKeys.VoiceSubtitleOpacityDefault));
            Bilingual = XingShuConfigService.GetBool(XingShuConfigKeys.VoiceSubtitleBilingual, XingShuConfigKeys.VoiceSubtitleBilingualDefault);
            Changes++;
        }

        internal void SetShow(bool value)
        {
            if (value == Show) return;
            Show = value;
            XingShuConfigService.SetBool(XingShuConfigKeys.VoiceSubtitleEnabled, value);
            Changes++;
        }

        internal void SetLook(Look value)
        {
            value = Valid((int)value);
            if (value == Look) return;
            Look = value;
            XingShuConfigService.SetInt(XingShuConfigKeys.VoiceSubtitleLook, (int)value);
            Changes++;
        }

        internal void SetOpacity(float value)
        {
            value = Step(value);
            if (Math.Abs(value - Opacity) < 0.0001f) return;
            Opacity = value;
            XingShuConfigService.SetFloat(XingShuConfigKeys.VoiceSubtitleOpacity, value);
            Changes++;
        }

        internal void SetBilingual(bool value)
        {
            if (value == Bilingual) return;
            Bilingual = value;
            XingShuConfigService.SetBool(XingShuConfigKeys.VoiceSubtitleBilingual, value);
            Changes++;
        }

        internal void Reset()
        {
            SetLook(DefaultLook);
            SetOpacity(MaxOpacity);
            SetBilingual(false);
        }

        internal string Describe()
        {
            return string.Concat("样式 ", Look, "，不透明度 ", (int)(Opacity * 100f + 0.5f), "%，双语", Bilingual ? "开" : "关");
        }

        internal void Save()
        {
            XingShuConfigService.Save();
        }

        internal static Look Valid(int value)
        {
            if (value < 0 || value > 3) return DefaultLook;
            return (Look)value;
        }

        internal static float Step(float value)
        {
            if (float.IsNaN(value) || float.IsInfinity(value)) return MaxOpacity;
            if (value <= MinOpacity) return MinOpacity;
            return Math.Min(MaxOpacity, (float)Math.Round(value * 20f) / 20f);
        }
    }
}
