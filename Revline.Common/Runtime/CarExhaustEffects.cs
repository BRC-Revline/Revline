#if PLUGIN
using BepInEx;
using Reptile;
#endif
using System.Collections.Generic;
using UnityEngine;

namespace Revline.Common
{
    [DefaultExecutionOrder(100)]
    public sealed partial class CarExhaustEffects : MonoBehaviour
    {
        public bool FlameDebug = true;

        private sealed class ExhaustEmitter
        {
            public Transform Anchor;
            public Vector3 FlameOffset;
            public Transform SmokeAnchor;
            public GameObject BoostEffect;
            public Animation BoostAnimation;
            public SkinnedMeshRenderer BoostRenderer;
            public Material BoostMaterial;
            public int BoostFireTextureLevel = -1;
            public SkinnedMeshRenderer SparkRenderer;
            public Transform SparkRoot;
            public float BoostPulseTimer;
            public ParticleSystem Ring;
            public ParticleSystem IdleParticles;
            public bool IdleParticlesPlaying;
            public ParticleSystem Smoke;
            public Material SmokeMaterial;
            public ParticleSystem.Particle[] SmokeParticles;
            public Vector3 LastAnchorPosition;
            public Quaternion LastAnchorRotation;
            public bool HasLastAnchorPosition;

        }

        private const string MainBundleName = "revline-main";
        private const string BoostEffectAssetPath = "assets/revlinemain/exhausteffects/boosteffect.prefab";
        private const string DustCloudsAssetPath = "assets/revlinemain/exhausteffects/dustclouds.prefab";
        private const string BoostRingAssetPath = "assets/revlinemain/exhausteffects/sonicboomeffect.prefab";
        private const float BoostSparkDuration = 1f;
        private const float BoostRingSize = 0.3f;
        private const float BoostRingStartUnder = 0.1f;
        private const float BoostRingFireStart = 0.04f;
        private const float BoostRingFireTip = 1.3f;
        private const float BoostRingTravelExtra = 0.18f;
        private const float BoostRingShrinkStart = 0.5f;
        private const float BoostRingGone = 1f;
        private static readonly string[] FireTextureAssetPaths =
        {
            "assets/revlinemain/exhausteffects/firet1.png",
            "assets/revlinemain/exhausteffects/firet2.png",
            "assets/revlinemain/exhausteffects/firet3.png",
            "assets/revlinemain/exhausteffects/firet4.png",
            "assets/revlinemain/exhausteffects/firet5.png"
        };

        private static readonly Texture2D[] _fireTextures = new Texture2D[5];
        private static bool _fireTexturesLoadAttempted;
        private static AssetBundle _mainBundle;
        private static GameObject _boostEffectTemplate;
        private static GameObject _dustCloudsTemplate;
        private static GameObject _boostRingTemplate;
        private static bool _boostRingLoadAttempted;
        private static bool _sparkMaterialWarningLogged;
        private static bool _mainBundleLoadAttempted;

        private readonly List<ExhaustEmitter> _emitters = new List<ExhaustEmitter>();
        private DrivableCar _car;
        private bool _initialized;
        private float _flameIntensity;
        private float _smokeIntensity;
        private bool _damageSmokeSuppressed;
        private bool _darkSmokeActivePrevious;
        private float _readyBlend;
        private float _startRevSmokeBlend;
        private float _firstDriftReadySmokeBlend;
        private float _fireVisibility;
        private float _fireVisibilityCooldown;
        private int _lastBoostPulse;
        private int _lastReserveGainPulse;
        private int _lastPowerSlideMeterResetPulse;
        private float _reserveGainPulseTimer;
        private float _powerSlideMeterResetSuppressionTimer;
        private bool _lastHasFireActive;
        private bool _debugEffectsHidden;

        public void Initialize(DrivableCar car)
        {
            if (_initialized || car == null)
                return;

            _initialized = true;
            _car = car;
            LoadBrcExhaustTemplates();
            LoadFireTextures();
            BuildEmitters();
            _lastBoostPulse = _car.BoostPulse;
            _lastReserveGainPulse = _car.ReserveGainPulse;
            _lastPowerSlideMeterResetPulse = _car.PowerSlideMeterResetPulse;

        }

        private void OnDestroy()
        {
            for (var index = 0; index < _emitters.Count; index++)
            {
                var emitter = _emitters[index];
                if (emitter.BoostMaterial != null)
                    UnityEngine.Object.Destroy(emitter.BoostMaterial);
                if (emitter.SmokeMaterial != null)
                    UnityEngine.Object.Destroy(emitter.SmokeMaterial);
            }
        }

        private void LateUpdate()
        {
            if (!_initialized || _car == null || _car.Rigidbody == null)
                return;

            if (Core.Instance != null && Core.Instance.IsCorePaused && !CarController.KartGraffitiActive)
                return;

            var planarSpeed = Vector3.ProjectOnPlane(_car.Rigidbody.velocity, Vector3.up).magnitude;
            var animationReferenceSpeed = Mathf.Max(1f, Mathf.Max(_car.NormalMaximumSpeed, _car.FireSpeedTarget));
            var speedRatio = planarSpeed / animationReferenceSpeed;
            var groundedSmokeSpeed = _car.Grounded ? Mathf.Sqrt(Mathf.Clamp01(speedRatio)) : 0f;
            var smokeTurnLift = groundedSmokeSpeed * Mathf.Abs(_car.SteerAxis);
            var smokeRiseMultiplier = 1f + (groundedSmokeSpeed * 0.6f) + (smokeTurnLift * 0.25f);
            var debugToggles = (DrivableCar.RevlineDebugOptions || CarController.FreecamActive) && !CarController.TimeTrialActive;
            if (debugToggles && FlameDebug && Input.GetKeyDown(KeyCode.Alpha2))
            {
                _debugEffectsHidden = !_debugEffectsHidden;
                if (_debugEffectsHidden)
                    ClearEffects();
            }
            else if (!debugToggles || !FlameDebug)
            {
                _debugEffectsHidden = false;
            }

            var active = (_car.Driving && _car.InputEnabled) || _car.NetworkVisualStateActive;
            var fireScale = GetCTRFireSizeScale();

            if (_car.BoostPulse != _lastBoostPulse)
            {
                _lastBoostPulse = _car.BoostPulse;
                _fireVisibilityCooldown = 0f;
                if (_car.ExhaustFireLevel >= 3)
                    _fireVisibility = 1f;
            }

            if (_car.ReserveGainPulse != _lastReserveGainPulse)
            {
                _lastReserveGainPulse = _car.ReserveGainPulse;
                _reserveGainPulseTimer = 0.24f;
                if (active && !_debugEffectsHidden)
                    TriggerBoostPulseEffects();
            }

            if (_car.PowerSlideMeterResetPulse != _lastPowerSlideMeterResetPulse)
            {
                _lastPowerSlideMeterResetPulse = _car.PowerSlideMeterResetPulse;
                ClearStaleSmoke();
                _powerSlideMeterResetSuppressionTimer = 0.12f;
            }

            _reserveGainPulseTimer = Mathf.Max(0f, _reserveGainPulseTimer - Time.deltaTime);
            _powerSlideMeterResetSuppressionTimer = Mathf.Max(0f, _powerSlideMeterResetSuppressionTimer - Time.deltaTime);

            _fireVisibilityCooldown = Mathf.Max(0f, _fireVisibilityCooldown - Time.deltaTime);

            var targetFlame = active && !_debugEffectsHidden && fireScale > 0f && (_car.ReserveAmount > 0f || _car.Boosting) ? 1f : 0f;
            var flameResponse = targetFlame > _flameIntensity ? 28f : 7f;
            _flameIntensity = Mathf.Lerp(_flameIntensity, targetFlame, 1f - Mathf.Exp(-flameResponse * Time.deltaTime));

            var targetVisibility = targetFlame > 0f && _fireVisibilityCooldown <= 0f ? 1f : 0f;
            var visibilityResponse = targetVisibility > _fireVisibility ? 30f : 7f;
            _fireVisibility = Mathf.Lerp(_fireVisibility, targetVisibility, 1f - Mathf.Exp(-visibilityResponse * Time.deltaTime));

            var smokeActive = active && !_debugEffectsHidden && !_car.Damaged;
            if (_car.Damaged)
            {
                if (!_damageSmokeSuppressed)
                {
                    foreach (var emitter in _emitters)
                    {
                        if (emitter.Smoke != null)
                            emitter.Smoke.Clear(true);
                    }
                    _damageSmokeSuppressed = true;
                }
                _smokeIntensity = 0f;
                _readyBlend = 0f;
            }
            else
            {
                _damageSmokeSuppressed = false;
            }

            var powerSlideCharging = smokeActive && _car.PowerSliding && _car.PowerSlideBoostMeterActive;
            var startRevving = smokeActive && _car.TimeTrialRevving;
            var hasFire = active && !_debugEffectsHidden && _car.ExhaustFireLevel > 0;
            var smokeBlockingFire = hasFire && !(_car.DJMaskAkuAkuActive && _car.ReserveAmount <= 0f && !_car.Boosting);
            var charge = Mathf.Clamp01(_car.PowerSlideBoostCharge);
            var targetSmoke = smokeActive ? (powerSlideCharging ? Mathf.Lerp(0.6f, 1f, charge) : startRevving ? Mathf.Lerp(0.55f, 0.9f, _car.TimeTrialRevCharge) : 0.2f) : 0f;
            var powerSlideDarkSmokeActive = powerSlideCharging && _car.PowerSlideBoostReady;
            if (smokeBlockingFire && !_lastHasFireActive && !powerSlideDarkSmokeActive)
            {
                ClearStaleSmoke();
                _smokeIntensity = 0f;
            }

            _lastHasFireActive = smokeBlockingFire;
            var startRevSmokeTarget = startRevving ? 1f : 0f;
            var startRevSmokeResponse = startRevSmokeTarget > _startRevSmokeBlend ? 21f : 15f;
            _startRevSmokeBlend = Mathf.Lerp(_startRevSmokeBlend, startRevSmokeTarget, 1f - Mathf.Exp(-startRevSmokeResponse * Time.deltaTime));
            if (_startRevSmokeBlend < 0.002f)
                _startRevSmokeBlend = 0f;
            else if (_startRevSmokeBlend > 0.998f)
                _startRevSmokeBlend = 1f;

            var powerSlideReadySmoke = powerSlideCharging && _car.PowerSlideBoostReady;
            var firstDriftReadySmoke = powerSlideReadySmoke && _car.PowerSlideBoostCount == 0;
            var firstDriftReadyTarget = firstDriftReadySmoke ? 1f : 0f;
            var firstDriftReadyResponse = firstDriftReadyTarget > _firstDriftReadySmokeBlend ? 26f : 36f;
            _firstDriftReadySmokeBlend = Mathf.Lerp(_firstDriftReadySmokeBlend, firstDriftReadyTarget, 1f - Mathf.Exp(-firstDriftReadyResponse * Time.deltaTime));
            if (_firstDriftReadySmokeBlend < 0.002f)
                _firstDriftReadySmokeBlend = 0f;
            else if (_firstDriftReadySmokeBlend > 0.998f)
                _firstDriftReadySmokeBlend = 1f;

            var darkSmokeActive = powerSlideDarkSmokeActive || startRevving;
            if (darkSmokeActive != _darkSmokeActivePrevious)
            {
                var startLineBlendTransition = !powerSlideDarkSmokeActive && (_startRevSmokeBlend > 0f || startRevving);
                var firstDriftBlendTransition = firstDriftReadySmoke || _firstDriftReadySmokeBlend > 0f;
                var exitingToFire = !darkSmokeActive && smokeBlockingFire;
                if (exitingToFire)
                {
                    ClearStaleSmoke();
                    _smokeIntensity = 0f;
                }
                else if (!startLineBlendTransition && !firstDriftBlendTransition)
                {
                    RecolorSmokeParticles(darkSmokeActive);
                }
                _darkSmokeActivePrevious = darkSmokeActive;
            }
            if (!powerSlideDarkSmokeActive && (_startRevSmokeBlend > 0f || startRevving))
            {
                if (smokeBlockingFire)
                    RecolorSmokeParticles(true);
                else
                    RecolorSmokeParticles(_startRevSmokeBlend);
            }
            else if (firstDriftReadySmoke)
                RecolorSmokeParticles(_firstDriftReadySmokeBlend);

            if (smokeBlockingFire && !powerSlideReadySmoke)
                targetSmoke = 0f;
            _smokeIntensity = Mathf.Lerp(_smokeIntensity, targetSmoke, 1f - Mathf.Exp(-11f * Time.deltaTime));
            var targetReady = firstDriftReadySmoke ? _firstDriftReadySmokeBlend : powerSlideDarkSmokeActive ? 1f : _startRevSmokeBlend;
            var readyResponse = firstDriftReadySmoke ? 48f : powerSlideDarkSmokeActive ? 20f : 20f;
            _readyBlend = Mathf.Lerp(_readyBlend, targetReady, 1f - Mathf.Exp(-readyResponse * Time.deltaTime));

            UpdateBRCFlameEffects(fireScale);
            UpdateBRCSmokeEffects(smokeRiseMultiplier, groundedSmokeSpeed);
        }


        private void ClearEffects()
        {
            foreach (var emitter in _emitters)
            {
                if (emitter.BoostRenderer != null)
                    emitter.BoostRenderer.enabled = false;
                StopBoostPulse(emitter);
                if (emitter.Ring != null)
                    emitter.Ring.Clear(true);
                if (emitter.IdleParticles != null)
                {
                    emitter.IdleParticles.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
                    emitter.IdleParticlesPlaying = false;
                }
                if (emitter.Smoke != null)
                    emitter.Smoke.Clear(true);
            }

            _flameIntensity = 0f;
            _smokeIntensity = 0f;
            _readyBlend = 0f;
            _startRevSmokeBlend = 0f;
            _firstDriftReadySmokeBlend = 0f;
            _darkSmokeActivePrevious = false;
            _lastHasFireActive = false;
            _fireVisibility = 0f;
            _reserveGainPulseTimer = 0f;

        }


    }
}
