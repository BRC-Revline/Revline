using System;
using UnityEngine;

namespace Revline.Common
{
    public partial class DrivableCar
    {

        private void UpdateIceSurfaceState()
        {
            // TERRAIN_ICE
            // slowUntilSpeed 100
            // groundFrictionScale 32
            // turnAngleScale 128
            // turnResponseScale 32

            _onIce = false;
            if (Wheels != null)
            {
                for (var i = 0; i < Wheels.Length; i++)
                {
                    var wheel = Wheels[i];
                    if (wheel == null || !wheel.Grounded || wheel.GroundCollider == null)
                        continue;
                    if (wheel.GroundIsIceRoad)
                    {
                        _onIce = true;
                        return;
                    }
                }
            }
            if (!HasGroundContact())
                return;
            CleanupSurfaceRegionTriggers(_iceRegionTriggers);
            if (_iceRegionTriggers.Count == 0)
                return;
            Vector3 centerGroundPoint;
            if (TryGetCenterGroundPoint(out centerGroundPoint) && IsInsideSurfaceRegion(_iceRegionTriggers, centerGroundPoint))
                _onIce = true;
        }

        private void TrackIceRegionTrigger(Collider other, bool entering)
        {
            if (other == null || !other.isTrigger || !(TrackToolboxLookup.Get(other.transform).IceRoad || HasSurfaceRegionName(other.transform, "IceRoad")))
                return;
            if (entering)
            {
                if (!_iceRegionTriggers.Contains(other))
                    _iceRegionTriggers.Add(other);
            }
            else
                _iceRegionTriggers.Remove(other);
        }

    }
}
