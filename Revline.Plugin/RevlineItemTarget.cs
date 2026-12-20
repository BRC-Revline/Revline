using Revline.Common;
using Revline.TrackToolbox;
using UnityEngine;

namespace Revline.Plugin
{
    internal static class RevlineItemTargetNotifier
    {
        internal static void NotifyDirectHit(Collider collider, RevlineItemType item, Vector3 position, DrivableCar ownerCar)
        {
            if (RevlineItemTarget.HasTargets)
                RevlineItemTarget.NotifyDirectHit(collider, item, position, IsLocalOwner(ownerCar));
        }

        internal static void NotifyExplosion(Vector3 position, float radius, RevlineItemType item, DrivableCar ownerCar)
        {
            if (RevlineItemTarget.HasTargets)
                RevlineItemTarget.NotifyExplosion(position, radius, item, IsLocalOwner(ownerCar));
        }

        private static bool IsLocalOwner(DrivableCar ownerCar)
        {
            var controller = CarController.Instance;
            return ownerCar != null && controller != null && controller.CurrentCar == ownerCar;
        }
    }
}
