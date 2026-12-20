using System;
using System.Collections.Generic;
using UnityEngine;

namespace Revline.Common
{
    public partial class DrivableCar
    {
        private void UpdateSurfaceState()
        {
            UpdateOffroadSurfaceState();
            UpdateIceSurfaceState();
        }

        private void TrackSurfaceRegionTrigger(Collider other, bool entering)
        {
            TrackOffroadRegionTrigger(other, entering);
            TrackIceRegionTrigger(other, entering);
        }

        private bool TryGetCenterGroundPoint(out Vector3 groundPoint)
        {
            groundPoint = transform.position;
            if (Wheels == null || Wheels.Length == 0)
                return false;

            var totalRange = 0f;
            var count = 0;
            for (var i = 0; i < Wheels.Length; i++)
            {
                var wheel = Wheels[i];
                if (wheel == null)
                    continue;
                totalRange += wheel.MaxDistance + wheel.StartLength;
                count++;
            }
            if (count == 0)
                return false;

            var probeRange = totalRange / count;
            var origin = transform.position + (Vector3.up * (probeRange * 0.25f));
            RaycastHit hit;
            if (!Physics.Raycast(origin, Vector3.down, out hit, probeRange * 1.25f, GroundMask, QueryTriggerInteraction.Ignore))
                return false;

            groundPoint = hit.point;
            return true;
        }

        private static bool IsInsideSurfaceRegion(List<Collider> triggers, Vector3 centerGroundPoint)
        {
            for (var i = 0; i < triggers.Count; i++)
            {
                var trigger = triggers[i];
                if (trigger == null)
                    continue;
                var closestPoint = trigger.ClosestPoint(centerGroundPoint);
                if ((closestPoint - centerGroundPoint).sqrMagnitude <= 0.0001f)
                    return true;
            }
            return false;
        }

        private static void CleanupSurfaceRegionTriggers(List<Collider> triggers)
        {
            for (var i = triggers.Count - 1; i >= 0; i--)
            {
                if (triggers[i] == null || !triggers[i].enabled || !triggers[i].gameObject.activeInHierarchy)
                    triggers.RemoveAt(i);
            }
        }

        private static bool HasSurfaceRegionName(Transform transform, string surfaceName)
        {
            for (var current = transform; current != null; current = current.parent)
            {
                if (TrackToolboxLookup.NameOf(current).IndexOf(surfaceName, StringComparison.OrdinalIgnoreCase) >= 0)
                    return true;
            }
            return false;
        }
    }
}
