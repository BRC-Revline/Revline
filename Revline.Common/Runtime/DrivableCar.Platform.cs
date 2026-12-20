using UnityEngine;

namespace Revline.Common
{
    public partial class DrivableCar
    {
        public bool DebugMovingPlatMomentumPreservation = true;
        private Transform _groundPlatform;
        private Vector3 _groundPlatformPosition;
        private Quaternion _groundPlatformRotation;
        private Rigidbody _groundPlatformBody;
        private bool _groundPlatformMoving;
        private Vector3 _groundPlatformCarryVelocity;
        private Vector3 _groundPlatformCarryAngularVelocity;

        public Vector3 DrivingVelocity => Rigidbody.velocity - _groundPlatformCarryVelocity;

        public Vector3 GetDrivingPointVelocity(Vector3 point)
        {
            return Rigidbody.GetPointVelocity(point) - _groundPlatformCarryVelocity - Vector3.Cross(_groundPlatformCarryAngularVelocity, point - Rigidbody.worldCenterOfMass);
        }

        private void ClearGroundPlatform()
        {
            _groundPlatform = null;
            _groundPlatformCarryVelocity = Vector3.zero;
            _groundPlatformCarryAngularVelocity = Vector3.zero;
        }

        private void RemoveGroundPlatformCarry()
        {
            if (_groundPlatformCarryVelocity == Vector3.zero && _groundPlatformCarryAngularVelocity == Vector3.zero)
                return;
            Rigidbody.velocity -= _groundPlatformCarryVelocity;
            Rigidbody.angularVelocity -= _groundPlatformCarryAngularVelocity;
            _groundPlatformCarryVelocity = Vector3.zero;
            _groundPlatformCarryAngularVelocity = Vector3.zero;
        }

        private void UpdateGroundPlatform()
        {
            var previousBody = _groundPlatform != null ? _groundPlatformBody : null;
            _groundPlatformMoving = false;
            if (_groundPlatform != null && Time.fixedDeltaTime > 0f)
            {
                GetGroundPlatformPose(out var platformPosition, out var platformRotation);
                var rotated = !platformRotation.Equals(_groundPlatformRotation);
                if (rotated || !platformPosition.Equals(_groundPlatformPosition))
                {
                    var rotationDelta = platformRotation * Quaternion.Inverse(_groundPlatformRotation);
                    var centerOfMass = Rigidbody.worldCenterOfMass;
                    _groundPlatformCarryVelocity = (platformPosition + (rotationDelta * (centerOfMass - _groundPlatformPosition)) - centerOfMass) / Time.fixedDeltaTime;
                    if (rotated)
                    {
                        rotationDelta.ToAngleAxis(out var angle, out var axis);
                        if (angle > 180f)
                            angle -= 360f;
                        _groundPlatformCarryAngularVelocity = axis * (angle * Mathf.Deg2Rad / Time.fixedDeltaTime);
                    }
                    if (Rigidbody.IsSleeping())
                        Rigidbody.WakeUp();
                    Rigidbody.velocity += _groundPlatformCarryVelocity;
                    Rigidbody.angularVelocity += _groundPlatformCarryAngularVelocity;
                    _groundPlatformMoving = true;
                }
            }

            if (Still && Rigidbody.useGravity && !Rigidbody.IsSleeping())
                Rigidbody.AddForce(-Physics.gravity, ForceMode.Acceleration);

            _groundPlatform = null;
            _groundPlatformBody = null;
            for (var i = 0; i < Wheels.Length; i++)
            {
                var collider = Wheels[i].GroundCollider;
                if (collider == null)
                    continue;
                _groundPlatform = collider.transform;
                _groundPlatformBody = collider.attachedRigidbody;
                GetGroundPlatformPose(out _groundPlatformPosition, out _groundPlatformRotation);
                return;
            }

            if (DebugMovingPlatMomentumPreservation && previousBody != null && previousBody.isKinematic)
                Rigidbody.velocity += previousBody.GetPointVelocity(Rigidbody.position);
        }

        private void GetGroundPlatformPose(out Vector3 position, out Quaternion rotation)
        {
            if (_groundPlatformBody != null)
            {
                position = _groundPlatformBody.position;
                rotation = _groundPlatformBody.rotation;
                return;
            }
            position = _groundPlatform.position;
            rotation = _groundPlatform.rotation;
        }
    }
}
