using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using UnityEngine;

namespace Revline.Common
{
    public class OneShotAudioSource : MonoBehaviour
    {
        private AudioSource[] _pooledAudioSources;
        private void Awake()
        {
            _pooledAudioSources = GetComponentsInChildren<AudioSource>();
        }

        private AudioSource GetPooledAudioSource()
        {
            if (_pooledAudioSources == null || _pooledAudioSources.Length == 0)
                _pooledAudioSources = GetComponentsInChildren<AudioSource>(true);

            if (_pooledAudioSources == null || _pooledAudioSources.Length == 0)
                return null;

            AudioSource fallback = null;
            foreach (var audioSource in _pooledAudioSources)
            {
                if (audioSource == null)
                    continue;

                if (fallback == null)
                    fallback = audioSource;

                if (!audioSource.isPlaying)
                    return audioSource;
            }

            return fallback;
        }

        public void Play(AudioClip clip)
        {
            if (clip == null)
                return;

            var audioSource = GetPooledAudioSource();
            if (audioSource == null)
                return;

            audioSource.Stop();
            audioSource.clip = clip;
            audioSource.Play();
        }

    }
}
