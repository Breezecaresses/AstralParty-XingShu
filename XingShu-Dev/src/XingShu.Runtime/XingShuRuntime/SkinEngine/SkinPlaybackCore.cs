using System;
using System.Collections.Generic;

namespace XingShuRuntime.SkinEngine
{
    /// <summary>
    /// Deterministic, Unity-independent frame clock, cue dispatcher, dice variant selector,
    /// and multi-pack priority registry for the XingShu Fine Skin Runtime.
    /// </summary>
    public sealed class SkinAnimPlaybackState
    {
        public const float MaxFrameStepSeconds = 0.10f;
        public const float MinSafetyTimeoutSeconds = 12.0f;

        public SkinAnimRule Rule { get; }
        public SkinAtlasData Atlas { get; }
        public float EffectiveFps { get; }
        public float TotalDuration { get; }

        public float ElapsedSeconds { get; private set; }
        public int CurrentFrameIndex { get; private set; }
        public bool Completed { get; private set; }
        public bool DeadlockTimedOut { get; private set; }

        private int _nextCueIndex;
        private bool _started;

        public SkinAnimPlaybackState(SkinAnimRule rule, SkinAtlasData atlas)
        {
            Rule = rule ?? throw new ArgumentNullException(nameof(rule));
            Atlas = atlas ?? throw new ArgumentNullException(nameof(atlas));
            float fps = rule.FrameRate > 0.1f ? rule.FrameRate : (atlas.DefaultFps > 0.1f ? atlas.DefaultFps : 30f);
            EffectiveFps = fps < 1f ? 1f : (fps > 120f ? 120f : fps);
            int count = atlas.Frames != null ? atlas.Frames.Length : 0;
            TotalDuration = count > 0 ? count / EffectiveFps : 0f;
        }

        public bool IsHoldingYield =>
            Rule.CompleteBeforeYield
            && !Completed
            && !DeadlockTimedOut;

        public bool ShouldStayOnFinalFrame => Completed && Rule.HoldAfter;

        public void Reset()
        {
            ElapsedSeconds = 0f;
            CurrentFrameIndex = 0;
            Completed = false;
            DeadlockTimedOut = false;
            _nextCueIndex = 0;
            _started = false;
        }

        /// <summary>
        /// Advances playback by one tick and appends any HitCues whose timestamps fall in this step.
        /// Guarantees monotonic fire-once cue semantics and deadlock timeout protection.
        /// </summary>
        public void Advance(float scaledDt, float unscaledDt, List<SkinHitCue> firedCues)
        {
            int frameCount = Atlas.Frames != null ? Atlas.Frames.Length : 0;
            if (frameCount <= 0)
            {
                Completed = true;
                return;
            }

            float rawDt = Rule.RespectTimeScale ? scaledDt : unscaledDt;
            if (rawDt < 0f || float.IsNaN(rawDt) || float.IsInfinity(rawDt))
            {
                rawDt = 0f;
            }
            if (rawDt > MaxFrameStepSeconds)
            {
                rawDt = MaxFrameStepSeconds;
            }

            if (!_started)
            {
                _started = true;
                FireCuesUpTo(0f, firedCues);
            }

            ElapsedSeconds += rawDt;

            if (Rule.Loop)
            {
                int rawFrame = (int)Math.Floor(ElapsedSeconds * EffectiveFps);
                CurrentFrameIndex = ((rawFrame % frameCount) + frameCount) % frameCount;
                return;
            }

            FireCuesUpTo(ElapsedSeconds, firedCues);

            int idx = (int)Math.Floor(ElapsedSeconds * EffectiveFps);
            if (idx >= frameCount - 1)
            {
                CurrentFrameIndex = frameCount - 1;
                if (ElapsedSeconds >= TotalDuration)
                {
                    Completed = true;
                }
            }
            else
            {
                CurrentFrameIndex = idx < 0 ? 0 : idx;
            }

            float hardTimeout = Math.Max(TotalDuration + 1.5f, MinSafetyTimeoutSeconds);
            if (!Completed && ElapsedSeconds >= hardTimeout)
            {
                DeadlockTimedOut = true;
                Completed = true;
            }
        }

        private void FireCuesUpTo(float timeSeconds, List<SkinHitCue> firedCues)
        {
            if (Rule.HitCues == null || Rule.HitCues.Length == 0) return;
            while (_nextCueIndex < Rule.HitCues.Length && Rule.HitCues[_nextCueIndex].Time <= timeSeconds + 0.0001f)
            {
                firedCues?.Add(Rule.HitCues[_nextCueIndex]);
                _nextCueIndex++;
            }
        }
    }

    public static class SkinVariantSelector
    {
        public static SkinVideoVariant Select(SkinVideoRule rule, int attackerDice, double random01)
        {
            if (rule == null || rule.Variants == null || rule.Variants.Length == 0)
            {
                return null;
            }

            var specificMatches = new List<SkinVideoVariant>(rule.Variants.Length);
            var fallbackMatches = new List<SkinVideoVariant>(rule.Variants.Length);
            for (int i = 0; i < rule.Variants.Length; i++)
            {
                SkinVideoVariant v = rule.Variants[i];
                if (v == null || string.IsNullOrEmpty(v.FullPath)) continue;
                bool hasBound = v.MinDice.HasValue || v.MaxDice.HasValue;
                if (v.MinDice.HasValue && attackerDice < v.MinDice.Value) continue;
                if (v.MaxDice.HasValue && attackerDice > v.MaxDice.Value) continue;
                if (hasBound) specificMatches.Add(v);
                else fallbackMatches.Add(v);
            }

            // Bounded dice variants take priority over unbounded fallback variants (e.g. dice<=2 / dice>=4 vs dice==3 fallback).
            var matching = specificMatches.Count > 0 ? specificMatches : fallbackMatches;
            if (matching.Count == 0) return null;
            if (matching.Count == 1) return matching[0];

            double totalWeight = 0.0;
            for (int i = 0; i < matching.Count; i++)
            {
                totalWeight += Math.Max(0.001, matching[i].Weight);
            }

            double clamped = random01 < 0.0 ? 0.0 : (random01 >= 1.0 ? 0.999999 : random01);
            double cursor = clamped * totalWeight;
            double acc = 0.0;
            for (int i = 0; i < matching.Count; i++)
            {
                acc += Math.Max(0.001, matching[i].Weight);
                if (cursor <= acc)
                {
                    return matching[i];
                }
            }
            return matching[matching.Count - 1];
        }
    }

    /// <summary>
    /// Merged, priority-resolved lookup registry across all enabled <see cref="SkinPackManifest"/> instances.
    /// Higher <see cref="SkinPackManifest.Priority"/> overrides lower priority; equal priority resolves by pack ID order.
    /// </summary>
    public sealed class SkinRegistry
    {
        private readonly List<SkinPackManifest> _allPacks = new List<SkinPackManifest>();
        private readonly Dictionary<string, SkinTextureRule> _textures = new Dictionary<string, SkinTextureRule>(StringComparer.OrdinalIgnoreCase);
        private readonly Dictionary<string, SkinTextureRule> _bornLands = new Dictionary<string, SkinTextureRule>(StringComparer.OrdinalIgnoreCase);
        private readonly Dictionary<string, SkinTextureRule> _dynamicCards = new Dictionary<string, SkinTextureRule>(StringComparer.OrdinalIgnoreCase);
        private readonly Dictionary<string, SkinAnimRule> _animsByClip = new Dictionary<string, SkinAnimRule>(StringComparer.OrdinalIgnoreCase);
        private readonly Dictionary<string, SkinAnimRule> _animsByPhase = new Dictionary<string, SkinAnimRule>(StringComparer.OrdinalIgnoreCase);
        private readonly Dictionary<string, SkinVideoRule> _videosByKey = new Dictionary<string, SkinVideoRule>(StringComparer.OrdinalIgnoreCase);
        private readonly Dictionary<int, List<SkinVideoRule>> _videosBySkin = new Dictionary<int, List<SkinVideoRule>>();
        private readonly Dictionary<string, SkinAudioRule> _audiosByEvent = new Dictionary<string, SkinAudioRule>(StringComparer.OrdinalIgnoreCase);
        private readonly List<SkinVfxRule> _vfxRules = new List<SkinVfxRule>();
        private readonly Dictionary<int, List<SkinAmbientVfxRule>> _ambientVfxsBySkin = new Dictionary<int, List<SkinAmbientVfxRule>>();
        private readonly Dictionary<int, SkinEffectPresetRule> _effectPresets = new Dictionary<int, SkinEffectPresetRule>();
        private readonly HashSet<int> _skinnedIds = new HashSet<int>();

        public IReadOnlyList<SkinPackManifest> AllPacks => _allPacks;
        public int EnabledPackCount { get; private set; }
        public int TextureCount => _textures.Count;
        public int AnimationCount => _animsByClip.Count + _animsByPhase.Count;
        public int VideoCount => _videosByKey.Count;
        public int AudioCount => _audiosByEvent.Count;
        public int VfxCount => _vfxRules.Count;
        public int AmbientVfxCount { get; private set; }
        public int EffectPresetCount => _effectPresets.Count;
        public IReadOnlyDictionary<int, SkinEffectPresetRule> EffectPresets => _effectPresets;

        public void Rebuild(IEnumerable<SkinPackManifest> packs)
        {
            _allPacks.Clear();
            _textures.Clear();
            _bornLands.Clear();
            _dynamicCards.Clear();
            _animsByClip.Clear();
            _animsByPhase.Clear();
            _videosByKey.Clear();
            _videosBySkin.Clear();
            _audiosByEvent.Clear();
            _vfxRules.Clear();
            _ambientVfxsBySkin.Clear();
            _effectPresets.Clear();
            _skinnedIds.Clear();
            EnabledPackCount = 0;
            AmbientVfxCount = 0;

            if (packs == null) return;
            foreach (var p in packs)
            {
                if (p != null) _allPacks.Add(p);
            }

            // Sort ascending by priority so higher-priority packs overwrite lower-priority entries last.
            _allPacks.Sort((a, b) =>
            {
                int cmp = a.Priority.CompareTo(b.Priority);
                return cmp != 0 ? cmp : string.Compare(a.Id, b.Id, StringComparison.OrdinalIgnoreCase);
            });

            for (int i = 0; i < _allPacks.Count; i++)
            {
                SkinPackManifest p = _allPacks[i];
                if (!p.Enabled || !string.IsNullOrEmpty(p.LoadError)) continue;
                EnabledPackCount++;

                for (int t = 0; t < p.Textures.Count; t++)
                {
                    SkinTextureRule r = p.Textures[t];
                    if (r.IsDynamicCardVideo) _dynamicCards[r.TargetKey] = r;
                    else if (r.IsBornLand) _bornLands[r.TargetKey] = r;
                    else _textures[r.TargetKey] = r;
                }

                for (int a = 0; a < p.Animations.Count; a++)
                {
                    SkinAnimRule r = p.Animations[a];
                    _skinnedIds.Add(r.SkinId);
                    if (r.TriggerPhase != SkinTriggerPhase.None)
                    {
                        _animsByPhase[PhaseKey(r.SkinId, r.TriggerPhase)] = r;
                    }
                    else
                    {
                        _animsByClip[ClipKey(r.SkinId, r.ClipName)] = r;
                    }
                }

                for (int v = 0; v < p.Videos.Count; v++)
                {
                    SkinVideoRule r = p.Videos[v];
                    _videosByKey[r.TargetKey] = r;
                    if (r.SkinId > 0)
                    {
                        _skinnedIds.Add(r.SkinId);
                        if (!_videosBySkin.TryGetValue(r.SkinId, out var list))
                        {
                            list = new List<SkinVideoRule>();
                            _videosBySkin[r.SkinId] = list;
                        }
                        list.Add(r);
                    }
                }

                for (int s = 0; s < p.Audios.Count; s++)
                {
                    SkinAudioRule r = p.Audios[s];
                    _audiosByEvent[r.EventName] = r;
                }

                for (int x = 0; x < p.VfxRules.Count; x++)
                {
                    _vfxRules.Add(p.VfxRules[x]);
                }

                for (int av = 0; av < p.AmbientVfxs.Count; av++)
                {
                    SkinAmbientVfxRule r = p.AmbientVfxs[av];
                    if (r != null && r.SkinId > 0 && !string.IsNullOrEmpty(r.FullPath))
                    {
                        if (!_ambientVfxsBySkin.TryGetValue(r.SkinId, out var list))
                        {
                            list = new List<SkinAmbientVfxRule>();
                            _ambientVfxsBySkin[r.SkinId] = list;
                        }
                        list.Add(r);
                        AmbientVfxCount++;
                        _skinnedIds.Add(r.SkinId);
                    }
                }

                for (int ep = 0; ep < p.EffectPresets.Count; ep++)
                {
                    SkinEffectPresetRule r = p.EffectPresets[ep];
                    if (r != null && r.SkinId > 0)
                    {
                        _effectPresets[r.SkinId] = r;
                        _skinnedIds.Add(r.SkinId);
                    }
                }
            }
        }

        public bool HasSkin(int skinId) => _skinnedIds.Contains(skinId);

        public bool TryGetTexture(string key, out SkinTextureRule rule)
        {
            rule = null;
            if (string.IsNullOrEmpty(key)) return false;
            if (_textures.TryGetValue(key, out rule)) return true;
            if (key.EndsWith("_sfw", StringComparison.OrdinalIgnoreCase))
            {
                string baseKey = key.Substring(0, key.Length - 4);
                if (_textures.TryGetValue(baseKey, out SkinTextureRule baseRule) && baseRule.AutoSfw)
                {
                    rule = baseRule;
                    return true;
                }
            }
            return false;
        }

        public bool TryGetBornLand(string key, out SkinTextureRule rule)
        {
            rule = null;
            if (string.IsNullOrEmpty(key)) return false;
            return _bornLands.TryGetValue(key, out rule) || _textures.TryGetValue(key, out rule);
        }

        public bool TryGetDynamicCardVideo(string key, out SkinTextureRule rule)
        {
            rule = null;
            if (string.IsNullOrEmpty(key)) return false;
            return _dynamicCards.TryGetValue(key, out rule);
        }

        public bool TryGetAnimation(int skinId, string clipName, out SkinAnimRule rule)
        {
            rule = null;
            if (skinId <= 0 || string.IsNullOrEmpty(clipName)) return false;
            return _animsByClip.TryGetValue(ClipKey(skinId, clipName), out rule);
        }

        public bool TryGetPhaseAnimation(int skinId, SkinTriggerPhase phase, out SkinAnimRule rule)
        {
            rule = null;
            if (skinId <= 0 || phase == SkinTriggerPhase.None) return false;
            return _animsByPhase.TryGetValue(PhaseKey(skinId, phase), out rule);
        }

        public bool TryGetVideo(string targetKey, out SkinVideoRule rule)
        {
            rule = null;
            if (string.IsNullOrEmpty(targetKey)) return false;
            if (_videosByKey.TryGetValue(targetKey, out rule)) return true;
            if (!targetKey.EndsWith(".usm", StringComparison.OrdinalIgnoreCase)
                && _videosByKey.TryGetValue(targetKey + ".usm", out rule))
            {
                return true;
            }
            if (targetKey.EndsWith(".usm", StringComparison.OrdinalIgnoreCase)
                && _videosByKey.TryGetValue(targetKey.Substring(0, targetKey.Length - 4), out rule))
            {
                return true;
            }
            return false;
        }

        public bool TryGetForegroundFightVideoForSkin(int skinId, out SkinVideoRule rule)
        {
            rule = null;
            if (skinId <= 0 || !_videosBySkin.TryGetValue(skinId, out var list)) return false;
            for (int i = list.Count - 1; i >= 0; i--)
            {
                if (list[i].Foreground)
                {
                    rule = list[i];
                    return true;
                }
            }
            return false;
        }

        public bool TryGetAudio(string eventName, out SkinAudioRule rule)
        {
            rule = null;
            if (string.IsNullOrEmpty(eventName)) return false;
            return _audiosByEvent.TryGetValue(eventName, out rule);
        }

        public bool TryMatchVfx(int skinId, string textureName, out SkinVfxRule rule)
        {
            rule = null;
            if (string.IsNullOrEmpty(textureName)) return false;
            for (int i = _vfxRules.Count - 1; i >= 0; i--)
            {
                SkinVfxRule candidate = _vfxRules[i];
                if (candidate.SkinId > 0 && skinId > 0 && candidate.SkinId != skinId) continue;
                if (candidate.Matches(textureName))
                {
                    rule = candidate;
                    return true;
                }
            }
            return false;
        }

        public bool TryGetEffectPreset(int skinId, out SkinEffectPresetRule rule)
        {
            rule = null;
            return skinId > 0 && _effectPresets.TryGetValue(skinId, out rule);
        }

        public IReadOnlyList<SkinAmbientVfxRule> GetAmbientVfxsForSkin(int skinId)
        {
            if (skinId > 0 && _ambientVfxsBySkin.TryGetValue(skinId, out var list))
            {
                return list;
            }
            return Array.Empty<SkinAmbientVfxRule>();
        }

        public void CollectPrewarmTargetsForSkin(
            int skinId,
            List<SkinAnimRule> battleAnims,
            List<SkinAnimRule> boardAnims,
            List<string> worldTextures,
            List<string> vfxSprites,
            List<string> bgmPaths)
        {
            if (skinId <= 0) return;
            var seenPaths = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            for (int i = 0; i < _vfxRules.Count; i++)
            {
                SkinVfxRule vr = _vfxRules[i];
                if (vr == null || vr.Hide || string.IsNullOrEmpty(vr.FullPath)) continue;
                if (vr.SkinId > 0 && vr.SkinId != skinId) continue;
                if (seenPaths.Add(vr.FullPath)) worldTextures?.Add(vr.FullPath);
            }

            IReadOnlyList<SkinAmbientVfxRule> amb = GetAmbientVfxsForSkin(skinId);
            for (int i = 0; i < amb.Count; i++)
            {
                if (amb[i] != null && !string.IsNullOrEmpty(amb[i].FullPath) && seenPaths.Add(amb[i].FullPath))
                {
                    vfxSprites?.Add(amb[i].FullPath);
                }
            }

            var seenAnimAtlas = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            void CollectAnim(SkinAnimRule r)
            {
                if (r == null || r.SkinId != skinId) return;
                if (!string.IsNullOrEmpty(r.AtlasFullPath) && seenAnimAtlas.Add(r.AtlasFullPath + "|" + r.Scale.ToString("0.###")))
                {
                    bool isBattle = r.TriggerPhase != SkinTriggerPhase.None
                        || (!string.IsNullOrEmpty(r.ClipName) && r.ClipName.StartsWith("Fight", StringComparison.OrdinalIgnoreCase));
                    if (isBattle) battleAnims?.Add(r);
                    else boardAnims?.Add(r);
                }
                if (r.HitCues != null)
                {
                    for (int c = 0; c < r.HitCues.Length; c++)
                    {
                        SkinHitCue cue = r.HitCues[c];
                        if (cue == null) continue;
                        if (!string.IsNullOrEmpty(cue.VfxPath) && seenPaths.Add(cue.VfxPath)) vfxSprites?.Add(cue.VfxPath);
                        if (!string.IsNullOrEmpty(cue.VfxBurstPath) && seenPaths.Add(cue.VfxBurstPath)) vfxSprites?.Add(cue.VfxBurstPath);
                    }
                }
            }

            foreach (var kv in _animsByClip) CollectAnim(kv.Value);
            foreach (var kv in _animsByPhase) CollectAnim(kv.Value);

            if (TryGetEffectPreset(skinId, out SkinEffectPresetRule ep)
                && ep != null && !string.IsNullOrEmpty(ep.CustomFightBgmPath)
                && seenPaths.Add(ep.CustomFightBgmPath))
            {
                bgmPaths?.Add(ep.CustomFightBgmPath);
            }
        }

        private static string ClipKey(int skinId, string clipName) => skinId.ToString() + "/" + clipName;
        private static string PhaseKey(int skinId, SkinTriggerPhase phase) => skinId.ToString() + "#" + ((int)phase).ToString();
    }
}
