using Reptile;
using System.Security.Cryptography;
using UnityEngine;
using static UnityEngine.ParticleSystem.PlaybackState;

namespace Revline.Common
{
    public partial class DrivableCar
    {
        private const bool AllowFastFall = true; // yeah im pretty sure this is staying in this is sick af
        private const float FastFallRampRate = 5f;
        private const float FastFallBaseInitialSpeedMultiplier = 1f;
        private const float FastFallBaseMaximumSpeedMultiplier = 1.5f;
        private const float FastFallUltraSacredInitialSpeedMultiplier = 5f;
        private const float FastFallUltraSacredMaximumSpeedMultiplier = 8f;
        private const float FastFallFireSpeedScaleExponent = 1.4f;
        private const float FastFallMaximumReserveDrainMultiplier = 2.27f;
        private const float FastFallMinimumSideSquish = 0.1f;
        private const float FastFallMaximumSideSquish = 0.28f;
        private const float FastFallMinimumVerticalStretch = 0.04f;
        private const float FastFallMaximumVerticalStretch = 0.14f;
        // _powerSlideArmed fires during normal air steering so its a new chord window now
        private const float FastFallChordWindowSeconds = 0.15f;
        private const float FastFallMinimumAirTime = HangtimeMinimumAirTime * 0.625f;
        private const float FastFallGravityCompensationMultiplier = 1.1f;
        private const float FastFallReferenceHopVelocity = 5.5f;
        private const float FastFallMinJumpHeight = (FastFallReferenceHopVelocity * FastFallReferenceHopVelocity) / (2f * AirRiseGravityAcceleration * RevKartAirGravityMultiplier);
        private const float FastFallMinimumVerticalDistance = FastFallMinJumpHeight + 0.125f;
        private const float TerminalVelocityAirTime = 1f;
        private const float TerminalVelocityDrop = 1.5f;

        /* -------- Fast Fall scaling --------
        * normalizedFire = Clamp01((currentFireSpeedMultiplier - 1.0) / 0.65)
        * scaledFire = normalizedFire ^ 1.4
        * 
        * Initial Fast Fall Multiplier:
        * 1.0 + (4.0 * scaledFire)
        * 
        * Maximum Fast Fall Multiplier:
        * 1.5 + (6.5 * scaledFire)
        */

        private bool _fastFallActive;
        private bool _fastFallRequested;
        private float _fastFallElapsed;
        private float _fastFallInitialSpeedMultiplier = FastFallBaseInitialSpeedMultiplier;
        private float _fastFallMaximumSpeedMultiplier = FastFallBaseMaximumSpeedMultiplier;
        private float _fastFallVisualIntensity;
        private float _fastFallLeftPressTime = float.NegativeInfinity;
        private float _fastFallRightPressTime = float.NegativeInfinity;
        private float _fastFallJumpStartY;
        private float _fastFallStartY;
        private bool _fastFallJumpStartHeightValid;
        private bool _fastFallVerticalDistanceUnlocked;
        private AudioSource _fastFallSfxSource;

        public bool FastFalling => _fastFallActive;
        public bool FastFallAvailable => AllowFastFall && !_fastFallActive && _airborneTracking && (_airTime >= FastFallMinimumAirTime || _fastFallVerticalDistanceUnlocked);

        private bool TryRequestFastFallInput(bool leftHeld, bool rightHeld, bool leftNew, bool rightNew)
        {
            UpdateFastFallUnlockState();

            if (!AllowFastFall || _fastFallActive || !_isRevKart || !Driving || !InputEnabled || _respawning || _damageState != DamageState.None
                || !_jumpAnimationActive || !_wasAllWheelsOffGround || _powerSlideActive || !FastFallAvailable)
            {
                _fastFallLeftPressTime = float.NegativeInfinity;
                _fastFallRightPressTime = float.NegativeInfinity;
                return false;
            }

            var now = Time.unscaledTime;
            if (leftNew)
                _fastFallLeftPressTime = now;
            if (rightNew)
                _fastFallRightPressTime = now;

            if (!leftHeld || !rightHeld || (!leftNew && !rightNew))
                return false;
            if (now - _fastFallLeftPressTime > FastFallChordWindowSeconds || now - _fastFallRightPressTime > FastFallChordWindowSeconds)
                return false;

            _fastFallRequested = true;
            _fastFallLeftPressTime = float.NegativeInfinity;
            _fastFallRightPressTime = float.NegativeInfinity;
            return true;
        }

        private void BeginFastFallJumpTracking()
        {
            _fastFallJumpStartY = Rigidbody != null ? Rigidbody.position.y : transform.position.y;
            _fastFallJumpStartHeightValid = true;
            _fastFallVerticalDistanceUnlocked = false;
        }

        private void UpdateFastFallUnlockState()
        {
            if (_fastFallVerticalDistanceUnlocked || !_fastFallJumpStartHeightValid || Rigidbody == null || !_jumpAnimationActive)
                return;

            if (Rigidbody.position.y - _fastFallJumpStartY >= FastFallMinimumVerticalDistance)
                _fastFallVerticalDistanceUnlocked = true;
        }

        private void UpdateFastFall(int groundedWheelCount)
        {
            UpdateFastFallUnlockState();

            if (_fastFallRequested)
            {
                _fastFallRequested = false;
                if (AllowFastFall && _isRevKart && Driving && InputEnabled && !_respawning && _damageState == DamageState.None && _jumpAnimationActive && AllWheelsOffGround)
                {
                    BeginFastFall();
                    return;
                }
            }

            if (!_fastFallActive)
                return;

            if (groundedWheelCount > 0)
            {
                EndFastFall(true);
                return;
            }

            _fastFallElapsed += Time.fixedDeltaTime;
        }

        private void BeginFastFall()
        {
            _fastFallActive = true;
            _fastFallElapsed = 0f;
            _fastFallStartY = Rigidbody.position.y;
            _hangtimeHopArmTimer = 0f;
            _jumpAnimationWasAirborne = true;
            ResolveFastFallProfile();
            PlayFastFallSfx();
            TriggerControllerRumblePulse(0.42f, 0.42f, 0.12f);

            var velocity = Rigidbody.velocity;
            var initialDownwardSpeed = FastFallReferenceHopVelocity * _fastFallInitialSpeedMultiplier;
            if (velocity.y > -initialDownwardSpeed)
                velocity.y = -initialDownwardSpeed;
            Rigidbody.velocity = velocity;
            Rigidbody.WakeUp();
        }

        private void PlayFastFallSfx()
        {
            var player = GetDriverPlayer();
            if (player == null || player.audioManager == null)
                return;

            if (!IsUsableAudioSource(_fastFallSfxSource))
                _fastFallSfxSource = CreateRevlineSfxSource("Revline Fast Fall SFX", false);

            player.audioManager.PlaySfxGameplay(SfxCollectionID.GenericMovementSfx, AudioClipID.jump_special, _fastFallSfxSource, 0f);
            _fastFallSfxSource.volume = 2f;
            PlayRevlineSfx("fastfall");
            OnKartSfxPlayed?.Invoke(this, NetworkKartSfxCue.FastFall);
        }

        private void EndFastFall(bool landed)
        {
            if (!_fastFallActive)
                return;

            if (landed)
            {
                if (_fastFallElapsed >= TerminalVelocityAirTime || _fastFallStartY - Rigidbody.position.y >= TerminalVelocityDrop)
                    RevlineChallenges.Complete(this, RevlineChallenges.TerminalVelocity);
                var hangtimeWillReward = _airborneTracking
                    && _eligibleForHangtimeBoost
                    && _airTime >= HangtimeMinimumAirTime;

                if (!hangtimeWillReward)
                {
                    TriggerFastFallLandingBoost();
                    _airborneTracking = false;
                    _eligibleForHangtimeBoost = false;
                    _airTime = 0f;
                }
            }

            _fastFallActive = false;
            _fastFallRequested = false;
            _fastFallElapsed = 0f;
            if (landed)
                _landingBoostSquashTimer = LandingBoostSquashDuration;
        }

        private void TriggerFastFallLandingBoost()
        {
            if (Rigidbody == null || Damaged)
                return;

            var normal = GetDrivingSurfaceNormal();
            var normalVelocity = Vector3.Project(Rigidbody.velocity, normal);
            var planarVelocity = Rigidbody.velocity - normalVelocity;
            var forward = Vector3.ProjectOnPlane(transform.forward, normal);
            if (forward.sqrMagnitude < 0.0001f)
                return;

            forward.Normalize();
            var forwardSpeed = Vector3.Dot(planarVelocity, forward);
            var lateralVelocity = planarVelocity - (forward * forwardSpeed);
            SetFireVisualLevel(1);
            var maximumSpeed = GetFireSpeedTarget(FireTier.Red);
            var boostedForwardSpeed = Mathf.Min(Mathf.Max(0f, forwardSpeed) + (PowerSlideBoostInitialSpeedGain * BoostSpeedScale), maximumSpeed);
            forwardSpeed = Mathf.Max(forwardSpeed, boostedForwardSpeed);
            Rigidbody.velocity = (forward * forwardSpeed) + (lateralVelocity * 0.55f) + normalVelocity;
            Rigidbody.WakeUp();
            _powerSlideBoostTimer = Mathf.Max(_powerSlideBoostTimer, PowerSlideBoostDuration);
            _activeBoostTime = Mathf.Max(_activeBoostTime, _powerSlideBoostTimer);
            _totalBoostCount++;
            CheckBoostComboChallenges();
            if (CarController.Instance != null && CarController.Instance.CurrentCar == this && PlayerData.Instance != null)
                PlayerData.Instance.RecordBoost();
            _boostPulse++;
            PlayNetworkedKartSfx(NetworkKartSfxCue.FlameBurst1, "flameburst1");
#if PLUGIN
            TriggerControllerRumblePulse(0.40f, 0.65f, 0.11f);
            PlayDriverSfx(AudioClipID.boostStart);
            PlayBoostVoice();
#endif
        }

        private void ResetFastFall()
        {
            _fastFallActive = false;
            _fastFallRequested = false;
            _fastFallElapsed = 0f;
            _fastFallInitialSpeedMultiplier = FastFallBaseInitialSpeedMultiplier;
            _fastFallMaximumSpeedMultiplier = FastFallBaseMaximumSpeedMultiplier;
            _fastFallVisualIntensity = 0f;
            _fastFallLeftPressTime = float.NegativeInfinity;
            _fastFallRightPressTime = float.NegativeInfinity;
            _fastFallJumpStartY = 0f;
            _fastFallJumpStartHeightValid = false;
            _fastFallVerticalDistanceUnlocked = false;
        }

        private void ResolveFastFallProfile()
        {
            var normalMaximum = Mathf.Max(1f, GetNormalMaximumSpeed());
            var fireSpeedRatio = ReserveFireActive ? Mathf.Max(1f, GetActiveFireSpeedTarget() / normalMaximum) : 1f;
            var ultraSacredSpeedRatio = Mathf.Max(1.0001f, GetFireSpeedTarget(FireTier.UltraSacred) / normalMaximum);
            var normalizedFireSpeed = Mathf.InverseLerp(1f, ultraSacredSpeedRatio, fireSpeedRatio);
            var scaledFireSpeed = Mathf.Pow(Mathf.Clamp01(normalizedFireSpeed), FastFallFireSpeedScaleExponent);

            _fastFallInitialSpeedMultiplier = Mathf.Lerp(FastFallBaseInitialSpeedMultiplier, FastFallUltraSacredInitialSpeedMultiplier, scaledFireSpeed);
            _fastFallMaximumSpeedMultiplier = Mathf.Lerp(FastFallBaseMaximumSpeedMultiplier, FastFallUltraSacredMaximumSpeedMultiplier, scaledFireSpeed);
            _fastFallVisualIntensity = scaledFireSpeed;
        }

        private float GetFastFallProgress()
        {
            if (!_fastFallActive)
                return 0f;
            return Mathf.Clamp01(1f - Mathf.Exp(-FastFallRampRate * _fastFallElapsed));
        }

        private float GetFastFallSpeedMultiplier()
        {
            if (!_fastFallActive)
                return 1f;
            return FastFallGravityCompensationMultiplier * Mathf.Lerp(_fastFallInitialSpeedMultiplier, _fastFallMaximumSpeedMultiplier, GetFastFallProgress());
        }

        private float GetFastFallReserveDrainMultiplier()
        {
            if (!_fastFallActive)
                return 1f;
            return Mathf.Lerp(1f, FastFallMaximumReserveDrainMultiplier, GetFastFallProgress());
        }

        private void GetFastFallVisualTransform(out Vector3 position, out Vector3 scale)
        {
            position = Vector3.zero;
            scale = Vector3.one;
            if (!_fastFallActive)
                return;

            var progress = Mathf.SmoothStep(0f, 1f, GetFastFallProgress());
            var sideSquish = Mathf.Lerp(FastFallMinimumSideSquish, FastFallMaximumSideSquish, _fastFallVisualIntensity);
            var verticalStretch = Mathf.Lerp(FastFallMinimumVerticalStretch, FastFallMaximumVerticalStretch, _fastFallVisualIntensity);
            scale = new Vector3(
                1f - (sideSquish * progress),
                1f + (verticalStretch * progress),
                1f);
        }
    }
}
