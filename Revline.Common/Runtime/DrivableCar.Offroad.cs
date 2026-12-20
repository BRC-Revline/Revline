using System;
using UnityEngine;

namespace Revline.Common
{
    public partial class DrivableCar
    {
        private void UpdateOffroadSurfaceState()
        {
            _onOffroad = false;
            if (Wheels != null)
            {
                for (var i = 0; i < Wheels.Length; i++)
                {
                    var wheel = Wheels[i];
                    if (wheel == null || !wheel.Grounded || wheel.GroundCollider == null)
                        continue;
                    if (wheel.GroundIsOffroad)
                    {
                        _onOffroad = true;
                        return;
                    }
                }
            }
            if (!HasGroundContact())
                return;
            CleanupSurfaceRegionTriggers(_offroadRegionTriggers);
            if (_offroadRegionTriggers.Count == 0)
                return;
            Vector3 centerGroundPoint;
            if (TryGetCenterGroundPoint(out centerGroundPoint) && IsInsideSurfaceRegion(_offroadRegionTriggers, centerGroundPoint))
                _onOffroad = true;

        }

        private void TrackOffroadRegionTrigger(Collider other, bool entering)
        {
            if (other == null || !other.isTrigger || !(TrackToolboxLookup.Get(other.transform).Offroad || HasSurfaceRegionName(other.transform, "OffRoad")))
                return;
            if (entering)
            {
                if (!_offroadRegionTriggers.Contains(other))
                    _offroadRegionTriggers.Add(other);
            }
            else
                _offroadRegionTriggers.Remove(other);
        }

        private void ApplyOffroadSpeedLimit()
        {
            if (!_isRevKart || !Driving || !_onOffroad || AllWheelsOffGround || Rigidbody == null || DJMaskAkuAkuActive)
                return;

            // SLOWGRASS/SLOWDIRT terrain speed 100/256
            var normal = GetDrivingSurfaceNormal();
            var normalVelocity = Vector3.Project(Rigidbody.velocity, normal);
            var planarVelocity = Rigidbody.velocity - normalVelocity;
            var planarSpeed = planarVelocity.magnitude;
            if (planarSpeed < 0.01f)
                return;

            var targetSpeed = GetCurrentSpeedGateTarget() * CTROffroadSpeedMultiplier;
            if (planarSpeed <= targetSpeed)
                return;

            var resolvedSpeed = Mathf.MoveTowards(planarSpeed, targetSpeed, CTROffroadDeceleration * Time.fixedDeltaTime);
            Rigidbody.velocity = (planarVelocity * (resolvedSpeed / planarSpeed)) + normalVelocity;
        }

    }
}
