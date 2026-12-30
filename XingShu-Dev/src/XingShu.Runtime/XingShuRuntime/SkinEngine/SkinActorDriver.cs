using System;
using System.Collections.Generic;
using System.Reflection;
using Core.Scene;
using Core.Unit;
using GameLogic;
using Tools;
using UnityEngine;
using UnityEngine.Playables;
using XingShu.Runtime;

namespace XingShuRuntime.SkinEngine
{
    /// <summary>
    /// LateUpdate frame driver for:
    /// 1. Board characters (<see cref="CharacterAnimator"/> with <c>owner != null</c>)
    /// 2. UI / Loading / Room-Hero preview animations (<see cref="CharacterAnimator"/> with <c>owner == null</c>,
    ///    tagged via <see cref="RegisterExternalPreview"/> or resolved from active clip/sprite prefix)
    /// 3. Battle actors (<see cref="BattleActor"/> driven by <see cref="PlayableDirector"/> timelines — NOT Animator!)
    ///
    /// Critical Unity architecture note verified against AstralParty.Runtime:
    /// - BattleActor plays TimelineAssets via PlayableDirector targeting <c>actorRenderer</c>'s SpriteRenderer.
    ///   Animator.GetCurrentAnimatorClipInfo(0) returns EMPTY during Timeline playback!
    ///   Therefore we resolve the active battle clip directly from <c>PlayableDirector.playableAsset.name</c>
    ///   AND <c>SpriteRenderer.sprite.name</c> prefix (e.g. "Fight-idle-attack_00012" -> "Fight-idle-attack"),
    ///   and also respect <c>BattleActor.Play</c> scale resets + sync <c>CharacterOutlineController</c>.
    /// </summary>
    internal sealed class SkinActorDriver : IDisposable
    {
        private sealed class ExternalPreviewTag
        {
            public int SkinId;
            public string ClipName;
        }

        private sealed class TrackedActor
        {
            public int InstanceId;
            public Animator Animator;
            public SpriteRenderer SpriteRenderer;
            public CharacterOutlineController OutlineController;
            public string ActiveClipName = string.Empty;
            public SkinLoadedAtlas ActiveAtlas;
            public SkinAnimPlaybackState ActivePlayback;
            public int SkinId;
            public bool LoggedFirstSwap;
        }

        private static readonly Dictionary<int, ExternalPreviewTag> ExternalTagsByAnimatorId = new Dictionary<int, ExternalPreviewTag>();
        private static readonly Dictionary<string, int> LabelToSkinCache = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        private static FieldInfo _actorPlayerDataField;
        private static FieldInfo _outlineActiveField;
        private static MethodInfo _outlineRenderMethod;

        private readonly SkinRegistry _registry;
        private readonly SkinAssetCache _cache;
        private readonly SkinBattleChoreographer _choreographer;
        private readonly Action<int> _onSkinSeen;
        private readonly Dictionary<int, TrackedActor> _tracked = new Dictionary<int, TrackedActor>();
        private readonly List<int> _pruneIds = new List<int>();
        private readonly List<SkinHitCue> _cueScratch = new List<SkinHitCue>(4);

        private float _nextDiscoveryAt;
        private CharacterAnimator[] _cachedBoardChars = Array.Empty<CharacterAnimator>();
        private readonly BattleActor[] _directBattleActors = new BattleActor[3];

        public int ActiveOverriddenActors { get; private set; }

        public SkinActorDriver(SkinRegistry registry, SkinAssetCache cache, SkinBattleChoreographer choreographer, Action<int> onSkinSeen = null)
        {
            _registry = registry;
            _cache = cache;
            _choreographer = choreographer;
            _onSkinSeen = onSkinSeen;
        }

        internal static void RegisterExternalPreview(CharacterAnimator ca, int skinId, string clipName)
        {
            if (ca == null || skinId <= 0) return;
            ExternalTagsByAnimatorId[ca.GetInstanceID()] = new ExternalPreviewTag
            {
                SkinId = skinId,
                ClipName = clipName ?? "Idle",
            };
        }

        public void LateTick(float scaledDt, float unscaledDt, SkinAudioBackend audio)
        {
            if (_registry.EnabledPackCount == 0 || _registry.AnimationCount == 0)
            {
                if (_tracked.Count > 0) RestoreAll();
                ActiveOverriddenActors = 0;
                return;
            }

            bool inBattle = _choreographer != null && _choreographer.IsInBattle;

            // Skip expensive FindObjectsOfType<CharacterAnimator>() during active battle (board camera is hidden anyway!)
            if (!inBattle && Time.unscaledTime >= _nextDiscoveryAt)
            {
                _nextDiscoveryAt = Time.unscaledTime + 0.90f;
                RefreshBoardCharacters();
            }

            int activeCount = 0;

            // 1. Drive Board Characters + UI/Loading Preview CharacterAnimators (skipped during battle for zero wasted work!)
            if (!inBattle)
            {
                for (int i = 0; i < _cachedBoardChars.Length; i++)
                {
                    CharacterAnimator ca = _cachedBoardChars[i];
                    if (ca == null || !ca.isActiveAndEnabled) continue;

                    int skinId = ResolveSkinId(ca, out string forcedClip);
                    if (skinId <= 0 || !_registry.HasSkin(skinId)) continue;

                    _onSkinSeen?.Invoke(skinId);
                    if (DriveBoardOrPreviewCharacter(ca, skinId, forcedClip, scaledDt, unscaledDt, audio))
                    {
                        activeCount++;
                    }
                }
            }

            // 2. Drive Battle Actors directly from BattleShowDirector (O(1) pointer read — ZERO FindObjectsOfType<BattleActor>()!)
            int battleCount = PopulateDirectBattleActors();
            for (int i = 0; i < battleCount; i++)
            {
                BattleActor ba = _directBattleActors[i];
                if (ba == null || !ba.isActiveAndEnabled || ba.actorRenderer == null) continue;

                int skinId = ResolveSkinId(ba);
                if (skinId <= 0 || !_registry.HasSkin(skinId)) continue;

                if (DriveBattleActor(ba, skinId, scaledDt, unscaledDt, audio))
                {
                    activeCount++;
                }
            }

            PruneDeadTracked();
            ActiveOverriddenActors = activeCount;
            MaybeLogDiagnosticSnapshot();
        }

        private float _nextDiagLogAt;

        private void MaybeLogDiagnosticSnapshot()
        {
            if (Time.unscaledTime < _nextDiagLogAt) return;
            _nextDiagLogAt = Time.unscaledTime + 8.0f;
            int battleCount = PopulateDirectBattleActors();
            if (_cachedBoardChars.Length == 0 && battleCount == 0) return;

            try
            {
                var sb = new System.Text.StringBuilder(256);
                sb.Append("[XingShu SkinDriver] 诊断快照: board=").Append(_cachedBoardChars.Length)
                  .Append(", battle=").Append(battleCount)
                  .Append(", active=").Append(ActiveOverriddenActors);
                if (battleCount > 0)
                {
                    BattleActor ba = _directBattleActors[0];
                    if (ba != null)
                    {
                        int sid = ResolveSkinId(ba);
                        string tl = ba.player != null && ba.player.playableAsset != null ? ba.player.playableAsset.name : "<null>";
                        SpriteRenderer sr = ba.actorRenderer != null ? ba.actorRenderer.GetComponentInChildren<SpriteRenderer>() : null;
                        string spName = sr != null && sr.sprite != null ? sr.sprite.name : "<null>";
                        sb.Append(" | battle0: skinId=").Append(sid).Append(", tl=").Append(tl).Append(", sp=").Append(spName);
                    }
                }
                if (_cachedBoardChars.Length > 0)
                {
                    for (int i = 0; i < Math.Min(2, _cachedBoardChars.Length); i++)
                    {
                        CharacterAnimator ca = _cachedBoardChars[i];
                        if (ca == null) continue;
                        int sid = ResolveSkinId(ca, out string fc);
                        SpriteRenderer sr = ca.GetComponentInChildren<SpriteRenderer>();
                        string spName = sr != null && sr.sprite != null ? sr.sprite.name : "<null>";
                        sb.Append(" | board").Append(i).Append(": skinId=").Append(sid).Append(", owner=").Append(ca.owner != null ? "Y" : "N")
                          .Append(", fc=").Append(fc ?? "-").Append(", sp=").Append(spName);
                    }
                }
                XingShuRuntimeHost.LogLifecycle(sb.ToString());
            }
            catch { }
        }

        public void RestoreAll()
        {
            _tracked.Clear();
            _cachedBoardChars = Array.Empty<CharacterAnimator>();
            _directBattleActors[0] = null;
            _directBattleActors[1] = null;
            _directBattleActors[2] = null;
            ActiveOverriddenActors = 0;
        }

        public void Dispose()
        {
            RestoreAll();
        }

        private void RefreshBoardCharacters()
        {
            try
            {
                _cachedBoardChars = UnityEngine.Object.FindObjectsOfType<CharacterAnimator>() ?? Array.Empty<CharacterAnimator>();
            }
            catch
            {
                _cachedBoardChars = Array.Empty<CharacterAnimator>();
            }
        }

        private int PopulateDirectBattleActors()
        {
            int n = 0;
            try
            {
                BattleSceneController ctrl = BattleSceneController.inst;
                global::BattleShowDirector show = ctrl != null ? ctrl.directorManager : null;
                if (show != null)
                {
                    if (show.attacker != null) _directBattleActors[n++] = show.attacker;
                    if (show.victim != null) _directBattleActors[n++] = show.victim;
                    if (show.ChainAttacker != null) _directBattleActors[n++] = show.ChainAttacker;
                }
            }
            catch { }
            for (int i = n; i < _directBattleActors.Length; i++) _directBattleActors[i] = null;
            return n;
        }

        private bool DriveBoardOrPreviewCharacter(
            CharacterAnimator ca,
            int skinId,
            string forcedClip,
            float scaledDt,
            float unscaledDt,
            SkinAudioBackend audio)
        {
            int id = ca.GetInstanceID();
            TrackedActor tr = GetOrTrack(id, ca.animator, ca.gameObject, skinId);
            if (tr == null || tr.SpriteRenderer == null) return false;

            string clipName = ResolveBoardClipName(ca, tr.SpriteRenderer, forcedClip);
            if (string.IsNullOrEmpty(clipName) || !_registry.TryGetAnimation(skinId, clipName, out SkinAnimRule rule))
            {
                tr.ActiveClipName = string.Empty;
                tr.ActivePlayback = null;
                return false;
            }
            if (rule.SelfOnly && ca.owner != null && !IsLocalPlayer(ca))
            {
                return false;
            }

            if (ca.owner != null)
            {
                _choreographer?.VfxDirector?.SyncAmbientForActor(skinId, id, tr.SpriteRenderer.transform, tr.SpriteRenderer, isBattle: false);
            }

            return RenderClipRule(tr, rule, scaledDt, unscaledDt, audio, isBattleActor: false, battleActor: null);
        }

        private bool DriveBattleActor(BattleActor ba, int skinId, float scaledDt, float unscaledDt, SkinAudioBackend audio)
        {
            int id = ba.GetInstanceID();
            Animator anim = ba.actorRenderer.GetComponentInChildren<Animator>();
            TrackedActor tr = GetOrTrack(id, anim, ba.actorRenderer, skinId);
            if (tr == null || tr.SpriteRenderer == null) return false;

            _choreographer?.VfxDirector?.SyncAmbientForActor(skinId, id, tr.SpriteRenderer.transform, tr.SpriteRenderer, isBattle: true);

            // Phase choreography takes highest priority (DefenderChosen 150f iaido / ForegroundVideoEnded land / DefenderDefend guard)
            if (_choreographer.TryGetPhaseFrame(ba, out SkinLoadedAtlas phaseAtlas, out SkinAnimPlaybackState phasePlayback))
            {
                ApplyFrameToRenderer(tr, phaseAtlas, phasePlayback, isBattleActor: true);
                return true;
            }

            string clipName = ResolveBattleClipName(ba, anim, tr.SpriteRenderer);
            if (string.IsNullOrEmpty(clipName) || !_registry.TryGetAnimation(skinId, clipName, out SkinAnimRule rule))
            {
                tr.ActiveClipName = string.Empty;
                tr.ActivePlayback = null;
                return false;
            }
            if (rule.SelfOnly && !IsLocalPlayer(ba))
            {
                return false;
            }

            return RenderClipRule(tr, rule, scaledDt, unscaledDt, audio, isBattleActor: true, battleActor: ba);
        }

        private bool RenderClipRule(
            TrackedActor tr,
            SkinAnimRule rule,
            float scaledDt,
            float unscaledDt,
            SkinAudioBackend audio,
            bool isBattleActor,
            BattleActor battleActor)
        {
            if (!string.Equals(tr.ActiveClipName, rule.ClipName, StringComparison.OrdinalIgnoreCase)
                || tr.ActivePlayback == null
                || tr.ActiveAtlas == null)
            {
                SkinLoadedAtlas atlas = _cache.GetOrLoadAtlas(rule);
                if (atlas == null || atlas.FrameSprites == null || atlas.FrameSprites.Length == 0)
                {
                    return false;
                }
                tr.ActiveClipName = rule.ClipName;
                tr.ActiveAtlas = atlas;
                tr.ActivePlayback = new SkinAnimPlaybackState(rule, atlas.Data);
            }

            _cueScratch.Clear();
            tr.ActivePlayback.Advance(scaledDt, unscaledDt, _cueScratch);
            for (int i = 0; i < _cueScratch.Count; i++)
            {
                if (_choreographer != null)
                {
                    _choreographer.ExecuteClipHitCue(_cueScratch[i], isBattleActor, battleActor, tr.SpriteRenderer);
                }
                else if (!string.IsNullOrEmpty(_cueScratch[i].AudioPath))
                {
                    audio.PlayFile(_cueScratch[i].AudioPath, _cueScratch[i].Volume);
                }
            }

            ApplyFrameToRenderer(tr, tr.ActiveAtlas, tr.ActivePlayback, isBattleActor);
            return true;
        }

        private static void ApplyFrameToRenderer(
            TrackedActor tr,
            SkinLoadedAtlas atlas,
            SkinAnimPlaybackState playback,
            bool isBattleActor)
        {
            if (tr.SpriteRenderer == null || atlas == null || atlas.FrameSprites == null || atlas.FrameSprites.Length == 0)
            {
                return;
            }
            int idx = Mathf.Clamp(playback.CurrentFrameIndex, 0, atlas.FrameSprites.Length - 1);
            Sprite sp = atlas.FrameSprites[idx];
            if (sp == null) return;

            // Only update sprite; never mutate sprite.name to match vanilla prefix so we can distinguish our sprites cleanly.
            tr.SpriteRenderer.sprite = sp;

            // Sync CharacterOutlineController if active so board outline silhouette tracks our custom sprite cleanly
            if (tr.OutlineController != null)
            {
                try
                {
                    if (_outlineActiveField == null)
                    {
                        _outlineActiveField = typeof(CharacterOutlineController).GetField("isOutline",
                            BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
                    }
                    if (_outlineActiveField != null && _outlineActiveField.GetValue(tr.OutlineController) is bool ol && ol)
                    {
                        if (_outlineRenderMethod == null)
                        {
                            _outlineRenderMethod = typeof(CharacterOutlineController).GetMethod("RenderOutline",
                                BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
                        }
                        _outlineRenderMethod?.Invoke(tr.OutlineController, null);
                    }
                }
                catch { }
            }

            if (!tr.LoggedFirstSwap)
            {
                tr.LoggedFirstSwap = true;
                Vector3 ls = tr.SpriteRenderer.transform.localScale;
                XingShuRuntimeHost.LogLifecycle(
                    $"[XingShu SkinDriver] 首次接管小人渲染: skinId={tr.SkinId}, battle={isBattleActor}, clip={playback.Rule.ClipName}, frames={atlas.FrameSprites.Length}, fps={playback.EffectiveFps:0.#}, scale={playback.Rule.Scale:0.##}, localScale=({ls.x:0.##},{ls.y:0.##})");
            }
        }

        private TrackedActor GetOrTrack(int id, Animator anim, GameObject visualRoot, int skinId)
        {
            if (_tracked.TryGetValue(id, out TrackedActor existing))
            {
                if (existing.SpriteRenderer != null && existing.SkinId == skinId)
                {
                    return existing;
                }
                _tracked.Remove(id);
            }

            if (visualRoot == null) return null;
            SpriteRenderer sr = visualRoot.GetComponentInChildren<SpriteRenderer>();
            if (sr == null) return null;

            var tr = new TrackedActor
            {
                InstanceId = id,
                Animator = anim,
                SpriteRenderer = sr,
                OutlineController = visualRoot.GetComponentInChildren<CharacterOutlineController>(),
                SkinId = skinId,
            };
            _tracked[id] = tr;
            return tr;
        }

        private void PruneDeadTracked()
        {
            _pruneIds.Clear();
            foreach (var kv in _tracked)
            {
                if (kv.Value.SpriteRenderer == null) _pruneIds.Add(kv.Key);
            }
            for (int i = 0; i < _pruneIds.Count; i++)
            {
                _tracked.Remove(_pruneIds[i]);
                ExternalTagsByAnimatorId.Remove(_pruneIds[i]);
            }
        }

        private static string ResolveBoardClipName(CharacterAnimator ca, SpriteRenderer sr, string forcedClip)
        {
            // 1. Animator clip info (standard board characters with RuntimeAnimatorController)
            string fromAnim = ReadCurrentAnimatorClipName(ca.animator);
            if (!string.IsNullOrEmpty(fromAnim)) return fromAnim;

            // 2. Active sprite name prefix (handles PlayableGraph / PlayAnimationByPlayable clips!)
            string fromSprite = ExtractClipFromVanillaSprite(sr != null ? sr.sprite : null);
            if (!string.IsNullOrEmpty(fromSprite)) return fromSprite;

            // 3. Explicit tag registered by ExternalAssetManager.PlayAnimationInUI (loading screen / hero select)
            if (!string.IsNullOrEmpty(forcedClip)) return forcedClip;

            // 4. Animator boolean fallback for board walk state
            try
            {
                if (ca.GetAnimeStatus("Walk-Back")) return "Walk-back";
                if (ca.GetAnimeStatus("Walk")) return "Walk";
            }
            catch { }
            return "Idle";
        }

        internal static string ResolveBattleClipName(BattleActor ba, Animator anim, SpriteRenderer sr)
        {
            // 1. PlayableDirector timeline asset name is the ground truth on BattleActor!
            //    e.g. Hero115_FightIdleAttack -> Fight-idle-attack, Hero115_FightAttack -> Fight-attack
            try
            {
                PlayableDirector dir = ba != null ? ba.player : null;
                if (dir != null && dir.playableAsset != null && !string.IsNullOrEmpty(dir.playableAsset.name))
                {
                    string mapped = MapTimelineNameToClip(dir.playableAsset.name);
                    if (!string.IsNullOrEmpty(mapped)) return mapped;
                }
            }
            catch { }

            // 2. Animator clip info fallback (if animator controller is active)
            string fromAnim = ReadCurrentAnimatorClipName(anim);
            if (!string.IsNullOrEmpty(fromAnim)) return fromAnim;

            // 3. Vanilla sprite name prefix fallback (e.g. "Fight-idle-attack_00012" -> "Fight-idle-attack")
            string fromSprite = ExtractClipFromVanillaSprite(sr != null ? sr.sprite : null);
            if (!string.IsNullOrEmpty(fromSprite)) return fromSprite;

            return string.Empty;
        }

        internal static string MapTimelineNameToClip(string timelineName)
        {
            if (string.IsNullOrEmpty(timelineName)) return string.Empty;
            string lower = timelineName.ToLowerInvariant();
            if (lower.Contains("fightidleattack") || lower.Contains("fight_idle_attack")) return "Fight-idle-attack";
            if (lower.Contains("fightidledefense") || lower.Contains("fight_idle_defense")) return "Fight-idle-defense";
            if (lower.Contains("fightattackhard") || lower.Contains("fight_attack_hard")) return "Fight-attack-hard";
            if (lower.Contains("fightattackback") || lower.Contains("fight_attack_back")) return "Fight-attack-back";
            if (lower.Contains("fightattack") || lower.Contains("fight_attack")) return "Fight-attack";
            if (lower.Contains("fightdodge") || lower.Contains("fight_dodge")) return "Fight-dodge";
            if (lower.Contains("fighthurt") || lower.Contains("fighthit") || lower.Contains("fight_hit")) return "Fight-hit";
            if (lower.Contains("fightmove") || lower.Contains("fight_move")) return "Fight-move";
            if (lower.Contains("fightwin") || lower.Contains("fightcheer")) return "Cheer";
            if (lower.Contains("fightdead") || lower.Contains("fightdie")) return "Die";
            if (lower.Contains("fanfare")) return "Fight-fanfare";
            return string.Empty;
        }

        private static string ExtractClipFromVanillaSprite(Sprite sp)
        {
            if (sp == null || string.IsNullOrEmpty(sp.name)) return string.Empty;
            string nm = sp.name;
            // Ignore sprites created by our own SkinAssetCache ("XS_SP:<clip>_<idx>")
            if (nm.StartsWith("XS_SP:", StringComparison.Ordinal)) return string.Empty;
            int idx = nm.LastIndexOf('_');
            if (idx > 0)
            {
                return nm.Substring(0, idx);
            }
            return string.Empty;
        }

        private static string ReadCurrentAnimatorClipName(Animator anim)
        {
            if (anim == null || !anim.isActiveAndEnabled || anim.runtimeAnimatorController == null) return string.Empty;
            try
            {
                AnimatorClipInfo[] infos = anim.GetCurrentAnimatorClipInfo(0);
                if (infos != null && infos.Length > 0 && infos[0].clip != null)
                {
                    return infos[0].clip.name ?? string.Empty;
                }
            }
            catch { }
            return string.Empty;
        }

        internal static BattlePlayerData ReadActorPlayerData(BattleActor ba)
        {
            if (ba == null) return null;
            try
            {
                if (_actorPlayerDataField == null)
                {
                    _actorPlayerDataField = typeof(BattleActor).GetField("playerData",
                        BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
                }
                return _actorPlayerDataField?.GetValue(ba) as BattlePlayerData;
            }
            catch { return null; }
        }

        internal static int ResolveSkinId(CharacterAnimator ca, out string forcedClip)
        {
            forcedClip = null;
            if (ca == null) return 0;

            // 1. Live board character with owner -> exact standingPainting.ItemID!
            try
            {
                if (ca.owner != null && ca.owner.player != null)
                {
                    return ResolveSkinId(ca.owner.player);
                }
            }
            catch { }

            // 2. Registered UI / Loading / Room-Hero preview animator
            if (ExternalTagsByAnimatorId.TryGetValue(ca.GetInstanceID(), out ExternalPreviewTag tag))
            {
                forcedClip = tag.ClipName;
                return tag.SkinId;
            }

            // 3. Fallback: derive hero from RuntimeAnimatorController name (e.g. "Hero115_Controller" -> 100115001)
            try
            {
                if (ca.animator != null && ca.animator.runtimeAnimatorController != null)
                {
                    return ResolveSkinIdFromControllerName(ca.animator.runtimeAnimatorController.name);
                }
            }
            catch { }

            return 0;
        }

        internal static int ResolveSkinIdFromControllerName(string ctrlName)
        {
            if (string.IsNullOrEmpty(ctrlName)) return 0;
            if (LabelToSkinCache.TryGetValue(ctrlName, out int cached)) return cached;
            int resolved = 0;
            // Parse "Hero115_Controller" or "Hero115_02_Controller" or "Hero115"
            if (ctrlName.StartsWith("Hero", StringComparison.OrdinalIgnoreCase))
            {
                int i = 4;
                int heroId = 0;
                while (i < ctrlName.Length && char.IsDigit(ctrlName[i]))
                {
                    heroId = heroId * 10 + (ctrlName[i] - '0');
                    i++;
                }
                if (heroId > 0)
                {
                    string tail = ctrlName.Substring(i);
                    if (tail.StartsWith("_Controller", StringComparison.OrdinalIgnoreCase)
                        || tail.Length == 0
                        || tail.StartsWith("_PC", StringComparison.OrdinalIgnoreCase))
                    {
                        resolved = 100000000 + heroId * 1000 + 1;
                    }
                    else if (tail.StartsWith("_Max", StringComparison.OrdinalIgnoreCase))
                    {
                        resolved = 100000000 + heroId * 1000 + 2;
                    }
                    else if (tail.Length >= 3 && tail[0] == '_' && char.IsDigit(tail[1]) && char.IsDigit(tail[2]))
                    {
                        int sub = (tail[1] - '0') * 10 + (tail[2] - '0');
                        resolved = 100000000 + heroId * 1000 + (sub + 2);
                    }
                }
            }
            LabelToSkinCache[ctrlName] = resolved;
            return resolved;
        }

        internal static int ResolveSkinId(BattleActor ba)
        {
            if (ba == null) return 0;
            try
            {
                // Primary: private field BattleActor.playerData
                BattlePlayerData bpd = ReadActorPlayerData(ba);
                if (bpd != null && bpd.player != null)
                {
                    int id = ResolveSkinId(bpd.player);
                    if (id > 0) return id;
                }

                // Secondary: look up via BattleShowDirector.attackerId / defendeId + BattleLogic!
                BattleSceneController bsc = BattleSceneController.inst;
                global::BattleShowDirector show = bsc != null ? bsc.directorManager : null;
                if (show != null)
                {
                    long pid = 0L;
                    if (object.ReferenceEquals(ba, show.attacker)) pid = show.attackerId;
                    else if (object.ReferenceEquals(ba, show.victim)) pid = show.defendeId;
                    if (pid > 0L)
                    {
                        GameLogicManager logic = SimpleSingletonProvider<GameLogicManager>.inst;
                        if (logic != null && logic.battle != null)
                        {
                            BattlePlayerData found = logic.battle.GetPlayerDataById(pid);
                            if (found != null && found.player != null)
                            {
                                int id = ResolveSkinId(found.player);
                                if (id > 0) return id;
                            }
                        }
                    }
                }

                // Tertiary: parse PlayableDirector timeline name ("Hero115_FightIdleAttack" -> 100115001)
                if (ba.player != null && ba.player.playableAsset != null)
                {
                    int fromTl = ResolveSkinIdFromControllerName(ba.player.playableAsset.name);
                    if (fromTl > 0) return fromTl;
                }
            }
            catch { }
            return 0;
        }

        internal static int ResolveSkinId(RoomPlayer rp)
        {
            if (rp == null) return 0;
            try
            {
                if (rp.standingPainting != null && rp.standingPainting.ItemID > 0)
                {
                    return rp.standingPainting.ItemID;
                }
                if (rp.Hero != null && rp.Hero.HeroId > 0)
                {
                    return 100000000 + rp.Hero.HeroId * 1000 + 1;
                }
            }
            catch { }
            return 0;
        }

        internal static bool IsLocalPlayer(CharacterAnimator ca)
        {
            try
            {
                long pid = ca != null && ca.owner != null && ca.owner.player != null ? ca.owner.player.Id : 0L;
                return IsLocalPlayerId(pid);
            }
            catch { return false; }
        }

        internal static bool IsLocalPlayer(BattleActor ba)
        {
            try
            {
                BattlePlayerData bpd = ReadActorPlayerData(ba);
                long pid = bpd != null && bpd.player != null ? bpd.player.Id : 0L;
                if (pid <= 0L)
                {
                    BattleSceneController bsc = BattleSceneController.inst;
                    global::BattleShowDirector show = bsc != null ? bsc.directorManager : null;
                    if (show != null)
                    {
                        if (object.ReferenceEquals(ba, show.attacker)) pid = show.attackerId;
                        else if (object.ReferenceEquals(ba, show.victim)) pid = show.defendeId;
                    }
                }
                return IsLocalPlayerId(pid);
            }
            catch { return false; }
        }

        internal static bool IsLocalPlayerId(long playerId)
        {
            if (playerId <= 0) return false;
            try
            {
                GameLogicManager logic = SimpleSingletonProvider<GameLogicManager>.inst;
                BattlePlayerData self = logic != null && logic.battle != null ? logic.battle.GetSelfPlayerData() : null;
                return self != null && self.player != null && self.player.Id == playerId;
            }
            catch { return false; }
        }
    }
}

