using System;
using System.Collections.Generic;
using FairyGUI;
using UnityEngine;
using XingShuRuntime.Core;
using XingShuRuntime.Engine;
using XingShuRuntime.UI.Ball;
using XingShuRuntime.Utilities;

namespace XingShuRuntime.UI.Center;

/// <summary>The game and the rest of the runtime, as the window sees them.</summary>
internal sealed class CenterGame : CenterWorld
{
    internal const int FirstStyle = 3;

    private readonly XingShuUICenter _center;
    private readonly Dictionary<int, bool> _loaded = new Dictionary<int, bool>();
    private List<CenterFeature> _plugins;
    private CenterCreditGame _credit;
    private bool _inMatch;

    internal CenterGame(XingShuUICenter center)
    {
        _center = center;
        Bind();
    }

    /// <summary>Also after the size of the screen has changed: some parts can be put as far as it reaches.</summary>
    internal void Bind() => CenterBindings.Bind(Store);

    /// <summary>Which features there are is looked up anew.</summary>
    internal void Forget()
    {
        _loaded.Clear();
        _plugins = null;
    }

    /// <summary>What may have changed since the last drawing.</summary>
    internal void Refresh()
    {
        Forget();
        _inMatch = XingShuHandPanelPeek.IsInBattleScene();
        // Who there is comes with the tables of the game, long after everything else was bound.
        if (CenterCast.Look()) CenterBindings.BindViewPortraitChoice(Store);
        if (CenterCardCast.Look()) CenterBindings.BindViewCardArtChoice(Store);
    }

    internal override bool Available(CenterFeature feature)
    {
        if (feature.External != null) return true;
        if (!_loaded.TryGetValue(feature.Tab, out bool loaded)) _loaded[feature.Tab] = loaded = XingShuUICenter.TabAvailable(feature.Tab);
        return loaded;
    }

    internal override List<CenterFeature> Plugins() => _plugins ??= CenterPlugins.List(Store);

    internal override bool InMatch => _inMatch;

    internal override CenterCreditSource Credit => CreditGuardRuntime.HasInstance ? _credit ??= new CenterCreditGame(this) : null;

    internal override bool IsMobile => XingShuMobileUIHelper.IsMobile;

    internal override void SafeMargins(out float left, out float top, out float right, out float bottom)
    {
        if (!XingShuMobileUIHelper.IsMobile || Screen.width <= 0 || Screen.height <= 0)
        {
            left = top = right = bottom = 0f;
            return;
        }
        float scale = 1080f / Screen.height;
        Rect safe = XingShuMobileUIHelper.SafeScreenRect;
        left = Mathf.Max(0f, safe.xMin * scale);
        right = Mathf.Max(0f, (Screen.width - safe.xMax) * scale);
        top = Mathf.Max(0f, (Screen.height - safe.yMax) * scale);
        bottom = Mathf.Max(0f, safe.yMin * scale);
    }

    internal override string UpdateBadge
    {
        get
        {
#if XINGSHU_ANDROID_PREVIEW
            if (AndroidCoreHotUpdater.HasUpdateAvailable)
            {
                string shortVer = AndroidCoreHotUpdater.LatestManifest != null
                    ? AndroidCoreHotUpdaterCore.ShortVersionLabel(AndroidCoreHotUpdater.LatestManifest.RuntimeVersion)
                    : string.Empty;
                return string.IsNullOrEmpty(shortVer) ? "有新版" : "更新 " + shortVer;
            }
            if (AndroidCoreHotUpdater.IsPendingRestart) return "重启生效";
#elif XINGSHU_MODULAR_LAUNCHER
            if (DesktopCoreUpdateCheck.NewVersion.Length > 0) return "有新版 " + DesktopCoreUpdateCheck.NewVersion;
#endif
            return null;
        }
    }

    private readonly List<PanelBox> _near = new List<PanelBox>();

    internal override float Below(float x, float y, float w, float h)
    {
        if (!_inMatch || GRoot.inst == null || GRoot.inst.isDisposed || GRoot.inst.height <= 0f) return y;
        _near.Clear();
        // The boxes come in units of the interface of the game, and the board is 1080 high.
        float unit = 1080f / GRoot.inst.height;
        foreach (string name in new[] { "__xs_action_nav_bar__", "XINGSHU_SpeedPad", "XINGSHU_MonsterTurns", "XINGSHU_EventSpawnBannerRoot" }) Block(GRoot.inst.GetChild(name));
        Block(PlayerPanelRows.OpenTasks);
        MutatorAidRuntime.Occupied(_near);
        VoiceSubtitle.VoiceSubtitleRuntime.Occupied(_near);
        for (int i = 0; i < _near.Count; i++) _near[i] = new PanelBox(_near[i].X * unit, _near[i].Y * unit, _near[i].W * unit, _near[i].H * unit);
        return NewsRoom.Below(new PanelBox(x, y, w, h), _near, 8f, 430f);

        void Block(GObject part)
        {
            if (!MonsterHeadBadgeHost.OnScreen(part) || part.width <= 0f || part.height <= 0f) return;
            Rect at = GRoot.inst.GlobalToLocal(part.LocalToGlobal(new Rect(0f, 0f, part.width, part.height)));
            _near.Add(new PanelBox(at.x, at.y, at.width, at.height));
        }
    }

    internal override void OpenUpdate()
    {
#if XINGSHU_ANDROID_PREVIEW
        AndroidCoreUpdatePrompt.OpenManual();
#else
        // The files of the plugin are in use as long as the game runs.
        XingShuUICenter.TellBoard("退出游戏后，在星枢启动器里更新");
#endif
    }

    // ── Keys ──

    private static bool TryKey(string shortcut, out XingShuShortcut key, out int index)
    {
        index = -1;
        key = default;
        for (int i = 0; i < XingShuHotkeys.Count; i++)
        {
            XingShuHotkeys.Binding binding = XingShuHotkeys.GetAt(i);
            if (binding.Action.ToString() != shortcut) continue;
            key = binding.Action;
            index = i;
            return true;
        }
        return false;
    }

    internal override string KeyText(string shortcut)
    {
        if (!TryKey(shortcut, out _, out int index)) return "";
        XingShuHotkeys.Binding binding = XingShuHotkeys.GetAt(index);
        return binding.Key == KeyCode.None ? "" : binding.Display;
    }

    internal override string KeyWaiting => XingShuHotkeys.CapturingIndex >= 0 ? XingShuHotkeys.GetAt(XingShuHotkeys.CapturingIndex).Action.ToString() : null;

    internal override string KeyNews
    {
        get
        {
            string news = XingShuHotkeys.Status;
            if (string.IsNullOrEmpty(news) || news == XingShuHotkeys.Guide) return null;
            // By the names that stand in the list here.
            for (int i = 0; i < XingShuHotkeys.Count; i++)
            {
                XingShuHotkeys.Binding binding = XingShuHotkeys.GetAt(i);
                string[] own = Array.Find(CenterCatalog.Shortcuts, shortcut => shortcut[0] == binding.Action.ToString());
                if (own != null) news = news.Replace("「" + binding.Name + "」", "“" + own[1] + "”");
            }
            return news;
        }
    }

    internal override void ChangeKey(string shortcut)
    {
        if (TryKey(shortcut, out _, out int index)) XingShuHotkeys.BeginCapture(index);
    }

    internal override void ClearKey(string shortcut)
    {
        if (TryKey(shortcut, out XingShuShortcut key, out _)) XingShuHotkeys.Change(key, KeyCode.None, XingShuHotkeyModifiers.None);
    }

    internal override void ResetKey(string shortcut)
    {
        if (!TryKey(shortcut, out XingShuShortcut key, out int index)) return;
        XingShuHotkeys.Binding binding = XingShuHotkeys.GetAt(index);
        XingShuHotkeys.Change(key, binding.DefaultKey, binding.DefaultModifiers);
    }

    internal override void ResetKeys() => XingShuHotkeys.ResetAll();

    internal override void CancelKey() => XingShuHotkeys.CancelCapture();

    // ── The window ──

    internal override void OpenPage(int tab, object external) => _center.ShowBoardPage(tab, external as IXingShuExternalPage);

    internal override void Close() => XingShuUICenter.Close();

    internal override void OpenCenter() => XingShuUICenter.Open();

    internal override void Placing(bool placing) => _center.BoardPlacing(placing);

    internal override int Look
    {
        get => XingShuUICenter.CenterStyle - FirstStyle;
        set => XingShuUICenter.SetCenterStyle(FirstStyle + value);
    }

    internal override int Side
    {
        get => XingShuConfigService.GetInt(XingShuConfigKeys.UiCenterSide, XingShuConfigKeys.UiCenterSideDefault);
        set
        {
            XingShuConfigService.SetInt(XingShuConfigKeys.UiCenterSide, value);
            XingShuConfigService.Save();
        }
    }

    internal override string Quick
    {
        get => XingShuConfigService.GetString(XingShuConfigKeys.UiCenterQuick, XingShuConfigKeys.UiCenterQuickDefault);
        set
        {
            XingShuConfigService.SetString(XingShuConfigKeys.UiCenterQuick, value ?? XingShuConfigKeys.UiCenterQuickDefault);
            XingShuConfigService.Save();
        }
    }

    internal override string About => "星枢局内版本 " + XingShuUICenter.GetShortRuntimeVersion() + "。源代码在 github.com/Breezecaresses/AstralParty-XingShu";

    internal override Action Report => () =>
    {
        // The launcher has a form of its own, with more filled in. The website is for when it is closed, old or missing.
        if (OpenLauncherForm())
        {
            XingShuUICenter.TellBoard("已在星枢启动器里打开反馈页");
            return;
        }
#if XINGSHU_ANDROID_PREVIEW
        const bool android = true;
#else
        const bool android = false;
#endif
        string runtime = XingShuUICenter.GetShortRuntimeVersion(), game = Application.version;
        // On the clipboard too, for whoever asks in a group instead or finds the form empty.
        GUIUtility.systemCopyBuffer = "插件 " + FeedbackLink.Versions(runtime, game);
        Application.OpenURL(FeedbackLink.Address(runtime, game, android));
        XingShuUICenter.TellBoard("已在浏览器打开反馈页，版本信息也复制好了");
    };

    private static bool OpenLauncherForm()
    {
#if XINGSHU_ANDROID_PREVIEW
        // Only a launcher that knows this address answers to it. Otherwise startActivityIfNeeded throws.
        try
        {
            using (var unity = new AndroidJavaClass("com.unity3d.player.UnityPlayer"))
            using (var activity = unity.GetStatic<AndroidJavaObject>("currentActivity"))
            using (var uris = new AndroidJavaClass("android.net.Uri"))
            using (var uri = uris.CallStatic<AndroidJavaObject>("parse", FeedbackLink.InLauncher))
            using (var intent = new AndroidJavaObject("android.content.Intent", "android.intent.action.VIEW", uri))
                return activity.Call<bool>("startActivityIfNeeded", intent, -1);
        }
        catch (Exception)
        {
            return false;
        }
#else
        if (!XingShu.Bridge.XingShuBridgeClient.Instance.HubHasFeedbackForm) return false;
        Application.OpenURL(FeedbackLink.InLauncher);
        return true;
#endif
    }

    internal override List<CenterDeed> QuickDeeds()
    {
        var deeds = new List<CenterDeed>();
#if XINGSHU_ANDROID_PREVIEW
        if (AndroidCoreHotUpdater.HasUpdateAvailable || AndroidCoreHotUpdater.IsPendingRestart)
        {
            string shortVer = AndroidCoreHotUpdater.LatestManifest != null
                ? AndroidCoreHotUpdaterCore.ShortVersionLabel(AndroidCoreHotUpdater.LatestManifest.RuntimeVersion)
                : string.Empty;
            string title = AndroidCoreHotUpdater.IsPendingRestart
                ? "新核心已就绪（重启生效）"
                : (string.IsNullOrEmpty(shortVer) ? "核心热更新可用" : "核心热更新 " + shortVer);
            deeds.Add(new CenterDeed
            {
                Name = title,
                On = true,
                Press = () => AndroidCoreUpdatePrompt.OpenManual(),
            });
        }
#endif
        foreach (AssistBall.ActionItem action in PluginQuickMenu.Actions())
        {
            AssistBall.ActionItem own = action;
            bool on = false;
            try
            {
                on = own.IsActive != null && own.IsActive();
            }
            catch (Exception)
            {
                // A plugin that fails to tell is shown without it.
            }
            deeds.Add(new CenterDeed
            {
                Name = own.Title,
                On = on,
                Press = () =>
                {
                    // The plugin may have been stopped since.
                    if (AssistBall.IsRegistered(own))
                    {
                        own.Callback?.Invoke();
                        _center.MarkBoardStale();
                    }
                },
            });
        }
        return deeds;
    }

    internal override List<BallSitter> Sitters => BallFigures.All;

    internal override int UsualSitter => BallFigures.Usual;

    internal override bool UsualKnown => BallFigures.UsualKnown;

    internal override bool UsualAsked => BallFigures.UsualAsked;

    internal override float BallStep => AssistBallGUI.SizeStep;

    internal override long EggSeen(string id) => AssistBallGUI.Album.First(id);

    internal override int Today => AssistBallGUI.DayNumber(DateTime.Now);

    internal override BallCase Medals => AssistBallGUI.Case;

    internal override void EggPlayed(string id) => AssistBallGUI.EggPlayed(id);

    internal override void MedalsLookedAt() => AssistBallGUI.MedalsLookedAt();

    internal override List<CenterPortrait> Portraits => CenterCast.All;

    internal override string PortraitsNote => CenterCast.Note;

    internal override bool AngelNow => global::Core.GameSettings.angelMode;

    internal override bool ArtLost(string address) => CenterArt.Lost(address);

    internal override bool EditionReady(string id) => PortraitEditions.Find(id) is PortraitEdition one && PortraitEditionArt.Has(one);

    internal override bool EditionLost(string id) => PortraitEditions.Find(id) is PortraitEdition one && PortraitEditionArt.Lacks(one);

    internal override bool EditionsFit => PortraitEditionArt.Fits;

    internal override List<CenterCard> Cards => CenterCardCast.All;

    internal override string CardsNote => CenterCardCast.Note;

    internal override List<string> CardCustomFiles => CenterCardCast.CustomFiles;

    internal override string CardCustomDir => CardArtChoiceRuntime.ResolveCustomCardsDirectory();

    internal override CardArtChoiceList CardChoices => CardArtChoice.Choices;

    internal override int CardCropMode => CardArtChoice.CropMode;

    internal override void SetCardChoiceFollow(string imageKey) => CardArtChoice.SetFollow(imageKey);

    internal override void SetCardChoiceVanilla(string imageKey) => CardArtChoice.SetVanilla(imageKey);

    internal override void SetCardChoiceCustom(string imageKey, string relativeFile, int crop) => CardArtChoice.SetCustom(imageKey, relativeFile, crop);

    internal override void SetCardChoiceCrop(string imageKey, int crop) => CardArtChoice.SetCrop(imageKey, crop);

    internal override Action KeepCardChoice(string imageKey) => CardArtChoice.Keep(imageKey);

    internal override Action KeepAllCardChoices() => CardArtChoice.KeepAll();

    internal override void RefreshCardFiles()
    {
        CenterCardCast.Look(forceFiles: true);
        CardArtChoiceRuntime.InvalidateTextureCache();
    }

    internal override string OpenCardFolder() => CardArtChoiceRuntime.OpenCustomCardsFolder();

    internal override float WordsWidth(string text, float size, bool plain) => CenterType.Width(text, size, plain);

    internal override float WordsHeight(string text, float size, bool plain, float width) =>
        CenterType.Lines(text, size, plain, width).Count * CenterType.LineHeight(size, plain);
}

/// <summary>The plugins that are installed, as features: a switch for the plugin, and a button for each of its pages.</summary>
internal static class CenterPlugins
{
    internal static List<CenterFeature> List(CenterStore store)
    {
        var features = new List<CenterFeature>();
        var pages = new List<IXingShuExternalPage>();
        foreach (IXingShuExternalPage page in XingShuCenterPluginHost.GetPagesSnapshot())
            if (Shown(page)) pages.Add(page);

        foreach (XingShuPluginRecord record in XingShuPluginEngine.GetExternalPluginSnapshot())
        {
            var own = new List<IXingShuExternalPage>();
            for (int i = pages.Count - 1; i >= 0; i--)
            {
                XingShuPluginRecord owner = XingShuPluginEngine.RecordOfOwner(XingShuCenterPluginHost.OwnerOf(pages[i].Id));
                if (owner == null || !Same(owner.Id, record.Id)) continue;
                own.Insert(0, pages[i]);
                pages.RemoveAt(i);
            }
            features.Add(Of(store, record, own));
        }
        // Pages that belong to nobody any more, or that were registered without the engine.
        foreach (IXingShuExternalPage page in pages) features.Add(Of(store, page));
        return features;
    }

    private static bool Same(string a, string b) => string.Equals(a, b, StringComparison.OrdinalIgnoreCase);

    private static bool Shown(IXingShuExternalPage page)
    {
        try
        {
            return page != null && page.IsAvailable();
        }
        catch (Exception)
        {
            return false;
        }
    }

    private static CenterFeature Of(CenterStore store, XingShuPluginRecord record, List<IXingShuExternalPage> pages)
    {
        string id = "plugin:" + record.Id, name = string.IsNullOrEmpty(record.Name) ? record.Id : record.Name;
        var items = new List<CenterItem>();
        string trouble = Trouble(record);
        if (trouble != null)
        {
            items.Add(new CenterItem { Kind = CenterKind.Note, Id = "state" });
            store.Note(id + "/state", () => trouble);
        }
        if (pages.Count == 0 && trouble == null && record.State == XingShuPluginState.Loaded)
        {
            items.Add(new CenterItem { Kind = CenterKind.Note, Id = "bare" });
            store.Note(id + "/bare", () => "这个插件没有设置页。");
        }
        AddPages(store, id, items, pages);

        string path = record.FilePath;
        bool on = record.State != XingShuPluginState.Disabled;
        store.Switch(id + "/on", () => on, value =>
        {
            bool done = XingShuPluginEngine.HotSetPluginDisabled(path, !value, out string news);
            if (!string.IsNullOrEmpty(news)) XingShuUICenter.TellBoard(news);
            else if (!done) XingShuUICenter.TellBoard(value ? "未能启用这个插件" : "未能停用这个插件");
        }, true);
        return new CenterFeature
        {
            Group = "plug", Id = id, Title = name, Old = record.Id + " " + record.Author, What = About(record), Tab = -1, External = record, First = items.ToArray(),
        };
    }

    private static CenterFeature Of(CenterStore store, IXingShuExternalPage page)
    {
        string id = "page:" + page.Id;
        var items = new List<CenterItem>();
        AddPages(store, id, items, new List<IXingShuExternalPage> { page });
        return new CenterFeature
        {
            Group = "plug", Id = id, Title = page.Title, Old = page.Id + " " + page.Category, What = string.IsNullOrEmpty(page.Subtitle) ? "插件带来的设置页。" : page.Subtitle,
            Tab = -1, Go = true, External = page, First = items.ToArray(),
        };
    }

    private static void AddPages(CenterStore store, string id, List<CenterItem> items, List<IXingShuExternalPage> pages)
    {
        foreach (IXingShuExternalPage page in pages)
        {
            string pageId = page.Id;
            items.Add(new CenterItem { Kind = CenterKind.Button, Id = "page:" + pageId, Name = page.Title, Hint = string.IsNullOrEmpty(page.Subtitle) ? null : page.Subtitle, Action = "打开设置" });
            store.Press(id + "/page:" + pageId, () => XingShuUICenter.OpenPluginPage(pageId));
        }
    }

    private static string About(XingShuPluginRecord record)
    {
        string about = string.IsNullOrEmpty(record.Description) ? "装在游戏里的插件。" : record.Description;
        string by = "";
        if (!string.IsNullOrEmpty(record.Author)) by = "作者：" + record.Author;
        if (!string.IsNullOrEmpty(record.Version)) by += (by.Length > 0 ? "，" : "") + "版本 " + record.Version;
        return by.Length > 0 ? about + "\n" + by : about;
    }

    private static string Trouble(XingShuPluginRecord record)
    {
        switch (record.State)
        {
            case XingShuPluginState.Failed:
                return "这个插件没有加载成功" + (string.IsNullOrEmpty(record.ErrorMessage) ? "。" : "：" + record.ErrorMessage);
            case XingShuPluginState.PendingRestart:
                return "有改动要重新启动游戏后才生效。";
            case XingShuPluginState.Stopped:
                return record.StatusNote;
            case XingShuPluginState.Disabled:
                // One that runs from its own entry goes on until the game is closed.
                return record.IsLegacyEntry && !string.IsNullOrEmpty(record.StatusNote) ? record.StatusNote : null;
            default:
                return null;
        }
    }
}
