using Revline.Common;
using Reptile;
using UnityEngine;

namespace Revline.Plugin
{
    internal sealed partial class TimeTrialManager : MonoBehaviour
    {
        // Race music/audio
        private void CreateTimeTrialSfxSource()
        {
            if (_timeTrialSfxSource != null)
                return;
            _timeTrialSfxSource = gameObject.AddComponent<AudioSource>();
            _timeTrialSfxSource.playOnAwake = false;
            _timeTrialSfxSource.loop = false;
            _timeTrialSfxSource.spatialBlend = 0f;
            _timeTrialSfxSource.volume = 1f;
            _timeTrialSfxSource.outputAudioMixerGroup = Core.Instance.AudioManager.mixerGroups[(int)CarAudioSource.AudioTypes.SFX];
        }

        private float PlayTimeTrialSfx(string clipName, float volumeScale = 1f)
        {
            var clip = RevlineSfx.Get(clipName);
            if (clip == null)
                return 0f;
            CreateTimeTrialSfxSource();
            _timeTrialSfxSource.PlayOneShot(clip, volumeScale);
            return clip.length;
        }

        private float PlayRvaSfx(string clipName)
        {
            var clip = RevlineSfx.Get(clipName);
            if (clip == null)
                return 0f;
            CreateLapVoiceSfxSource();
            _lapVoiceSfxSource.PlayOneShot(clip, 1.75f);
            return clip.length;
        }

        private void CreateLapVoiceSfxSource()
        {
            if (_lapVoiceSfxSource != null)
                return;
            _lapVoiceSfxSource = gameObject.AddComponent<AudioSource>();
            _lapVoiceSfxSource.playOnAwake = false;
            _lapVoiceSfxSource.loop = false;
            _lapVoiceSfxSource.spatialBlend = 0f;
            _lapVoiceSfxSource.volume = 1f;
            _lapVoiceSfxSource.outputAudioMixerGroup = Core.Instance.AudioManager.mixerGroups[(int)CarAudioSource.AudioTypes.SFX];
        }

        private void PlayCountdownNumber(int number)
        {
            number = Mathf.Clamp(number, 1, 3);
            if (_lastCountdownNumber == number)
                return;
            _lastCountdownNumber = number;
            _countdownPopTimer = CountdownPopDuration;
            PlayTimeTrialSfx("countdown");
            if (_rvaExtendedCountdown)
                PlayRvaSfx(number == 3 ? "rva-ex-three" : number == 2 ? "rva-ex-two" : "rva-ex-one");
            else
                PlayRvaSfx(number == 3 ? "rva-three" : number == 2 ? "rva-two" : "rva-one");
        }

        private void PlayFinishSfx(bool newTrackRecord = false)
        {
            if (_finishSfxPlayed)
                return;
            _finishSfxPlayed = true;
            PlayTimeTrialSfx("highscore");
            PlayRvaSfx(newTrackRecord ? "rva-newtrackrecord" : "rva-finish");
        }
    }
}
