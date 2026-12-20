using System;

namespace Revline.Music
{
#pragma warning disable 0649
    [Serializable]
    internal sealed class MusicMetadata
    {
        public string trackName;
        public string artist;
        public string audioFile;
        public string audioFileFinalLap;
        public string audioFileIntro;
        public float audioFileVolume = 1f;
        public float audioFileFinalLapVolume = 1f;
        public float audioFileIntroVolume = 1f;
        public bool audioFileIntroFadeOut = true;
        public float baseVolume = 1f;
        public bool playOnBoot = true;
        public LoopMetadata loop = new LoopMetadata();
        public LoopMetadata loopFinalLap = new LoopMetadata();
    }

    [Serializable]
    internal sealed class LoopMetadata
    {
        public bool enabled = true;
        public bool useEmbeddedWaveLoop = true;
        public int startSample = -1;
        public int endSample = -1;
        public float startSeconds = -1f;
        public float endSeconds = -1f;
    }
#pragma warning restore 0649
}
