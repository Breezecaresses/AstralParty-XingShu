// Run only with a trusted, locally built plugin. The callbacks execute in this process.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text.Json;
using GameLogic;
using UnityEngine;
using XingShuRuntime.Engine;
using XingShuRuntime.UI;

internal static class Smoke
{
    private static int Main(string[] args)
    {
        Console.OutputEncoding = new System.Text.UTF8Encoding(false);
        if ((args.Length != 5 && args.Length != 6) || (args[4] != "mobile" && args[4] != "desktop"))
        {
            Console.Error.WriteLine("Usage: dotnet Smoke.dll path/to/Plugin.dll expectedId expectedVersion pluginsRoot desktop|mobile [callbacks.json]");
            return 2;
        }
        try
        {
            using var replay = args.Length == 6 ? JsonDocument.Parse(File.ReadAllBytes(args[5])) : null;
            string path = Path.GetFullPath(args[0]);
            var types = Assembly.LoadFrom(path).GetTypes()
                .Where(t => !t.IsAbstract && typeof(IXingShuPlugin).IsAssignableFrom(t)).ToArray();
            if (types.Length != 1 || !types[0].IsPublic || types[0].ContainsGenericParameters
                || types[0].BaseType?.FullName != "PluginBase" || types[0].GetConstructor(Type.EmptyTypes) == null)
                throw new InvalidOperationException("请只保留一个 public、非抽象、有公开无参构造函数的 PluginBase 直接子类。");
            bool mobile = args[4] == "mobile";
            {
                var store = new Dictionary<string, object>();
                var state = new Dictionary<string, string>();
                for (int pass = 1; pass <= (replay == null ? 2 : 1); pass++)
                {
                    var events = new XingShuEngineEvents();
                    Console.WriteLine($"[{(mobile ? "mobile" : "desktop")} #{pass}] {types[0].FullName}");
                    var ctx = new FakeContext(args[1], args[3], mobile, store, events);
                    var plugin = (IXingShuPlugin)Activator.CreateInstance(types[0]);
                    Exception primary = null;
                    try
                    {
                        Run("Initialize", () => plugin.Initialize(ctx));
                        if (replay != null && (Debug.EventErrors != 0 || ctx.Errors != 0))
                            throw new InvalidOperationException("插件初始化时报告错误，未开始回放。");
                        if (state.Count > 0 && plugin is IXingShuHotReloadablePlugin restored)
                            Run("RestoreHotReloadState", () => restored.RestoreHotReloadState(state));
                        if (plugin.Id != args[1] || plugin.Version != args[2])
                            throw new InvalidOperationException(
                                $"预期 {args[1]}@{args[2]}，插件返回 {plugin.Id}@{plugin.Version}。");
                        Console.WriteLine($"{plugin.Name} / {plugin.Category} / {plugin.Author} / {plugin.Description}");
                        if (replay == null) ctx.Exercise();
                        else ctx.Replay(replay.RootElement);
                        if (replay == null && pass == 1 && plugin is IXingShuHotReloadablePlugin hot)
                            Run("CaptureHotReloadState", () => hot.CaptureHotReloadState(state));
                    }
                    catch (Exception error)
                    {
                        primary = error;
                        throw;
                    }
                    finally
                    {
                        try { Run("Shutdown", plugin.Shutdown); }
                        catch (Exception cleanup) when (primary != null)
                        {
                            throw new AggregateException("插件执行与关闭均失败。", primary, cleanup);
                        }
                    }
                    if (Debug.EventErrors != 0 || ctx.Errors != 0)
                        throw new InvalidOperationException($"事件异常 {Debug.EventErrors} 次，插件报错 {ctx.Errors} 次。");
                }
            }
            string task = replay == null ? "完成启动、关闭和复开"
                : replay.RootElement.GetProperty("expectedLog").GetString() == null
                    ? "完成回放事件派发，未验证插件是否响应"
                    : "完成回放事件派发，已匹配预期插件日志";
            Console.WriteLine($"PASS {args[1]}@{args[2]} · {args[4]} 标志下{task}。未验证 Unity 渲染和设备兼容性。");
            return 0;
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine($"FAIL [{args[4]}] {ex}");
            return 1;
        }
    }

    private static void Run(string step, Action action)
    {
        try { action(); }
        catch (Exception ex) { throw new InvalidOperationException($"执行 {step} 失败。", ex); }
    }

    // One in-memory settings namespace per platform. Only saved values survive a restart.
    private sealed class ConfigStore : IXingShuConfigStore
    {
        private readonly Dictionary<string, object> saved;
        private readonly Dictionary<string, object> current;
        internal ConfigStore(Dictionary<string, object> saved)
        {
            this.saved = saved;
            current = new Dictionary<string, object>(saved);
        }
        private T Get<T>(string key, T fallback) =>
            current.TryGetValue(key, out object value) && value is T typed ? typed : fallback;
        public bool HasKey(string key) => current.ContainsKey(key);
        public bool GetBool(string key, bool defaultValue = false) => GetInt(key, defaultValue ? 1 : 0) != 0;
        public int GetInt(string key, int defaultValue = 0) => Get(key, defaultValue);
        public float GetFloat(string key, float defaultValue = 0f) => Get(key, defaultValue);
        public string GetString(string key, string defaultValue = "") => Get(key, defaultValue);
        public void SetBool(string key, bool value) => SetInt(key, value ? 1 : 0);
        public void SetInt(string key, int value) => current[key] = value;
        public void SetFloat(string key, float value)
        {
            if (!float.IsNaN(value) && !float.IsInfinity(value)) current[key] = value;
        }
        public void SetString(string key, string value) => current[key] = value ?? string.Empty;
        public void ResetKey(string key) => current.Remove(key);
        public void Save()
        {
            saved.Clear();
            foreach (var pair in current) saved.Add(pair.Key, pair.Value);
        }
    }

    // Each activation owns a fresh set of registrations, like a runtime plugin scope.
    private sealed class FakeContext : IXingShuPluginContext
    {
        private readonly string pluginId;
        private readonly Dictionary<string, Action> pages = new();
        private readonly Dictionary<string, XingShuQuickActionSpec> buttons = new();
        private readonly Dictionary<string, MonsterHeadBadgeProvider> monsters = new();
        private readonly Dictionary<string, PlayerCardBadgeProvider> cards = new();
        private readonly Dictionary<string, RoomBannerProvider> banners = new();
        public string EngineVersion => "2.1.0";
        public int ApiVersion => 1;
        public bool IsMobile { get; }
        public string PluginsDirectory { get; }
        public GameObject HostObject { get; } = new GameObject();
        public IXingShuConfigStore Config { get; }
        public XingShuEngineEvents Events { get; }
        internal int Errors { get; private set; }

        internal FakeContext(string id, string directory, bool mobile, Dictionary<string, object> saved,
            XingShuEngineEvents events)
        {
            pluginId = id;
            PluginsDirectory = directory;
            IsMobile = mobile;
            Config = new ConfigStore(saved);
            Events = events;
        }

        public T AddComponent<T>() where T : Component =>
            throw new NotSupportedException($"离线测试无法模拟 Unity AddComponent<{typeof(T).Name}>，请在游戏环境验证。");

        public void RegisterSettingsPage(IXingShuExternalPage page) =>
            RegisterSimplePage(page.Id, page.Title, page.Category, page.Subtitle, page.Order,
                page.BuildContent, page.OnSync, page.IsAvailable);

        public void RegisterSimplePage(string id, string title, string category, string subtitle, int order,
            Action<GameObject> buildContent, Action onSync = null, Func<bool> isAvailable = null)
        {
            if (buildContent == null) throw new ArgumentNullException(nameof(buildContent));
            pages[id] = () =>
            {
                if (isAvailable != null && !isAvailable()) return;
                buildContent(new GameObject());
                onSync?.Invoke();
            };
        }

        public void RegisterQuickAction(XingShuQuickActionSpec spec)
        {
            if (spec?.OnClick == null || string.IsNullOrEmpty(spec.Title))
                throw new ArgumentException("快捷按钮需要 Title 和 OnClick。");
            buttons[string.IsNullOrEmpty(spec.Id) ? pluginId + "." + spec.Title : spec.Id] = spec;
        }
        public void RegisterMonsterHeadBadge(string id, int order, MonsterHeadBadgeProvider provider) => monsters[id] = provider;
        public void UnregisterMonsterHeadBadge(string id) => monsters.Remove(id);
        public void RegisterPlayerCardBadge(string id, int order, PlayerCardBadgeProvider provider) => cards[id] = provider;
        public void UnregisterPlayerCardBadge(string id) => cards.Remove(id);
        public void RegisterRoomBanner(string id, int order, RoomBannerProvider provider) => banners[id] = provider;
        public void UnregisterRoomBanner(string id) => banners.Remove(id);
        private string expectedLog;
        private bool matched;
        public void LogInfo(string message)
        {
            if (message == expectedLog) matched = true;
            Console.WriteLine("[info] " + message);
        }
        public void LogWarn(string message)
        {
            if (message == expectedLog) matched = true;
            Console.Error.WriteLine("[warn] " + message);
        }
        public void LogError(string message)
        {
            Errors++;
            Console.Error.WriteLine("[error] " + message);
        }

        // Feed only callbacks evidenced by the recording, once, in source order. Never synthesize
        // an opening round, click a UI button or inject the smoke test's fixed sequence here.
        internal void Replay(JsonElement recording)
        {
            expectedLog = recording.GetProperty("expectedLog").GetString();
            matched = false;
            bool trace = recording.GetProperty("trace").GetBoolean();
            var sequence = recording.GetProperty("events");
            if (sequence.GetArrayLength() == 0) throw new InvalidDataException("回放中没有可派发的事件。");
            foreach (var item in sequence.EnumerateArray())
            {
                int round = item.GetProperty("round").GetInt32();
                long actor = item.GetProperty("actor").GetInt64();
                int skill = item.GetProperty("skill").GetInt32();
                string kind = item.GetProperty("type").GetString();
                int index = item.GetProperty("index").GetInt32();
                string where = $"步骤 #{index} · 第 {round} 轮 · {kind}";
                if (kind != "RoundStarted") where += $" · 参与者 {actor}";
                if (kind == "SkillUsed") where += $" · 技能 {skill}";
                if (trace) Console.WriteLine(where);
                switch (kind)
                {
                    case "RoundStarted": Events.RaiseRoundStarted(round); break;
                    case "ActionActorChanged": Events.RaiseActionActorChanged(actor); break;
                    case "SkillUsed": Events.RaiseSkillUsed(actor, skill); break;
                    default: throw new InvalidDataException(where + " 未知事件");
                }
                if (Debug.EventErrors != 0 || Errors != 0)
                    throw new InvalidOperationException(where + "，检测到事件异常或插件报错。");
            }
            if (expectedLog != null && !matched)
                throw new InvalidOperationException("回放期间未收到预期插件日志 · " + expectedLog);
            Console.WriteLine($"已派发 {sequence.GetArrayLength()} 个事件。");
        }

        internal void Exercise()
        {
            foreach (var page in pages.ToArray()) Run("页面 " + page.Key, page.Value);
            Events.RaiseRoundStarted(1);
            Events.RaiseRoundStarted(1);
            Events.RaiseRoundStarted(2);
            Events.RaiseActionActorChanged(1L);
            Events.RaiseActionActorChanged(1L);
            Events.RaiseActionActorChanged(2L);
            Events.RaiseSkillUsed(1L, 1);
            // MapEventTriggered has no live source in this runtime.
            Console.WriteLine($"页面 {pages.Count}，按钮 {buttons.Count}，怪物徽章 {monsters.Count}，玩家徽章 {cards.Count}，横幅 {banners.Count}");
            QueryProviders();
            foreach (var button in buttons.ToArray())
            {
                Run("快捷按钮 " + button.Key, () =>
                {
                    var spec = button.Value;
                    bool? before = spec.IsActive?.Invoke();
                    spec.OnClick();
                    bool? after = spec.IsActive?.Invoke();
                    Console.WriteLine($"{button.Key} 已点击" + (before.HasValue ? $" ({before} → {after})" : ""));
                });
                QueryProviders();
            }
        }

        // A provider can legitimately return null when a badge is hidden.
        private void QueryProviders()
        {
            foreach (var badge in monsters.ToArray())
                Run("怪物徽章 " + badge.Key, () =>
                {
                    var text = badge.Value(new BattlePlayerData());
                    if (!string.IsNullOrEmpty(text)) Console.WriteLine($"[Battle] 怪物徽章 {badge.Key} · {text}");
                });
            foreach (PlayerCardScene scene in Enum.GetValues<PlayerCardScene>())
            {
                foreach (var card in cards.ToArray())
                    Run($"玩家徽章 {card.Key} ({scene})", () =>
                    {
                        var badge = card.Value(1L, scene);
                        if (badge != null) Console.WriteLine($"[{scene}] 玩家徽章 {card.Key} · {badge.Text}");
                    });
                if (scene == PlayerCardScene.Battle) continue;
                foreach (var banner in banners.ToArray())
                    Run($"横幅 {banner.Key} ({scene})", () =>
                    {
                        var spec = banner.Value(scene);
                        if (spec != null) Console.WriteLine($"[{scene}] 横幅 {banner.Key} · {spec.Text}");
                    });
            }
        }
    }
}
