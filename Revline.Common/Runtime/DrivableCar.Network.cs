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
    public partial class DrivableCar
    {
        private float _networkSteerAxis;
        public byte SprayUseSerial { get; private set; }
        public float AnimationSteerAxis => _networkVisualStateActive ? _networkSteerAxis : SteerAxis;

        public void NotifySprayUse()
        {
            SprayUseSerial++;
        }

        public void SetNetworkSteerAxis(float steerAxis)
        {
            _networkSteerAxis = Mathf.Clamp(steerAxis, -1f, 1f);
        }

        public void SetNetworkTransformControlled(bool controlled)
        {
            _networkTransformControlled = controlled;
            if (!controlled || Rigidbody == null)
                return;
            Rigidbody.useGravity = false;
            Rigidbody.isKinematic = true;
            Rigidbody.interpolation = RigidbodyInterpolation.Interpolate;
        }

        public void SetNetworkHornHeld(bool hornHeld)
        {
            _networkHornOverrideActive = true;
            _networkHornHeld = hornHeld;
        }

        public void SetNetworkMotion(Vector3 linearVelocity, Vector3 angularVelocity)
        {
            _networkLinearVelocity = linearVelocity;
            _networkAngularVelocity = angularVelocity;
        }

        public void SetNetworkVisualState(bool powerSliding, float powerSlideBoostCharge, bool powerSlideBoostReady, int exhaustFireLevel, bool flameActive, float driftVisualYaw, float driftVisualTilt, bool jumpAnimationActive, bool spraypaintActive, bool remoteAudioEnabled = true)
        {
            _networkVisualStateActive = true;
            _networkPowerSliding = powerSliding;
            _networkPowerSlideBoostCharge = Mathf.Clamp01(powerSlideBoostCharge);
            _networkPowerSlideBoostReady = powerSlideBoostReady;
            _networkExhaustFireLevel = Mathf.Max(0, exhaustFireLevel);
            _networkFlameActive = flameActive;
            SetNetworkSacredFireLoop(remoteAudioEnabled && _networkFlameActive && _networkExhaustFireLevel >= (int)FireVisualLevel.PowerSlideThree);
            _networkDriftVisualYaw = driftVisualYaw;
            _networkDriftVisualTilt = driftVisualTilt;
            if (jumpAnimationActive != _networkJumpAnimationActive && DriverSeat != null)
            {
                if (jumpAnimationActive)
                    DriverSeat.BeginJumpAnimation();
                else
                    DriverSeat.BeginLandingAnimation();
            }
            if (jumpAnimationActive && !_networkJumpAnimationActive && !_networkTransformControlled)
                _hopRoadReleaseTimer = HopRoadReleaseDuration;
            _networkJumpAnimationActive = jumpAnimationActive;
            _networkSpraypaintActive = spraypaintActive;
        }

        public void SetNetworkBrakeActive(bool brakeActive)
        {
            _networkBrakeActive = brakeActive;
        }

        public void PlayNetworkDeathRespawnMask(bool started)
        {
            if (started)
                OnRemoteDeathRespawnMaskStarted?.Invoke(this);
            else
                OnRemoteDeathRespawnMaskEnded?.Invoke(this);
        }

        public void ClearNetworkVisualState()
        {
            _networkVisualStateActive = false;
            _networkPowerSliding = false;
            _networkPowerSlideBoostCharge = 0f;
            _networkPowerSlideBoostReady = false;
            _networkExhaustFireLevel = 0;
            _networkFlameActive = false;
            SetNetworkSacredFireLoop(false);
            _networkDriftVisualYaw = 0f;
            _networkDriftVisualTilt = 0f;
            _networkJumpAnimationActive = false;
            _networkSpraypaintActive = false;
            _networkBrakeActive = false;
            _networkSteerAxis = 0f;
        }
    }
}
