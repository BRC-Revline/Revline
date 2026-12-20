using UnityEngine;

namespace Revline.Plugin
{
    internal sealed partial class TimeTrialManager : MonoBehaviour
    {
        internal static bool ApiActive => _instance != null && _instance._active;
        internal static bool ApiOnline => ApiActive && _instance._onlineRaceSessionActive;
        internal static int ApiCompletedLaps => ApiActive ? _instance._completedLaps : 0;
        internal static int ApiTotalLaps => ApiActive ? _instance._totalLaps : 0;
        internal static int ApiCurrentCheckpoint => ApiActive ? _instance._currentCheckpoint : 0;
        internal static int ApiCheckpointCount => ApiActive ? _instance._checkpointCount : 0;
        internal static float ApiRaceTime => ApiActive && _instance._raceStarted ? _instance._raceTimer : 0f;
        internal static float ApiLapTime => ApiActive && _instance._raceStarted && !_instance._finished ? Mathf.Max(0f, _instance._raceTimer - _instance._lapStartTime) : 0f;

        internal static RevlineRacePhase ApiPhase
        {
            get
            {
                if (!ApiActive)
                    return RevlineRacePhase.None;
                if (_instance._finished)
                    return RevlineRacePhase.Finished;
                if (_instance._raceStarted)
                    return RevlineRacePhase.Racing;
                if (_instance._onlineRaceWaiting)
                    return RevlineRacePhase.Waiting;
                return RevlineRacePhase.Countdown;
            }
        }
    }
}
