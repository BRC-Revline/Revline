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
    public class CarAudioSource : MonoBehaviour
    {
        public enum AudioTypes
        {
            Master = 0,
            Music = 4,
            SFX = 1,
            UI = 2,
            Gameplay = 3,
            Voices = 5,
            Ambience = 6
        }

        public AudioTypes AudioType = AudioTypes.Gameplay;
        [NonSerialized]
        public bool AlwaysMuted;
        private static readonly List<CarAudioSource> Instances = new List<CarAudioSource>();
        private static bool _externalMute;
        private DrivableCar _car;
        private AudioSource _audioSource;  // BRC audio source
        private bool _paused;
        private void Awake()
        {
            _car = GetComponentInParent<DrivableCar>();
            _audioSource = GetComponent<AudioSource>();
            Instances.Add(this);
            if (_externalMute)
                _audioSource.mute = true;
#if PLUGIN
            _audioSource.outputAudioMixerGroup = Core.Instance.AudioManager.mixerGroups[(int)AudioType];
            Core.OnCoreUpdatePaused += OnPause;
            Core.OnCoreUpdateUnPaused += OnUnPause;
#endif
        }

        private void OnDestroy()
        {
            Instances.Remove(this);
#if PLUGIN
            Core.OnCoreUpdatePaused -= OnPause;
            Core.OnCoreUpdateUnPaused -= OnUnPause;
#endif
        }

        private void OnPause()
        {
            _paused = true;
            _audioSource.mute = true;
        }

        private void OnUnPause()
        {
            _paused = false;
            _audioSource.mute = _externalMute || AlwaysMuted;
        }

        public static void SetExternalMute(bool muted)
        {
            if (_externalMute == muted)
                return;
            _externalMute = muted;
            for (var i = 0; i < Instances.Count; i++)
            {
                var instance = Instances[i];
                if (instance != null && instance._audioSource != null)
                    instance._audioSource.mute = muted || instance._paused || instance.AlwaysMuted;
            }
        }

        private void Update()
        {
#if PLUGIN
            if (Core.Instance.IsCorePaused) return;
#endif
            var carCamera = CarCamera.Instance;
            if (DrivableCar.TrackIntroEngineWorldAudio || carCamera == null || carCamera.Target != _car)
                _audioSource.spatialBlend = 1f;
            else
                _audioSource.spatialBlend = 0f;
        }
    }
}
