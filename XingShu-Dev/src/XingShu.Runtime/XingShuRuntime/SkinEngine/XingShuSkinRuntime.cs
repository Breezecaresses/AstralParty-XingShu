using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using Core;
using Core.Unit;
using FairyGUI;
using UI;
using UnityEngine;
using XingShu.Runtime;
using XingShuRuntime.Core;
using XingShuRuntime.Utilities;

namespace XingShuRuntime.SkinEngine
{
    /// <summary>
    /// XingShu Native Fine Skin Runtime Framework (星枢精细皮肤运行框架 v1.0).
    /// Unifies PC (4 channels) and Android PE skin rendering without rebuilding Unity AssetBundles:
    /// - Multi-page 15-60fps chibi atlases with per-frame tight crop &amp; normalized pivots
    /// - Multi-act battle phase choreography (DefenderChosen / AttackerRolled / DefenderDefend / ForegroundVideoEnded)
    /// - Native HitCues (low-latency WAV SFX, victim hit/knockback/flash, camera shake)
    /// - Dice-branched foreground USM/MP4 cut-in videos with fade &amp; scale zoom
    /// - UI / Portrait / Emoji / BornLand hot-swap &amp; vanilla audio override/muting
    /// - Supports both native <c>skin.json</c> and ContentPatcher <c>manifest.json + content.json</c> packs under <c>xingshu/skins/</c>.
    /// </summary>
    public sealed class XingShuSkinRuntime : MonoBehaviour
    {
        private const string PrefEnabledPrefix = "XingShu_SkinPack_Enabled_";
        private const string PrefMasterEnabled = "XingShu_SkinEngine_Enabled";

        private static XingShuSkinRuntime _instance;
        private static readonly object Sync = new object();

        private sealed class VanillaSkinEffectSnapshot
        {
            public string FightBackGround = string.Empty;
            public int FightBackGroundPP;
            public int FightBGM;
            public int MoveVfxId;
            public int[] SoundBankIds = Array.Empty<int>();
        }

        private readonly SkinRegistry _registry = new SkinRegistry();
        private readonly Dictionary<int, VanillaSkinEffectSnapshot> _vanillaEffectSnapshots = new Dictionary<int, VanillaSkinEffectSnapshot>();
        private SkinAssetCache _cache;
        private SkinAudioBackend _audio;
        private SkinVfxDirector _vfx;
        private SkinBattleChoreographer _choreographer;
        private SkinActorDriver _driver;
        private int _audioInterceptLogCount;

        private bool _masterEnabled = true;
        private string _skinsDirectory = string.Empty;
        private int _revision;
        private string _lastStatus = string.Empty;
        private SkinConfigure _lastPatchedSkinConfigure;
        private int _lastPatchedEffectRevision = -1;

        public static XingShuSkinRuntime Instance => _instance;
        public static int Revision => _instance != null ? _instance._revision : 0;
        public static string SkinsDirectory => _instance != null ? _instance._skinsDirectory : ResolveBestSkinsDirectory();
        public static string LastStatus => _instance != null ? _instance._lastStatus : "未初始化";

        public static bool IsMasterEnabled
        {
            get => _instance != null ? _instance._masterEnabled : XingShuConfigService.GetBool(PrefMasterEnabled, true);
            set
            {
                XingShuConfigService.SetBool(PrefMasterEnabled, value);
                XingShuConfigService.Save();
                if (_instance != null)
                {
                    _instance._masterEnabled = value;
                    if (!value)
                    {
                        _instance.RestoreVanillaSkinEffectPresets();
                        _instance._driver?.RestoreAll();
                        _instance._choreographer?.ResetAll();
                    }
                    else
                    {
                        _instance._lastPatchedEffectRevision = -1;
                        _instance.EnsureSkinEffectPresetsApplied();
                    }
                    _instance._revision++;
                }
            }
        }

        public static IReadOnlyList<SkinPackManifest> LoadedPacks =>
            _instance != null ? _instance._registry.AllPacks : Array.Empty<SkinPackManifest>();

        public static string SummaryText
        {
            get
            {
                if (_instance == null) return "精细皮肤框架未挂载";
                if (!_instance._masterEnabled) return "精细皮肤框架已暂停";
                SkinRegistry r = _instance._registry;
                if (r.AllPacks.Count == 0)
                {
                    return "就绪 · 尚未放入皮肤包（目录：xingshu/skins/）";
                }
                return $"运行中 · 已启用 {r.EnabledPackCount}/{r.AllPacks.Count} 套皮肤（动画 {r.AnimationCount} · 贴图 {r.TextureCount} · 视频 {r.VideoCount} · 音效 {r.AudioCount}）";
            }
        }

        public static void Install(GameObject host)
        {
            if (host == null) return;
            if (host.GetComponent<XingShuSkinRuntime>() == null)
            {
                host.AddComponent<XingShuSkinRuntime>();
            }
        }

        public static void HotReload()
        {
            if (_instance != null)
            {
                _instance.ReloadPacksInternal();
            }
        }

        public static void SetPackEnabled(string packId, bool enabled)
        {
            if (string.IsNullOrEmpty(packId)) return;
            XingShuConfigService.SetBool(PrefEnabledPrefix + packId, enabled);
            XingShuConfigService.Save();
            HotReload();
        }

        // ---------------------------------------------------------------------
        // Static Hooks invoked by ModImgTextureLoader & Mono.Cecil game patches
        // ---------------------------------------------------------------------

        public static NTexture TryResolveUiTexture(GLoader loader, string url)
        {
            XingShuSkinRuntime inst = _instance;
            if (inst == null || !inst._masterEnabled || !CanRunFast() || string.IsNullOrEmpty(url))
            {
                return null;
            }
            if (inst._registry.EnabledPackCount == 0) return null;

            string stem = ExtractStem(url);
            if (string.IsNullOrEmpty(stem)) return null;

            if (inst._registry.TryGetTexture(stem, out SkinTextureRule rule))
            {
                return inst._cache.GetOrLoadUiTexture(url, rule.FullPath);
            }
            return null;
        }

        public static Texture TryResolveWorldTexture(string textureName)
        {
            XingShuSkinRuntime inst = _instance;
            if (inst == null || !inst._masterEnabled || !CanRunFast() || string.IsNullOrEmpty(textureName))
            {
                return null;
            }
            if (inst._registry.EnabledPackCount == 0) return null;

            if (inst._registry.TryGetBornLand(textureName, out SkinTextureRule rule))
            {
                return inst._cache.GetOrLoadWorldTexture(rule.FullPath, textureName);
            }
            return null;
        }

        public static bool TryInterceptAudioEvent(int configId, GameObject attached)
        {
            XingShuSkinRuntime inst = _instance;
            if (inst == null || !inst._masterEnabled || !CanRunFast() || inst._registry.AudioCount == 0)
            {
                return false;
            }

            try
            {
                var audioCfg = StaticConfigure.Audio;
                if (audioCfg == null || audioCfg.EventDict == null) return false;
                if (!audioCfg.EventDict.TryGetValue(configId, out AudioEventConfigure evt) || evt == null) return false;
                if (string.IsNullOrEmpty(evt.EventName)) return false;

                if (!inst._registry.TryGetAudio(evt.EventName, out SkinAudioRule rule))
                {
                    return false;
                }

                if (rule.IsMute)
                {
                    return true; // Intentionally mute vanilla audio event
                }

                float volScale = 1f;
                try
                {
                    float master = Mathf.Clamp(GameSettings.GetMasterVolume(), 0f, 100f) / 100f;
                    bool isVoice = evt.EventName.StartsWith("Voice_", StringComparison.OrdinalIgnoreCase);
                    float ch = Mathf.Clamp(isVoice ? GameSettings.GetVoiceVolume() : GameSettings.GetSFXVolume(), 0f, 100f) / 100f;
                    volScale = master * ch;
                }
                catch { }

                bool ok = inst._audio.PlayFile(rule.FullPath, rule.Volume * volScale);
                if (ok && inst._audioInterceptLogCount < 15)
                {
                    inst._audioInterceptLogCount++;
                    XingShuRuntimeHost.LogLifecycle($"[XingShu SkinAudio] 拦截替换语音/音效: {evt.EventName} -> {Path.GetFileName(rule.FullPath)} (vol={rule.Volume * volScale:0.##})");
                }
                return ok;
            }
            catch
            {
                return false;
            }
        }

        public static bool ShouldHoldBattleActor(BattleActor actor)
        {
            XingShuSkinRuntime inst = _instance;
            if (inst == null || !inst._masterEnabled || !CanRunFast() || inst._choreographer == null)
            {
                return false;
            }
            try
            {
                return inst._choreographer.ShouldHoldBattleActor(actor);
            }
            catch
            {
                return false;
            }
        }

        public static void ObservePlayAnimationInUI(CharacterAnimator ca, SkinStandingPaintingConfigureItem standingPainting, string animeName)
        {
            try
            {
                if (ca == null || standingPainting == null || standingPainting.ItemID <= 0) return;
                SkinActorDriver.RegisterExternalPreview(ca, standingPainting.ItemID, animeName);
            }
            catch { }
        }

        public static bool TryOverrideCriMovieAsset(object controller, string videoKey)
        {
            XingShuSkinRuntime inst = _instance;
            if (inst == null || !inst._masterEnabled || !CanRunFast() || controller == null || string.IsNullOrEmpty(videoKey))
            {
                return false;
            }
            if (!inst._registry.TryGetVideo(videoKey, out SkinVideoRule rule) || rule.Foreground)
            {
                return false;
            }
            if (string.IsNullOrEmpty(rule.FullPath) || !File.Exists(rule.FullPath))
            {
                return false;
            }
            return SkinBattleChoreographer.TryBindCustomUsmFile(controller, videoKey, rule.FullPath);
        }

        public static bool TryInterceptFightVideo(FightWindow win, string videoKey)
        {
            XingShuSkinRuntime inst = _instance;
            if (inst == null || !inst._masterEnabled || !CanRunFast() || inst._choreographer == null)
            {
                return false;
            }
            try
            {
                return inst._choreographer.TryInterceptFightVideo(win, videoKey);
            }
            catch
            {
                return false;
            }
        }

        // ---------------------------------------------------------------------
        // Unity Lifecycle
        // ---------------------------------------------------------------------

        private void Awake()
        {
            _instance = this;
            _masterEnabled = XingShuConfigService.GetBool(PrefMasterEnabled, true);
            _cache = new SkinAssetCache();
            _audio = new SkinAudioBackend();
            _vfx = new SkinVfxDirector(_registry, _cache);
            _choreographer = new SkinBattleChoreographer(_registry, _cache, _audio, _vfx);
            _driver = new SkinActorDriver(_registry, _cache, _choreographer, RequestPrewarmForSkin);
            ReloadPacksInternal();
        }

        private void RequestPrewarmForSkin(int skinId)
        {
            if (skinId > 0 && _cache != null)
            {
                _cache.EnqueuePrewarmForSkin(_registry, skinId, _audio);
            }
        }

        private void Update()
        {
            if (!_masterEnabled || !CanRunFast()) return;
            try
            {
                EnsureSkinEffectPresetsApplied();
                _audio?.Tick();
                _choreographer?.Tick(Time.deltaTime, Time.unscaledDeltaTime);
                _cache?.TickPrewarm(allowGpuUpload: _choreographer == null || !_choreographer.IsInBattle);
            }
            catch (Exception ex)
            {
                Debug.LogWarning("[XingShu SkinRuntime] Update 异常: " + ex.Message);
            }
        }

        private void LateUpdate()
        {
            if (!_masterEnabled || !CanRunFast()) return;
            try
            {
                _driver?.LateTick(Time.deltaTime, Time.unscaledDeltaTime, _audio);
            }
            catch (Exception ex)
            {
                Debug.LogWarning("[XingShu SkinRuntime] LateUpdate 异常: " + ex.Message);
            }
        }

        private void OnDestroy()
        {
            try
            {
                RestoreVanillaSkinEffectPresets();
                _driver?.Dispose();
                _choreographer?.Dispose();
                _vfx?.Dispose();
                _audio?.Dispose();
                _cache?.Dispose();
            }
            catch { }
            if (_instance == this) _instance = null;
        }

        private void ReloadPacksInternal()
        {
            lock (Sync)
            {
                RestoreVanillaSkinEffectPresets();
                _driver?.RestoreAll();
                _choreographer?.ResetAll();
                _audio?.ClearCacheAndStopAll();
                _cache?.ClearAll();

                _skinsDirectory = ResolveBestSkinsDirectory();
                var discovered = new List<SkinPackManifest>();

                try
                {
                    if (!string.IsNullOrEmpty(_skinsDirectory) && Directory.Exists(_skinsDirectory))
                    {
                        string[] subDirs = Directory.GetDirectories(_skinsDirectory);
                        Array.Sort(subDirs, StringComparer.OrdinalIgnoreCase);

                        for (int i = 0; i < subDirs.Length; i++)
                        {
                            SkinPackManifest pack = TryLoadPackOrNested(subDirs[i]);
                            if (pack == null) continue;
                            bool savedEnabled = XingShuConfigService.GetBool(PrefEnabledPrefix + pack.Id, pack.Enabled);
                            pack.Enabled = savedEnabled;
                            discovered.Add(pack);
                        }
                    }
                }
                catch (Exception ex)
                {
                    _lastStatus = "扫描皮肤目录异常: " + ex.Message;
                    Debug.LogWarning("[XingShu SkinRuntime] " + _lastStatus);
                }

                _registry.Rebuild(discovered);
                if (_registry.AudioCount > 0 || _registry.EffectPresetCount > 0)
                {
                    _audio?.Prewarm();
                    foreach (var kv in _registry.EffectPresets)
                    {
                        if (kv.Value != null && !string.IsNullOrEmpty(kv.Value.CustomFightBgmPath))
                        {
                            _audio?.PrewarmBgm(kv.Value.CustomFightBgmPath);
                        }
                    }
                }
                ModImgTextureLoader.InvalidateCache();
                _revision++;
                _lastPatchedEffectRevision = -1;
                EnsureSkinEffectPresetsApplied();
                _lastStatus = SummaryText;
                XingShuRuntimeHost.LogLifecycle("[XingShu SkinRuntime] 热重载完成: " + _lastStatus + " | dir=" + _skinsDirectory);
                Debug.Log("[XingShu SkinRuntime] 热重载完成: " + _lastStatus + " | dir=" + _skinsDirectory);
            }
        }

        private static SkinPackManifest TryLoadPackOrNested(string dir)
        {
            SkinPackManifest direct = SkinPackParser.LoadPackDirectory(dir);
            if (direct != null) return direct;

            // Support ZIP-extracted single-root folders (e.g. xingshu/skins/char_murasame_307/Char.Murasame/content.json)
            try
            {
                string[] children = Directory.GetDirectories(dir);
                if (children != null && children.Length == 1)
                {
                    return SkinPackParser.LoadPackDirectory(children[0]);
                }
            }
            catch { }
            return null;
        }

        public static string ResolveBestSkinsDirectory()
        {
#if XINGSHU_ANDROID_PREVIEW
            string primary = Path.Combine(Application.persistentDataPath ?? string.Empty, "xingshu/skins");
            try
            {
                if (Directory.Exists(primary) && Directory.GetDirectories(primary).Length > 0)
                {
                    return primary;
                }
                string pkg = Application.identifier;
                if (!string.IsNullOrEmpty(pkg) && pkg.IndexOf('/') < 0 && pkg.IndexOf('\\') < 0 && !pkg.Contains(".."))
                {
                    string ext = "/storage/emulated/0/Android/data/" + pkg + "/files/xingshu/skins";
                    if (Directory.Exists(ext)) return ext;
                }
            }
            catch { }
            return primary;
#else
            string gameRoot = Path.GetDirectoryName(Application.dataPath);
            return Path.Combine(gameRoot ?? string.Empty, "xingshu/skins");
#endif
        }

        private static readonly FieldInfo FieldFightBackGround = typeof(SkinStandingPaintingConfigureItem)
            .GetField("fightBackGround_", BindingFlags.Instance | BindingFlags.NonPublic);
        private static readonly FieldInfo FieldFightBackGroundPP = typeof(SkinStandingPaintingConfigureItem)
            .GetField("fightBackGroundPP_", BindingFlags.Instance | BindingFlags.NonPublic);
        private static readonly FieldInfo FieldFightBGM = typeof(SkinStandingPaintingConfigureItem)
            .GetField("fightBGM_", BindingFlags.Instance | BindingFlags.NonPublic);
        private static readonly FieldInfo FieldMoveVfxId = typeof(SkinStandingPaintingConfigureItem)
            .GetField("moveVfxId_", BindingFlags.Instance | BindingFlags.NonPublic);

        private static void SetBackingField(FieldInfo fi, object obj, object val)
        {
            if (fi != null && obj != null)
            {
                fi.SetValue(obj, val);
            }
        }

        private void EnsureSkinEffectPresetsApplied()
        {
            if (!_masterEnabled || _registry.EffectPresetCount == 0) return;

            SkinConfigure skinCfg;
            try
            {
                skinCfg = StaticConfigure.Skin;
            }
            catch
            {
                return;
            }
            if (skinCfg == null || skinCfg.StandingPaintings == null || skinCfg.StandingPaintings.Count == 0)
            {
                return;
            }
            if (ReferenceEquals(skinCfg, _lastPatchedSkinConfigure) && _lastPatchedEffectRevision == _revision)
            {
                return;
            }

            try
            {
                var bySkinId = new Dictionary<int, SkinStandingPaintingConfigureItem>();
                for (int i = 0; i < skinCfg.StandingPaintings.Count; i++)
                {
                    SkinStandingPaintingConfigure sp = skinCfg.StandingPaintings[i];
                    if (sp == null || sp.SkinStandingPaintingConfigureItems == null) continue;
                    for (int j = 0; j < sp.SkinStandingPaintingConfigureItems.Count; j++)
                    {
                        SkinStandingPaintingConfigureItem item = sp.SkinStandingPaintingConfigureItems[j];
                        if (item != null && item.ItemID > 0)
                        {
                            bySkinId[item.ItemID] = item;
                        }
                    }
                }
                if (bySkinId.Count == 0) return;

                if (!ReferenceEquals(skinCfg, _lastPatchedSkinConfigure))
                {
                    _vanillaEffectSnapshots.Clear();
                }

                foreach (var kv in _registry.EffectPresets)
                {
                    SkinEffectPresetRule rule = kv.Value;
                    if (rule == null || !bySkinId.TryGetValue(rule.SkinId, out SkinStandingPaintingConfigureItem target) || target == null)
                    {
                        continue;
                    }

                    if (!_vanillaEffectSnapshots.ContainsKey(rule.SkinId))
                    {
                        int[] banks = Array.Empty<int>();
                        if (target.Soundbankid != null && target.Soundbankid.Count > 0)
                        {
                            banks = new int[target.Soundbankid.Count];
                            for (int b = 0; b < target.Soundbankid.Count; b++) banks[b] = target.Soundbankid[b];
                        }
                        _vanillaEffectSnapshots[rule.SkinId] = new VanillaSkinEffectSnapshot
                        {
                            FightBackGround = target.FightBackGround ?? string.Empty,
                            FightBackGroundPP = target.FightBackGroundPP,
                            FightBGM = target.FightBGM,
                            MoveVfxId = target.MoveVfxId,
                            SoundBankIds = banks,
                        };
                    }

                    SkinStandingPaintingConfigureItem src = null;
                    if (rule.FromSkinId > 0)
                    {
                        bySkinId.TryGetValue(rule.FromSkinId, out src);
                    }

                    if (src != null)
                    {
                        if (rule.CopyFightBackGround)
                        {
                            if (!string.IsNullOrEmpty(src.FightBackGround))
                            {
                                SetBackingField(FieldFightBackGround, target, src.FightBackGround);
                            }
                            SetBackingField(FieldFightBackGroundPP, target, src.FightBackGroundPP);
                        }
                        if (rule.CopyFightBgm && src.FightBGM > 0)
                        {
                            SetBackingField(FieldFightBGM, target, src.FightBGM);
                        }
                        if (rule.CopyMoveVfx && src.MoveVfxId > 0)
                        {
                            SetBackingField(FieldMoveVfxId, target, src.MoveVfxId);
                        }
                        if (rule.CopySoundBanks && src.Soundbankid != null && target.Soundbankid != null)
                        {
                            for (int b = 0; b < src.Soundbankid.Count; b++)
                            {
                                int bid = src.Soundbankid[b];
                                if (bid > 0 && !target.Soundbankid.Contains(bid))
                                {
                                    target.Soundbankid.Add(bid);
                                }
                            }
                        }
                    }

                    if (!string.IsNullOrEmpty(rule.FightBackGroundOverride))
                    {
                        SetBackingField(FieldFightBackGround, target, rule.FightBackGroundOverride);
                    }
                    if (rule.FightBackGroundPpOverride.HasValue)
                    {
                        SetBackingField(FieldFightBackGroundPP, target, rule.FightBackGroundPpOverride.Value);
                    }
                    if (rule.FightBgmOverride.HasValue)
                    {
                        SetBackingField(FieldFightBGM, target, rule.FightBgmOverride.Value);
                    }
                    if (rule.MoveVfxIdOverride.HasValue)
                    {
                        SetBackingField(FieldMoveVfxId, target, rule.MoveVfxIdOverride.Value);
                    }

                    string msg = $"[XingShu SkinRuntime] 应用皮肤特效预设: {rule.SkinId} <- {rule.FromSkinId} (BG={target.FightBackGround}, PP={target.FightBackGroundPP}, BGM={target.FightBGM}, Banks={target.Soundbankid?.Count ?? 0})";
                    XingShuRuntimeHost.LogLifecycle(msg);
                    Debug.Log(msg);
                }

                _lastPatchedSkinConfigure = skinCfg;
                _lastPatchedEffectRevision = _revision;
            }
            catch (Exception ex)
            {
                Debug.LogWarning("[XingShu SkinRuntime] 应用皮肤特效预设异常: " + ex.Message);
            }
        }

        private void RestoreVanillaSkinEffectPresets()
        {
            if (_vanillaEffectSnapshots.Count == 0) return;
            try
            {
                SkinConfigure skinCfg = StaticConfigure.Skin;
                if (skinCfg != null && skinCfg.StandingPaintings != null)
                {
                    for (int i = 0; i < skinCfg.StandingPaintings.Count; i++)
                    {
                        SkinStandingPaintingConfigure sp = skinCfg.StandingPaintings[i];
                        if (sp == null || sp.SkinStandingPaintingConfigureItems == null) continue;
                        for (int j = 0; j < sp.SkinStandingPaintingConfigureItems.Count; j++)
                        {
                            SkinStandingPaintingConfigureItem item = sp.SkinStandingPaintingConfigureItems[j];
                            if (item == null || !_vanillaEffectSnapshots.TryGetValue(item.ItemID, out VanillaSkinEffectSnapshot snap))
                            {
                                continue;
                            }
                            SetBackingField(FieldFightBackGround, item, snap.FightBackGround);
                            SetBackingField(FieldFightBackGroundPP, item, snap.FightBackGroundPP);
                            SetBackingField(FieldFightBGM, item, snap.FightBGM);
                            SetBackingField(FieldMoveVfxId, item, snap.MoveVfxId);
                            if (item.Soundbankid != null)
                            {
                                item.Soundbankid.Clear();
                                for (int b = 0; b < snap.SoundBankIds.Length; b++)
                                {
                                    item.Soundbankid.Add(snap.SoundBankIds[b]);
                                }
                            }
                        }
                    }
                }
            }
            catch { }
            finally
            {
                _vanillaEffectSnapshots.Clear();
                _lastPatchedEffectRevision = -1;
            }
        }

        private static bool CanRunFast()
        {
            return LauncherModules.CanLoad(nameof(XingShuSkinRuntime))
                || (LauncherModules.CanLoad("StaticPortraitGUI") && StaticPortraitGUI.IsEnabled);
        }

        private static string ExtractStem(string url)
        {
            string clean = url.Replace('\\', '/');
            int q = clean.IndexOfAny(new[] { '?', '#' });
            if (q >= 0) clean = clean.Substring(0, q);
            int slash = clean.LastIndexOf('/');
            if (slash >= 0) clean = clean.Substring(slash + 1);
            string stem = Path.GetFileNameWithoutExtension(clean);
            return string.IsNullOrEmpty(stem) ? clean : stem;
        }
    }
}
