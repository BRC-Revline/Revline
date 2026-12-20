using System;

namespace Revline.Plugin
{
    public static class RevlineRaceEvents
    {
        public static event Action CountdownStarted
        {
            add => Revline.Common.RevlineRaceEvents.CountdownStarted += value;
            remove => Revline.Common.RevlineRaceEvents.CountdownStarted -= value;
        }

        public static event Action RaceStarted
        {
            add => Revline.Common.RevlineRaceEvents.RaceStarted += value;
            remove => Revline.Common.RevlineRaceEvents.RaceStarted -= value;
        }

        public static event Action<float> FinalLapStarted
        {
            add => Revline.Common.RevlineRaceEvents.FinalLapStarted += value;
            remove => Revline.Common.RevlineRaceEvents.FinalLapStarted -= value;
        }

        public static event Action<float> LapVoiceStarted
        {
            add => Revline.Common.RevlineRaceEvents.LapVoiceStarted += value;
            remove => Revline.Common.RevlineRaceEvents.LapVoiceStarted -= value;
        }

        public static event Action RaceEnded
        {
            add => Revline.Common.RevlineRaceEvents.RaceEnded += value;
            remove => Revline.Common.RevlineRaceEvents.RaceEnded -= value;
        }

        public static event Action SessionExited
        {
            add => Revline.Common.RevlineRaceEvents.SessionExited += value;
            remove => Revline.Common.RevlineRaceEvents.SessionExited -= value;
        }

        public static event Action<bool, int, bool> RaceCompleted
        {
            add => Revline.Common.RevlineRaceEvents.RaceCompleted += value;
            remove => Revline.Common.RevlineRaceEvents.RaceCompleted -= value;
        }

        public static event Action<string, string> MusicTrackAnnounced
        {
            add => Revline.Common.RevlineRaceEvents.MusicTrackAnnounced += value;
            remove => Revline.Common.RevlineRaceEvents.MusicTrackAnnounced -= value;
        }

        internal static void RaiseCountdownStarted() => Revline.Common.RevlineRaceEvents.RaiseCountdownStarted();
        internal static void RaiseRaceStarted() => Revline.Common.RevlineRaceEvents.RaiseRaceStarted();
        internal static void RaiseFinalLapStarted(float cueDuration) => Revline.Common.RevlineRaceEvents.RaiseFinalLapStarted(cueDuration);
        internal static void RaiseLapVoiceStarted(float cueDuration) => Revline.Common.RevlineRaceEvents.RaiseLapVoiceStarted(cueDuration);
        internal static void RaiseRaceEnded() => Revline.Common.RevlineRaceEvents.RaiseRaceEnded();
        internal static void RaiseSessionExited() => Revline.Common.RevlineRaceEvents.RaiseSessionExited();
        internal static void RaiseRaceCompleted(bool onlineRace, int placement, bool newPersonalBest) => Revline.Common.RevlineRaceEvents.RaiseRaceCompleted(onlineRace, placement, newPersonalBest);
        internal static void RaiseDJMaskMusicOverrideChanged(bool active) => Revline.Common.RevlineRaceEvents.RaiseDJMaskMusicOverrideChanged(active);
        internal static void RaiseTrackIntroMusicChanged(bool active) => Revline.Common.RevlineRaceEvents.RaiseTrackIntroMusicChanged(active);
        internal static void RaiseTrackIntroMusicSkipped() => Revline.Common.RevlineRaceEvents.RaiseTrackIntroMusicSkipped();
        internal static void RaiseCreditsMusicChanged(bool active) => Revline.Common.RevlineRaceEvents.RaiseCreditsMusicChanged(active);
        internal static void RaiseRaceArrivalChanged(bool active) => Revline.Common.RevlineRaceEvents.RaiseRaceArrivalChanged(active);
    }
}
