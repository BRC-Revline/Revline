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
    public class Horn : MonoBehaviour
    {
        public float LerpSpeed = 5f;
        private DrivableCar _car;
        private AudioSource _audioSource;
        private float _currentVolume = 0f;
        private void Awake()
        {
            _car = GetComponentInParent<DrivableCar>();
            _audioSource = GetComponent<AudioSource>();
        }

        private void Update()
        {
#if PLUGIN
            if (Core.Instance.IsCorePaused) return;
#endif
            if (_car != null && _car.JumpAnimationActive)
            {
                _currentVolume = 0f;
                _audioSource.volume = 0f;
                if (_audioSource.isPlaying)
                    _audioSource.Stop();
                return;
            }
            var targetVolume = 0f;
            if (_car.HornActive)
            {
                targetVolume = 1f;
                _audioSource.loop = true;
                if (!_audioSource.isPlaying)
                    _audioSource.Play();
            }
            _currentVolume = Mathf.Lerp(_currentVolume, targetVolume, LerpSpeed * Time.deltaTime);
            if (!_car.HornActive && _currentVolume <= 0.1f)
            {
                _currentVolume = 0f;
                if (_audioSource.isPlaying)
                    _audioSource.Stop();
            }
            _audioSource.volume = _currentVolume;
        }
    }
}
