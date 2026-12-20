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
    public class TyreAudio : MonoBehaviour
    {

        public float LerpSpeed = 5f; // how quick the tyre audio volume transitions
        public bool PowerslideTyreAudioSFX = true;
        public bool BrakeTyreAudioSFX = true;
        private DrivableCar _car;
        private AudioSource _audioSource;
        private float _currentVolume = 0f;
        
        private void Awake()
        {
            _car = GetComponentInParent<DrivableCar>();
            _audioSource = GetComponent<AudioSource>();
            _audioSource.loop = true;
            _audioSource.volume = 0f;
        }

        private void Update()
        {
#if PLUGIN
            if (Core.Instance.IsCorePaused) return;
#endif
            var targetVolume = 0f;
            var powerslideActive = _car.PowerSliding;
            var groundedUTurnActive = _car.UTurning && !_car.AllWheelsOffGround;
            var planarVelocity = Vector3.ProjectOnPlane(_car.DrivingVelocity, _car.transform.up);
            var movingEnoughForTyreAudio = planarVelocity.sqrMagnitude >= 0.25f;
            if (powerslideActive)
            {
                if (PowerslideTyreAudioSFX && movingEnoughForTyreAudio && !_car.AllWheelsOffGround && _audioSource.clip != null)
                {
                    _audioSource.loop = true;
                    _currentVolume = 0.8f;
                    _audioSource.volume = _currentVolume;
                    if (!_audioSource.isPlaying)
                        _audioSource.Play();
                }
                else
                {
                    _currentVolume = 0f;
                    _audioSource.volume = 0f;
                    if (_audioSource.isPlaying)
                        _audioSource.Stop();
                }
                return;
            }
            foreach(var wheel in _car.Wheels)
            {
                if (!wheel.Grounded || !movingEnoughForTyreAudio)
                    continue;
                if (groundedUTurnActive)
                    continue;
                if (BrakeTyreAudioSFX && _car.BrakeHeld)
                {
                    targetVolume = 1f;
                    break;
                }
                if (wheel.Slipping >= 0.3f)
                {
                    targetVolume = 1f;
                    break;
                }
            }
            if (targetVolume > 0f)
            {
                _audioSource.loop = true;
                if (!_audioSource.isPlaying && _audioSource.clip != null)
                    _audioSource.Play();
            }
            _currentVolume = Mathf.Lerp(_currentVolume, targetVolume, LerpSpeed * Time.deltaTime);
            _audioSource.volume = _currentVolume;
            if (targetVolume <= 0f && _currentVolume <= 0.001f && _audioSource.isPlaying)
                _audioSource.Stop();
        }


    }
}
