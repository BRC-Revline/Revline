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
#if !PLUGIN
        private void OnValidate()
        {
            if (CurrentVersion != Version)
                FixUpVersion();
            Version = CurrentVersion;
        }
#endif

        public void Initialize()
        {
            if (Rigidbody == null)
                Rigidbody = GetComponent<Rigidbody>();
            if (Rigidbody == null)
                return;
            Driving = false;
            _respawnVoicePlayed = false;
            ResetBoostStuff();
            ResetLastSafeLocation();
        }

        /// <summary>
        /// Fix layers and stuff custom cars might not have set properly.
        /// </summary>
        private void FixUp()
        {
            gameObject.layer = Layers.Enemies;
            var interactionTrigger = transform.Find("Interaction");

            if (interactionTrigger != null)
                interactionTrigger.gameObject.layer = Layers.PlayerInteract;

            FixUpVersion();
        }

        private void FixUpVersion()
        {
            // Update cars
            if (Version < 1)
            {
                var wheels = GetComponentsInChildren<CarWheel>();
                foreach (var wheel in wheels)
                {
                    wheel.HandBrake = wheel.Throttle;
                }
            }
        }

        private void ApplyReverseTuning()
        {
            ReverseCurveMax *= ReverseTopSpeedMultiplier;
            foreach (var wheel in Wheels)
            {
                if (wheel != null && wheel.Throttle)
                    wheel.ReverseSpeed *= ReverseForceMultiplier;
            }
        }

        public void RefreshEngineTuning()
        {
            if (Rigidbody != null && _baseRigidbodyMass > 0f)
                Rigidbody.mass = _baseRigidbodyMass * EngineTypeTuning.CollisionWeightMultiplier;
        }

        protected virtual void Awake()
        {
            Chassis = gameObject;
            _passengerSeats = Chassis.GetComponentsInChildren<CarPassengerSeat>();
            if (DriverSeat == null)
                DriverSeat = Chassis.GetComponentInChildren<CarDriverSeat>();
            _scrapeAudio = Chassis.GetComponentInChildren<ScrapeAudio>();
            _oneShotAudioSource = Chassis.GetComponentInChildren<OneShotAudioSource>();
            _driverAudioSource = _oneShotAudioSource != null ? _oneShotAudioSource.GetComponentInChildren<AudioSource>(true) : Chassis.GetComponentInChildren<AudioSource>(true);
            CreateRevlineSfxSources();
            Rigidbody = Chassis.GetComponent<Rigidbody>();
            CachePowerSlideSolidColliders();
            if (Rigidbody == null)
            {
                enabled = false;
                return;
            }
            // FUCK FUCK FUCK DO NOT TOUCH THIS IM DONE ITS FINE RAISING WILL MAKE KART POP UP
            Rigidbody.maxDepenetrationVelocity = 1.25f;
            GroundMask &= ~((1 << Layers.Junk) | (1 << Layers.NonCollidingJunk));
            Wheels = Chassis.GetComponentsInChildren<CarWheel>();
            _isRevKart = true;
            _baseRigidbodyMass = Rigidbody.mass;
            RefreshEngineTuning();
            ApplyReverseTuning();
            InitializeVisualHandling();
            _exhaustEffects = Chassis.GetComponent<CarExhaustEffects>();
            if (_exhaustEffects == null)
                _exhaustEffects = Chassis.AddComponent<CarExhaustEffects>();
            _exhaustEffects.Initialize(this);
            var powerSlideSpark = Chassis.GetComponent<CarPowerslideSpark>();
            if (powerSlideSpark == null)
                powerSlideSpark = Chassis.AddComponent<CarPowerslideSpark>();
            powerSlideSpark.Initialize(this);
            if (_isRevKart)
            {
                _skidMarks = Chassis.GetComponent<CarSkidMarks>();
                if (_skidMarks == null)
                    _skidMarks = Chassis.AddComponent<CarSkidMarks>();
                _skidMarks.Initialize(this);
                _damageSkidMarks = Chassis.GetComponent<DamageCarSkidMarks>();
                if (_damageSkidMarks == null)
                    _damageSkidMarks = Chassis.AddComponent<DamageCarSkidMarks>();
                _damageSkidMarks.Initialize(this);
            }
            var configuredMaximum = SpeedCurveMax > 1f ? SpeedCurveMax : PowerSlideBoostMaximumSpeed;
            _normalMaximumSpeedEstimate = Mathf.Min(configuredMaximum, PowerSlideBoostMaximumSpeed / RedFireSpeedMultiplier);
            if (CenterOfMass != null)
            {
                Rigidbody.centerOfMass = CenterOfMass.localPosition;
            }
            foreach (var wheel in Wheels)
                wheel.Initialize(this);
            var sharedMaxDistance = 0f;
            foreach (var wheel in Wheels)
            {
                if (wheel != null && wheel.MaxDistance > sharedMaxDistance)
                    sharedMaxDistance = wheel.MaxDistance;
            }
            foreach (var wheel in Wheels)
            {
                if (wheel != null)
                    wheel.MaxDistance = sharedMaxDistance;
            }
            if (_isRevKart)
            {
                var revKartSuspensionStrengthMultiplier = GroundGravityAcceleration / NormalGravityAcceleration;
                var revKartSuspensionDampingMultiplier = Mathf.Sqrt(revKartSuspensionStrengthMultiplier);
                foreach (var wheel in Wheels)
                {
                    if (wheel == null)
                        continue;
                    wheel.Strength *= revKartSuspensionStrengthMultiplier;
                    wheel.Damping *= revKartSuspensionDampingMultiplier;
                }
            }
            foreach (var wheel in Wheels)
                wheel.ForceImmediateGroundSettle();
            var selectedKartWheelVisuals = GetComponent<SelectedKartWheelVisuals>();
            if (selectedKartWheelVisuals != null)
                selectedKartWheelVisuals.CaptureBaseline();

            InitializeSeamContactModification();

            ResetLastSafeLocation();
            FixUp();
#if PLUGIN
            RefreshLastTrackSegmentIndex();
            RefreshPassThroughRegistry();
            Core.OnCoreUpdatePaused += OnPause;
            Core.OnCoreUpdateUnPaused += OnUnPause;
            var continuous = CarController.Config.ContinuousCollisionDetection;
            Rigidbody.collisionDetectionMode = continuous ? CollisionDetectionMode.ContinuousSpeculative : CollisionDetectionMode.Discrete; // speculative, sweeps stop the kart on curved road
            Rigidbody.interpolation = RigidbodyInterpolation.Interpolate;
#endif
        }

#if PLUGIN

        public CarPassengerSeat GetPassengerSeat(int index)
        {
            foreach(var seat in _passengerSeats)
            {
                if (seat.SeatIndex == index)
                    return seat;
            }
            return null;
        }

        public void EnterCar(Reptile.Player player)
        {
            if (DriverSeat == null) return;
            if (CustomDriverAnimatorController != null)
                DriverSeat.controller = CustomDriverAnimatorController;
            _respawnVoicePlayed = false;
            ResetDamageState();
            _seamContactModifier?.SetRider(player != null ? player.gameObject : null);
            DriverSeat.PutInSeat(player);
        }

        public void ExitCar()
        {
            CancelTeleportForRestart();
            if (DriverSeat == null) return;
            _respawnVoicePlayed = false;
            ResetBoostStuff();
            ResetDamageState();
            _seamContactModifier?.ClearRider();
            DriverSeat.ExitSeat();
        }
#endif

        private void DoForcedPause()
        {
            OnPause();
            _forcedPause = true;
        }

        private void UndoForcedPause()
        {
            _forcedPause = false;
            OnUnPause();
        }

        private bool _externalFreeze;

        public void SetExternalFreeze(bool frozen)
        {
            if (frozen)
            {
                if (_forcedPause)
                    return;
                DoForcedPause();
                _externalFreeze = true;
                return;
            }

            if (!_externalFreeze)
                return;
            _externalFreeze = false;
            UndoForcedPause();
        }

        public void ClearReservesAndStop()
        {
            ClearReserveFire();
            _velocityBeforePause = Vector3.zero;
            _angularVelocityBeforePause = Vector3.zero;
            if (Rigidbody != null && !Rigidbody.isKinematic)
            {
                Rigidbody.velocity = Vector3.zero;
                Rigidbody.angularVelocity = Vector3.zero;
            }
        }

        private void OnPause()
        {
            if (_forcedPause) return;
#if PLUGIN
            StopControllerRumble();
#endif
            if (_revlineLoopSource != null && _revlineLoopSource.isPlaying)
                _revlineLoopSource.volume = 0.3f;
            if (_revlineCrowdSource != null)
                _revlineCrowdSource.volume = 0.3f;
            if (Rigidbody == null) return;
            _velocityBeforePause = Rigidbody.velocity;
            _angularVelocityBeforePause = Rigidbody.angularVelocity;
            Rigidbody.isKinematic = true;
        }

        private void OnUnPause()
        {
            if (_forcedPause) return;
            if (_revlineLoopSource != null && _revlineLoopSource.isPlaying)
                _revlineLoopSource.volume = 1f;
            if (_revlineCrowdSource != null)
                _revlineCrowdSource.volume = 1f;
            if (Rigidbody == null) return;
            if (_networkTransformControlled)
            {
                Rigidbody.isKinematic = true;
                Rigidbody.useGravity = false;
                return;
            }
            Rigidbody.isKinematic = _deathRespawnDropKinematic;
            Rigidbody.velocity = _velocityBeforePause;
            Rigidbody.angularVelocity = _angularVelocityBeforePause;
        }
    }
}
