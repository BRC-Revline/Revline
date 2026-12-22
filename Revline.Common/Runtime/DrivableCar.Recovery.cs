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
        private void UpdateAutoRecovery()
        {
            var autoRecover = true;
            autoRecover = PlayerData.Instance.AutoRecover;
            if (!autoRecover || !AllowAutoRecovery)
            {
                _autoRecoveryTimer = AutoRecoveryTime;
                return;
            }
            if (IsStuck())
            {
                _autoRecoveryTimer -= Time.deltaTime;
                if (_autoRecoveryTimer <= 0f)
                {
                    _autoRecoveryTimer = AutoRecoveryTime;
                    ResetMotionForRespawn();
                    PlaceAtLastSafeLocation();
                }
            }
            else
                _autoRecoveryTimer = AutoRecoveryTime;
        }

        private bool IsStuck()
        {
            var velocity = Rigidbody.velocity.magnitude + Rigidbody.angularVelocity.magnitude;
            if (velocity > AutoRecoveryVelocityThreshold) return false;
            if (!AllWheelsOffGround && !_steep) return false;
            return true;
        }

        private void ResetMotionForRespawn()
        {
            ResetBoostStuff();
            ResetDamageState();
            StopPowerSlide();
            ResetFastFall();

            _hopRequested = false;
            _hopInputBufferTimer = 0f;
            _hopRoadReleaseTimer = 0f;
            _hopCoyoteTimeTimer = 0f;
            _hopTakeoffPending = false;
            _hopTakeoffDirection = Vector3.up;
            _hopTakeoffTargetSpeed = 0f;

            _landingStabilityTimer = 0f;
            _landingStabilityNormal = Vector3.up;
            _lastGroundNormal = Vector3.up;

            _roadFrameNormal = Vector3.up;
            _roadFrameForward = Vector3.ProjectOnPlane(transform.forward, Vector3.up);
            _groundContactNormal = Vector3.up;
            _slopeTakeoffFromHop = false;

            if (_roadFrameForward.sqrMagnitude < 0.0001f)
                _roadFrameForward = Vector3.forward;
            else
                _roadFrameForward.Normalize();

            _roadFrameSupportGraceTimer = 0f;
            _roadFrameHasSupport = false;
            _wasRoadFrameSupported = false;
            _velocityBeforePause = Vector3.zero;
            _angularVelocityBeforePause = Vector3.zero;
            _previousVelocity = Vector3.zero;
            _previousAngularVelocity = Vector3.zero;
            _expectedPostStepAngularVelocity = Vector3.zero;

            if (Rigidbody != null)
            {
                Rigidbody.velocity = Vector3.zero;
                Rigidbody.angularVelocity = Vector3.zero;
                Rigidbody.Sleep();
            }
        }

        public void PrepareForRaceRestart()
        {
            CarController.AllowPhoneInCar = false;
            CarController.RaceMenuInputLocked = false;
            CancelTeleportForRestart();
            StopBoostAudioForDeathRespawn();
            ResetMotionForRespawn();
            // quick retry skips respawn fyi
            RestoreEngineAudioAfterDamage();
            RestoreEngineAudioAfterDeathRespawn();
            SetTimeTrialRevState(0f, false);
            TimeTrialControlLocked = false;
        }

        private void PlaceAtLastSafeLocation()
        {
            PlaceAt(_prevLastSafePosition, _prevLastSafeRotation, false);
            ResetLastSafeLocation();
        }

        private void RecordLastSafeLocation()
        {
            _lastSafeLocationTimer = LastSafeLocationInterval;
            _prevLastSafePosition = _lastSafePosition;
            _prevLastSafeRotation = _lastSafeRotation;
            _lastSafePosition = Rigidbody.position;
            _lastSafeRotation = Rigidbody.rotation;
        }

        private void ResetLastSafeLocation()
        {
            _lastSafeLocationTimer = LastSafeLocationInterval;
            _lastSafePosition = Rigidbody.position;
            _lastSafeRotation = Rigidbody.rotation;
            _prevLastSafePosition = _lastSafePosition;
            _prevLastSafeRotation = _lastSafeRotation;
        }
    }
}
