using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Reflection;
using Core;
using Core.Scene;
using Core.Unit;
using FairyGUI;
using GameLogic;
using Tools;
using UI;
using UnityEngine;
using UnityEngine.Playables;
using UnityEngine.Video;
using XingShu.Runtime;

namespace XingShuRuntime.SkinEngine
{
    /// <summary>
    /// Orchestrates multi-act battle choreography:
    /// - TriggerPhase animations (DefenderChosen, AttackerRolled, DefenderDefend, ForegroundVideoEnded)
    /// - CompleteBeforeYield director holding with hard timeout protection
    /// - Native HitCues (low-latency WAV SFX, victim hit/knockback/color flash, camera shake)
    /// - Dice-branched foreground USM/MP4 cut-in videos with fade &amp; scale zoom
    /// - Particle/VFX texture replacement and vanilla VFX hiding
    /// </summary>
    internal sealed class SkinBattleChoreographer : IDisposable
    {
        private sealed class ActivePhaseSession
        {
            public BattleActor Actor;
            public int SkinId;
            public SkinTriggerPhase Phase;
            public SkinAnimPlaybackState Playback;
            public SkinLoadedAtlas Atlas;
            public bool PausedDirector;
        }

        private sealed class ActiveKnockback
        {
            public Transform Target;
            public Vector3 BaseLocalPos;
            public float DirectionSign;
            public float Magnitude;
            public float Elapsed;
            public float Duration;
        }

        private sealed class ActiveFlash
        {
            public SpriteRenderer Renderer;
            public Color BaseColor;
            public Color FlashColor;
            public float Elapsed;
            public float Duration;
        }

        private sealed class ActiveCameraShake
        {
            public Transform CameraTransform;
            public Vector3 LastOffset;
            public float Intensity;
            public float Elapsed;
            public float Duration;
        }

        private sealed class PendingForegroundVideo
        {
            public SkinVideoRule Rule;
            public BattleActor Attacker;
            public int AttackerSkinId;
            public int AttackerDice;
            public float QueuedAtUnscaled;
        }

        private sealed class ForegroundVideoSession
        {
            public SkinVideoRule Rule;
            public BattleActor Attacker;
            public int AttackerSkinId;
            public GGraph Graph;
            public Component CriController;
            public object CriPlayer;
            public Material CriMaterial;
            public GameObject VideoGo;
            public VideoPlayer VideoPlayer;
            public RenderTexture RenderTex;
            public float StartedAtUnscaled;
            public bool Finishing;
            public float FinishStartedAt;
        }

        private sealed class SavedVfxRendererState
        {
            public Renderer Renderer;
            public bool OrigEnabled;
            public bool DeactivatedGo;
        }

        private sealed class SavedVfxTexState
        {
            public Material Material;
            public string PropName;
            public Texture OrigTex;
        }

        private static readonly string[] VfxTexProps = new[] { "_MainTex", "_Main_Tex", "_BaseMap" };

        private readonly SkinRegistry _registry;
        private readonly SkinAssetCache _cache;
        private readonly SkinAudioBackend _audio;
        private readonly SkinVfxDirector _vfx;
        private readonly System.Random _rng = new System.Random();

        private readonly Dictionary<int, ActivePhaseSession> _phaseByActorId = new Dictionary<int, ActivePhaseSession>();
        private readonly List<SkinHitCue> _cueScratch = new List<SkinHitCue>(8);
        private readonly HashSet<int> _attackTriggeredActors = new HashSet<int>();
        private readonly HashSet<int> _videoTriggeredBattleIds = new HashSet<int>();
        private readonly Dictionary<int, SavedVfxRendererState> _savedVfxRenderers = new Dictionary<int, SavedVfxRendererState>();
        private readonly Dictionary<string, SavedVfxTexState> _savedVfxTextures = new Dictionary<string, SavedVfxTexState>(StringComparer.Ordinal);
        private readonly HashSet<int> _loggedVfxSwaps = new HashSet<int>();

        private ActiveKnockback _knockback;
        private ActiveFlash _flash;
        private ActiveCameraShake _shake;
        private PendingForegroundVideo _pendingVideo;
        private ForegroundVideoSession _activeVideo;

        private long _lastBattleId;
        private long _lastStageAtkId;
        private long _lastStageDefId;
        private int _activePlatformSkinId;
        private bool _stageFallbackResolved;
        private int _stageVfxScanCount;
        private bool _attackerRolledDispatched;
        private bool _defenderChoiceDispatched;
        private bool _attackPhaseDispatched;
        private float _lastVfxScanTime;
        private string _activeCustomBgmPath = string.Empty;
        private bool _vanillaBgmSuppressed;
        private float _nextBgmReassertTime;

        // Cached CriWare reflection handles (same IL2CPP-safe pattern as DynamicCardVideoManager)
        private static bool _criReflInit;
        private static FieldInfo _criMaterialField;
        private static Type _criCtrlType;
        private static Type _criTargetType;
        private static PropertyInfo _criCtrlMaterialProp;
        private static PropertyInfo _criCtrlTargetProp;
        private static PropertyInfo _criCtrlMaxFrameDropProp;
        private static FieldInfo _criCtrlRenderModeField;
        private static MethodInfo _criCtrlManualSetupMethod;
        private static PropertyInfo _criPlayerProp;
        private static MethodInfo _criPlayerStopMethod;
        private static MethodInfo _criPlayerStartMethod;
        private static MethodInfo _criPlayerPauseMethod;
        private static MethodInfo _criPlayerLoopMethod;
        private static MethodInfo _criPlayerSetVolumeMethod;
        private static MethodInfo _criPlayerSetFileMethod;
        private static MethodInfo _criPlayerStatusPropGetter;
        private static MethodInfo _criPlayerManualInitMethod;

        public int ActiveCueExecutions { get; private set; }
        public int ActiveForegroundVideos { get; private set; }
        public bool IsInBattle => _lastBattleId != 0L;
        internal SkinVfxDirector VfxDirector => _vfx;

        public SkinBattleChoreographer(SkinRegistry registry, SkinAssetCache cache, SkinAudioBackend audio, SkinVfxDirector vfx)
        {
            _registry = registry;
            _cache = cache;
            _audio = audio;
            _vfx = vfx;
        }

        public bool ShouldHoldBattleActor(BattleActor actor)
        {
            if (actor == null) return false;
            int id = actor.GetInstanceID();
            if (_phaseByActorId.TryGetValue(id, out ActivePhaseSession session)
                && session.Playback != null
                && session.Playback.IsHoldingYield)
            {
                return true;
            }
            if (_pendingVideo != null && _pendingVideo.Attacker == actor)
            {
                return true;
            }
            if (_activeVideo != null && _activeVideo.Attacker == actor && !_activeVideo.Finishing)
            {
                return true;
            }
            return false;
        }

        public bool TryGetPhaseFrame(BattleActor actor, out SkinLoadedAtlas atlas, out SkinAnimPlaybackState playback)
        {
            atlas = null;
            playback = null;
            if (actor == null) return false;
            if (_phaseByActorId.TryGetValue(actor.GetInstanceID(), out ActivePhaseSession session)
                && session.Atlas != null && session.Playback != null)
            {
                atlas = session.Atlas;
                playback = session.Playback;
                return true;
            }
            return false;
        }

        public bool TryInterceptFightVideo(FightWindow win, string videoKey)
        {
            if (string.IsNullOrEmpty(videoKey)) return false;
            if (!_registry.TryGetVideo(videoKey, out SkinVideoRule rule))
            {
                return false;
            }

            global::BattleShowDirector show = GetActiveShowDirector();
            BattleActor attacker = show != null ? show.attacker : null;
            int attackerSkinId = SkinActorDriver.ResolveSkinId(attacker);
            if (rule.SelfOnly && !SkinActorDriver.IsLocalPlayer(attacker))
            {
                return false;
            }

            BattleFightData fightData = ReadFightData();
            long battleId = fightData != null ? fightData.battleId : 0L;
            int dedupeKey = unchecked((int)(battleId * 31L) ^ videoKey.GetHashCode());
            if (rule.OncePerAttack && _videoTriggeredBattleIds.Contains(dedupeKey))
            {
                return true; // Suppress duplicate replay within same attack
            }
            if (rule.OncePerAttack)
            {
                _videoTriggeredBattleIds.Add(dedupeKey);
            }

            int diceVal = ReadAttackerDice(fightData);
            if (rule.Foreground)
            {
                if (rule.WaitForPhaseAnim && attacker != null && IsActorRunningBlockingPhase(attacker))
                {
                    _pendingVideo = new PendingForegroundVideo
                    {
                        Rule = rule,
                        Attacker = attacker,
                        AttackerSkinId = attackerSkinId,
                        AttackerDice = diceVal,
                        QueuedAtUnscaled = Time.unscaledTime,
                    };
                }
                else
                {
                    StartForegroundVideo(rule, attacker, attackerSkinId, diceVal);
                }
                return true;
            }

            return false;
        }

        public void Tick(float scaledDt, float unscaledDt)
        {
            ObserveBattleLifecycle();
            TickPhaseSessions(scaledDt, unscaledDt);
            TickPendingVideo();
            TickForegroundVideo(unscaledDt);
            TickKnockback(unscaledDt);
            TickFlash(unscaledDt);
            TickCameraShake(unscaledDt);
            _vfx?.Tick(unscaledDt);

            // Stop scanning renderers every 0.12s once the battle stage has been swapped (eliminates per-frame GC/traversal spikes on Android!)
            if (_lastBattleId != 0L && _stageVfxScanCount < 3 && Time.unscaledTime - _lastVfxScanTime >= 0.25f)
            {
                _lastVfxScanTime = Time.unscaledTime;
                ApplyBattleVfxRules();
            }
        }

        public void ResetAll()
        {
            RestoreKnockback();
            RestoreFlash();
            RestoreCameraShake();
            DisposeForegroundVideo();
            StopCustomFightBgmIfActive();
            _pendingVideo = null;

            foreach (var kv in _phaseByActorId)
            {
                ResumeDirectorIfPaused(kv.Value);
            }
            _phaseByActorId.Clear();
            _attackTriggeredActors.Clear();
            _videoTriggeredBattleIds.Clear();
            RestoreAllVfx();
            _vfx?.ClearAll();
            _lastBattleId = 0L;
            _lastStageAtkId = 0L;
            _lastStageDefId = 0L;
            _activePlatformSkinId = 0;
            _stageFallbackResolved = false;
            _stageVfxScanCount = 0;
            _attackerRolledDispatched = false;
            _defenderChoiceDispatched = false;
            _attackPhaseDispatched = false;
        }

        public void Dispose()
        {
            ResetAll();
        }

        private void ObserveBattleLifecycle()
        {
            global::BattleShowDirector show = GetActiveShowDirector();
            BattleFightData fightData = ReadFightData();
            bool fightActive = IsFightActive()
                && show != null
                && show.gameObject != null
                && show.gameObject.activeInHierarchy
                && fightData != null
                && fightData.battleId > 0;

            if (!fightActive)
            {
                if (_lastBattleId != 0L || !string.IsNullOrEmpty(_activeCustomBgmPath) || _vanillaBgmSuppressed
                    || _savedVfxRenderers.Count > 0 || _savedVfxTextures.Count > 0)
                {
                    ClearPerBattleState();
                }
                return;
            }

            BattleActor attacker = show.attacker;
            BattleActor victim = show.victim;

            long battleId = fightData.battleId;
            if (battleId != _lastBattleId)
            {
                ClearPerBattleState();
                _lastBattleId = battleId;
                EnsureDefenderFightStageFallback(show, attacker, victim);
                _lastVfxScanTime = Time.unscaledTime;
                ApplyBattleVfxRules();
            }
            else if (!_stageFallbackResolved || show.attackerId != _lastStageAtkId || show.defendeId != _lastStageDefId)
            {
                _stageFallbackResolved = false;
                _stageVfxScanCount = 0;
                EnsureDefenderFightStageFallback(show, attacker, victim);
                _lastVfxScanTime = Time.unscaledTime;
                ApplyBattleVfxRules();
            }

            SyncCustomFightBgm(attacker, victim);

            // Detect defender defensive phases (AttackerRolled / DefenderDefend)
            if (!_attackerRolledDispatched && ReadAttackerDice(fightData) > 0 && victim != null)
            {
                _attackerRolledDispatched = true;
                TryStartPhase(victim, SkinTriggerPhase.AttackerRolled, SkinBattleRole.Defender);
            }

            if (!_defenderChoiceDispatched && fightData.defenderInfo != null
                && (fightData.defenderInfo.Point > 0 || fightData.defenderInfo.Dodge)
                && victim != null)
            {
                _defenderChoiceDispatched = true;
                TryStartPhase(victim, SkinTriggerPhase.DefenderDefend, SkinBattleRole.Defender);
            }

            // Detect attack execution start (DefenderChosen -> Act 1 multi-act attack)
            if (!_attackPhaseDispatched && attacker != null && IsActorPlayingAttackClip(attacker))
            {
                _attackPhaseDispatched = true;
                if (TryStartPhase(attacker, SkinTriggerPhase.DefenderChosen, SkinBattleRole.Attacker))
                {
                    int skinId = SkinActorDriver.ResolveSkinId(attacker);
                    // If skin also has a foreground fight video bound to this skinId and vanilla doesn't trigger ShowFightVideo, queue it!
                    if (_pendingVideo == null && _activeVideo == null
                        && _registry.TryGetForegroundFightVideoForSkin(skinId, out SkinVideoRule fgRule))
                    {
                        _pendingVideo = new PendingForegroundVideo
                        {
                            Rule = fgRule,
                            Attacker = attacker,
                            AttackerSkinId = skinId,
                            AttackerDice = ReadAttackerDice(fightData),
                            QueuedAtUnscaled = Time.unscaledTime,
                        };
                    }
                }
            }
        }

        private void ClearPerBattleState()
        {
            RestoreKnockback();
            RestoreFlash();
            RestoreCameraShake();
            DisposeForegroundVideo();
            StopCustomFightBgmIfActive();
            RestoreAllVfx();
            _vfx?.HideBattleEmitters();
            _pendingVideo = null;
            foreach (var kv in _phaseByActorId)
            {
                ResumeDirectorIfPaused(kv.Value);
            }
            _phaseByActorId.Clear();
            _attackTriggeredActors.Clear();
            _videoTriggeredBattleIds.Clear();
            _lastBattleId = 0L;
            _lastStageAtkId = 0L;
            _lastStageDefId = 0L;
            _activePlatformSkinId = 0;
            _stageFallbackResolved = false;
            _stageVfxScanCount = 0;
            _attackerRolledDispatched = false;
            _defenderChoiceDispatched = false;
            _attackPhaseDispatched = false;
        }

        private void EnsureDefenderFightStageFallback(global::BattleShowDirector show, BattleActor attacker, BattleActor victim)
        {
            if (show == null || show.battlePlatform == null) return;

            long atkId = show.attackerId;
            long defId = show.defendeId;
            if (atkId <= 0 && defId <= 0) return;

            _lastStageAtkId = atkId;
            _lastStageDefId = defId;

            SkinStandingPaintingConfigureItem atkStanding = GetStandingPainting(atkId);
            string atkPlatform = atkStanding != null ? atkStanding.GetBattlePlatform() : string.Empty;
            int atkSkin = SkinActorDriver.ResolveSkinId(attacker);
            if (atkSkin <= 0 && atkStanding != null) atkSkin = atkStanding.ItemID;

            if (!string.IsNullOrEmpty(atkPlatform))
            {
                _activePlatformSkinId = atkSkin;
                _stageFallbackResolved = true;
                return;
            }

            SkinStandingPaintingConfigureItem defStanding = GetStandingPainting(defId);
            string defPlatform = defStanding != null ? defStanding.GetBattlePlatform() : string.Empty;
            int vicSkin = SkinActorDriver.ResolveSkinId(victim);
            if (vicSkin <= 0 && defStanding != null) vicSkin = defStanding.ItemID;

            if (!string.IsNullOrEmpty(defPlatform) && defId > 0
                && _registry.TryGetEffectPreset(vicSkin, out SkinEffectPresetRule vicPreset)
                && vicPreset != null && vicPreset.CopyFightBackGround)
            {
                try
                {
                    show.battlePlatform.OpenFightBackGround(defId);
                    int ppId = defStanding.FightBackGroundPP;
                    if (ppId > 0 && StaticConfigure.BattleResource != null
                        && StaticConfigure.BattleResource.PostProcessDict != null
                        && StaticConfigure.BattleResource.PostProcessDict.TryGetValue(ppId, out BattleResourcePostProcessConfigure ppCfg)
                        && BattleSceneController.inst != null)
                    {
                        BattleSceneController.inst.SetVolumeBloom(ppCfg);
                    }
                    _activePlatformSkinId = vicSkin;
                    _stageFallbackResolved = true;
                    XingShuRuntimeHost.LogLifecycle($"[XingShu SkinBattle] 受击方启用专属战斗舞台: defId={defId}, skinId={vicSkin}, stage={defPlatform}");
                    return;
                }
                catch (Exception ex)
                {
                    Debug.LogWarning("[XingShu SkinBattle] 受击方启用战斗舞台异常: " + ex.Message);
                }
            }

            _activePlatformSkinId = atkSkin > 0 ? atkSkin : vicSkin;
            _stageFallbackResolved = true;
        }

        private static bool IsFightActive()
        {
            try
            {
                if (!SimpleSingletonProvider<GameLogicManager>.hasInstance) return false;
                GameLogicManager logic = SimpleSingletonProvider<GameLogicManager>.inst;
                return logic != null && logic.fight != null && logic.fight.fightStatus;
            }
            catch { return false; }
        }

        private static SkinStandingPaintingConfigureItem GetStandingPainting(long playerId)
        {
            if (playerId <= 0) return null;
            try
            {
                if (!SimpleSingletonProvider<GameLogicManager>.hasInstance) return null;
                GameLogicManager logic = SimpleSingletonProvider<GameLogicManager>.inst;
                if (logic == null || logic.battle == null) return null;
                BattlePlayerData data = logic.battle.GetPlayerDataById(playerId);
                return data != null && data.player != null ? data.player.standingPainting : null;
            }
            catch { return null; }
        }

        private bool TryStartPhase(BattleActor actor, SkinTriggerPhase phase, SkinBattleRole role)
        {
            if (actor == null) return false;
            int skinId = SkinActorDriver.ResolveSkinId(actor);
            if (skinId <= 0) return false;
            if (!_registry.TryGetPhaseAnimation(skinId, phase, out SkinAnimRule rule)) return false;
            if (rule.BattleRole != SkinBattleRole.Any && rule.BattleRole != role) return false;
            if (rule.SelfOnly && !SkinActorDriver.IsLocalPlayer(actor)) return false;

            SkinLoadedAtlas atlas = _cache.GetOrLoadAtlas(rule);
            if (atlas == null || atlas.FrameSprites == null || atlas.FrameSprites.Length == 0) return false;

            int actorId = actor.GetInstanceID();
            if (_phaseByActorId.TryGetValue(actorId, out ActivePhaseSession prev))
            {
                ResumeDirectorIfPaused(prev);
            }

            // Prewarm hit-cue audio files before frame 0 for zero-stall playback
            if (rule.HitCues != null)
            {
                for (int i = 0; i < rule.HitCues.Length; i++)
                {
                    if (!string.IsNullOrEmpty(rule.HitCues[i].AudioPath))
                    {
                        _audio.PrewarmWav(rule.HitCues[i].AudioPath);
                    }
                }
            }

            var session = new ActivePhaseSession
            {
                Actor = actor,
                SkinId = skinId,
                Phase = phase,
                Atlas = atlas,
                Playback = new SkinAnimPlaybackState(rule, atlas.Data),
            };

            if (rule.CompleteBeforeYield)
            {
                PauseDirector(session);
            }

            _phaseByActorId[actorId] = session;
            XingShuRuntimeHost.LogLifecycle(
                $"[XingShu SkinBattle] 启动战斗阶段演出: skinId={skinId}, phase={phase}, role={role}, clip={rule.ClipName}, frames={atlas.FrameSprites.Length}, cues={(rule.HitCues != null ? rule.HitCues.Length : 0)}, hold={rule.CompleteBeforeYield}");
            return true;
        }

        private void TickPhaseSessions(float scaledDt, float unscaledDt)
        {
            if (_phaseByActorId.Count == 0) return;
            var toRemove = new List<int>();
            global::BattleShowDirector show = GetActiveShowDirector();

            foreach (var kv in _phaseByActorId)
            {
                ActivePhaseSession s = kv.Value;
                if (s.Actor == null || s.Playback == null)
                {
                    toRemove.Add(kv.Key);
                    continue;
                }

                // If a non-blocking defensive phase (AttackerRolled / DefenderDefend) is running and the game's
                // PlayableDirector transitions to Hit / Dodge / Die / Cheer, release the guard phase immediately!
                if (!s.Playback.IsHoldingYield
                    && (s.Phase == SkinTriggerPhase.AttackerRolled || s.Phase == SkinTriggerPhase.DefenderDefend))
                {
                    string liveClip = SkinActorDriver.ResolveBattleClipName(s.Actor, null, null);
                    if (!string.IsNullOrEmpty(liveClip)
                        && (liveClip.Equals("Fight-hit", StringComparison.OrdinalIgnoreCase)
                            || liveClip.Equals("Fight-dodge", StringComparison.OrdinalIgnoreCase)
                            || liveClip.Equals("Die", StringComparison.OrdinalIgnoreCase)
                            || liveClip.Equals("Cheer", StringComparison.OrdinalIgnoreCase)))
                    {
                        toRemove.Add(kv.Key);
                        continue;
                    }
                }

                _cueScratch.Clear();
                s.Playback.Advance(scaledDt, unscaledDt, _cueScratch);
                for (int i = 0; i < _cueScratch.Count; i++)
                {
                    ExecuteHitCue(_cueScratch[i], show, s.Actor);
                }

                if (s.Playback.Completed)
                {
                    if (s.PausedDirector)
                    {
                        ResumeDirectorIfPaused(s);
                    }
                    if (!s.Playback.ShouldStayOnFinalFrame)
                    {
                        toRemove.Add(kv.Key);
                    }
                }
            }

            for (int i = 0; i < toRemove.Count; i++)
            {
                _phaseByActorId.Remove(toRemove[i]);
            }
        }

        internal void ExecuteClipHitCue(SkinHitCue cue, bool isBattleActor, BattleActor battleActor, SpriteRenderer fallbackSr)
        {
            if (cue == null) return;
            global::BattleShowDirector show = isBattleActor ? GetActiveShowDirector() : null;
            BattleActor attacker = battleActor != null ? battleActor : (show != null ? show.attacker : null);
            ExecuteHitCue(cue, show, attacker, fallbackSr);
        }

        private void ExecuteHitCue(SkinHitCue cue, global::BattleShowDirector show, BattleActor attacker, SpriteRenderer fallbackSr = null)
        {
            if (cue == null) return;
            ActiveCueExecutions++;

            if (!string.IsNullOrEmpty(cue.AudioPath))
            {
                float sfxScale = ReadGameSfxScale();
                _audio.PlayFile(cue.AudioPath, cue.Volume * sfxScale);
            }

            BattleActor victim = show != null ? show.victim : null;
            if (victim == attacker && show != null && show.attacker != attacker)
            {
                victim = show.attacker;
            }
            _vfx?.SpawnCueVfx(cue, attacker, victim, fallbackSr);

            if (victim != null && victim != attacker)
            {
                if (cue.VictimPlayHit)
                {
                    try { victim.PlayHit(); } catch { }
                }

                if (Math.Abs(cue.VictimKnockback) > 0.001f && victim.actorRenderer != null)
                {
                    RestoreKnockback();
                    float dir = 1f;
                    if (attacker != null && attacker.transform != null && victim.transform != null)
                    {
                        dir = victim.transform.position.x >= attacker.transform.position.x ? 1f : -1f;
                    }
                    _knockback = new ActiveKnockback
                    {
                        Target = victim.actorRenderer.transform,
                        BaseLocalPos = victim.actorRenderer.transform.localPosition,
                        DirectionSign = dir,
                        Magnitude = cue.VictimKnockback,
                        Duration = cue.KnockbackDuration,
                    };
                }

                if (cue.VictimFlash && victim.actorRenderer != null)
                {
                    SpriteRenderer sr = victim.actorRenderer.GetComponentInChildren<SpriteRenderer>();
                    if (sr != null)
                    {
                        RestoreFlash();
                        _flash = new ActiveFlash
                        {
                            Renderer = sr,
                            BaseColor = sr.color,
                            FlashColor = ParseHexColor(cue.VictimFlashColorHex, new Color(1f, 0.2f, 0.25f, 1f)),
                            Duration = cue.FlashDuration,
                        };
                    }
                }
            }

            if (cue.CameraShake > 0.001f)
            {
                Camera cam = Camera.main;
                if (cam != null)
                {
                    RestoreCameraShake();
                    _shake = new ActiveCameraShake
                    {
                        CameraTransform = cam.transform,
                        LastOffset = Vector3.zero,
                        Intensity = cue.CameraShake,
                        Duration = cue.ShakeDuration,
                    };
                }
            }
        }

        private void TickPendingVideo()
        {
            if (_pendingVideo == null) return;
            bool waiting = _pendingVideo.Attacker != null && IsActorRunningBlockingPhase(_pendingVideo.Attacker);
            bool timedOut = (Time.unscaledTime - _pendingVideo.QueuedAtUnscaled) >= _pendingVideo.Rule.MaxWaitSec;
            if (!waiting || timedOut)
            {
                var p = _pendingVideo;
                _pendingVideo = null;
                StartForegroundVideo(p.Rule, p.Attacker, p.AttackerSkinId, p.AttackerDice);
            }
        }

        private void StartForegroundVideo(SkinVideoRule rule, BattleActor attacker, int skinId, int attackerDice)
        {
            DisposeForegroundVideo();
            if (rule == null || GRoot.inst == null) return;

            string videoPath = rule.FullPath;
            string voicePath = string.Empty;
            SkinVideoVariant picked = SkinVariantSelector.Select(rule, attackerDice, _rng.NextDouble());
            if (picked != null)
            {
                videoPath = picked.FullPath;
                if (picked.VoiceFullPaths != null && picked.VoiceFullPaths.Length > 0)
                {
                    voicePath = picked.VoiceFullPaths[_rng.Next(picked.VoiceFullPaths.Length)];
                }
            }

            if (string.IsNullOrEmpty(videoPath) || !File.Exists(videoPath))
            {
                NotifyForegroundVideoEnded(attacker, skinId);
                return;
            }

            if (!string.IsNullOrEmpty(voicePath))
            {
                _audio.PlayFile(voicePath, rule.Volume);
            }

            bool isUsm = videoPath.EndsWith(".usm", StringComparison.OrdinalIgnoreCase);
            var session = new ForegroundVideoSession
            {
                Rule = rule,
                Attacker = attacker,
                AttackerSkinId = skinId,
                StartedAtUnscaled = Time.unscaledTime,
            };

            float stageW = Math.Max(1280f, GRoot.inst.width);
            float stageH = Math.Max(720f, GRoot.inst.height);
            var graph = new GGraph();
            graph.name = "XingShu_SkinFgVideo";
            graph.touchable = false;
            graph.SetPivot(0.5f, 0.5f, true);
            graph.SetSize(stageW, stageH);
            graph.SetXY(stageW * 0.5f, stageH * 0.5f);
            graph.sortingOrder = rule.SortingOrder;
            graph.DrawRect(stageW, stageH, 0, Color.clear, Color.white);
            graph.alpha = rule.FadeInSec > 0.005f ? 0f : 1f;
            float s0 = rule.ZoomFrom > 0.1f ? rule.ZoomFrom : 1f;
            graph.SetScale(s0, s0);
            GRoot.inst.AddChild(graph);
            session.Graph = graph;

            bool started = isUsm
                ? TryAttachCriForeground(session, videoPath)
                : TryAttachUnityVideoForeground(session, videoPath);

            if (!started)
            {
                DisposeForegroundVideo(session);
                NotifyForegroundVideoEnded(attacker, skinId);
                return;
            }

            _activeVideo = session;
            ActiveForegroundVideos++;
            XingShuRuntimeHost.LogLifecycle(
                $"[XingShu SkinBattle] 启动前景过场视频: skinId={skinId}, target={rule.TargetKey}, dice={attackerDice}, usm={isUsm}, file={Path.GetFileName(videoPath)}");
        }

        private bool TryAttachCriForeground(ForegroundVideoSession s, string usmPath)
        {
            EnsureCriReflection();
            if (_criCtrlType == null || _criPlayerProp == null || _criPlayerSetFileMethod == null) return false;
            try
            {
                GameObject go = s.Graph.shape != null ? s.Graph.shape.gameObject : null;
                if (go == null) return false;

                Component ctrl = go.AddComponent(_criCtrlType);
                if (ctrl == null) return false;
                s.CriController = ctrl;

                object player = _criPlayerProp.GetValue(ctrl, null);
                if (player == null)
                {
                    _criPlayerManualInitMethod?.Invoke(ctrl, null);
                    player = _criPlayerProp.GetValue(ctrl, null);
                }
                if (player == null) return false;

                ParameterInfo[] ps = _criPlayerSetFileMethod.GetParameters();
                if (ps.Length == 2) _criPlayerSetFileMethod.Invoke(player, new object[] { null, usmPath });
                else if (ps.Length == 3) _criPlayerSetFileMethod.Invoke(player, new object[] { null, usmPath, null });
                else return false;

                s.CriPlayer = player;
                Material baseMat = _criMaterialField != null ? _criMaterialField.GetValue(null) as Material : null;
                if (baseMat == null)
                {
                    Shader sh = Shader.Find("CriMana/SofdecPrimeYuv");
                    if (sh != null) baseMat = new Material(sh);
                }
                if (baseMat != null && _criCtrlMaterialProp != null)
                {
                    s.CriMaterial = new Material(baseMat);
                    _criCtrlMaterialProp.SetValue(ctrl, s.CriMaterial, null);
                }

                MeshRenderer mr = s.Graph.shape.graphics != null ? s.Graph.shape.graphics.meshRenderer : null;
                if (mr != null && _criTargetType != null && _criCtrlTargetProp != null)
                {
                    object target = Activator.CreateInstance(_criTargetType, new object[] { mr });
                    _criCtrlTargetProp.SetValue(ctrl, target, null);
                }

                _criCtrlManualSetupMethod?.Invoke(ctrl, null);
                if (s.Graph.shape.graphics != null && s.CriMaterial != null)
                {
                    s.Graph.shape.graphics.material = s.CriMaterial;
                }
                if (_criCtrlRenderModeField != null)
                {
                    _criCtrlRenderModeField.SetValue(ctrl, Enum.ToObject(_criCtrlRenderModeField.FieldType, 0));
                }
                if (_criCtrlMaxFrameDropProp != null)
                {
                    _criCtrlMaxFrameDropProp.SetValue(ctrl, Enum.ToObject(_criCtrlMaxFrameDropProp.PropertyType, 2), null);
                }
                if (mr != null) mr.enabled = true;

                _criPlayerLoopMethod?.Invoke(player, new object[] { false });
                _criPlayerSetVolumeMethod?.Invoke(player, new object[] { s.Rule.Volume });
                _criPlayerPauseMethod?.Invoke(player, new object[] { false });
                _criPlayerStartMethod?.Invoke(player, null);
                return true;
            }
            catch (Exception ex)
            {
                Debug.LogWarning("[XingShu SkinVideo] 启动 USM 前景演出失败: " + ex.Message);
                return false;
            }
        }

        private static bool TryAttachUnityVideoForeground(ForegroundVideoSession s, string videoPath)
        {
            try
            {
                GameObject go = new GameObject("XingShu_SkinFgVideoPlayer");
                UnityEngine.Object.DontDestroyOnLoad(go);
                VideoPlayer vp = go.AddComponent<VideoPlayer>();
                RenderTexture rt = new RenderTexture(1280, 720, 0, RenderTextureFormat.ARGB32);
                rt.Create();
                vp.playOnAwake = false;
                vp.isLooping = false;
                vp.renderMode = VideoRenderMode.RenderTexture;
                vp.targetTexture = rt;
                vp.source = VideoSource.Url;
                vp.url = new Uri(videoPath).AbsoluteUri;
                vp.Play();

                s.VideoGo = go;
                s.VideoPlayer = vp;
                s.RenderTex = rt;
                if (s.Graph.shape != null && s.Graph.shape.graphics != null)
                {
                    s.Graph.shape.graphics.texture = new NTexture(rt);
                }
                return true;
            }
            catch (Exception ex)
            {
                Debug.LogWarning("[XingShu SkinVideo] 启动 MP4 前景演出失败: " + ex.Message);
                return false;
            }
        }

        private void TickForegroundVideo(float unscaledDt)
        {
            if (_activeVideo == null) return;
            ForegroundVideoSession s = _activeVideo;
            float elapsed = Time.unscaledTime - s.StartedAtUnscaled;

            if (!s.Finishing)
            {
                // Fade-in + scale interpolation
                if (s.Rule.FadeInSec > 0.005f && elapsed < s.Rule.FadeInSec)
                {
                    float t = Mathf.Clamp01(elapsed / s.Rule.FadeInSec);
                    s.Graph.alpha = t;
                    float sc = Mathf.Lerp(s.Rule.ZoomFrom, 1f, t);
                    s.Graph.SetScale(sc, sc);
                }
                else
                {
                    s.Graph.alpha = 1f;
                    s.Graph.SetScale(1f, 1f);
                }

                bool ended = elapsed >= 10f;
                if (!ended && s.CriPlayer != null && _criPlayerStatusPropGetter != null && elapsed > 0.12f)
                {
                    try
                    {
                        object st = _criPlayerStatusPropGetter.Invoke(s.CriPlayer, null);
                        string name = st != null ? st.ToString() : string.Empty;
                        if (string.Equals(name, "PlayEnd", StringComparison.OrdinalIgnoreCase)
                            || string.Equals(name, "Stop", StringComparison.OrdinalIgnoreCase)
                            || string.Equals(name, "Error", StringComparison.OrdinalIgnoreCase))
                        {
                            ended = true;
                        }
                    }
                    catch { ended = true; }
                }
                else if (!ended && s.VideoPlayer != null && elapsed > 0.2f)
                {
                    if (!s.VideoPlayer.isPlaying && !s.VideoPlayer.isPrepared)
                    {
                        if (elapsed > 3f) ended = true;
                    }
                    else if (s.VideoPlayer.isPrepared && !s.VideoPlayer.isPlaying)
                    {
                        ended = true;
                    }
                }

                if (ended)
                {
                    s.Finishing = true;
                    s.FinishStartedAt = Time.unscaledTime;
                    NotifyForegroundVideoEnded(s.Attacker, s.AttackerSkinId);
                }
            }
            else
            {
                float fadeElapsed = Time.unscaledTime - s.FinishStartedAt;
                if (s.Rule.FadeOutSec <= 0.005f || fadeElapsed >= s.Rule.FadeOutSec)
                {
                    DisposeForegroundVideo();
                }
                else
                {
                    float t = Mathf.Clamp01(fadeElapsed / s.Rule.FadeOutSec);
                    s.Graph.alpha = 1f - t;
                    float sc = Mathf.Lerp(1f, s.Rule.ZoomTo, t);
                    s.Graph.SetScale(sc, sc);
                }
            }
        }

        private void NotifyForegroundVideoEnded(BattleActor attacker, int skinId)
        {
            if (attacker != null)
            {
                TryStartPhase(attacker, SkinTriggerPhase.ForegroundVideoEnded, SkinBattleRole.Attacker);
            }
        }

        private void DisposeForegroundVideo()
        {
            if (_activeVideo != null)
            {
                DisposeForegroundVideo(_activeVideo);
                _activeVideo = null;
            }
        }

        private static void DisposeForegroundVideo(ForegroundVideoSession s)
        {
            if (s == null) return;
            if (s.CriPlayer != null)
            {
                try { _criPlayerStopMethod?.Invoke(s.CriPlayer, null); } catch { }
            }
            if (s.VideoPlayer != null)
            {
                try { s.VideoPlayer.Stop(); s.VideoPlayer.targetTexture = null; } catch { }
            }
            if (s.VideoGo != null)
            {
                try { UnityEngine.Object.Destroy(s.VideoGo); } catch { }
            }
            if (s.RenderTex != null)
            {
                try { s.RenderTex.Release(); UnityEngine.Object.Destroy(s.RenderTex); } catch { }
            }
            if (s.CriMaterial != null)
            {
                try { UnityEngine.Object.Destroy(s.CriMaterial); } catch { }
            }
            if (s.Graph != null && !s.Graph.isDisposed)
            {
                try { s.Graph.RemoveFromParent(); s.Graph.Dispose(); } catch { }
            }
        }

        private void TickKnockback(float dt)
        {
            if (_knockback == null) return;
            if (_knockback.Target == null) { _knockback = null; return; }
            _knockback.Elapsed += dt;
            if (_knockback.Elapsed >= _knockback.Duration)
            {
                RestoreKnockback();
                return;
            }
            float t = _knockback.Elapsed / _knockback.Duration;
            // Fast punch-out then smooth spring return
            float curve = t < 0.22f ? (t / 0.22f) : (1f - (t - 0.22f) / 0.78f);
            Vector3 p = _knockback.BaseLocalPos;
            p.x += _knockback.DirectionSign * _knockback.Magnitude * curve;
            _knockback.Target.localPosition = p;
        }

        private void RestoreKnockback()
        {
            if (_knockback != null && _knockback.Target != null)
            {
                try { _knockback.Target.localPosition = _knockback.BaseLocalPos; } catch { }
            }
            _knockback = null;
        }

        private void TickFlash(float dt)
        {
            if (_flash == null) return;
            if (_flash.Renderer == null) { _flash = null; return; }
            _flash.Elapsed += dt;
            if (_flash.Elapsed >= _flash.Duration)
            {
                RestoreFlash();
                return;
            }
            float t = _flash.Elapsed / _flash.Duration;
            _flash.Renderer.color = Color.Lerp(_flash.FlashColor, _flash.BaseColor, t);
        }

        private void RestoreFlash()
        {
            if (_flash != null && _flash.Renderer != null)
            {
                try { _flash.Renderer.color = _flash.BaseColor; } catch { }
            }
            _flash = null;
        }

        private void TickCameraShake(float dt)
        {
            if (_shake == null) return;
            if (_shake.CameraTransform == null) { _shake = null; return; }
            // Undo previous frame delta before applying fresh shake so camera tracking never drifts
            _shake.CameraTransform.localPosition -= _shake.LastOffset;
            _shake.Elapsed += dt;
            if (_shake.Elapsed >= _shake.Duration)
            {
                _shake = null;
                return;
            }
            float decay = 1f - (_shake.Elapsed / _shake.Duration);
            float amp = _shake.Intensity * decay;
            float angle = _shake.Elapsed * 95f;
            Vector3 delta = new Vector3(Mathf.Sin(angle) * amp, Mathf.Cos(angle * 1.37f) * amp * 0.7f, 0f);
            _shake.LastOffset = delta;
            _shake.CameraTransform.localPosition += delta;
        }

        private void RestoreCameraShake()
        {
            if (_shake != null && _shake.CameraTransform != null)
            {
                try { _shake.CameraTransform.localPosition -= _shake.LastOffset; } catch { }
            }
            _shake = null;
        }

        private void ApplyBattleVfxRules()
        {
            if (_registry.VfxCount <= 0) return;
            global::BattleShowDirector show = GetActiveShowDirector();
            if (show == null) return;

            int atkSkin = SkinActorDriver.ResolveSkinId(show.attacker);
            int vicSkin = SkinActorDriver.ResolveSkinId(show.victim);
            if (show.battlePlatform != null)
            {
                int platformSkin = _activePlatformSkinId > 0
                    ? _activePlatformSkinId
                    : (atkSkin > 0 ? atkSkin : vicSkin);
                ApplyVfxOnRoot(show.battlePlatform.gameObject, platformSkin, allowHideSprite: true);
            }
            if (_savedVfxTextures.Count > 0 || _savedVfxRenderers.Count > 0)
            {
                _stageVfxScanCount = 3; // Swapped cleanly -> no more renderer scans needed this battle!
            }
            else
            {
                _stageVfxScanCount++;
            }
        }

        private void ApplyVfxOnRoot(GameObject root, int skinId, bool allowHideSprite)
        {
            if (root == null) return;
            Renderer[] renderers = root.GetComponentsInChildren<Renderer>(true);
            for (int i = 0; i < renderers.Length; i++)
            {
                Renderer r = renderers[i];
                if (r == null) continue;

                if (r is SpriteRenderer sr)
                {
                    if (!allowHideSprite) continue;
                    string goName = r.gameObject != null ? r.gameObject.name : string.Empty;
                    string spTexName = sr.sprite != null && sr.sprite.texture != null ? sr.sprite.texture.name : string.Empty;
                    SkinVfxRule srRule = null;
                    if ((!string.IsNullOrEmpty(goName) && _registry.TryMatchVfx(skinId, goName, out srRule))
                        || (!string.IsNullOrEmpty(spTexName) && _registry.TryMatchVfx(skinId, spTexName, out srRule)))
                    {
                        if (srRule != null && srRule.Hide && (r.enabled || r.gameObject.activeSelf))
                        {
                            int rid = r.GetInstanceID();
                            if (!_savedVfxRenderers.ContainsKey(rid))
                            {
                                _savedVfxRenderers[rid] = new SavedVfxRendererState
                                {
                                    Renderer = r,
                                    OrigEnabled = r.enabled,
                                    DeactivatedGo = r.gameObject.activeSelf,
                                };
                            }
                            r.enabled = false;
                            r.gameObject.SetActive(false);
                            if (_loggedVfxSwaps.Add(rid))
                            {
                                XingShuRuntimeHost.LogLifecycle($"[XingShu SkinVfx] 隐藏战斗背景精灵: go={goName}, tex={spTexName}, skinId={skinId}");
                            }
                        }
                    }
                    continue;
                }

                Material sharedMat = r.sharedMaterial;
                if (sharedMat == null) continue;

                string matchedProp = null;
                Texture origTex = null;
                SkinVfxRule rule = null;

                for (int p = 0; p < VfxTexProps.Length; p++)
                {
                    string prop = VfxTexProps[p];
                    if (!sharedMat.HasProperty(prop)) continue;
                    Texture t = sharedMat.GetTexture(prop);
                    if (t == null || string.IsNullOrEmpty(t.name)) continue;
                    if (_registry.TryMatchVfx(skinId, t.name, out rule))
                    {
                        matchedProp = prop;
                        origTex = t;
                        break;
                    }
                }

                if (rule == null && r.gameObject != null && _registry.TryMatchVfx(skinId, r.gameObject.name, out rule))
                {
                    for (int p = 0; p < VfxTexProps.Length; p++)
                    {
                        string prop = VfxTexProps[p];
                        if (sharedMat.HasProperty(prop))
                        {
                            matchedProp = prop;
                            origTex = sharedMat.GetTexture(prop);
                            break;
                        }
                    }
                }

                if (rule == null) continue;

                int rId = r.GetInstanceID();
                if (rule.Hide)
                {
                    if (!_savedVfxRenderers.ContainsKey(rId))
                    {
                        _savedVfxRenderers[rId] = new SavedVfxRendererState { Renderer = r, OrigEnabled = r.enabled };
                    }
                    r.enabled = false;
                    continue;
                }

                if (!string.IsNullOrEmpty(rule.FullPath))
                {
                    string texKeyName = origTex != null ? origTex.name : (r.gameObject != null ? r.gameObject.name : "VfxTex");
                    Texture2D rep = _cache.GetOrLoadWorldTexture(rule.FullPath, texKeyName);
                    if (rep == null) continue;

                    Material inst = r.material;
                    if (inst == null) continue;

                    for (int p = 0; p < VfxTexProps.Length; p++)
                    {
                        string prop = VfxTexProps[p];
                        if (!inst.HasProperty(prop)) continue;
                        Texture cur = inst.GetTexture(prop);
                        if (cur == rep) continue;
                        if (prop != matchedProp && (cur == null || (origTex != null && cur != origTex))) continue;

                        string saveKey = inst.GetInstanceID().ToString() + ":" + prop;
                        if (!_savedVfxTextures.ContainsKey(saveKey))
                        {
                            _savedVfxTextures[saveKey] = new SavedVfxTexState
                            {
                                Material = inst,
                                PropName = prop,
                                OrigTex = cur,
                            };
                        }
                        inst.SetTexture(prop, rep);
                        if (_loggedVfxSwaps.Add(rId ^ prop.GetHashCode()))
                        {
                            XingShuRuntimeHost.LogLifecycle($"[XingShu SkinVfx] 替换战斗背景贴图: go={r.gameObject.name}, prop={prop}, orig={texKeyName} -> {Path.GetFileName(rule.FullPath)}");
                        }
                    }
                }
            }
        }

        private void RestoreAllVfx()
        {
            foreach (var kv in _savedVfxRenderers)
            {
                SavedVfxRendererState st = kv.Value;
                if (st != null && st.Renderer != null)
                {
                    try
                    {
                        if (st.DeactivatedGo && st.Renderer.gameObject != null)
                        {
                            st.Renderer.gameObject.SetActive(true);
                        }
                        st.Renderer.enabled = st.OrigEnabled;
                    }
                    catch { }
                }
            }
            _savedVfxRenderers.Clear();

            foreach (var kv in _savedVfxTextures)
            {
                SavedVfxTexState st = kv.Value;
                if (st != null && st.Material != null)
                {
                    try { st.Material.SetTexture(st.PropName, st.OrigTex); } catch { }
                }
            }
            _savedVfxTextures.Clear();
            _loggedVfxSwaps.Clear();
        }

        private void SyncCustomFightBgm(BattleActor attacker, BattleActor victim)
        {
            SkinEffectPresetRule bgmRule = null;
            int atkSkin = SkinActorDriver.ResolveSkinId(attacker);
            if (atkSkin > 0 && _registry.TryGetEffectPreset(atkSkin, out SkinEffectPresetRule ar)
                && ar != null && !string.IsNullOrEmpty(ar.CustomFightBgmPath))
            {
                bgmRule = ar;
            }
            else
            {
                int vicSkin = SkinActorDriver.ResolveSkinId(victim);
                if (vicSkin > 0 && _registry.TryGetEffectPreset(vicSkin, out SkinEffectPresetRule vr)
                    && vr != null && !string.IsNullOrEmpty(vr.CustomFightBgmPath))
                {
                    bgmRule = vr;
                }
            }

            if (bgmRule == null)
            {
                StopCustomFightBgmIfActive();
                return;
            }

            float volScale = ReadGameBgmScale();
            float effVol = Mathf.Clamp01(bgmRule.CustomFightBgmVolume * volScale);
            if (!string.Equals(_activeCustomBgmPath, bgmRule.CustomFightBgmPath, StringComparison.OrdinalIgnoreCase))
            {
                if (_audio.PlayLoopingBgm(bgmRule.CustomFightBgmPath, effVol))
                {
                    _activeCustomBgmPath = bgmRule.CustomFightBgmPath;
                    _nextBgmReassertTime = 0f;
                    XingShuRuntimeHost.LogLifecycle($"[XingShu SkinBattle] 启动皮肤自定义战斗BGM: {Path.GetFileName(_activeCustomBgmPath)} (vol={effVol:0.##})");
                }
            }
            else
            {
                _audio.SetBgmVolume(effVol);
            }

            if (!string.IsNullOrEmpty(_activeCustomBgmPath))
            {
                float now = Time.unscaledTime;
                if (!_vanillaBgmSuppressed || now >= _nextBgmReassertTime)
                {
                    _vanillaBgmSuppressed = true;
                    _nextBgmReassertTime = now + 0.40f;
                    TrySetVanillaBgmRtpc(0f);
                }
            }
        }

        private void StopCustomFightBgmIfActive()
        {
            if (!string.IsNullOrEmpty(_activeCustomBgmPath))
            {
                _activeCustomBgmPath = string.Empty;
                _audio?.StopLoopingBgm();
            }
            if (_vanillaBgmSuppressed)
            {
                _vanillaBgmSuppressed = false;
                try { TrySetVanillaBgmRtpc(GameSettings.GetBGMVolume()); } catch { }
            }
        }

        private static void TrySetVanillaBgmRtpc(float value)
        {
            try
            {
                if (!SimpleSingletonProvider<AudioManager>.hasInstance) return;
                AudioManager am = SimpleSingletonProvider<AudioManager>.inst;
                if (am != null) am.SetRTPCValue(LocalStore.BGMVolumeLabel, value);
            }
            catch { }
        }

        private static float ReadGameBgmScale()
        {
            try
            {
                float m = Mathf.Clamp(GameSettings.GetMasterVolume(), 0f, 100f) / 100f;
                float b = Mathf.Clamp(GameSettings.GetBGMVolume(), 0f, 100f) / 100f;
                return m * b;
            }
            catch { return 0.85f; }
        }

        private static float ReadGameSfxScale()
        {
            try
            {
                float m = Mathf.Clamp(GameSettings.GetMasterVolume(), 0f, 100f) / 100f;
                float s = Mathf.Clamp(GameSettings.GetSFXVolume(), 0f, 100f) / 100f;
                return m * s;
            }
            catch { return 0.90f; }
        }

        private bool IsActorRunningBlockingPhase(BattleActor actor)
        {
            return actor != null
                && _phaseByActorId.TryGetValue(actor.GetInstanceID(), out ActivePhaseSession s)
                && s.Playback != null
                && s.Playback.IsHoldingYield;
        }

        private static bool IsActorPlayingAttackClip(BattleActor actor)
        {
            if (actor == null || actor.actorRenderer == null) return false;
            // Check PlayableDirector timeline name first (BattleActor runs TimelineAsset, not Animator!)
            try
            {
                if (actor.player != null && actor.player.playableAsset != null)
                {
                    string mapped = SkinActorDriver.MapTimelineNameToClip(actor.player.playableAsset.name);
                    if (!string.IsNullOrEmpty(mapped) && mapped.StartsWith("Fight-attack", StringComparison.OrdinalIgnoreCase))
                    {
                        return true;
                    }
                }
            }
            catch { }

            Animator anim = actor.actorRenderer.GetComponentInChildren<Animator>();
            SpriteRenderer sr = actor.actorRenderer.GetComponentInChildren<SpriteRenderer>();
            string clip = SkinActorDriver.ResolveBattleClipName(actor, anim, sr);
            return !string.IsNullOrEmpty(clip) && clip.StartsWith("Fight-attack", StringComparison.OrdinalIgnoreCase);
        }

        private static void PauseDirector(ActivePhaseSession s)
        {
            try
            {
                PlayableDirector dir = s.Actor != null ? s.Actor.player : null;
                if (dir != null && dir.playableGraph.IsValid() && dir.playableGraph.GetRootPlayableCount() > 0)
                {
                    dir.playableGraph.GetRootPlayable(0).SetSpeed(0.0);
                    s.PausedDirector = true;
                }
            }
            catch { }
        }

        private static void ResumeDirectorIfPaused(ActivePhaseSession s)
        {
            if (s == null || !s.PausedDirector) return;
            s.PausedDirector = false;
            try
            {
                PlayableDirector dir = s.Actor != null ? s.Actor.player : null;
                if (dir != null && dir.playableGraph.IsValid() && dir.playableGraph.GetRootPlayableCount() > 0)
                {
                    dir.playableGraph.GetRootPlayable(0).SetSpeed(1.0);
                }
            }
            catch { }
        }

        private static global::BattleShowDirector GetActiveShowDirector()
        {
            try
            {
                BattleSceneController ctrl = BattleSceneController.inst;
                return ctrl != null ? ctrl.directorManager : null;
            }
            catch { return null; }
        }

        private static BattleFightData ReadFightData()
        {
            try
            {
                GameLogicManager logic = SimpleSingletonProvider<GameLogicManager>.inst;
                return logic != null && logic.fight != null ? logic.fight.battleFightData : null;
            }
            catch { return null; }
        }

        private static int ReadAttackerDice(BattleFightData fightData)
        {
            try
            {
                if (fightData == null || fightData.attackerInfo == null) return 0;
                return fightData.attackerInfo.Point;
            }
            catch { return 0; }
        }

        private static Color ParseHexColor(string hex, Color fallback)
        {
            if (string.IsNullOrEmpty(hex)) return fallback;
            string clean = hex.Trim().TrimStart('#');
            if (clean.Length != 6 && clean.Length != 8) return fallback;
            try
            {
                byte r = byte.Parse(clean.Substring(0, 2), NumberStyles.HexNumber, CultureInfo.InvariantCulture);
                byte g = byte.Parse(clean.Substring(2, 2), NumberStyles.HexNumber, CultureInfo.InvariantCulture);
                byte b = byte.Parse(clean.Substring(4, 2), NumberStyles.HexNumber, CultureInfo.InvariantCulture);
                byte a = clean.Length == 8 ? byte.Parse(clean.Substring(6, 2), NumberStyles.HexNumber, CultureInfo.InvariantCulture) : (byte)255;
                return new Color32(r, g, b, a);
            }
            catch { return fallback; }
        }

        internal static bool TryBindCustomUsmFile(object ctrl, string videoKey, string usmPath)
        {
            EnsureCriReflection();
            if (ctrl == null || _criPlayerProp == null || _criPlayerSetFileMethod == null) return false;
            try
            {
                FieldInfo keyField = ctrl.GetType().GetField("CurrentVideoKey", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
                keyField?.SetValue(ctrl, videoKey);

                object player = _criPlayerProp.GetValue(ctrl, null);
                if (player == null)
                {
                    _criPlayerManualInitMethod?.Invoke(ctrl, null);
                    player = _criPlayerProp.GetValue(ctrl, null);
                }
                if (player == null) return false;

                ParameterInfo[] ps = _criPlayerSetFileMethod.GetParameters();
                if (ps.Length == 2) _criPlayerSetFileMethod.Invoke(player, new object[] { null, usmPath });
                else if (ps.Length == 3) _criPlayerSetFileMethod.Invoke(player, new object[] { null, usmPath, null });
                else return false;
                return true;
            }
            catch (Exception ex)
            {
                Debug.LogWarning("[XingShu SkinVideo] 绑定自定义 USM 失败 (" + videoKey + "): " + ex.Message);
                return false;
            }
        }

        private static void EnsureCriReflection()
        {
            if (_criReflInit) return;
            _criReflInit = true;
            try
            {
                _criMaterialField = typeof(CriMovieManager).GetField("CriMaterial", BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic);
                _criCtrlType = typeof(CriManaMovieControllerForGGraph);
                _criTargetType = typeof(FManaMovieMaterialFGUIGraphTarget);
                _criCtrlMaterialProp = _criCtrlType.GetProperty("material", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
                _criCtrlTargetProp = _criCtrlType.GetProperty("Target", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
                _criCtrlMaxFrameDropProp = _criCtrlType.GetProperty("maxFrameDrop", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
                _criCtrlRenderModeField = _criCtrlType.GetField("renderMode", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
                _criCtrlManualSetupMethod = _criCtrlType.GetMethod("PlayerManualSetup", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
                _criPlayerManualInitMethod = _criCtrlType.GetMethod("PlayerManualInitialize", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
                _criPlayerProp = _criCtrlType.GetProperty("player", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);

                if (_criPlayerProp != null)
                {
                    Type pt = _criPlayerProp.PropertyType;
                    _criPlayerStopMethod = pt.GetMethod("Stop", BindingFlags.Instance | BindingFlags.Public, null, Type.EmptyTypes, null);
                    _criPlayerStartMethod = pt.GetMethod("Start", BindingFlags.Instance | BindingFlags.Public, null, Type.EmptyTypes, null);
                    _criPlayerPauseMethod = pt.GetMethod("Pause", BindingFlags.Instance | BindingFlags.Public, null, new[] { typeof(bool) }, null);
                    _criPlayerLoopMethod = pt.GetMethod("Loop", BindingFlags.Instance | BindingFlags.Public, null, new[] { typeof(bool) }, null);
                    _criPlayerSetVolumeMethod = pt.GetMethod("SetVolume", BindingFlags.Instance | BindingFlags.Public, null, new[] { typeof(float) }, null);
                    _criPlayerStatusPropGetter = pt.GetProperty("status", BindingFlags.Instance | BindingFlags.Public)?.GetGetMethod(true);
                    MethodInfo[] ms = pt.GetMethods(BindingFlags.Instance | BindingFlags.Public);
                    for (int i = 0; i < ms.Length; i++)
                    {
                        if (ms[i].Name == "SetFile" && ms[i].GetParameters().Length >= 2)
                        {
                            _criPlayerSetFileMethod = ms[i];
                            break;
                        }
                    }
                }
            }
            catch { }
        }
    }
}
