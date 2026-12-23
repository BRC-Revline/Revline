using System;
using System.Collections.Concurrent;
using System.Threading;
using Unity.Collections;
using UnityEngine;

namespace Revline.Common
{
    internal sealed class SeamContactModifier : IDisposable
    {
        private static readonly ConcurrentDictionary<int, SeamContactModifier> Registry = new ConcurrentDictionary<int, SeamContactModifier>();
        private static readonly ConcurrentDictionary<int, byte> PassThroughSurfaces = new ConcurrentDictionary<int, byte>();
        private static readonly ConcurrentDictionary<int, byte> WallSurfaces = new ConcurrentDictionary<int, byte>();
        private static readonly object EventLock = new object();
        private static int _eventUsers;

        private readonly Collider[] _colliders;
        private readonly int[] _colliderIds;
        private readonly bool[] _originalModifiableContactFlags;
        private Collider[] _riderColliders = Array.Empty<Collider>();
        private int[] _riderColliderIds = Array.Empty<int>();
        private bool[] _riderOriginalFlags = Array.Empty<bool>();
        private bool _disposed;
        private int _floorVersion;
        private int _floorStep;
        private int _ceilingStep = -2;
        private bool _floorActive;
        private Vector3 _floorPoint;
        private Vector3 _floorNormal;
        private float _floorUnderBodyHeight;
        private WallNormals _floorWalls;
        private WheelSurfaces _floorWheels;
        private bool _floorWheelSupported;
        private int _motionVersion;
        private bool _motionActive;
        private Vector3 _motionVelocity;
        private Vector3 _motionAngularVelocity;
        private Vector3 _motionCenterOfMass;
        private float _motionMass;
        private float _motionAllowedSpeed;

        internal struct WallNormals
        {
            private const int Capacity = 8;
            private const float MatchMinimumDot = 0.95f;
            private Vector3 _a;
            private Vector3 _b;
            private Vector3 _c;
            private Vector3 _d;
            private Vector3 _e;
            private Vector3 _f;
            private Vector3 _g;
            private Vector3 _h;
            private int _count;

            public void Add(Vector3 normal)
            {
                if (_count >= Capacity || Matches(normal))
                    return;
                if (_count == 0) _a = normal;
                else if (_count == 1) _b = normal;
                else if (_count == 2) _c = normal;
                else if (_count == 3) _d = normal;
                else if (_count == 4) _e = normal;
                else if (_count == 5) _f = normal;
                else if (_count == 6) _g = normal;
                else _h = normal;
                _count++;
            }

            public bool Matches(Vector3 normal)
            {
                if (_count == 0)
                    return false;
                var magnitude = normal.magnitude;
                if (magnitude < 0.0001f)
                    return false;
                var minimumDot = MatchMinimumDot * magnitude;
                return Vector3.Dot(_a, normal) >= minimumDot
                    || (_count > 1 && Vector3.Dot(_b, normal) >= minimumDot)
                    || (_count > 2 && Vector3.Dot(_c, normal) >= minimumDot)
                    || (_count > 3 && Vector3.Dot(_d, normal) >= minimumDot)
                    || (_count > 4 && Vector3.Dot(_e, normal) >= minimumDot)
                    || (_count > 5 && Vector3.Dot(_f, normal) >= minimumDot)
                    || (_count > 6 && Vector3.Dot(_g, normal) >= minimumDot)
                    || (_count > 7 && Vector3.Dot(_h, normal) >= minimumDot);
            }
        }

        internal struct WheelSurfaces
        {
            private const int Capacity = 12;
            private const float SeamHeightTolerance = 0.05f;
            private const float SeamTieTolerance = 0.01f;
            private Vector3 _pointA, _pointB, _pointC, _pointD, _pointE, _pointF, _pointG, _pointH, _pointI, _pointJ, _pointK, _pointL;
            private Vector3 _normalA, _normalB, _normalC, _normalD, _normalE, _normalF, _normalG, _normalH, _normalI, _normalJ, _normalK, _normalL;
            private int _count;

            public void Add(Vector3 point, Vector3 normal)
            {
                if (_count >= Capacity || normal.sqrMagnitude < 0.0001f)
                    return;
                normal.Normalize();
                if (_count == 0) { _pointA = point; _normalA = normal; }
                else if (_count == 1) { _pointB = point; _normalB = normal; }
                else if (_count == 2) { _pointC = point; _normalC = normal; }
                else if (_count == 3) { _pointD = point; _normalD = normal; }
                else if (_count == 4) { _pointE = point; _normalE = normal; }
                else if (_count == 5) { _pointF = point; _normalF = normal; }
                else if (_count == 6) { _pointG = point; _normalG = normal; }
                else if (_count == 7) { _pointH = point; _normalH = normal; }
                else if (_count == 8) { _pointI = point; _normalI = normal; }
                else if (_count == 9) { _pointJ = point; _normalJ = normal; }
                else if (_count == 10) { _pointK = point; _normalK = normal; }
                else { _pointL = point; _normalL = normal; }
                _count++;
            }

            private void Get(int index, out Vector3 point, out Vector3 normal)
            {
                if (index == 0) { point = _pointA; normal = _normalA; }
                else if (index == 1) { point = _pointB; normal = _normalB; }
                else if (index == 2) { point = _pointC; normal = _normalC; }
                else if (index == 3) { point = _pointD; normal = _normalD; }
                else if (index == 4) { point = _pointE; normal = _normalE; }
                else if (index == 5) { point = _pointF; normal = _normalF; }
                else if (index == 6) { point = _pointG; normal = _normalG; }
                else if (index == 7) { point = _pointH; normal = _normalH; }
                else if (index == 8) { point = _pointI; normal = _normalI; }
                else if (index == 9) { point = _pointJ; normal = _normalJ; }
                else if (index == 10) { point = _pointK; normal = _normalK; }
                else { point = _pointL; normal = _normalL; }
            }

            public bool TrySeamSurface(Vector3 surfacePoint, Vector3 push, out Vector3 surface)
            {
                surface = Vector3.up;
                var nearestHeight = SeamHeightTolerance;
                var nearestDot = 0f;
                var found = false;
                for (var i = 0; i < _count; i++)
                {
                    Get(i, out var point, out var normal);
                    var height = Mathf.Abs(Vector3.Dot(surfacePoint - point, normal));
                    var dot = Vector3.Dot(push, normal);
                    if (height > SeamHeightTolerance || dot <= 0f)
                        continue;
                    if (found && height >= nearestHeight - SeamTieTolerance && (height > nearestHeight + SeamTieTolerance || dot <= nearestDot))
                        continue;
                    nearestHeight = height;
                    nearestDot = dot;
                    surface = normal;
                    found = true;
                }
                return found;
            }

            public Vector3 Nearest(Vector3 push, Vector3 fallback)
            {
                var nearest = fallback;
                var nearestDot = float.MinValue;
                for (var i = 0; i < _count; i++)
                {
                    Get(i, out _, out var normal);
                    var dot = Vector3.Dot(normal, push);
                    if (dot <= nearestDot)
                        continue;
                    nearestDot = dot;
                    nearest = normal;
                }
                return nearest;
            }

            public bool TryRoadSurface(Vector3 contactPoint, Vector3 push, out Vector3 surface)
            {
                surface = Vector3.up;
                if (_count == 0 || Vector3.Dot(push, Vector3.up) < DrivableCar.ContinuousRoadSurfaceMinimumWorldUpDot)
                    return false;
                var nearestDistance = float.MaxValue;
                for (var i = 0; i < _count; i++)
                {
                    Get(i, out var point, out var normal);
                    var distance = Vector3.ProjectOnPlane(contactPoint - point, normal).magnitude;
                    if (distance >= nearestDistance)
                        continue;
                    nearestDistance = distance;
                    surface = normal;
                }
                return Vector3.Angle(push, surface) <= DrivableCar.SurfaceBendLimitAt(nearestDistance);
            }
        }

        private SeamContactModifier(Collider[] colliders, int[] colliderIds, bool[] originalModifiableContactFlags)
        {
            _colliders = colliders;
            _colliderIds = colliderIds;
            _originalModifiableContactFlags = originalModifiableContactFlags;
        }

        public static SeamContactModifier Create(GameObject chassis, Rigidbody rigidbody)
        {
            if (chassis == null || rigidbody == null)
                return null;

            var chassisColliders = chassis.GetComponentsInChildren<Collider>(true);
            var solidCount = 0;
            for (var i = 0; i < chassisColliders.Length; i++)
            {
                var collider = chassisColliders[i];
                if (collider != null && !collider.isTrigger && collider.attachedRigidbody == rigidbody)
                    solidCount++;
            }
            if (solidCount == 0)
                return null;

            var colliders = new Collider[solidCount];
            var colliderIds = new int[solidCount];
            var originalFlags = new bool[solidCount];
            var modifier = new SeamContactModifier(colliders, colliderIds, originalFlags);
            var index = 0;
            for (var i = 0; i < chassisColliders.Length; i++)
            {
                var collider = chassisColliders[i];
                if (collider == null || collider.isTrigger || collider.attachedRigidbody != rigidbody)
                    continue;

                colliders[index] = collider;
                colliderIds[index] = collider.GetInstanceID();
                originalFlags[index] = collider.hasModifiableContacts;
                collider.hasModifiableContacts = true;
                Registry[colliderIds[index]] = modifier;
                index++;
            }

            lock (EventLock)
            {
                if (_eventUsers++ == 0)
                {
                    Physics.ContactModifyEvent += ModifyContacts;
                    Physics.ContactModifyEventCCD += ModifyContacts;
                }
            }

            return modifier;
        }

        // OLD: 0.82f (35 deg)
        // NEW: 0.5299193f (58 deg)
        private const float RoadPushMinimumUpDot = 0.1736482f; // more than 10 deg above the kart's sideways is road, walls stay solid and can spin it
        private const byte IgnoredSurface = 1;
        private const byte PushedSurface = 2;

        public static void SetPassThroughSurfaces(System.Collections.Generic.List<Collider> ignoredColliders, System.Collections.Generic.List<Collider> pushedColliders)
        {
            PassThroughSurfaces.Clear();
            for (var i = 0; i < pushedColliders.Count; i++)
            {
                if (pushedColliders[i] != null)
                    PassThroughSurfaces[pushedColliders[i].GetInstanceID()] = PushedSurface;
            }
            for (var i = 0; i < ignoredColliders.Count; i++)
            {
                if (ignoredColliders[i] != null)
                    PassThroughSurfaces[ignoredColliders[i].GetInstanceID()] = IgnoredSurface;
            }
        }

        public static void SetWallSurfaces(System.Collections.Generic.List<Collider> wallColliders)
        {
            WallSurfaces.Clear();
            for (var i = 0; i < wallColliders.Count; i++)
            {
                if (wallColliders[i] != null)
                    WallSurfaces[wallColliders[i].GetInstanceID()] = 1;
            }
        }

        public static bool IsPassThroughSurface(Collider collider)
        {
            return collider != null && PassThroughSurfaces.Count > 0 && PassThroughSurfaces.ContainsKey(collider.GetInstanceID());
        }

        public static bool IsKartCollider(Collider collider)
        {
            return collider != null && Registry.ContainsKey(collider.GetInstanceID());
        }


        public void SetRider(GameObject rider)
        {
            ClearRider();
            if (rider == null || _disposed)
                return;
            var colliders = rider.GetComponentsInChildren<Collider>(true);
            var count = 0;
            for (var i = 0; i < colliders.Length; i++)
            {
                if (colliders[i] != null && !colliders[i].isTrigger && !Registry.ContainsKey(colliders[i].GetInstanceID()))
                    count++;
            }
            if (count == 0)
                return;
            _riderColliders = new Collider[count];
            _riderColliderIds = new int[count];
            _riderOriginalFlags = new bool[count];
            var index = 0;
            for (var i = 0; i < colliders.Length; i++)
            {
                var collider = colliders[i];
                if (collider == null || collider.isTrigger || Registry.ContainsKey(collider.GetInstanceID()))
                    continue;
                _riderColliders[index] = collider;
                _riderColliderIds[index] = collider.GetInstanceID();
                _riderOriginalFlags[index] = collider.hasModifiableContacts;
                collider.hasModifiableContacts = true;
                Registry[_riderColliderIds[index]] = this;
                index++;
            }
        }

        public void ClearRider()
        {
            for (var i = 0; i < _riderColliderIds.Length; i++)
            {
                Registry.TryRemove(_riderColliderIds[i], out _);
                var collider = _riderColliders[i];
                if (collider != null)
                    collider.hasModifiableContacts = _riderOriginalFlags[i];
            }
            _riderColliders = Array.Empty<Collider>();
            _riderColliderIds = Array.Empty<int>();
            _riderOriginalFlags = Array.Empty<bool>();
        }

        public void SetFloor(bool active, Vector3 point, Vector3 normal, float underBodyHeight, WallNormals walls = default, WheelSurfaces wheels = default, bool wheelSupported = false)
        {
            Interlocked.Increment(ref _floorVersion);
            _floorStep++;
            _floorActive = active;
            _floorPoint = point;
            _floorNormal = normal;
            _floorUnderBodyHeight = underBodyHeight;
            _floorWalls = walls;
            _floorWheels = wheels;
            _floorWheelSupported = wheelSupported;
            Interlocked.Increment(ref _floorVersion);
        }

        public void SetMotion(bool active, Vector3 velocity, Vector3 angularVelocity, Vector3 centerOfMass, float mass, float allowedSpeed)
        {
            Interlocked.Increment(ref _motionVersion);
            _motionActive = active;
            _motionVelocity = velocity;
            _motionAngularVelocity = angularVelocity;
            _motionCenterOfMass = centerOfMass;
            _motionMass = mass;
            _motionAllowedSpeed = allowedSpeed;
            Interlocked.Increment(ref _motionVersion);
        }

        private bool TryReadMotion(out Vector3 velocity, out Vector3 angularVelocity, out Vector3 centerOfMass, out float mass, out float allowedSpeed)
        {
            for (var attempt = 0; attempt < 3; attempt++)
            {
                var version = Volatile.Read(ref _motionVersion);
                if ((version & 1) != 0)
                    continue;
                var active = _motionActive;
                velocity = _motionVelocity;
                angularVelocity = _motionAngularVelocity;
                centerOfMass = _motionCenterOfMass;
                mass = _motionMass;
                allowedSpeed = _motionAllowedSpeed;
                Thread.MemoryBarrier();
                if (version == Volatile.Read(ref _motionVersion))
                    return active;
            }
            velocity = Vector3.zero;
            angularVelocity = Vector3.zero;
            centerOfMass = Vector3.zero;
            mass = 0f;
            allowedSpeed = 0f;
            return false;
        }

        private void CapContactImpulses(ModifiableContactPair pair, bool firstIsKart)
        {
            if (pair.contactCount == 0 || (firstIsKart ? pair.otherBodyInstanceID : pair.bodyInstanceID) != 0)
                return;
            if (!TryReadMotion(out var velocity, out var angularVelocity, out var centerOfMass, out var mass, out var allowedSpeed) || mass <= 0f)
                return;
            var share = mass / pair.contactCount;
            for (var contactIndex = 0; contactIndex < pair.contactCount; contactIndex++)
            {
                var contactNormal = pair.GetNormal(contactIndex);
                var normalMagnitude = contactNormal.magnitude;
                if (normalMagnitude < 0.0001f)
                    continue;
                var push = (firstIsKart ? contactNormal : -contactNormal) / normalMagnitude;
                var pointVelocity = velocity + Vector3.Cross(angularVelocity, pair.GetPoint(contactIndex) - centerOfMass);
                var approachSpeed = Mathf.Max(0f, -Vector3.Dot(pointVelocity, push));
                pair.SetMaxImpulse(contactIndex, (mass * approachSpeed) + (share * allowedSpeed));
            }
        }

        private bool TryReadFloor(out Vector3 point, out Vector3 normal, out float underBodyHeight, out WallNormals walls, out WheelSurfaces wheels, out bool wheelSupported, out int step)
        {
            for (var attempt = 0; attempt < 3; attempt++)
            {
                var version = Volatile.Read(ref _floorVersion);
                if ((version & 1) != 0)
                    continue;
                var active = _floorActive;
                point = _floorPoint;
                normal = _floorNormal;
                underBodyHeight = _floorUnderBodyHeight;
                walls = _floorWalls;
                wheels = _floorWheels;
                wheelSupported = _floorWheelSupported;
                step = _floorStep;
                Thread.MemoryBarrier();
                if (version == Volatile.Read(ref _floorVersion))
                    return active;
            }
            point = Vector3.zero;
            normal = Vector3.up;
            underBodyHeight = 0f;
            walls = default;
            wheels = default;
            wheelSupported = false;
            step = 0;
            return false;
        }

        public void Dispose()
        {
            if (_disposed)
                return;

            _disposed = true;
            ClearRider();
            SetFloor(false, Vector3.zero, Vector3.up, 0f);
            SetMotion(false, Vector3.zero, Vector3.zero, Vector3.zero, 0f, 0f);
            for (var i = 0; i < _colliderIds.Length; i++)
            {
                SeamContactModifier removed;
                Registry.TryRemove(_colliderIds[i], out removed);
                var collider = i < _colliders.Length ? _colliders[i] : null;
                if (collider != null && i < _originalModifiableContactFlags.Length)
                    collider.hasModifiableContacts = _originalModifiableContactFlags[i];
            }

            lock (EventLock)
            {
                _eventUsers = Mathf.Max(0, _eventUsers - 1);
                if (_eventUsers == 0)
                {
                    Physics.ContactModifyEvent -= ModifyContacts;
                    Physics.ContactModifyEventCCD -= ModifyContacts;
                }
            }
        }

        internal static bool PushesKartSideways(Vector3 push, Vector3 kartUp)
        {
            return Mathf.Abs(Vector3.Dot(push, kartUp)) < RoadPushMinimumUpDot;
        }

        // PhysX normals point from the second collider to the first, so this is the push on the kart
        internal static bool PushesIntoRoad(Vector3 surfacePoint, Vector3 push, Vector3 floorPoint, Vector3 floorNormal, float underBodyHeight)
        {
            return Vector3.Dot(push, floorNormal) < 0f && Vector3.Dot(surfacePoint - floorPoint, floorNormal) < underBodyHeight;
        }

        private static bool PushesKartUpOnly(ModifiableContactPair pair, bool firstIsKart, WallNormals walls)
        {
            if (pair.contactCount == 0)
                return false;
            var kartUp = (firstIsKart ? pair.rotation : pair.otherRotation) * Vector3.up;
            for (var contactIndex = 0; contactIndex < pair.contactCount; contactIndex++)
            {
                var push = pair.GetNormal(contactIndex);
                if (!firstIsKart)
                    push = -push;
                push.Normalize();
                if (PushesKartSideways(push, kartUp) || Vector3.Dot(push, kartUp) < 0f || walls.Matches(push))
                    return false;
            }
            return true;
        }

        private static void ModifyContacts(PhysicsScene scene, NativeArray<ModifiableContactPair> pairs)
        {
            for (var pairIndex = 0; pairIndex < pairs.Length; pairIndex++)
            {
                var pair = pairs[pairIndex];
                SeamContactModifier modifier;
                SeamContactModifier otherModifier;
                var firstIsKart = Registry.TryGetValue(pair.colliderInstanceID, out modifier);
                var secondIsKart = Registry.TryGetValue(pair.otherColliderInstanceID, out otherModifier);
                if (firstIsKart == secondIsKart)
                    continue;
                if (!firstIsKart)
                    modifier = otherModifier;
                var surfaceInstanceId = firstIsKart ? pair.otherColliderInstanceID : pair.colliderInstanceID;
                if (modifier == null || PassThroughSurfaces.ContainsKey(surfaceInstanceId))
                    continue;
                if (!modifier.TryReadFloor(out var floorPoint, out var floorNormal, out var underBodyHeight, out _, out _, out _, out var step) || modifier._ceilingStep == step)
                    continue;
                var wall = WallSurfaces.ContainsKey(surfaceInstanceId);
                for (var contactIndex = 0; contactIndex < pair.contactCount; contactIndex++)
                {
                    var contactNormal = pair.GetNormal(contactIndex);
                    var normalMagnitude = contactNormal.magnitude;
                    if (normalMagnitude < 0.0001f)
                        continue;
                    var push = (firstIsKart ? contactNormal : -contactNormal) / normalMagnitude;
                    if (Vector3.Dot(push, floorNormal) > -RoadPushMinimumUpDot)
                        continue;
                    var surfacePoint = pair.GetPoint(contactIndex) - (push * pair.GetSeparation(contactIndex));
                    if (wall || !PushesIntoRoad(surfacePoint, push, floorPoint, floorNormal, underBodyHeight))
                    {
                        modifier._ceilingStep = step;
                        break;
                    }
                }
            }

            for (var pairIndex = 0; pairIndex < pairs.Length; pairIndex++)
            {
                var pair = pairs[pairIndex];
                SeamContactModifier modifier;
                SeamContactModifier otherModifier;
                var firstIsKart = Registry.TryGetValue(pair.colliderInstanceID, out modifier);
                var secondIsKart = Registry.TryGetValue(pair.otherColliderInstanceID, out otherModifier);
                if (firstIsKart == secondIsKart)
                {
                    if (firstIsKart)
                    {
                        for (var contactIndex = 0; contactIndex < pair.contactCount; contactIndex++)
                            pair.IgnoreContact(contactIndex);
                    }
                    continue;
                }
                if (!firstIsKart)
                    modifier = otherModifier;

                var surfaceInstanceId = firstIsKart ? pair.otherColliderInstanceID : pair.colliderInstanceID;
                byte passThroughType;
                if (PassThroughSurfaces.TryGetValue(surfaceInstanceId, out passThroughType))
                {
                    if (passThroughType == IgnoredSurface)
                    {
                        for (var contactIndex = 0; contactIndex < pair.contactCount; contactIndex++)
                            pair.IgnoreContact(contactIndex);
                    }
                    else
                    {
                        pair.massProperties = new ModifiableMassProperties
                        {
                            inverseMassScale = firstIsKart ? 0f : 1f,
                            inverseInertiaScale = firstIsKart ? 0f : 1f,
                            otherInverseMassScale = firstIsKart ? 1f : 0f,
                            otherInverseInertiaScale = firstIsKart ? 1f : 0f
                        };
                    }
                    continue;
                }

                if (modifier == null)
                    continue;
                if (WallSurfaces.ContainsKey(surfaceInstanceId))
                {
                    modifier.CapContactImpulses(pair, firstIsKart);
                    continue;
                }
                var hasFloor = modifier.TryReadFloor(out var floorPoint, out var floorNormal, out var underBodyHeight, out var walls, out var wheels, out var wheelSupported, out var step);
                if (hasFloor)
                {
                    for (var contactIndex = 0; contactIndex < pair.contactCount; contactIndex++)
                    {
                        var separation = pair.GetSeparation(contactIndex);
                        var contactNormal = pair.GetNormal(contactIndex);
                        var normalMagnitude = contactNormal.magnitude;
                        if (normalMagnitude < 0.0001f)
                            continue;
                        var push = (firstIsKart ? contactNormal : -contactNormal) / normalMagnitude;
                        var surfacePoint = pair.GetPoint(contactIndex) - (push * separation);
                        // uggghhh reugen darx has weird geo under the road that keeps bonking the kart, flattening anything under the floor fixes, leave this ALONE
                        if (step - modifier._ceilingStep > 1 && PushesIntoRoad(surfacePoint, push, floorPoint, floorNormal, underBodyHeight))
                        {
                            pair.SetNormal(contactIndex, firstIsKart ? floorNormal : -floorNormal);
                            continue;
                        }
                        if (walls.Matches(push))
                            continue;
                        if (wheels.TrySeamSurface(surfacePoint, push, out var surfacePush))
                            pair.SetNormal(contactIndex, firstIsKart ? surfacePush : -surfacePush);
                        else if (wheelSupported && separation < 0f)
                            pair.SetNormal(contactIndex, firstIsKart ? floorNormal : -floorNormal);
                    }
                }

                // road cant turn the kart, so it only pushes the kart up
                // cant spin the kart, steering and the road frame own the kart's rotation, like CTR
                if (PushesKartUpOnly(pair, firstIsKart, walls))
                {
                    pair.massProperties = new ModifiableMassProperties
                    {
                        inverseMassScale = 1f,
                        inverseInertiaScale = firstIsKart ? 0f : 1f,
                        otherInverseMassScale = 1f,
                        otherInverseInertiaScale = firstIsKart ? 1f : 0f
                    };
                }
                modifier.CapContactImpulses(pair, firstIsKart);
            }
        }

    }
}
