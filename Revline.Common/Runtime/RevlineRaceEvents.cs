using System;

namespace Revline.Common
{
    public static class RevlineRaceEvents
    {
        public static event Action CountdownStarted;
        public static event Action RaceStarted;
        public static event Action<float> FinalLapStarted;
        public static event Action<float> LapVoiceStarted;
        public static event Action RaceEnded;
        public static event Action SessionExited;
        public static event Action<bool, int, bool> RaceCompleted;
        public static event Action RaceRestartPending;
        public static event Action<string, string> MusicTrackAnnounced;
        public static event Action<bool> DJMaskMusicOverrideChanged;
        public static event Action<bool> TrackIntroMusicChanged;
        public static event Action TrackIntroMusicSkipped;
        public static event Action<bool> CreditsMusicChanged;
        public static event Action<CreditsMusicRequest> CreditsMusicRequested;
        public static event Action<bool> RaceArrivalChanged;

        public static void RaiseCountdownStarted()
        {
            CountdownStarted?.Invoke();
        }

        public static void RaiseRaceStarted()
        {
            RaceStarted?.Invoke();
        }

        public static void RaiseFinalLapStarted(float cueDuration)
        {
            FinalLapStarted?.Invoke(cueDuration);
        }

        public static void RaiseLapVoiceStarted(float cueDuration)
        {
            LapVoiceStarted?.Invoke(cueDuration);
        }

        public static void RaiseRaceEnded()
        {
            RaceEnded?.Invoke();
        }

        public static void RaiseSessionExited()
        {
            SessionExited?.Invoke();
        }

        public static void RaiseRaceCompleted(bool onlineRace, int placement, bool newPersonalBest)
        {
            RaceCompleted?.Invoke(onlineRace, placement, newPersonalBest);
        }

        public static void RaiseRaceRestartPending()
        {
            RaceRestartPending?.Invoke();
        }

        public static void RaiseMusicTrackAnnounced(string artist, string trackName)
        {
            MusicTrackAnnounced?.Invoke(artist, trackName);
        }

        public static void RaiseDJMaskMusicOverrideChanged(bool active)
        {
            DJMaskMusicOverrideChanged?.Invoke(active);
        }

        public static void RaiseTrackIntroMusicChanged(bool active)
        {
            TrackIntroMusicChanged?.Invoke(active);
        }

        public static void RaiseTrackIntroMusicSkipped()
        {
            TrackIntroMusicSkipped?.Invoke();
        }

        public static void RaiseCreditsMusicChanged(bool active)
        {
            CreditsMusicChanged?.Invoke(active);
        }

        public static void RaiseCreditsMusicRequested(CreditsMusicRequest request)
        {
            CreditsMusicRequested?.Invoke(request);
        }

        public static void RaiseRaceArrivalChanged(bool active)
        {
            RaceArrivalChanged?.Invoke(active);
        }
    }

    public enum CreditsMusicRequest
    {
        Hold,
        LetFinish,
        Cancel
    }
}
