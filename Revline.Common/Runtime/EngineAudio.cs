using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using UnityEngine;
#if PLUGIN
using Reptile;
#endif

namespace Revline.Common
{
    [RequireComponent(typeof(AudioSource))]
    public class EngineAudio : MonoBehaviour
    {
        public float MinimumSpeed = 0f;
        public float PitchLerp = 5f;
        public AnimationCurve PitchCurve;
        public float PitchCurveMax = 100f;
        public float AddPitch = 1f;
        private DrivableCar _car;
        private AudioSource _audioSource;
        private float _originalSpatialBlend;
        private AudioRolloffMode _originalRolloffMode;
        private float _originalMinDistance;
        private float _originalMaxDistance;
        private float _originalDopplerLevel;
        private bool _worldAudioApplied;
        private float _currentPitch = 1f;
        private bool _wasTimeTrialRevInput;

        private void Awake()
        {
            _car = GetComponentInParent<DrivableCar>();
            _audioSource = GetComponent<AudioSource>();
            _originalSpatialBlend = _audioSource.spatialBlend;
            _originalRolloffMode = _audioSource.rolloffMode;
            _originalMinDistance = _audioSource.minDistance;
            _originalMaxDistance = _audioSource.maxDistance;
            _originalDopplerLevel = _audioSource.dopplerLevel;
        }

        private float EvaluatePitchCurve(float value)
        {
            var val = Mathf.Min(PitchCurveMax, Mathf.Abs(value)) / PitchCurveMax;
            return PitchCurve.Evaluate(val);
        }

        private void Update()
        {
#if PLUGIN
            if (Core.Instance.IsCorePaused) return;
#endif
            if (DrivableCar.TrackIntroEngineWorldAudio != _worldAudioApplied)
            {
                _worldAudioApplied = DrivableCar.TrackIntroEngineWorldAudio;
                if (_worldAudioApplied)
                {
                    _audioSource.spatialBlend = 1f;
                    _audioSource.rolloffMode = AudioRolloffMode.Linear;
                    _audioSource.minDistance = 3f;
                    _audioSource.maxDistance = 45f;
                    _audioSource.dopplerLevel = 0f;
                }
                else
                {
                    _audioSource.spatialBlend = _originalSpatialBlend;
                    _audioSource.rolloffMode = _originalRolloffMode;
                    _audioSource.minDistance = _originalMinDistance;
                    _audioSource.maxDistance = _originalMaxDistance;
                    _audioSource.dopplerLevel = _originalDopplerLevel;
                }
            }
            var targetPitch = 1f;
            var highestSpeed = 0f;
            var hasGroundedDrivenWheel = false;
            foreach(var wheel in _car.Wheels)
            {
                if (!wheel.Throttle || !wheel.Grounded) continue;
                hasGroundedDrivenWheel = true;
                var speed = Mathf.Abs(wheel.CurrentSpeed);
                if (speed > highestSpeed)
                    highestSpeed = speed;
            }
            var chassisPlanarSpeed = Vector3.ProjectOnPlane(_car.DrivingVelocity, Vector3.up).magnitude;
            if (!hasGroundedDrivenWheel)
                highestSpeed = chassisPlanarSpeed;
            if (chassisPlanarSpeed < DrivableCar.MaximumSpeedForStill && Mathf.Abs(_car.ThrottleAxis) < 0.0001f)
                highestSpeed = 0f;
            var timeTrialRevving = _car.TimeTrialControlLocked && _car.TimeTrialRevInputEnabled && _car.TimeTrialAccelerateHeld && !_car.TimeTrialRevOvercharged;
            var timeTrialRevDecaying = _car.TimeTrialControlLocked && _car.TimeTrialRevInputEnabled && !_car.TimeTrialAccelerateHeld && !_car.TimeTrialRevOvercharged && _car.TimeTrialRevCharge > 0f;
            var timeTrialRevActive = timeTrialRevving || timeTrialRevDecaying;
            var timeTrialRevCharge = timeTrialRevActive ? Mathf.Clamp01(_car.TimeTrialRevCharge) : 0f;
            var tierOneProgress = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(timeTrialRevCharge / 0.46f));
            var tierTwoProgress = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01((timeTrialRevCharge - 0.46f) / 0.24f));
            var tierThreeProgress = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01((timeTrialRevCharge - 0.7f) / 0.3f));
            var tieredRevResponse = 0.04f
                + tierOneProgress * 0.42f
                + tierTwoProgress * 0.24f
                + tierThreeProgress * 0.3f;
            var timeTrialRevResponse = timeTrialRevving
                ? tieredRevResponse
                : timeTrialRevDecaying
                    ? tieredRevResponse * 0.58f
                    : 0f;
            var audioSpeed = highestSpeed;
            if (timeTrialRevActive)
                audioSpeed = Mathf.Max(audioSpeed, PitchCurveMax * timeTrialRevResponse);

            var volumeMultiplier = 1f;
            if (MinimumSpeed > 0f)
                volumeMultiplier = Mathf.Min(MinimumSpeed, highestSpeed) / MinimumSpeed;
            if (timeTrialRevving)
            {
                var tieredVolume = 0.48f
                    + tierOneProgress * 0.28f
                    + tierTwoProgress * 0.12f
                    + tierThreeProgress * 0.12f;
                volumeMultiplier = Mathf.Max(volumeMultiplier, tieredVolume);
            }
            else if (timeTrialRevDecaying)
                volumeMultiplier = Mathf.Max(volumeMultiplier, Mathf.Lerp(0.16f, 0.52f, Mathf.Sqrt(timeTrialRevCharge)));

            var evaluatedPitch = EvaluatePitchCurve(audioSpeed) * AddPitch;
            targetPitch += evaluatedPitch;

            var pitchResponse = timeTrialRevActive ? Mathf.Max(PitchLerp, timeTrialRevving ? 32f : 18f) : PitchLerp;
            if (timeTrialRevActive && !_audioSource.isPlaying)
                _audioSource.Play();
            if (timeTrialRevving && !_wasTimeTrialRevInput)
            {
                _currentPitch = Mathf.Lerp(1f, targetPitch, 0.36f);
                _audioSource.volume = volumeMultiplier;
            }
            else
                _currentPitch = Mathf.Lerp(_currentPitch, targetPitch, pitchResponse * Time.deltaTime);
            _wasTimeTrialRevInput = timeTrialRevActive;
            _audioSource.pitch = _currentPitch;
            _audioSource.volume = volumeMultiplier;
        }
    }
}
