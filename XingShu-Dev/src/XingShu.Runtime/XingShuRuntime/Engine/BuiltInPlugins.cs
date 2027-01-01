using System;
using System.Collections.Generic;
using XingShuRuntime.Core;

namespace XingShuRuntime.Engine
{
    /// <summary>
    /// Plugins that became modules of XingShu itself. Both at once would answer to the same key and draw the same thing
    /// twice, so the plugin rests while the module is there, and the module goes on with what the player had set in it.
    /// </summary>
    internal static class BuiltInPlugins
    {
        internal const string Fps = "community.fps-unlock", Subtitles = "community.voice-subtitle";
        internal const string Note = "星枢已经自带这个功能，这一份不再运行。设置在功能中心的“画面”里。";

        private static readonly Dictionary<string, string> Modules = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            [Fps] = "FpsUnlockRuntime",
            [Subtitles] = "VoiceSubtitleRuntime",
        };

        // What a module that is already running does to read its settings again.
        internal static readonly Dictionary<string, Action> Reread = new Dictionary<string, Action>(StringComparer.OrdinalIgnoreCase);

        // Without the module, the plugin is still of use.
        internal static bool Replaces(string id) => id != null && Modules.TryGetValue(id, out string type) && LauncherModules.CanLoad(type);

        /// <summary>Only what was never set in the module itself. So it is done once, and never undoes a later choice.</summary>
        internal static void Adopt(string id, IXingShuConfigStore old)
        {
            bool any = false;
            if (string.Equals(id, Fps, StringComparison.OrdinalIgnoreCase))
            {
                Take("target", XingShuConfigKeys.FpsUnlockTarget, (from, to) => XingShuConfigService.SetInt(to, old.GetInt(from)));
            }
            else if (string.Equals(id, Subtitles, StringComparison.OrdinalIgnoreCase))
            {
                Take("show", XingShuConfigKeys.VoiceSubtitleEnabled, (from, to) => XingShuConfigService.SetBool(to, old.GetBool(from, XingShuConfigKeys.VoiceSubtitleEnabledDefault)));
                Take("look", XingShuConfigKeys.VoiceSubtitleLook, (from, to) => XingShuConfigService.SetInt(to, old.GetInt(from, XingShuConfigKeys.VoiceSubtitleLookDefault)));
                Take("opacity", XingShuConfigKeys.VoiceSubtitleOpacity, (from, to) => XingShuConfigService.SetFloat(to, old.GetFloat(from, XingShuConfigKeys.VoiceSubtitleOpacityDefault)));
                Take("bilingual", XingShuConfigKeys.VoiceSubtitleBilingual, (from, to) => XingShuConfigService.SetBool(to, old.GetBool(from, XingShuConfigKeys.VoiceSubtitleBilingualDefault)));
            }
            if (!any) return;
            XingShuConfigService.Save();
            if (Reread.TryGetValue(id, out Action reread)) reread();

            void Take(string from, string to, Action<string, string> copy)
            {
                if (XingShuConfigService.HasKey(to) || !old.HasKey(from)) return;
                copy(from, to);
                any = true;
            }
        }
    }
}
