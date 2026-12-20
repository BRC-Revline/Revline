#if PLUGIN
using DG.Tweening;
using Rewired;
#endif
using Reptile;
using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using Unity.Collections;
using UnityEngine;
using UnityEngine.Video;
using UnityEngine.SceneManagement;

namespace Revline.Common
{
    public partial class DrivableCar : MonoBehaviour
    {
        public const float ShieldBreakDuration = 0.24f;
        public enum DJMaskConsumeReason
        {
            Hit,
            Manual,
            DeathPlane,
            Expired
        }

        public event Action<DrivableCar> OnShieldConsumed;
        public event Action<DrivableCar, DJMaskConsumeReason> OnDJMaskConsumed;
        public event Action<DrivableCar> OnDJMaskHitBlocked;
        public event Func<DrivableCar, Collider, bool> OnIncomingDamageTrigger;
        public static Func<Transform, bool> IgnoreDamageTrigger;
        private bool _shieldActive;
        private bool _djMaskInvincibilityActive;
        private bool _djMaskAkuAkuActive;
        public bool ShieldActive => _shieldActive;
        public bool DJMaskInvincibilityActive => _djMaskInvincibilityActive;
        public bool DJMaskAkuAkuActive => _djMaskInvincibilityActive && _djMaskAkuAkuActive;
        public bool DamageInvincibilityActive => _damageInvincibilityTimer > 0f || _damageState != DamageState.None;

        public void ActivateShield()
        {
            if (_djMaskInvincibilityActive)
                return;
            _shieldActive = true;
        }

        public void ClearShield()
        {
            _shieldActive = false;
        }

        public void ActivateDJMaskInvincibility(bool akuAkuMode = false)
        {
            if (_shieldActive)
                return;
            _djMaskInvincibilityActive = true;
            _djMaskAkuAkuActive = akuAkuMode;
        }

        public void ClearDJMaskInvincibility()
        {
            _djMaskInvincibilityActive = false;
            _djMaskAkuAkuActive = false;
            RestoreFireVisualAfterDJMask();
        }

        public bool ForceConsumeDJMaskFromHazard()
        {
            if (!_djMaskInvincibilityActive)
                return false;
            _djMaskInvincibilityActive = false;
            _djMaskAkuAkuActive = false;
            RestoreFireVisualAfterDJMask();
            OnDJMaskConsumed?.Invoke(this, DJMaskConsumeReason.Hit);
            return true;
        }

        public bool ExpireDJMask()
        {
            return TryConsumeDJMask(DJMaskConsumeReason.Expired);
        }

        public bool TryDeactivateDefensiveItem()
        {
            if (_djMaskInvincibilityActive)
            {
                if (_djMaskAkuAkuActive)
                    return false;
                return TryConsumeDJMask(DJMaskConsumeReason.Manual);
            }
            return TryConsumeShield(false);
        }

        private bool TryConsumeDJMask(DJMaskConsumeReason reason = DJMaskConsumeReason.Hit)
        {
            if (!_djMaskInvincibilityActive)
                return false;

            if (_djMaskAkuAkuActive && reason == DJMaskConsumeReason.Hit)
            {
                OnDJMaskHitBlocked?.Invoke(this);
                return true;
            }
            if (_djMaskAkuAkuActive && reason == DJMaskConsumeReason.Manual)
                return false;

            _djMaskInvincibilityActive = false;
            _djMaskAkuAkuActive = false;
            RestoreFireVisualAfterDJMask();
            if (reason == DJMaskConsumeReason.Hit)
                _damageInvincibilityTimer = Mathf.Max(_damageInvincibilityTimer, ShieldBreakDuration);
            OnDJMaskConsumed?.Invoke(this, reason);
            return true;
        }

        private bool TryConsumeShield(bool grantDamageInvincibility = true)
        {
            if (!_shieldActive)
                return false;

            _shieldActive = false;
            if (grantDamageInvincibility)
            {
                _damageInvincibilityTimer = Mathf.Max(_damageInvincibilityTimer, ShieldBreakDuration);
                RevlineChallenges.Complete(this, RevlineChallenges.Denied);
            }
            OnShieldConsumed?.Invoke(this);
            return true;

        }

        private bool TryConsumeDefensiveItem(bool grantDamageInvincibility = true)
        {
            if (_djMaskInvincibilityActive)
                return TryConsumeDJMask(grantDamageInvincibility ? DJMaskConsumeReason.Hit : DJMaskConsumeReason.Manual);
            return TryConsumeShield(grantDamageInvincibility);
        }

        private int GetDamageTriggerType(Transform candidate, out Transform damageTrigger)
        {
            damageTrigger = null;
            var hazard = TrackToolboxLookup.Get(candidate).Hazard;
            if (hazard != null)
            {
                damageTrigger = hazard.transform;
                return (int)hazard.Type;
            }
            while (candidate != null)
            {
                var name = TrackToolboxLookup.NameOf(candidate);
                if (NormalizedNameEquals(name, "spinouttrigger"))
                {
                    damageTrigger = candidate;
                    return 1;
                }
                if (NormalizedNameEquals(name, "squashtrigger") || NormalizedNameEquals(name, "squishtrigger"))
                {
                    damageTrigger = candidate;
                    return 2;
                }
                if (NormalizedNameEquals(name, "tumbletrigger"))
                {
                    damageTrigger = candidate;
                    return 3;
                }
                candidate = candidate.parent;
            }
            return 0;
        }
        private static bool NormalizedNameEquals(string name, string target)
        {
            var targetIndex = 0;
            for (var i = 0; i < name.Length; i++)
            {
                var c = name[i];
                if (c == ' ' || c == '_' || c == '-')
                    continue;
                if (targetIndex >= target.Length)
                    return false;
                if (char.ToLowerInvariant(c) != target[targetIndex])
                    return false;
                targetIndex++;
            }
            return targetIndex == target.Length;
        }
        private static bool NormalizedNameStartsWith(string name, string prefix)
        {
            var prefixIndex = 0;
            for (var i = 0; i < name.Length && prefixIndex < prefix.Length; i++)
            {
                var c = name[i];
                if (c == ' ' || c == '_' || c == '-')
                    continue;
                if (char.ToLowerInvariant(c) != prefix[prefixIndex])
                    return false;
                prefixIndex++;
            }
            return prefixIndex == prefix.Length;
        }
        private bool TryHandleDamageTrigger(Collider other)
        {
            if (!Driving || !InputEnabled || !InCar || _respawning || other == null)
                return false;

            Transform damageTrigger;
            var damageType = GetDamageTriggerType(other.transform, out damageTrigger);
            if (damageType == 0)
                return false;
            if (IgnoreDamageTrigger != null && IgnoreDamageTrigger(damageTrigger))
                return true;

            var incomingHandlers = OnIncomingDamageTrigger;
            if (incomingHandlers != null && incomingHandlers(this, other))
                return true;

            if (damageType == 1 && _djMaskInvincibilityActive)
            {
                var sourceCar = damageTrigger.GetComponentInParent<DrivableCar>();
                if (sourceCar != null && sourceCar != this && sourceCar.DJMaskInvincibilityActive)
                    return true;
            }

            var instanceId = damageTrigger.GetInstanceID();
            if (_damageInvincibilityTimer > 0f || (_lastDamageTriggerInstanceId == instanceId && _damageTriggerRetriggerTimer > 0f) || _damageState != DamageState.None)
                return true;

            _lastDamageTriggerInstanceId = instanceId;
            _damageTriggerRetriggerTimer = DamageTriggerRetriggerDuration;
            if (TryConsumeDefensiveItem())
            {
                damageTrigger.gameObject.SendMessage("OnRevlineKartDamageTrigger", this, SendMessageOptions.DontRequireReceiver);
                return true;
            }

            if (damageType == 1)
                BeginDamage(DamageState.Spinout);
            else if (damageType == 2)
                BeginDamage(DamageState.Squash);
            else
                BeginDamage(DamageState.Tumble);

            damageTrigger.gameObject.SendMessage("OnRevlineKartDamageTrigger", this, SendMessageOptions.DontRequireReceiver);
            return true;

        }
        public bool TryApplySpinoutHit()
        {
            if (!Driving || !InputEnabled || !InCar || _respawning || _damageInvincibilityTimer > 0f || _damageState != DamageState.None)
                return false;

            if (TryConsumeDefensiveItem())
                return true;

            BeginDamage(DamageState.Spinout);
            return true;
        }

        public bool TryApplyMissileHit()
        {
            if (!Driving || !InputEnabled || !InCar || _respawning || _damageInvincibilityTimer > 0f || _damageState != DamageState.None)
                return false;

            if (TryConsumeDefensiveItem())
                return true;

            BeginDamage(DamageState.Tumble);
            return true;
        }

        public bool TryApplySquashHit()
        {
            if (!Driving || !InputEnabled || !InCar || _respawning || _damageInvincibilityTimer > 0f || _damageState != DamageState.None)
                return false;

            if (TryConsumeDefensiveItem())
                return false;

            BeginDamage(DamageState.Squash);
            return true;
        }

        public enum LightningHitResult
        {
            None,
            Squash,
            BlockedByMask,
            BlockedByShield
        }

        public LightningHitResult TryApplyOrRestartLightningSquashHit()
        {
            if (!Driving || !InputEnabled || !InCar || _respawning)
                return LightningHitResult.None;

            if (_djMaskInvincibilityActive)
                return LightningHitResult.BlockedByMask;

            if (_shieldActive)
            {
                TryConsumeShield(false);
                RevlineChallenges.Complete(this, RevlineChallenges.Denied);
                return LightningHitResult.BlockedByShield;
            }

            if (_damageInvincibilityTimer > 0f)
                return LightningHitResult.None;

            if (_damageState == DamageState.Squash)
            {
                _damageElapsedTime = 0f;
                _damageControlTimer = SquashControlDuration;
                _damageVisualDuration = SquashVisualDuration;
                _squashPopPlayed = false;
                PlayNetworkedKartSfx(NetworkKartSfxCue.Squished1, "squished1");
                PlayNetworkedKartSfx(NetworkKartSfxCue.SquishedSweetener, "squished_sweetener");
                OnDamageAnimationStarted?.Invoke(this, (byte)DamageState.Squash, _damageSpinDirection);
                return LightningHitResult.Squash;
            }

            if (_damageState != DamageState.None)
                return LightningHitResult.None;

            BeginDamage(DamageState.Squash);
            return LightningHitResult.Squash;
        }

        public void PlayNetworkDamageAnimation(byte damageState, float spinDirection)
        {
            if (damageState < (byte)DamageState.Spinout || damageState > (byte)DamageState.Tumble)
                return;

            _networkDamageState = (DamageState)damageState;
            _networkDamageElapsedTime = 0f;
            _networkDamageSpinDirection = spinDirection < 0f ? -1f : 1f;
            if (_networkDamageState == DamageState.Spinout)
                _networkDamageVisualDuration = SpinoutVisualDuration;
            else if (_networkDamageState == DamageState.Squash)
                _networkDamageVisualDuration = SquashVisualDuration;
            else
                _networkDamageVisualDuration = TumbleControlDuration;
        }
        private void UpdateNetworkDamageAnimation()
        {
            if (_networkDamageState == DamageState.None)
                return;

            _networkDamageElapsedTime += Time.deltaTime;
            if (_networkDamageElapsedTime < _networkDamageVisualDuration)
                return;

            _networkDamageState = DamageState.None;
            _networkDamageElapsedTime = 0f;
            _networkDamageVisualDuration = 0f;
        }
        private void BeginDamage(DamageState damageState)
        {
            var damageSteerAxis = SteerAxis;
            StopBoostAudioForDeathRespawn();
            StopEngineAudioForDamage();
            ResetBoostStuff();
            StopPowerSlide();
            ResetInputs();
            _uTurnEngaged = false;
            _uTurnSuppressedUntilChordRelease = true;
            _groundBrakeTurning = false;
            _airBrakeActive = false;
            _airBrakeLockedPlanarVelocity = Vector3.zero;
            _damageState = damageState;
            _damageElapsedTime = 0f;
            _squashPopPlayed = false;
            if (_revlineLoopSource != null)
                _revlineLoopSource.Stop();
            if (damageState == DamageState.Spinout)
                PlayRevlineSfx("spinout");
            else if (damageState == DamageState.Squash)
            {
                PlayNetworkedKartSfx(NetworkKartSfxCue.Squished1, "squished1");
                PlayNetworkedKartSfx(NetworkKartSfxCue.SquishedSweetener, "squished_sweetener");
            }

            var hitVoicePlayer = GetDriverPlayer();
            if (hitVoicePlayer != null)
                // BOOST_TRICK has more priority than COMBO so the hit voice never fucking plays otherwise, reset it like the deathplane
                hitVoicePlayer.currentVoicePriority = default(VoicePriority);
            TryPlayDriverVoice(AudioClipID.VoiceGetHit, VoicePriority.COMBO);

            var lateralSpeed = Rigidbody == null ? 0f : Vector3.Dot(Rigidbody.velocity, transform.right);
            if (Mathf.Abs(damageSteerAxis) > 0.01f)
                _damageSpinDirection = Mathf.Sign(damageSteerAxis);
            else if (Mathf.Abs(lateralSpeed) > 0.01f)
                _damageSpinDirection = Mathf.Sign(lateralSpeed);
            else
                _damageSpinDirection = _damageSpinDirection > 0f ? -1f : 1f;

            if (damageState == DamageState.Spinout)
            {
                _damageControlTimer = SpinoutControlDuration;
                _damageVisualDuration = SpinoutVisualDuration;
            }
            else if (damageState == DamageState.Squash)
            {
                _damageControlTimer = SquashControlDuration;
                _damageVisualDuration = SquashVisualDuration;
            }
            else
            {
                _damageControlTimer = TumbleControlDuration;
                _damageVisualDuration = TumbleControlDuration;
                _tumbleBounceCount = 0;
                if (Rigidbody != null)
                {
                    var velocity = Rigidbody.velocity;
                    var normal = GetDrivingSurfaceNormal();
                    var planarVelocity = Vector3.ProjectOnPlane(velocity, normal) * TumblePlanarSpeedMultiplier;
                    var launchVelocity = Mathf.Max(Vector3.Dot(velocity, normal), TumbleLaunchVelocity);
                    Rigidbody.velocity = planarVelocity + (normal * launchVelocity);
                    Rigidbody.angularVelocity = Vector3.zero;
                    Rigidbody.WakeUp();
                    _still = false;
                    _stillTimer = 0f;
                    _hopRoadReleaseTimer = TumbleRoadReleaseDuration;
                    _tumbleGravityGraceTimer = TumbleGravityGraceDuration;
                }
            }
            OnDamageAnimationStarted?.Invoke(this, (byte)damageState, _damageSpinDirection);
        }
        private void UpdateDamageDebugInput()
        {
            if (!RevlineContributorDebugOptions || CarController.TimeTrialActive || CarController.OnlineRaceActive && !RevlineSoloRaceActive || !Driving || !InputEnabled || !InCar || _respawning || _damageState != DamageState.None)
                return;

            if (Input.GetKeyDown(KeyCode.Alpha7))
                BeginDamage(DamageState.Spinout);
            else if (Input.GetKeyDown(KeyCode.Alpha8))
                BeginDamage(DamageState.Squash);
            else if (Input.GetKeyDown(KeyCode.Alpha9))
                BeginDamage(DamageState.Tumble);
        }
        private void ResetDamageState()
        {
            _damageState = DamageState.None;
            _damageElapsedTime = 0f;
            _damageControlTimer = 0f;
            _damageVisualDuration = 0f;
            _damageInvincibilityTimer = 0f;
            _tumbleBounceCount = 0;
            _tumbleGravityGraceTimer = 0f;
            _squashPopPlayed = false;
            if (_visualPivot != null)
            {
                _visualPivot.localPosition = Vector3.zero;
                _visualPivot.localRotation = Quaternion.identity;
                _visualPivot.localScale = Vector3.one;
            }
        }
        private void UpdateDamageState()
        {
            _damageTriggerRetriggerTimer = Mathf.Max(0f, _damageTriggerRetriggerTimer - Time.fixedDeltaTime);
            _damageInvincibilityTimer = Mathf.Max(0f, _damageInvincibilityTimer - Time.fixedDeltaTime);
            _tumbleGravityGraceTimer = Mathf.Max(0f, _tumbleGravityGraceTimer - Time.fixedDeltaTime);
            if (_damageState == DamageState.None)
                return;

            KeepEngineAudioStoppedForDamage();
            _damageElapsedTime += Time.fixedDeltaTime;
            _damageControlTimer = Mathf.Max(0f, _damageControlTimer - Time.fixedDeltaTime);

            if (_damageState == DamageState.Squash && !_squashPopPlayed &&
                _damageElapsedTime >= SquashVisualDuration - SquashRecoverDuration - Time.fixedDeltaTime)
            {
                _squashPopPlayed = true;
                PlayNetworkedKartSfx(NetworkKartSfxCue.SquishedPop, "squished_pop3");
            }

            if (_damageControlTimer > 0f && Rigidbody != null)
            {
                var normal = GetDrivingSurfaceNormal();
                var normalVelocity = Vector3.Project(Rigidbody.velocity, normal);
                var planarVelocity = Rigidbody.velocity - normalVelocity;
                var deceleration = _damageState == DamageState.Spinout
                    ? SpinoutPlanarDeceleration
                    : _damageState == DamageState.Squash
                        ? SquashPlanarDeceleration
                        : TumblePlanarDeceleration;
                planarVelocity = Vector3.MoveTowards(planarVelocity, Vector3.zero, deceleration * Time.fixedDeltaTime);
                if (_damageState == DamageState.Tumble)
                {
                    planarVelocity = Vector3.ClampMagnitude(planarVelocity, GetNormalMaximumSpeed() * TumbleMaximumSpeedMultiplier);
                    if (_damageControlTimer <= TumbleStoppingDuration)
                    {
                        var stoppingTime = Mathf.Max(_damageControlTimer, Time.fixedDeltaTime);
                        planarVelocity = Vector3.MoveTowards(planarVelocity, Vector3.zero, (planarVelocity.magnitude / stoppingTime) * Time.fixedDeltaTime);
                    }
                }
                Rigidbody.velocity = planarVelocity + normalVelocity;

                if (_damageState != DamageState.Tumble)
                {
                    var yawVelocity = Vector3.Dot(Rigidbody.angularVelocity, normal);
                    Rigidbody.angularVelocity -= normal * yawVelocity;
                }
            }

            if (_damageElapsedTime >= _damageVisualDuration)
            {
                if (_damageState == DamageState.Tumble)
                {
                    PlayNetworkedKartSfx(NetworkKartSfxCue.Land1, "land1");
                    if (Rigidbody != null)
                    {
                        var normal = _roadFrameHasSupport && _roadFrameNormal.sqrMagnitude > 0.0001f
                            ? _roadFrameNormal.normalized
                            : GetDrivingSurfaceNormal();
                        Rigidbody.velocity = Vector3.Project(Rigidbody.velocity, normal);
                        Rigidbody.angularVelocity = Vector3.zero;
                        var forward = Vector3.ProjectOnPlane(transform.forward, normal);
                        if (forward.sqrMagnitude > 0.0001f)
                            Rigidbody.MoveRotation(Quaternion.LookRotation(forward.normalized, normal));
                        Rigidbody.WakeUp();
                        _still = false;
                        _stillTimer = 0f;
                        _landingStabilityNormal = normal;
                        _landingStabilityTimer = LandingStabilityDuration;
                    }
                    _driftVisualYaw = 0f;
                    _driftVisualTilt = 0f;
                    _driftVisualTiltVelocity = 0f;
                }
                RestoreEngineAudioAfterDamage();
                ResetDamageState();
                _damageInvincibilityTimer = DamageInvincibilityDuration;
            }
        }
        private void UpdateTumbleBounce(bool wasAllWheelsOffGround)
        {
            if (_damageState != DamageState.Tumble || Rigidbody == null || !wasAllWheelsOffGround || AllWheelsOffGround)
                return;

            if (_tumbleBounceCount >= TumbleBounceCount)
                return;

            _tumbleBounceCount++;
            var tumbleLandSound = ((_tumbleBounceCount - 1) % 3) + 1;
            PlayNetworkedKartSfx((NetworkKartSfxCue)((int)NetworkKartSfxCue.Land1 + tumbleLandSound - 1), "land" + tumbleLandSound);
            var bounceProgress = TumbleBounceCount > 1
                ? (float)(_tumbleBounceCount - 1) / (TumbleBounceCount - 1)
                : 1f;
            var bounceVelocity = Mathf.Lerp(TumbleFirstBounceVelocity, TumbleMinimumBounceVelocity, bounceProgress);
            var normal = GetDrivingSurfaceNormal();
            var planarVelocity = Vector3.ProjectOnPlane(Rigidbody.velocity, normal) * TumbleBouncePlanarMultiplier;
            Rigidbody.velocity = planarVelocity + (normal * bounceVelocity);
            Rigidbody.angularVelocity = Vector3.zero;
            Rigidbody.WakeUp();
            _still = false;
            _stillTimer = 0f;
            _hopRoadReleaseTimer = TumbleRoadReleaseDuration;
            _tumbleGravityGraceTimer = TumbleGravityGraceDuration;
        }
        private void ApplySquashSpeedCap()
        {
            if (_damageState != DamageState.Squash || Rigidbody == null)
                return;

            var normal = GetDrivingSurfaceNormal();
            var normalVelocity = Vector3.Project(Rigidbody.velocity, normal);
            var planarVelocity = Rigidbody.velocity - normalVelocity;
            var planarSpeed = planarVelocity.magnitude;
            var maximumSpeed = GetNormalMaximumSpeed() * SquashSpeedMultiplier;
            if (planarSpeed <= maximumSpeed || planarSpeed < 0.01f)
                return;

            Rigidbody.velocity = (planarVelocity * (maximumSpeed / planarSpeed)) + normalVelocity;
        }
        private void GetDamageVisualTransform(out Vector3 position, out Quaternion rotation, out Vector3 scale)
        {
            position = Vector3.zero;
            rotation = Quaternion.identity;
            scale = Vector3.one;
            if (_respawnVisualPhase != 0)
            {
                var respawnProgress = Mathf.Clamp01(_respawnVisualProgress);
                if (_respawnVisualPhase == 1)
                {
                    if (respawnProgress < 0.58f)
                    {
                        var stretch = Mathf.SmoothStep(0f, 1f, respawnProgress / 0.58f);
                        scale = Vector3.Lerp(Vector3.one, new Vector3(0.84f, 1.30f, 0.84f), stretch);
                        position = Vector3.down * (0.08f * stretch);
                    }
                    else
                    {
                        var squash = Mathf.SmoothStep(0f, 1f, (respawnProgress - 0.58f) / 0.42f);
                        scale = Vector3.Lerp(new Vector3(0.84f, 1.30f, 0.84f), new Vector3(1.18f, 0.68f, 1.18f), squash);
                        position = Vector3.down * Mathf.Lerp(0.08f, 0.13f, squash);
                    }
                }
                else
                {
                    if (respawnProgress < 0.46f)
                    {
                        var stretch = Mathf.SmoothStep(0f, 1f, respawnProgress / 0.46f);
                        scale = Vector3.Lerp(new Vector3(1.18f, 0.68f, 1.18f), new Vector3(0.94f, 1.16f, 0.94f), stretch);
                        position = Vector3.down * Mathf.Lerp(0.13f, 0.03f, stretch);
                    }
                    else
                    {
                        var settle = Mathf.SmoothStep(0f, 1f, (respawnProgress - 0.46f) / 0.54f);
                        scale = Vector3.Lerp(new Vector3(0.94f, 1.16f, 0.94f), Vector3.one, settle);
                        position = Vector3.down * Mathf.Lerp(0.03f, 0f, settle);
                    }
                }
                return;
            }
            var revVisualTarget = TimeTrialRevving ? Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(_timeTrialRevCharge)) : 0f;
            var revVisualResponse = revVisualTarget > _timeTrialRevVisualAmount ? 18f : 14f;
            _timeTrialRevVisualAmount = Mathf.Lerp(_timeTrialRevVisualAmount, revVisualTarget, 1f - Mathf.Exp(-revVisualResponse * Time.deltaTime));
            if (_timeTrialRevVisualAmount > 0.001f)
            {
                var pulse = 0.5f + (Mathf.Sin(Time.time * 16f) * 0.5f);
                var revIntensity = Mathf.Pow(_timeTrialRevVisualAmount, 1.25f);
                var squashAmount = Mathf.Lerp(_timeTrialRevVisualAmount, revIntensity, 0.55f) * Mathf.Lerp(0.86f, 1f, pulse);
                var heightScale = Mathf.Lerp(1f, 0.86f, squashAmount);
                var widthScale = Mathf.Lerp(1f, 1.065f, squashAmount);
                var shake = revIntensity * Mathf.Lerp(0.45f, 1f, _timeTrialRevVisualAmount);
                var shakeX = Mathf.Sin(Time.time * 37f) * 0.55f * shake;
                var shakeY = Mathf.Sin((Time.time * 31f) + 1.7f) * 0.8f * shake;
                var shakeZ = Mathf.Sin((Time.time * 43f) + 0.8f) * 0.65f * shake;
                scale = new Vector3(widthScale, heightScale, widthScale);
                position = new Vector3(shakeX * 0.0035f, -((1f - heightScale) * 0.18f) + (shakeY * 0.002f), 0f);
                rotation = Quaternion.Euler(shakeX, shakeY, shakeZ);
                return;
            }
            var visualDamageState = _damageState;
            var visualElapsedTime = _damageElapsedTime;
            var visualDuration = _damageVisualDuration;
            var visualSpinDirection = _damageSpinDirection;
            if (visualDamageState == DamageState.None && _networkDamageState != DamageState.None)
            {
                visualDamageState = _networkDamageState;
                visualElapsedTime = _networkDamageElapsedTime;
                visualDuration = _networkDamageVisualDuration;
                visualSpinDirection = _networkDamageSpinDirection;
            }
            if (visualDamageState == DamageState.None || visualDuration <= 0f)
                return;

            var progress = Mathf.Clamp01(visualElapsedTime / visualDuration);
            if (visualDamageState == DamageState.Spinout)
            {
                var spinProgress = Mathf.Clamp01(progress / 0.82f);
                var angle = visualSpinDirection * 360f * SpinoutVisualTurns * spinProgress;
                if (progress > 0.82f)
                {
                    var settleProgress = Mathf.InverseLerp(0.82f, 1f, progress);
                    angle += visualSpinDirection * Mathf.Sin(settleProgress * Mathf.PI) * 10f;
                }
                rotation = Quaternion.Euler(0f, angle, 0f);
                return;
            }

            if (visualDamageState == DamageState.Squash)
            {
                var amount = Mathf.Clamp01(visualElapsedTime / SquashEnterDuration);
                amount = Mathf.SmoothStep(0f, 1f, amount);
                var wobble = Mathf.Sin(visualElapsedTime * SquashBounceFrequency);
                var counterWobble = Mathf.Sin((visualElapsedTime * SquashBounceFrequency) + (Mathf.PI * 0.5f));
                var heightScale = Mathf.Lerp(1f, SquashHeightScale, amount) + (wobble * 0.055f * amount);
                var widthScale = Mathf.Lerp(1f, SquashWidthScale, amount) - (wobble * 0.03f * amount);
                var recovery = Mathf.InverseLerp(SquashVisualDuration - SquashRecoverDuration, SquashVisualDuration, visualElapsedTime);
                if (recovery > 0f)
                {
                    if (recovery < SquashRecoverPeak)
                    {
                        var stretch = Mathf.SmoothStep(0f, 1f, recovery / SquashRecoverPeak);
                        heightScale = Mathf.Lerp(heightScale, SquashRecoverHeightScale, stretch);
                        widthScale = Mathf.Lerp(widthScale, SquashRecoverWidthScale, stretch);
                    }
                    else
                    {
                        var settle = Mathf.SmoothStep(0f, 1f, (recovery - SquashRecoverPeak) / (1f - SquashRecoverPeak));
                        heightScale = Mathf.Lerp(SquashRecoverHeightScale, 1f, settle);
                        widthScale = Mathf.Lerp(SquashRecoverWidthScale, 1f, settle);
                    }
                }
                scale = new Vector3(widthScale, heightScale, widthScale);
                var wobbleAmount = amount * (1f - recovery);
                position = Vector3.up * (((1f - heightScale) * 0.3f) + (wobble * SquashBounceHeight * wobbleAmount));
                rotation = Quaternion.Euler(
                    counterWobble * SquashPitchAngle * wobbleAmount,
                    wobble * SquashYawAngle * wobbleAmount,
                    visualSpinDirection * wobble * SquashRollAngle * wobbleAmount);
                return;
            }

            var tumbleProgress = Mathf.Clamp01(visualElapsedTime / TumbleVisualSpinDuration);
            var easedProgress = 1f - ((1f - tumbleProgress) * (1f - tumbleProgress));
            rotation = Quaternion.Euler(
                visualSpinDirection * 1080f * easedProgress,
                360f * easedProgress,
                visualSpinDirection * 720f * easedProgress);
        }

    }
}
