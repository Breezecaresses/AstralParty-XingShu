using System;
using GameLogic;
using UnityEngine;
using XingShuRuntime.UI;

namespace XingShuRuntime.Engine
{
    /// <summary>
    /// Optional metadata attribute for external XingShu mod plugins.
    /// Plugins may either implement <see cref="IXingShuPlugin"/> or decorate a class with
    /// this attribute and expose a static <c>Install(GameObject host)</c> method.
    /// </summary>
    [AttributeUsage(AttributeTargets.Class, Inherited = false, AllowMultiple = false)]
    public sealed class XingShuPluginAttribute : Attribute
    {
        public string Id { get; }
        public string Name { get; }
        public string Version { get; }
        public string Author { get; }
        public string Description { get; }
        public string Category { get; }

        public XingShuPluginAttribute(
            string id,
            string name,
            string version = "1.0.0",
            string author = "Community",
            string description = "",
            string category = "扩展插件")
        {
            Id = id ?? string.Empty;
            Name = name ?? string.Empty;
            Version = version ?? "1.0.0";
            Author = author ?? "Community";
            Description = description ?? string.Empty;
            Category = string.IsNullOrEmpty(category) ? "扩展插件" : category;
        }
    }

    /// <summary>
    /// Public lifecycle contract implemented by external C# mod plugins loaded by XingShu Core Engine.
    /// Compatible with both Windows PC and Android HybridCLR runtimes (zero P/Invoke).
    /// </summary>
    public interface IXingShuPlugin
    {
        string Id { get; }
        string Name { get; }
        string Version { get; }
        string Author { get; }
        string Description { get; }
        string Category { get; }
        void Initialize(IXingShuPluginContext context);
        void Shutdown();
    }

    /// <summary>
    /// Optional interface implemented by external plugins that want to preserve in-memory state
    /// across an in-game hot-reload or hot-swap transition (similar to state handoff).
    /// </summary>
    public interface IXingShuHotReloadablePlugin
    {
        void CaptureHotReloadState(System.Collections.Generic.IDictionary<string, string> state);
        void RestoreHotReloadState(System.Collections.Generic.IDictionary<string, string> state);
    }

    /// <summary>
    /// Namespaced key-value persistent config store passed to plugins.
    /// </summary>
    public interface IXingShuConfigStore
    {
        bool HasKey(string key);
        bool GetBool(string key, bool defaultValue = false);
        void SetBool(string key, bool value);
        int GetInt(string key, int defaultValue = 0);
        void SetInt(string key, int value);
        float GetFloat(string key, float defaultValue = 0f);
        void SetFloat(string key, float value);
        string GetString(string key, string defaultValue = "");
        void SetString(string key, string value);
        void ResetKey(string key);
        void Save();
    }

    /// <summary>
    /// Quick action button descriptor mounted onto the Assist Ball quick menu.
    /// </summary>
    public sealed class XingShuQuickActionSpec
    {
        public string Id;
        public string Title;
        public string Description;
        public string Icon = "✦";
        public int Order = 200;
        public Action OnClick;
        public Func<bool> IsActive;
    }

    /// <summary>
    /// Scene context where a player card badge can be mounted.
    /// </summary>
    public enum PlayerCardScene
    {
        RoomWait = 0,
        HeroSelect = 1,
        Battle = 2,
    }

    /// <summary>
    /// Visual descriptor returned by a player-card badge provider (e.g., Party Detector or third-party mod).
    /// </summary>
    public sealed class PlayerCardBadgeSpec
    {
        public string Text;
        public string Tooltip;
        public Color BackgroundColor = new Color(0.09f, 0.14f, 0.22f, 0.90f);
        public Color BorderColor = new Color(0.22f, 0.78f, 0.95f, 0.92f);
        public Color TextColor = Color.white;
        public int Order = 100;
        public bool IsAlert;
    }

    /// <summary>
    /// Visual descriptor for a room-top summary banner (RoomWait / HeroSelect).
    /// </summary>
    public sealed class RoomBannerSpec
    {
        public string Text;
        public Color BackgroundColor = new Color(0.08f, 0.12f, 0.20f, 0.90f);
        public Color BorderColor = new Color(0.22f, 0.78f, 0.95f, 0.85f);
        public Color TextColor = new Color(0.92f, 0.97f, 1f, 1f);
        public int Order = 100;
    }

    /// <summary>
    /// Delegate returning UBB markup for a monster's world-space status capsule above its native name plate.
    /// Return null or empty string to omit this provider's segment for that monster.
    /// </summary>
    public delegate string MonsterHeadBadgeProvider(BattlePlayerData monster);

    /// <summary>
    /// Delegate returning a player-card pill badge for a given player UID and UI scene.
    /// Return null to hide the badge for that player/scene.
    /// </summary>
    public delegate PlayerCardBadgeSpec PlayerCardBadgeProvider(long playerId, PlayerCardScene scene);

    /// <summary>
    /// Delegate returning a room-top summary banner for RoomWait / HeroSelect.
    /// Return null to hide the banner.
    /// </summary>
    public delegate RoomBannerSpec RoomBannerProvider(PlayerCardScene scene);

    /// <summary>
    /// Lifecycle state of a discovered plugin entry inside <see cref="XingShuPluginEngine"/>.
    /// </summary>
    public enum XingShuPluginState
    {
        Loaded = 0,
        Disabled = 1,
        Failed = 2,
        PendingRestart = 3,
        Stopped = 4,
    }

    /// <summary>
    /// Diagnostic record for a loaded/disabled/failed/pending-restart external plugin.
    /// </summary>
    public sealed class XingShuPluginRecord
    {
        public string Id;
        public string Name;
        public string Version;
        public string Author;
        public string Description;
        public string Category;
        public string FilePath;
        public XingShuPluginState State;
        public string ErrorMessage;
        public bool IsLegacyEntry;
        public string AssemblyName;
        public string Sha256;
        public string WorkshopModId;
        public string PluginDirectory;
        public string PendingVersion;
        public string StatusNote;
        public bool IsHotReloadable;
    }

    /// <summary>
    /// Fault-isolated read-only match &amp; room event bus exposed by XingShu Core Engine.
    /// </summary>
    public sealed class XingShuEngineEvents
    {
        internal XingShuEngineEvents() { }
        // The runtime provides the owning plugin's diagnostic sink. Standalone
        // simulators and the shared engine bus keep their existing warning path.
        internal Action<string, Exception> ReportCallbackFailure;
        // A stopped scope may still occur in a multicast invocation snapshot.
        // Check before every call, including callbacks of a self-disabling plugin.
        private bool _stopped;
        internal void Stop()
        {
            _stopped = true;
            ReportCallbackFailure = null;
            RoundStarted = null;
            SkillUsed = null;
            MapEventTriggered = null;
            ActionActorChanged = null;
        }

        public event Action<int> RoundStarted;
        public event Action<long, int> SkillUsed;
        public event Action<int, int> MapEventTriggered;
        public event Action<long> ActionActorChanged;

        internal void RaiseRoundStarted(int round)
        {
            InvokeSafely(RoundStarted, d => d(round), nameof(RoundStarted));
        }

        internal void RaiseSkillUsed(long playerId, int skillId)
        {
            InvokeSafely(SkillUsed, d => d(playerId, skillId), nameof(SkillUsed));
        }

        internal void RaiseMapEventTriggered(int mapId, int eventId)
        {
            InvokeSafely(MapEventTriggered, d => d(mapId, eventId), nameof(MapEventTriggered));
        }

        internal void RaiseActionActorChanged(long playerId)
        {
            InvokeSafely(ActionActorChanged, d => d(playerId), nameof(ActionActorChanged));
        }

        private void InvokeSafely<TDelegate>(TDelegate multicast, Action<TDelegate> invoker, string eventName)
            where TDelegate : Delegate
        {
            if (_stopped || multicast == null) return;
            var report = ReportCallbackFailure; // A handler may disable its own scope before throwing.
            Delegate[] list = multicast.GetInvocationList();
            for (int i = 0; i < list.Length; i++)
            {
                if (_stopped) return;
                try
                {
                    invoker((TDelegate)list[i]);
                }
                catch (Exception ex)
                {
                    if (report != null)
                    {
                        try { report(eventName, ex); }
                        catch { } // Logging must not stop another listener.
                    }
                    else Debug.LogWarning("[XingShu Engine] Event handler error (" + eventName + "): " + ex.Message);
                }
            }
        }
    }

    /// <summary>
    /// Stable facade supplied to every external plugin during <see cref="IXingShuPlugin.Initialize"/>.
    /// </summary>
    public interface IXingShuPluginContext
    {
        string EngineVersion { get; }
        int ApiVersion { get; }
        bool IsMobile { get; }
        string PluginsDirectory { get; }
        GameObject HostObject { get; }
        IXingShuConfigStore Config { get; }
        XingShuEngineEvents Events { get; }

        T AddComponent<T>() where T : Component;
        void RegisterSettingsPage(IXingShuExternalPage page);
        void RegisterSimplePage(
            string id,
            string title,
            string category,
            string subtitle,
            int order,
            Action<GameObject> buildContent,
            Action onSync = null,
            Func<bool> isAvailable = null);
        void RegisterQuickAction(XingShuQuickActionSpec spec);
        void RegisterMonsterHeadBadge(string providerId, int order, MonsterHeadBadgeProvider provider);
        void UnregisterMonsterHeadBadge(string providerId);
        void RegisterPlayerCardBadge(string providerId, int order, PlayerCardBadgeProvider provider);
        void UnregisterPlayerCardBadge(string providerId);
        void RegisterRoomBanner(string providerId, int order, RoomBannerProvider provider);
        void UnregisterRoomBanner(string providerId);
        void LogInfo(string message);
        void LogWarn(string message);
        void LogError(string message);
    }
}
