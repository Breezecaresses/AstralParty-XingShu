using System;
using System.Collections.Generic;
using Core.Unit;
using UnityEngine;

namespace XingShuRuntime.SkinEngine
{
    /// <summary>
    /// Native, zero-shader-stripping, object-pooled dynamic VFX director for SkinEngine (PC &amp; Android IL2CPP safe).
    /// Zero GameObject create/destroy churn on battle enter, attack bursts, or battle exit:
    /// 1. Ambient battle/board emitters (drifting sakura petals, rising sword-spirit wisps, rotating ground seal ring)
    ///    are pooled across battles via SetActive(false/true) instead of Destroy/Recreate.
    /// 2. Frame-accurate HitCue bursts (iaido flash, crescent slash arc, X-cross burst, radial petal scatter)
    ///    recycle SpriteRenderers from an internal pool.
    /// </summary>
    internal sealed class SkinVfxDirector : IDisposable
    {
        private sealed class OneShotVfx
        {
            public GameObject Go;
            public SpriteRenderer Sr;
            public Vector3 StartPos;
            public Vector3 Velocity;
            public Vector3 BaseScale;
            public float StartRotDeg;
            public float SpinDegPerSec;
            public float Elapsed;
            public float Duration;
            public float BaseAlpha;
            public bool IsPetalBurst;
            public float SwayPhase;
        }

        private sealed class AmbientParticle
        {
            public GameObject Go;
            public SpriteRenderer Sr;
            public float Phase;
            public float Speed;
            public float RadiusX;
            public float RadiusY;
            public float BaseScale;
            public float SpinSpeed;
            public float TumbleSpeed;
        }

        private sealed class AmbientEmitter
        {
            public int SkinId;
            public int AnchorId;
            public Transform AnchorTransform;
            public SpriteRenderer AnchorSr;
            public SkinAmbientVfxRule Rule;
            public bool IsBattle;
            public bool Hidden;
            public GameObject RootGo;
            public readonly List<AmbientParticle> Particles = new List<AmbientParticle>(24);
            public float LastSeenTime;
        }

        private const int MaxOneShotCount = 56;
        private readonly SkinRegistry _registry;
        private readonly SkinAssetCache _cache;
        private readonly System.Random _rng = new System.Random();

        private readonly List<OneShotVfx> _oneShots = new List<OneShotVfx>(32);
        private readonly Stack<SpriteRenderer> _oneShotPool = new Stack<SpriteRenderer>(32);
        private readonly Dictionary<string, AmbientEmitter> _emitters = new Dictionary<string, AmbientEmitter>(StringComparer.Ordinal);
        private readonly List<string> _pruneEmitterKeys = new List<string>(8);

        public SkinVfxDirector(SkinRegistry registry, SkinAssetCache cache)
        {
            _registry = registry;
            _cache = cache;
        }

        public void SpawnCueVfx(
            SkinHitCue cue,
            BattleActor attacker,
            BattleActor victim,
            SpriteRenderer fallbackSr)
        {
            if (cue == null) return;
            if (string.IsNullOrEmpty(cue.VfxPath) && string.IsNullOrEmpty(cue.VfxBurstPath)) return;

            SpriteRenderer atkSr = attacker != null && attacker.actorRenderer != null
                ? attacker.actorRenderer.GetComponentInChildren<SpriteRenderer>()
                : fallbackSr;
            SpriteRenderer vicSr = victim != null && victim.actorRenderer != null
                ? victim.actorRenderer.GetComponentInChildren<SpriteRenderer>()
                : null;
            SpriteRenderer refSr = atkSr != null ? atkSr : (vicSr != null ? vicSr : fallbackSr);
            if (refSr == null) return;

            Vector3 atkPos = atkSr != null ? atkSr.transform.position : refSr.transform.position;
            Vector3 vicPos = vicSr != null ? vicSr.transform.position : (atkPos + new Vector3(3.2f, 0f, 0f));

            // Determine attack direction (+1 = attacking right, -1 = attacking left)
            float dirX = (vicSr != null && Math.Abs(vicPos.x - atkPos.x) > 0.05f)
                ? (vicPos.x >= atkPos.x ? 1f : -1f)
                : (refSr.transform.lossyScale.x < 0f ? 1f : -1f);

            Vector3 origin;
            if (string.Equals(cue.VfxTarget, "victim", StringComparison.OrdinalIgnoreCase))
            {
                origin = vicPos;
            }
            else if (string.Equals(cue.VfxTarget, "between", StringComparison.OrdinalIgnoreCase))
            {
                origin = Vector3.Lerp(atkPos, vicPos, 0.58f);
            }
            else
            {
                origin = atkPos;
            }

            Vector3 worldPos = origin + new Vector3(cue.VfxOffsetX * dirX, cue.VfxOffsetY, -0.05f);
            Vector3 vel = new Vector3(cue.VfxMoveX * dirX, cue.VfxMoveY, 0f) / Math.Max(0.06f, cue.VfxDuration);

            if (!string.IsNullOrEmpty(cue.VfxPath))
            {
                Sprite sp = _cache.GetOrLoadVfxSprite(cue.VfxPath);
                if (sp != null)
                {
                    float flipSign = dirX >= 0f ? -1f : 1f;
                    SpawnOneShot(
                        sp,
                        worldPos,
                        vel,
                        new Vector3(cue.VfxScale * flipSign, cue.VfxScale, 1f),
                        0f,
                        cue.VfxSpinDeg * dirX,
                        cue.VfxDuration,
                        0.98f,
                        refSr.sortingLayerID,
                        refSr.sortingOrder + 8,
                        isPetalBurst: false);
                }
            }

            if (!string.IsNullOrEmpty(cue.VfxBurstPath) && cue.VfxBurstCount > 0)
            {
                Sprite bsp = _cache.GetOrLoadVfxSprite(cue.VfxBurstPath);
                if (bsp != null)
                {
                    int n = Math.Min(24, cue.VfxBurstCount);
                    for (int i = 0; i < n; i++)
                    {
                        float ang = (float)(i * (2.0 * Math.PI / n) + (_rng.NextDouble() - 0.5) * 0.45);
                        float spd = 1.8f + (float)_rng.NextDouble() * 3.4f;
                        Vector3 bv = new Vector3(
                            Mathf.Cos(ang) * spd + dirX * 0.8f,
                            Mathf.Sin(ang) * spd * 0.85f + 0.6f,
                            0f);
                        float sc = 0.24f + (float)_rng.NextDouble() * 0.22f;
                        float dur = 0.52f + (float)_rng.NextDouble() * 0.42f;
                        SpawnOneShot(
                            bsp,
                            worldPos + new Vector3(0f, 0.35f, -0.06f),
                            bv,
                            new Vector3(sc, sc, 1f),
                            (float)(_rng.NextDouble() * 360.0),
                            (float)((_rng.NextDouble() - 0.5) * 420.0),
                            dur,
                            0.95f,
                            refSr.sortingLayerID,
                            refSr.sortingOrder + 9,
                            isPetalBurst: true);
                    }
                }
            }
        }

        public void SyncAmbientForActor(int skinId, int anchorId, Transform anchorTransform, SpriteRenderer anchorSr, bool isBattle)
        {
            if (_registry.AmbientVfxCount == 0 || anchorTransform == null || anchorSr == null) return;
            IReadOnlyList<SkinAmbientVfxRule> rules = _registry.GetAmbientVfxsForSkin(skinId);
            if (rules == null || rules.Count == 0) return;

            float now = Time.unscaledTime;
            for (int i = 0; i < rules.Count; i++)
            {
                SkinAmbientVfxRule rule = rules[i];
                if (rule == null) continue;
                bool scopeMatch = string.Equals(rule.Scope, "both", StringComparison.OrdinalIgnoreCase)
                    || (isBattle && string.Equals(rule.Scope, "battle", StringComparison.OrdinalIgnoreCase))
                    || (!isBattle && string.Equals(rule.Scope, "board", StringComparison.OrdinalIgnoreCase));
                if (!scopeMatch) continue;

                // Battle emitters are pooled per (skinId, ruleIndex) so entering/exiting battles creates ZERO GameObjects!
                string key = isBattle
                    ? ("B:" + skinId.ToString() + ":" + i.ToString())
                    : ("W:" + anchorId.ToString() + ":" + i.ToString());

                if (_emitters.TryGetValue(key, out AmbientEmitter existing))
                {
                    if (existing.RootGo == null)
                    {
                        _emitters.Remove(key);
                    }
                    else
                    {
                        existing.AnchorId = anchorId;
                        existing.AnchorTransform = anchorTransform;
                        existing.AnchorSr = anchorSr;
                        existing.LastSeenTime = now;
                        if (existing.Hidden)
                        {
                            existing.Hidden = false;
                            existing.RootGo.SetActive(true);
                        }
                        continue;
                    }
                }

                Sprite sp = _cache.GetOrLoadVfxSprite(rule.FullPath);
                if (sp == null) continue;

                AmbientEmitter em = CreateAmbientEmitter(skinId, anchorId, anchorTransform, anchorSr, rule, sp, isBattle, now);
                if (em != null)
                {
                    _emitters[key] = em;
                }
            }
        }

        /// <summary>
        /// Immediately hides pooled battle emitters &amp; active one-shots without destroying GameObjects (0 GC stutter on battle exit).
        /// </summary>
        public void HideBattleEmitters()
        {
            for (int i = _oneShots.Count - 1; i >= 0; i--)
            {
                RecycleOneShot(_oneShots[i].Sr);
            }
            _oneShots.Clear();

            foreach (var kv in _emitters)
            {
                AmbientEmitter em = kv.Value;
                if (em != null && em.IsBattle && !em.Hidden && em.RootGo != null)
                {
                    em.Hidden = true;
                    em.AnchorTransform = null;
                    em.AnchorSr = null;
                    em.RootGo.SetActive(false);
                }
            }
        }

        public void Tick(float unscaledDt)
        {
            float dt = Mathf.Clamp(unscaledDt, 0f, 0.08f);
            TickOneShots(dt);
            TickAmbientEmitters(dt);
        }

        public void ClearAll()
        {
            for (int i = _oneShots.Count - 1; i >= 0; i--)
            {
                if (_oneShots[i].Go != null) UnityEngine.Object.Destroy(_oneShots[i].Go);
            }
            _oneShots.Clear();

            while (_oneShotPool.Count > 0)
            {
                SpriteRenderer sr = _oneShotPool.Pop();
                if (sr != null && sr.gameObject != null) UnityEngine.Object.Destroy(sr.gameObject);
            }

            foreach (var kv in _emitters)
            {
                DestroyEmitter(kv.Value);
            }
            _emitters.Clear();
        }

        public void Dispose()
        {
            ClearAll();
        }

        private SpriteRenderer AcquireOneShotRenderer()
        {
            while (_oneShotPool.Count > 0)
            {
                SpriteRenderer pooled = _oneShotPool.Pop();
                if (pooled != null && pooled.gameObject != null)
                {
                    pooled.gameObject.SetActive(true);
                    return pooled;
                }
            }
            var go = new GameObject("XS_SkinVfx_OneShot");
            return go.AddComponent<SpriteRenderer>();
        }

        private void RecycleOneShot(SpriteRenderer sr)
        {
            if (sr == null || sr.gameObject == null) return;
            sr.sprite = null;
            sr.gameObject.SetActive(false);
            if (_oneShotPool.Count < MaxOneShotCount)
            {
                _oneShotPool.Push(sr);
            }
            else
            {
                UnityEngine.Object.Destroy(sr.gameObject);
            }
        }

        private void SpawnOneShot(
            Sprite sp,
            Vector3 startPos,
            Vector3 velocity,
            Vector3 baseScale,
            float startRotDeg,
            float spinDegPerSec,
            float duration,
            float alpha,
            int sortingLayerId,
            int sortingOrder,
            bool isPetalBurst)
        {
            while (_oneShots.Count >= MaxOneShotCount)
            {
                RecycleOneShot(_oneShots[0].Sr);
                _oneShots.RemoveAt(0);
            }

            SpriteRenderer sr = AcquireOneShotRenderer();
            GameObject go = sr.gameObject;
            go.transform.position = startPos;
            go.transform.rotation = Quaternion.Euler(0f, 0f, startRotDeg);
            go.transform.localScale = baseScale;

            sr.sprite = sp;
            sr.sortingLayerID = sortingLayerId;
            sr.sortingOrder = sortingOrder;
            sr.color = new Color(1f, 1f, 1f, alpha);

            _oneShots.Add(new OneShotVfx
            {
                Go = go,
                Sr = sr,
                StartPos = startPos,
                Velocity = velocity,
                BaseScale = baseScale,
                StartRotDeg = startRotDeg,
                SpinDegPerSec = spinDegPerSec,
                Elapsed = 0f,
                Duration = Math.Max(0.06f, duration),
                BaseAlpha = alpha,
                IsPetalBurst = isPetalBurst,
                SwayPhase = (float)(_rng.NextDouble() * Math.PI * 2.0),
            });
        }

        private void TickOneShots(float dt)
        {
            for (int i = _oneShots.Count - 1; i >= 0; i--)
            {
                OneShotVfx fx = _oneShots[i];
                if (fx.Go == null || fx.Sr == null)
                {
                    _oneShots.RemoveAt(i);
                    continue;
                }

                fx.Elapsed += dt;
                float u = fx.Elapsed / fx.Duration;
                if (u >= 1f)
                {
                    RecycleOneShot(fx.Sr);
                    _oneShots.RemoveAt(i);
                    continue;
                }

                if (fx.IsPetalBurst)
                {
                    float easeOut = 1f - (1f - u) * (1f - u);
                    Vector3 pos = fx.StartPos + fx.Velocity * (easeOut * fx.Duration * 0.55f);
                    pos.y -= 1.35f * u * u;
                    pos.x += Mathf.Sin(u * 10f + fx.SwayPhase) * 0.14f;
                    fx.Go.transform.position = pos;
                    float flip = 0.35f + 0.65f * Mathf.Abs(Mathf.Cos(u * 7f + fx.SwayPhase));
                    fx.Go.transform.localScale = new Vector3(fx.BaseScale.x * flip, fx.BaseScale.y, 1f);
                    fx.Go.transform.rotation = Quaternion.Euler(0f, 0f, fx.StartRotDeg + fx.SpinDegPerSec * fx.Elapsed);
                    float a = u > 0.65f ? (1f - (u - 0.65f) / 0.35f) : 1f;
                    fx.Sr.color = new Color(1f, 1f, 1f, fx.BaseAlpha * Mathf.Clamp01(a));
                }
                else
                {
                    float pop = u < 0.18f
                        ? Mathf.Lerp(0.45f, 1.12f, u / 0.18f)
                        : Mathf.Lerp(1.12f, 1.24f, (u - 0.18f) / 0.82f);
                    float easeMove = 1f - (1f - u) * (1f - u);
                    fx.Go.transform.position = fx.StartPos + fx.Velocity * (easeMove * fx.Duration);
                    fx.Go.transform.localScale = new Vector3(fx.BaseScale.x * pop, fx.BaseScale.y * pop, 1f);
                    fx.Go.transform.rotation = Quaternion.Euler(0f, 0f, fx.StartRotDeg + fx.SpinDegPerSec * easeMove * fx.Duration);
                    float fadeIn = u < 0.10f ? (u / 0.10f) : 1f;
                    float fadeOut = u > 0.50f ? (1f - (u - 0.50f) / 0.50f) : 1f;
                    fx.Sr.color = new Color(1f, 1f, 1f, fx.BaseAlpha * Mathf.Clamp01(fadeIn * fadeOut));
                }
            }
        }

        private AmbientEmitter CreateAmbientEmitter(
            int skinId,
            int anchorId,
            Transform anchorTransform,
            SpriteRenderer anchorSr,
            SkinAmbientVfxRule rule,
            Sprite sp,
            bool isBattle,
            float now)
        {
            var root = new GameObject("XS_SkinAmbient_" + rule.Mode);
            var em = new AmbientEmitter
            {
                SkinId = skinId,
                AnchorId = anchorId,
                AnchorTransform = anchorTransform,
                AnchorSr = anchorSr,
                Rule = rule,
                IsBattle = isBattle,
                Hidden = false,
                RootGo = root,
                LastSeenTime = now,
            };

            int count = string.Equals(rule.Mode, "ring", StringComparison.OrdinalIgnoreCase) ? 1 : rule.Count;
            for (int i = 0; i < count; i++)
            {
                var pGo = new GameObject("P_" + i);
                pGo.transform.SetParent(root.transform, false);
                var pSr = pGo.AddComponent<SpriteRenderer>();
                pSr.sprite = sp;
                pSr.sortingLayerID = anchorSr.sortingLayerID;
                pSr.sortingOrder = anchorSr.sortingOrder + rule.SortingOffset;

                float phase = (float)(i / (double)Math.Max(1, count) + _rng.NextDouble() * 0.18) % 1f;
                em.Particles.Add(new AmbientParticle
                {
                    Go = pGo,
                    Sr = pSr,
                    Phase = phase,
                    Speed = rule.Speed * (0.78f + (float)_rng.NextDouble() * 0.48f),
                    RadiusX = (float)(_rng.NextDouble() * 2.0 - 1.0),
                    RadiusY = (float)(_rng.NextDouble() * 2.0 - 1.0),
                    BaseScale = rule.Scale * (0.72f + (float)_rng.NextDouble() * 0.52f),
                    SpinSpeed = (float)((_rng.NextDouble() - 0.5) * 140.0),
                    TumbleSpeed = 2.5f + (float)_rng.NextDouble() * 3.5f,
                });
            }
            return em;
        }

        private void TickAmbientEmitters(float dt)
        {
            if (_emitters.Count == 0) return;
            float now = Time.unscaledTime;
            _pruneEmitterKeys.Clear();

            foreach (var kv in _emitters)
            {
                AmbientEmitter em = kv.Value;
                if (em.RootGo == null)
                {
                    _pruneEmitterKeys.Add(kv.Key);
                    continue;
                }
                if (em.Hidden) continue;

                if (em.AnchorTransform == null || em.AnchorSr == null || !em.AnchorSr.gameObject.activeInHierarchy
                    || (now - em.LastSeenTime) > 0.65f)
                {
                    if (em.IsBattle)
                    {
                        // Pool battle emitters instead of destroying 28 GameObjects between fights!
                        em.Hidden = true;
                        em.AnchorTransform = null;
                        em.AnchorSr = null;
                        em.RootGo.SetActive(false);
                    }
                    else
                    {
                        _pruneEmitterKeys.Add(kv.Key);
                    }
                    continue;
                }

                Vector3 center = em.AnchorTransform.position;
                int layerId = em.AnchorSr.sortingLayerID;
                int baseOrder = em.AnchorSr.sortingOrder + em.Rule.SortingOffset;
                string mode = em.Rule.Mode;
                float alphaMax = em.Rule.Alpha;

                if (string.Equals(mode, "ring", StringComparison.OrdinalIgnoreCase))
                {
                    if (em.Particles.Count > 0)
                    {
                        AmbientParticle p = em.Particles[0];
                        p.Phase = (p.Phase + dt * 0.14f * em.Rule.Speed) % 1f;
                        float pulse = 1.0f + 0.06f * Mathf.Sin(now * 2.6f);
                        p.Go.transform.position = center + new Vector3(0f, 0.12f, 0.05f);
                        p.Go.transform.rotation = Quaternion.Euler(0f, 0f, now * 22f * em.Rule.Speed);
                        p.Go.transform.localScale = new Vector3(em.Rule.Scale * pulse, em.Rule.Scale * 0.38f * pulse, 1f);
                        p.Sr.sortingLayerID = layerId;
                        p.Sr.sortingOrder = baseOrder;
                        p.Sr.color = new Color(1f, 1f, 1f, alphaMax * (0.72f + 0.28f * Mathf.Sin(now * 2.1f)));
                    }
                    continue;
                }

                if (string.Equals(mode, "petals", StringComparison.OrdinalIgnoreCase))
                {
                    float spanX = em.IsBattle ? 6.8f : 1.5f;
                    float spanY = em.IsBattle ? 4.4f : 1.8f;
                    for (int i = 0; i < em.Particles.Count; i++)
                    {
                        AmbientParticle p = em.Particles[i];
                        p.Phase = (p.Phase + dt * 0.15f * p.Speed) % 1f;
                        float t = p.Phase;
                        float x = center.x + p.RadiusX * spanX + (0.5f - t) * spanX * 0.42f + Mathf.Sin(now * 1.9f + i * 1.7f) * 0.35f;
                        float y = center.y + (em.IsBattle ? 2.4f : 1.2f) - t * spanY + Mathf.Cos(now * 1.4f + i) * 0.12f;
                        p.Go.transform.position = new Vector3(x, y, center.z - 0.04f);
                        p.Go.transform.rotation = Quaternion.Euler(0f, 0f, now * p.SpinSpeed + i * 47f);
                        float flip = 0.32f + 0.68f * Mathf.Abs(Mathf.Cos(now * p.TumbleSpeed + i * 2.3f));
                        p.Go.transform.localScale = new Vector3(p.BaseScale * flip, p.BaseScale, 1f);
                        p.Sr.sortingLayerID = layerId;
                        p.Sr.sortingOrder = baseOrder;
                        float fade = Mathf.Sin(t * Mathf.PI);
                        p.Sr.color = new Color(1f, 1f, 1f, alphaMax * Mathf.Clamp01(fade * 1.35f));
                    }
                    continue;
                }

                float orbW = em.IsBattle ? 1.85f : 0.78f;
                float orbH = em.IsBattle ? 2.65f : 1.35f;
                for (int i = 0; i < em.Particles.Count; i++)
                {
                    AmbientParticle p = em.Particles[i];
                    p.Phase = (p.Phase + dt * 0.28f * p.Speed) % 1f;
                    float t = p.Phase;
                    float swirlAng = t * Mathf.PI * 2.2f + i * 2.1f;
                    float x = center.x + Mathf.Cos(swirlAng) * orbW * (0.45f + 0.55f * Mathf.Abs(p.RadiusX));
                    float y = center.y + 0.15f + t * orbH;
                    float sc = p.BaseScale * (0.55f + 0.65f * Mathf.Sin(t * Mathf.PI));
                    p.Go.transform.position = new Vector3(x, y, center.z - 0.03f);
                    p.Go.transform.rotation = Quaternion.identity;
                    p.Go.transform.localScale = new Vector3(sc, sc * (1.0f + 0.16f * Mathf.Sin(now * 5f + i)), 1f);
                    p.Sr.sortingLayerID = layerId;
                    p.Sr.sortingOrder = baseOrder;
                    float fade = Mathf.Sin(t * Mathf.PI);
                    p.Sr.color = new Color(1f, 1f, 1f, alphaMax * Mathf.Clamp01(fade * 1.25f));
                }
            }

            for (int i = 0; i < _pruneEmitterKeys.Count; i++)
            {
                string key = _pruneEmitterKeys[i];
                if (_emitters.TryGetValue(key, out AmbientEmitter dead))
                {
                    DestroyEmitter(dead);
                    _emitters.Remove(key);
                }
            }
        }

        private static void DestroyEmitter(AmbientEmitter em)
        {
            if (em != null && em.RootGo != null)
            {
                UnityEngine.Object.Destroy(em.RootGo);
                em.RootGo = null;
            }
            em?.Particles.Clear();
        }
    }
}
