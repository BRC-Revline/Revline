#if PLUGIN
using Reptile;
#endif
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using UnityEngine;

namespace Revline.Common
{
    [RequireComponent(typeof(AudioSource))]
    public class EngineRestingAudio : MonoBehaviour
    {
        public float MaximumSpeed = 1f;
        private DrivableCar _car;
        private AudioSource _audioSource;
        private float _originalSpatialBlend;
        private AudioRolloffMode _originalRolloffMode;
        private float _originalMinDistance;
        private float _originalMaxDistance;
        private float _originalDopplerLevel;
        private bool _worldAudioApplied;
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
            var highestSpeed = 0f;
            var hasGroundedDrivenWheel = false;
            foreach (var wheel in _car.Wheels)
            {
                if (!wheel.Throttle || !wheel.Grounded) continue;
                hasGroundedDrivenWheel = true;
                var speed = Mathf.Abs(wheel.CurrentSpeed);
                if (speed > highestSpeed)
                    highestSpeed = speed;
            }
            if (!hasGroundedDrivenWheel)
                highestSpeed = _car.AllWheelsOffGround ? Vector3.ProjectOnPlane(_car.Rigidbody.velocity, Vector3.up).magnitude : 0f;
            var volumeMultiplier = 0f;
            if (MaximumSpeed > 0f)
                volumeMultiplier = -(Mathf.Min(MaximumSpeed, highestSpeed) / MaximumSpeed) + 1f;
            var timeTrialRevInput = _car.TimeTrialControlLocked && _car.TimeTrialRevInputEnabled && _car.TimeTrialAccelerateHeld && !_car.TimeTrialRevOvercharged;
            var timeTrialRevDecaying = _car.TimeTrialControlLocked && _car.TimeTrialRevInputEnabled && !_car.TimeTrialAccelerateHeld && !_car.TimeTrialRevOvercharged && _car.TimeTrialRevCharge > 0f;
            if (timeTrialRevInput)
            {
                var firstRevBand = Mathf.Clamp01(_car.TimeTrialRevCharge / 0.38f);
                var revResponse = Mathf.Lerp(0.72f, 0.98f, Mathf.Sqrt(firstRevBand));
                volumeMultiplier *= 1f - revResponse;
            }
            else if (timeTrialRevDecaying)
            {
                var decayResponse = Mathf.Lerp(0.2f, 0.72f, Mathf.Sqrt(Mathf.Clamp01(_car.TimeTrialRevCharge)));
                volumeMultiplier *= 1f - decayResponse;
            }

            _audioSource.volume = volumeMultiplier;
            if (volumeMultiplier > 0f && !_car.Damaged && !_car.Respawning && !_audioSource.isPlaying)
                _audioSource.Play();
        }
    }
}
