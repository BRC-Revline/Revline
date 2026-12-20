using Revline.Common;
using Revline.UnlockedToolbox;
using UnityEngine;

namespace Revline.Plugin
{
    internal static class RevlineChallengeTriggerRuntime
    {
        internal static void Initialize()
        {
            DrivableCar.OnDeathPlaneEntered += OnDeathPlaneEntered;
        }

        private static void OnDeathPlaneEntered(DrivableCar car, Collider trigger)
        {
            var challenge = trigger != null ? trigger.GetComponentInParent<RevlineChallengeTrigger>() : null;
            if (challenge != null)
                RevlineChallenges.Complete(car, challenge.ChallengeId);
        }
    }
}
