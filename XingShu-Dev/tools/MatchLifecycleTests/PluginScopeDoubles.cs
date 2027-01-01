// Stand-ins for Unity and the in-game service boundaries only. The test compiles
// the real plugin engine, page registry, quick actions and loader metadata.
using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

namespace GameLogic { public class BattlePlayerData { } }
namespace UnityEngine.Events { }
namespace UnityEngine
{
    public class Object
    {
        public bool DestroyQueued;
        public static void Destroy(Object item) => item.DestroyQueued = true;
    }

    public class Component : Object { }
    public class GameObject : Object
    {
        public readonly List<Component> Components = new List<Component>();
        public readonly List<Button> Buttons = new List<Button>();
        public T GetComponent<T>() where T : Component => Components.Find(item => item is T) as T;
        public T AddComponent<T>() where T : Component
        {
            var item = Activator.CreateInstance<T>();
            Components.Add(item);
            return item;
        }
    }

    public static class Application { public static string dataPath; }
    public static class Debug
    {
        internal static string LastWarning, LastError;
        public static void Log(string text) { }
        public static void LogWarning(string text) => LastWarning = text;
        public static void LogError(string text) => LastError = text;
    }
    public struct Color
    {
        public static Color white => default;
        public Color(float r, float g, float b, float a) { }
    }
    public enum TextAnchor { MiddleLeft }
    public enum FontStyle { Normal }
    public enum HorizontalWrapMode { Overflow, Wrap }
    public class Sprite { }
}

namespace UnityEngine.UI
{
    public class ScrollRect { }
    public class Toggle { }
    public class Button
    {
        public GameObject gameObject = new GameObject();
        public Text Label = new Text();
        public Action Click;
        public T GetComponentInChildren<T>() where T : class => Label as T;
    }
    public class Text
    {
        public string text;
        public bool supportRichText = true;
        public HorizontalWrapMode horizontalOverflow;
    }
    public class LayoutElement : Component { public float minHeight, preferredHeight, flexibleHeight; }
    public class Slider { }
}

namespace XingShu.Runtime
{
    internal static class XingShuRuntimeHost
    {
        internal static readonly List<string> Diagnostics = new List<string>();
        internal static void LogLifecycle(string text) => Diagnostics.Add(text);
    }
    internal static class XSRuntimeBridge
    {
        internal static readonly Dictionary<string, object> Plugins = new Dictionary<string, object>();
        internal static readonly GameObject Host = new GameObject();
        internal static GameObject GetCanonicalHostObject() => Host;
        internal static void RegisterPlugin(string id, object plugin) => Plugins[id] = plugin;
        internal static void UnregisterPluginIfMatch(string id, object plugin)
        {
            if (Plugins.TryGetValue(id, out object current) && ReferenceEquals(current, plugin)) Plugins.Remove(id);
        }
    }
}

namespace XingShuRuntime.Utilities
{
    internal static class XingShuMobileUIHelper { internal static bool IsMobile => false; }
}

namespace XingShuRuntime.Core
{
    internal static class LauncherModules
    {
        internal static string Loaded;
        internal static bool CanLoad(string type) => Loaded == "both" || type == Loaded;
    }

    internal static class XingShuConfigService
    {
        private static readonly Dictionary<string, object> Store = new Dictionary<string, object>();
        internal static bool FailNextSave;
        internal static int Saves;
        internal static bool HasKey(string key) => Store.ContainsKey(key);
        internal static bool GetBool(string key, bool value) => GetInt(key, value ? 1 : 0) != 0;
        internal static void SetBool(string key, bool value) => SetInt(key, value ? 1 : 0);
        internal static int GetInt(string key, int value) => Store.TryGetValue(key, out object v) && v is int i ? i : value;
        internal static void SetInt(string key, int value) => Store[key] = value;
        internal static float GetFloat(string key, float value) => Store.TryGetValue(key, out object v) && v is float f ? f : value;
        internal static void SetFloat(string key, float value) => Store[key] = value;
        internal static string GetString(string key, string value) => Store.TryGetValue(key, out object v) && v is string s ? s : value;
        internal static void SetString(string key, string value) => Store[key] = value;
        internal static void ResetKey(string key) => Store.Remove(key);
        internal static void Save()
        {
            Saves++;
            if (!FailNextSave) return;
            FailNextSave = false;
            throw new System.IO.IOException("simulated save failure");
        }
    }
}

namespace XingShuRuntime.UI
{
    internal static class XingShuViewCardHelper
    {
        internal static ScrollRect CreatePageScroll(GameObject parent, string name, out GameObject content) { content = null; return null; }
        internal static GameObject CreateCardContainer(params object[] args) => null;
        internal static Button CreateActionButton(params object[] args) => null;
    }
    internal static class XingShuUIFactory
    {
        internal static Button CreateButton(GameObject parent, string name, string label, Sprite bgSprite,
            Color bgColor, Color textColor, Action onClick, int fontSize = 14)
        {
            var button = new Button { Click = onClick };
            button.Label.text = label;
            parent.Buttons.Add(button);
            return button;
        }
        internal static Text CreateText(params object[] args) => null;
        internal static Toggle CreateToggle(params object[] args) => null;
        internal static Slider CreateSlider(params object[] args) => null;
    }
}

namespace XingShuRuntime.Engine
{
    internal static class MonsterHeadBadgeHost
    {
        internal static MonsterHeadBadgeProvider Current;
        internal static void RegisterProvider(string id, int order, MonsterHeadBadgeProvider provider) => Current = provider;
        internal static void UnregisterProviderIfMatch(string id, MonsterHeadBadgeProvider expected)
        {
            if (ReferenceEquals(Current, expected)) Current = null;
        }
    }

    internal static class PlayerCardBadgeHost
    {
        internal static PlayerCardBadgeProvider Card;
        internal static RoomBannerProvider Banner;
        internal static void RegisterCardProvider(string id, int order, PlayerCardBadgeProvider provider) => Card = provider;
        internal static void RegisterBannerProvider(string id, int order, RoomBannerProvider provider) => Banner = provider;
        internal static void UnregisterCardProviderIfMatch(string id, PlayerCardBadgeProvider expected)
        {
            if (ReferenceEquals(Card, expected)) Card = null;
        }
        internal static void UnregisterBannerProviderIfMatch(string id, RoomBannerProvider expected)
        {
            if (ReferenceEquals(Banner, expected)) Banner = null;
        }
    }
}

namespace XingShuRuntime.Core
{
    // Only those that are handed on from a plugin that became a module.
    internal static class XingShuConfigKeys
    {
        internal const string FpsUnlockTarget = "XINGSHU_FPS_UNLOCK_TARGET";
        internal const string VoiceSubtitleEnabled = "XINGSHU_VOICE_SUBTITLE_ENABLED";
        internal const bool VoiceSubtitleEnabledDefault = true;
        internal const string VoiceSubtitleLook = "XINGSHU_VOICE_SUBTITLE_LOOK";
        internal const int VoiceSubtitleLookDefault = 1;
        internal const string VoiceSubtitleOpacity = "XINGSHU_VOICE_SUBTITLE_OPACITY";
        internal const float VoiceSubtitleOpacityDefault = 1.0f;
        internal const string VoiceSubtitleBilingual = "XINGSHU_VOICE_SUBTITLE_BILINGUAL";
        internal const bool VoiceSubtitleBilingualDefault = false;
    }
}
