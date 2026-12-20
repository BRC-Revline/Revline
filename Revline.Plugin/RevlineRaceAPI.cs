using Revline.AllCityNetwork;
using System;
using UnityEngine;

namespace Revline.Plugin
{
    public enum RevlineRacePhase
    {
        None,
        Waiting,
        Countdown,
        Racing,
        Finished
    }

    public static class RevlineRaceAPI
    {
        public static event Action CountdownStarted;
        public static event Action RaceStarted;
        public static event Action<int, int> LapChanged;
        public static event Action<int> CheckpointReached;
        public static event Action<bool, int, bool> RaceCompleted;
        public static event Action RaceEnded; 

        static RevlineRaceAPI()
        {
            Revline.Common.RevlineRaceEvents.CountdownStarted += OnCountdownStarted;
            Revline.Common.RevlineRaceEvents.RaceStarted += OnRaceStarted;
            Revline.Common.RevlineRaceEvents.RaceCompleted += OnRaceCompleted;
            Revline.Common.RevlineRaceEvents.RaceEnded += OnRaceEnded;
        }

        public static RevlineRacePhase Phase => TimeTrialManager.ApiPhase;
        public static bool InRace => TimeTrialManager.ApiActive;
        public static bool IsRacing => TimeTrialManager.ApiPhase == RevlineRacePhase.Racing;
        public static bool IsFinished => TimeTrialManager.ApiPhase == RevlineRacePhase.Finished;
        public static bool IsOnlineRace => TimeTrialManager.ApiOnline;
        public static bool IsTimeTrial => TimeTrialManager.ApiActive && !TimeTrialManager.ApiOnline;

        public static bool IsQuickRace
        {
            get
            {
                var manager = OnlineRaceManager.Instance;
                return TimeTrialManager.ApiOnline && manager != null && manager.IsQuickRace;
            }
        }

        public static bool IsHost
        {
            get
            {
                if (!TimeTrialManager.ApiActive)
                    return false;
                if (!TimeTrialManager.ApiOnline)
                    return true;
                var manager = OnlineRaceManager.Instance;
                return manager != null && manager.IsHost;
            }
        }

        public static int TotalLaps => TimeTrialManager.ApiTotalLaps;
        public static int CompletedLaps => TimeTrialManager.ApiCompletedLaps;
        public static int CurrentLap => TimeTrialManager.ApiActive ? Math.Min(TimeTrialManager.ApiCompletedLaps + 1, TimeTrialManager.ApiTotalLaps) : 0;
        public static bool IsFinalLap => IsRacing && TimeTrialManager.ApiCompletedLaps + 1 == TimeTrialManager.ApiTotalLaps;
        public static int CurrentCheckpoint => TimeTrialManager.ApiCurrentCheckpoint;
        public static int CheckpointCount => TimeTrialManager.ApiCheckpointCount;
        public static float RaceTime => TimeTrialManager.ApiRaceTime;
        public static float CurrentLapTime => TimeTrialManager.ApiLapTime;

        public static int PlayerCount
        {
            get
            {
                if (!TimeTrialManager.ApiActive)
                    return 0;
                if (!TimeTrialManager.ApiOnline)
                    return 1;
                var manager = OnlineRaceManager.Instance;
                return manager != null ? Math.Max(1, manager.RacerCount) : 1;
            }
        }

        public static int RacePosition
        {
            get
            {
                if (!TimeTrialManager.ApiActive)
                    return 0;
                if (!TimeTrialManager.ApiOnline)
                    return 1;
                var manager = OnlineRaceManager.Instance;
                return manager != null ? manager.CurrentRacePosition : 0;
            }
        }

        internal static void RaiseLapChanged(int lap, int totalLaps)
        {
            var handler = LapChanged;
            if (handler == null)
                return;
            try
            {
                handler(lap, totalLaps);
            }
            catch (Exception exception)
            {
                Debug.LogException(exception);
            }

        }

        internal static void RaiseCheckpointReached(int checkpoint)
        {
            var handler = CheckpointReached;
            if (handler == null)
                return;
            try
            {
                handler(checkpoint);
            }
            catch (Exception exception)
            {
                Debug.LogException(exception);
            }

        }

        private static void OnCountdownStarted()
        {
            Invoke(CountdownStarted);
        }

        private static void OnRaceStarted()
        {
            Invoke(RaceStarted);
        }

        private static void OnRaceEnded()
        {
            Invoke(RaceEnded);
        }

        private static void OnRaceCompleted(bool onlineRace, int placement, bool newPersonalBest)
        {
            var handler = RaceCompleted;
            if (handler == null)
                return;
            try
            {
                handler(onlineRace, placement, newPersonalBest);
            }
            catch (Exception exception)
            {
                Debug.LogException(exception);
            }
        }

        private static void Invoke(Action handler)
        {
            if (handler == null)
                return;
            try
            {
                handler();
            }
            catch (Exception exception)
            {
                Debug.LogException(exception);
            }
        }

    }
}
