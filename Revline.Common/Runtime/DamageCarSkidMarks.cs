using UnityEngine;
using UnityEngine.Rendering;

namespace Revline.Common
{
    public sealed class DamageCarSkidMarks : MonoBehaviour
    {
private sealed class WheelTrack
        {
            public CarWheel Wheel;
            public bool Rear;
            public GameObject MarkObject;
            public Mesh Mesh;
            public Vector3[] Vertices;
            public Color32[] Colors;
            public int[] Triangles;
            public float[] Times;
            public Transform[] Grounds;
            public Vector3[] GroundPositions;
            public Quaternion[] GroundRotations;
            public Transform Ground;
            public Vector3 GroundPosition;
            public Quaternion GroundRotation;
            public int NextSegment;
            public bool HasPrevious;
            public Vector3 PreviousLeft;
            public Vector3 PreviousRight;
            public Vector3 PreviousPoint;
            public Vector3 PreviousWidthDirection;
            public Vector3 SmoothedEmissionPoint;
            public bool HasSmoothedEmissionPoint;
            public Vector3 PreviousRawPoint;
            public bool HasLiveSegment;
            public Vector3 LastGroundContactLocal;
            public Vector3 LastGroundNormal;
            public Vector3 SmoothedGroundNormal;
            public float VisualGroundGraceUntil;
            public bool HasVisualGroundContact;
        }

        private const int LegacySegmentCount = 1536;
        private const float LegacyMinimumSegmentLength = 0.025f;
        private const float LegacyMaximumSegmentLength = 1.6f;
        private const float LegacyTargetSegmentLength = 0.035f;
        private const float LegacySpinoutPointBlend = 0.10f;
        private const float LegacySpinoutWidthResponse = 4f;
        private const float LegacyInitialSegmentLength = 0.025f;
        private const float LegacyGroundNormalResponse = 30f;
        private const float LegacySurfaceOffset = 0.025f;
        private const float LegacyVisualGroundContactGraceDuration = 0.64f;
        private const float MinimumSpeed = 2.5f;
        private const float MarkLifetime = 0.75f;
        private const float MarkFullOpacityDuration = 0.08f;
        private const float RearSlipThreshold = 0.22f;
        private const float FrontSlipThreshold = 0.44f;
        private const float GroundProbeStart = 0.15f;
        private const float GroundProbeDistance = 0.4f;
        private const int GroundProbeHitCapacity = 8;
        private static Texture2D _legacyTexture;
        private static Material _legacyMaterial;
        private DrivableCar _car;
        private WheelTrack[] _legacyTracks;
        private float _legacyRefreshUntil;
        private bool _initialized;
        private readonly RaycastHit[] _groundProbeHits = new RaycastHit[GroundProbeHitCapacity];

        public void Initialize(DrivableCar car)
        {
            if (_initialized || car == null || car.Wheels == null)
                return;
            _initialized = true;
            _car = car;
        }

        public void UpdateMarks()
        {
            if (!_initialized || _car == null)
                return;

            if (_car.SpinoutSkidding)
            {
                CreateLegacyTracks();
                for (var i = 0; i < _legacyTracks.Length; i++)
                    UpdateLegacyTrack(_legacyTracks[i], true);
                _legacyRefreshUntil = Time.time + 0.8f;
                return;
            }

            if (_legacyTracks == null || Time.time > _legacyRefreshUntil)
                return;
            for (var i = 0; i < _legacyTracks.Length; i++)
                UpdateLegacyTrack(_legacyTracks[i], false);

        }

        private void CreateLegacyTracks()
        {
            if (_legacyTracks != null)
                return;

            CreateLegacyResources();
            var minimumWheelZ = float.MaxValue;
            var maximumWheelZ = float.MinValue;
            foreach (var wheel in _car.Wheels)
            {
                if (wheel == null)
                    continue;
                var wheelZ = transform.InverseTransformPoint(GetSkidTransform(wheel).position).z;
                minimumWheelZ = Mathf.Min(minimumWheelZ, wheelZ);
                maximumWheelZ = Mathf.Max(maximumWheelZ, wheelZ);
            }
            var rearSplit = (minimumWheelZ + maximumWheelZ) * 0.5f;
            _legacyTracks = new WheelTrack[_car.Wheels.Length];
            for (var i = 0; i < _car.Wheels.Length; i++)
                _legacyTracks[i] = CreateLegacyTrack(_car.Wheels[i], i, rearSplit);

        }

        private static void CreateLegacyResources()
        {
            if (_legacyTexture == null)
            {
                const int width = 32;
                const int height = 8;
                _legacyTexture = new Texture2D(width, height, TextureFormat.RGBA32, false, true);
                _legacyTexture.name = "Revline CTR Tire Mark";
                _legacyTexture.hideFlags = HideFlags.HideAndDontSave;
                _legacyTexture.wrapMode = TextureWrapMode.Clamp;
                _legacyTexture.filterMode = FilterMode.Bilinear;
                var pixels = new Color32[width * height];
                for (var y = 0; y < height; y++)
                {
                    var edge = Mathf.Abs((((y + 0.5f) / height) * 2f) - 1f);
                    var alpha = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01((1f - edge) / 0.14f));
                    for (var x = 0; x < width; x++)
                    {
                        var grain = 0.98f + (Mathf.Sin((x * 1.71f) + (y * 2.37f)) * 0.02f);
                        pixels[(y * width) + x] = new Color32(255, 255, 255, (byte)Mathf.RoundToInt(alpha * grain * 255f));
                    }
                }
                _legacyTexture.SetPixels32(pixels);
                _legacyTexture.Apply(false, true);

            }

            if (_legacyMaterial == null)
            {
                var shader = Shader.Find("Sprites/Default");
                if (shader == null)
                    shader = Shader.Find("Legacy Shaders/Particles/Alpha Blended");
                if (shader == null)
                    shader = Shader.Find("Particles/Standard Unlit");
                _legacyMaterial = new Material(shader);
                _legacyMaterial.name = "CTR Tire Mark";
                _legacyMaterial.hideFlags = HideFlags.HideAndDontSave;
                _legacyMaterial.mainTexture = _legacyTexture;
                _legacyMaterial.color = new Color(0f, 0f, 0f, 1f);
                _legacyMaterial.renderQueue = 3010;

            }

        }

        private WheelTrack CreateLegacyTrack(CarWheel wheel, int index, float rearSplit)
        {
            var track = new WheelTrack
            {
                Wheel = wheel,
                Rear = wheel != null && transform.InverseTransformPoint(GetSkidTransform(wheel).position).z <= rearSplit,
                Mesh = new Mesh(),
                Vertices = new Vector3[LegacySegmentCount * 4],
                Colors = new Color32[LegacySegmentCount * 4],
                Triangles = new int[LegacySegmentCount * 6],
                Times = new float[LegacySegmentCount],
                Grounds = new Transform[LegacySegmentCount],
                GroundPositions = new Vector3[LegacySegmentCount],
                GroundRotations = new Quaternion[LegacySegmentCount]
            };
            track.Mesh.name = "CTR Tire Mark Mesh";
            track.Mesh.MarkDynamic();
            for (var segment = 0; segment < LegacySegmentCount; segment++)
            {
                var vertex = segment * 4;
                var triangle = segment * 6;
                track.Triangles[triangle] = vertex;
                track.Triangles[triangle + 1] = vertex + 2;
                track.Triangles[triangle + 2] = vertex + 1;
                track.Triangles[triangle + 3] = vertex + 1;
                track.Triangles[triangle + 4] = vertex + 2;
                track.Triangles[triangle + 5] = vertex + 3;
            }
            track.Mesh.vertices = track.Vertices;
            track.Mesh.colors32 = track.Colors;
            track.Mesh.triangles = track.Triangles;
            track.Mesh.uv = BuildLegacyUv();

            var markObject = new GameObject("CTR Tire Mark " + index);
            markObject.transform.position = Vector3.zero;
            markObject.transform.rotation = Quaternion.identity;
            markObject.transform.localScale = Vector3.one;
            track.MarkObject = markObject;
            var filter = markObject.AddComponent<MeshFilter>();
            filter.sharedMesh = track.Mesh;
            var renderer = markObject.AddComponent<MeshRenderer>();
            renderer.sharedMaterial = _legacyMaterial;
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            renderer.receiveShadows = false;
            renderer.lightProbeUsage = LightProbeUsage.Off;
            renderer.reflectionProbeUsage = ReflectionProbeUsage.Off;
            return track;
        }

        private static Vector2[] BuildLegacyUv()
        {
            var uv = new Vector2[LegacySegmentCount * 4];
            for (var segment = 0; segment < LegacySegmentCount; segment++)
            {
                var vertex = segment * 4;
                uv[vertex] = new Vector2(0f, 0f);
                uv[vertex + 1] = new Vector2(0f, 1f);
                uv[vertex + 2] = new Vector2(1f, 0f);
                uv[vertex + 3] = new Vector2(1f, 1f);
            }
            return uv;
        }

        private void UpdateLegacyTrack(WheelTrack track, bool allowEmission)
        {
            if (track == null || track.Wheel == null)
                return;

            FollowLegacyGrounds(track);
            var wheel = track.Wheel;
            var remote = _car.NetworkVisualStateActive;
            var speedNormal = track.LastGroundNormal.sqrMagnitude > 0.0001f ? track.LastGroundNormal : transform.up;
            var speed = remote
                ? Vector3.ProjectOnPlane(_car.NetworkLinearVelocity, speedNormal).magnitude
                : Vector3.ProjectOnPlane(_car.GetDrivingPointVelocity(GetSkidTransform(wheel).position), wheel.GroundNormal).magnitude;
            var pivotSkid = _car.GroundBrakeTurning || (_car.UTurning && !_car.AllWheelsOffGround);
            var kartSkid = remote ? _car.PowerSliding || _car.NetworkBrakeActive : _car.SpinoutSkidding;
            var slipSkid = !remote && wheel.Slipping >= (track.Rear ? RearSlipThreshold : FrontSlipThreshold);
            if (remote)
            {
                var groundNormal = track.LastGroundNormal.sqrMagnitude > 0.0001f ? track.LastGroundNormal.normalized : transform.up;
                var visualGroundPoint = GetVisualGroundPoint(wheel, groundNormal);
                var probeHeight = (GetSkidRadius(wheel) * 2f) + GroundProbeStart;
                RaycastHit groundHit;
                if (TryGetGroundHit(visualGroundPoint + (groundNormal * probeHeight), -groundNormal, probeHeight + GroundProbeDistance, out groundHit))
                {
                    track.LastGroundContactLocal = GetSkidTransform(wheel).InverseTransformPoint(groundHit.point);
                    track.LastGroundNormal = groundHit.normal.normalized;
                    track.VisualGroundGraceUntil = Time.time;
                    track.HasVisualGroundContact = true;
                }
                else
                {
                    track.HasVisualGroundContact = false;
                }
            }
            else if (wheel.Grounded)
            {
                var groundNormal = wheel.GroundNormal.sqrMagnitude > 0.0001f ? wheel.GroundNormal.normalized : transform.up;
                var visualGroundPoint = GetVisualGroundPoint(wheel, groundNormal);
                track.LastGroundContactLocal = GetSkidTransform(wheel).InverseTransformPoint(visualGroundPoint);
                track.LastGroundNormal = groundNormal;
                track.VisualGroundGraceUntil = Time.time + LegacyVisualGroundContactGraceDuration;
                track.HasVisualGroundContact = true;
            }

            var visualContactActive = remote ? track.HasVisualGroundContact : track.HasVisualGroundContact && Time.time <= track.VisualGroundGraceUntil;
            var groundedForEmission = remote || (!_car.AllWheelsOffGround && !_car.HopTakeoffActive);
            var emitting = allowEmission && (remote || _car.Driving) && visualContactActive && groundedForEmission && speed >= MinimumSpeed && (kartSkid || slipSkid);
            if (emitting)
                EmitLegacy(track);
            else
            {
                FinalizeLegacyLiveSegment(track);
                track.HasPrevious = false;
                track.HasSmoothedEmissionPoint = false;
            }

            RefreshLegacyMesh(track);

        }

        private void EmitLegacy(WheelTrack track)
        {
            var wheel = track.Wheel;
            var normal = wheel.Grounded && wheel.GroundNormal.sqrMagnitude > 0.0001f ? wheel.GroundNormal.normalized : track.LastGroundNormal;
            var groundPoint = wheel.Grounded ? GetVisualGroundPoint(wheel, normal) : GetSkidTransform(wheel).TransformPoint(track.LastGroundContactLocal);
            RaycastHit groundHit;
            var probeHeight = (GetSkidRadius(wheel) * 2f) + GroundProbeStart;
            var probeOrigin = groundPoint + (normal * probeHeight);
            if (!TryGetGroundHit(probeOrigin, -normal, probeHeight + GroundProbeDistance, out groundHit))
            {
                FinalizeLegacyLiveSegment(track);
                track.HasPrevious = false;
                track.HasSmoothedEmissionPoint = false;
                return;
            }

            track.Ground = groundHit.collider.transform;
            track.GroundPosition = track.Ground.position;
            track.GroundRotation = track.Ground.rotation;
            var hitNormal = groundHit.normal.normalized;
            var normalBlend = 1f - Mathf.Exp(-LegacyGroundNormalResponse * Time.deltaTime);
            normal = track.SmoothedGroundNormal.sqrMagnitude > 0.0001f
                ? Vector3.Slerp(track.SmoothedGroundNormal, hitNormal, normalBlend).normalized
                : hitNormal;
            track.SmoothedGroundNormal = normal;
            track.LastGroundNormal = normal;

            var rawPoint = groundHit.point + (normal * LegacySurfaceOffset);
            var contactVelocity = _car.NetworkVisualStateActive
                ? Vector3.ProjectOnPlane(_car.NetworkLinearVelocity, normal)
                : Vector3.ProjectOnPlane(_car.GetDrivingPointVelocity(GetSkidTransform(wheel).position), normal);
            var wheelRight = Vector3.ProjectOnPlane(GetSkidTransform(wheel).right, normal);

            if (!track.HasPrevious)
            {
                var initialDirection = contactVelocity.sqrMagnitude > 0.0001f
                    ? contactVelocity.normalized
                    : Vector3.ProjectOnPlane(GetSkidTransform(wheel).forward, normal).normalized;
                if (initialDirection.sqrMagnitude < 0.0001f)
                    initialDirection = Vector3.Cross(wheelRight.normalized, normal).normalized;
                var initialPoint = rawPoint - (initialDirection * LegacyInitialSegmentLength);
                SetLegacyPrevious(track, initialPoint, initialPoint, normal, wheelRight);
                UpdateLegacyLiveSegment(track, rawPoint, normal, wheelRight);
                return;
            }

            var rawMovement = rawPoint - track.PreviousRawPoint;
            var rawDistance = rawMovement.magnitude;
            if (rawDistance > LegacyMaximumSegmentLength)
            {
                FinalizeLegacyLiveSegment(track);
                SetLegacyPrevious(track, rawPoint, rawPoint, normal, wheelRight);
                return;
            }

            while (rawDistance >= LegacyTargetSegmentLength)
            {
                var rawDirection = rawMovement / rawDistance;
                var committedRawPoint = track.PreviousRawPoint + (rawDirection * LegacyTargetSegmentLength);
                var committedPoint = committedRawPoint;
                if (_car.SpinoutSkidding)
                {
                    if (!track.HasSmoothedEmissionPoint)
                    {
                        track.SmoothedEmissionPoint = track.PreviousPoint;
                        track.HasSmoothedEmissionPoint = true;
                    }
                    committedPoint = Vector3.Lerp(track.SmoothedEmissionPoint, committedRawPoint, LegacySpinoutPointBlend);
                    track.SmoothedEmissionPoint = committedPoint;
                }
                else
                {
                    track.SmoothedEmissionPoint = committedPoint;
                    track.HasSmoothedEmissionPoint = true;
                }

                var widthDirection = CalculateLegacyWidthDirection(track, committedPoint, normal, wheelRight, true);
                AddLegacyCommittedSegment(track, committedPoint, widthDirection);
                track.PreviousRawPoint = committedRawPoint;
                track.PreviousPoint = committedPoint;
                track.PreviousWidthDirection = widthDirection;

                rawMovement = rawPoint - track.PreviousRawPoint;
                rawDistance = rawMovement.magnitude;

            }

            UpdateLegacyLiveSegment(track, rawPoint, normal, wheelRight);
        }

        private Vector3 CalculateLegacyWidthDirection(WheelTrack track, Vector3 point, Vector3 normal, Vector3 wheelRight, bool committed)
        {
            var movement = point - track.PreviousPoint;
            var direction = Vector3.ProjectOnPlane(movement, normal);
            if (direction.sqrMagnitude < 0.0001f)
                direction = Vector3.ProjectOnPlane(GetSkidTransform(track.Wheel).forward, normal);

            var pathWidthDirection = direction.sqrMagnitude > 0.0001f
                ? Vector3.Cross(normal, direction.normalized)
                : track.PreviousWidthDirection;
            var widthDirection = _car.SpinoutSkidding && wheelRight.sqrMagnitude > 0.0001f
                ? wheelRight.normalized
                : pathWidthDirection.normalized;

            if (widthDirection.sqrMagnitude < 0.0001f)
                widthDirection = track.PreviousWidthDirection.sqrMagnitude > 0.0001f
                    ? track.PreviousWidthDirection.normalized
                    : Vector3.right;

            if (track.PreviousWidthDirection.sqrMagnitude > 0.0001f)
            {
                if (Vector3.Dot(widthDirection, track.PreviousWidthDirection) < 0f)
                    widthDirection = -widthDirection;
                if (_car.SpinoutSkidding)
                {
                    var widthBlend = committed
                        ? 0.10f
                        : 1f - Mathf.Exp(-LegacySpinoutWidthResponse * Time.deltaTime);
                    widthDirection = Vector3.Slerp(track.PreviousWidthDirection.normalized, widthDirection, widthBlend).normalized;
                }
            }

            return widthDirection.normalized;
        }

        private static void AddLegacyCommittedSegment(WheelTrack track, Vector3 point, Vector3 widthDirection)
        {
            var halfWidth = Mathf.Clamp(GetSkidRadius(track.Wheel) * 0.34f, 0.085f, 0.19f);
            var currentLeft = point - (widthDirection * halfWidth);
            var currentRight = point + (widthDirection * halfWidth);
            WriteLegacySegment(track, track.NextSegment, track.PreviousLeft, track.PreviousRight, currentLeft, currentRight, Time.time);
            track.NextSegment = (track.NextSegment + 1) % LegacySegmentCount;
            track.HasLiveSegment = false;
            track.PreviousLeft = currentLeft;
            track.PreviousRight = currentRight;
        }

        private void UpdateLegacyLiveSegment(WheelTrack track, Vector3 point, Vector3 normal, Vector3 wheelRight)
        {
            var movement = point - track.PreviousPoint;
            if (movement.sqrMagnitude < 0.000001f)
                return;

            var widthDirection = CalculateLegacyWidthDirection(track, point, normal, wheelRight, false);
            var halfWidth = Mathf.Clamp(GetSkidRadius(track.Wheel) * 0.34f, 0.085f, 0.19f);
            var currentLeft = point - (widthDirection * halfWidth);
            var currentRight = point + (widthDirection * halfWidth);
            WriteLegacySegment(track, track.NextSegment, track.PreviousLeft, track.PreviousRight, currentLeft, currentRight, Time.time);
            track.HasLiveSegment = true;
        }

        private static void WriteLegacySegment(WheelTrack track, int segment, Vector3 startLeft, Vector3 startRight, Vector3 endLeft, Vector3 endRight, float time)
        {
            var vertex = segment * 4;
            track.Vertices[vertex] = startLeft;
            track.Vertices[vertex + 1] = startRight;
            track.Vertices[vertex + 2] = endLeft;
            track.Vertices[vertex + 3] = endRight;
            track.Times[segment] = time;
            track.Grounds[segment] = track.Ground;
            track.GroundPositions[segment] = track.GroundPosition;
            track.GroundRotations[segment] = track.GroundRotation;
        }

        private static void FinalizeLegacyLiveSegment(WheelTrack track)
        {
            if (!track.HasLiveSegment)
                return;
            track.NextSegment = (track.NextSegment + 1) % LegacySegmentCount;
            track.HasLiveSegment = false;
        }

        private static void SetLegacyPrevious(WheelTrack track, Vector3 point, Vector3 rawPoint, Vector3 normal, Vector3 wheelRight)
        {
            var widthDirection = Vector3.ProjectOnPlane(wheelRight, normal).normalized;
            if (widthDirection.sqrMagnitude < 0.0001f)
                widthDirection = Vector3.right;
            var halfWidth = Mathf.Clamp(GetSkidRadius(track.Wheel) * 0.34f, 0.085f, 0.19f);
            track.PreviousLeft = point - (widthDirection * halfWidth);
            track.PreviousRight = point + (widthDirection * halfWidth);
            track.PreviousPoint = point;
            track.PreviousRawPoint = rawPoint;
            track.PreviousWidthDirection = widthDirection;
            track.SmoothedEmissionPoint = point;
            track.HasSmoothedEmissionPoint = true;
            track.HasPrevious = true;
            track.HasLiveSegment = false;
        }

        private static void FollowLegacyGrounds(WheelTrack track)
        {
            var now = Time.time;
            Transform ground = null;
            var groundValid = false;
            var groundPosition = Vector3.zero;
            var groundRotation = Quaternion.identity;
            for (var segment = 0; segment < LegacySegmentCount; segment++)
            {
                var segmentGround = track.Grounds[segment];
                if (ReferenceEquals(segmentGround, null) || track.Times[segment] <= 0f || now - track.Times[segment] > MarkLifetime)
                    continue;
                if (!ReferenceEquals(segmentGround, ground))
                {
                    ground = segmentGround;
                    groundValid = ground != null;
                    if (groundValid)
                    {
                        groundPosition = ground.position;
                        groundRotation = ground.rotation;
                    }
                }
                if (!groundValid || (groundPosition.Equals(track.GroundPositions[segment]) && groundRotation.Equals(track.GroundRotations[segment])))
                    continue;
                var oldPosition = track.GroundPositions[segment];
                var rotationDelta = groundRotation * Quaternion.Inverse(track.GroundRotations[segment]);
                var vertex = segment * 4;
                for (var i = vertex; i < vertex + 4; i++)
                    track.Vertices[i] = groundPosition + (rotationDelta * (track.Vertices[i] - oldPosition));
                track.GroundPositions[segment] = groundPosition;
                track.GroundRotations[segment] = groundRotation;
            }

            if (!track.HasPrevious || track.Ground == null)
                return;
            var trackGroundPosition = track.Ground.position;
            var trackGroundRotation = track.Ground.rotation;
            if (trackGroundPosition.Equals(track.GroundPosition) && trackGroundRotation.Equals(track.GroundRotation))
                return;
            var trackOldPosition = track.GroundPosition;
            var trackRotationDelta = trackGroundRotation * Quaternion.Inverse(track.GroundRotation);
            track.PreviousLeft = trackGroundPosition + (trackRotationDelta * (track.PreviousLeft - trackOldPosition));
            track.PreviousRight = trackGroundPosition + (trackRotationDelta * (track.PreviousRight - trackOldPosition));
            track.PreviousPoint = trackGroundPosition + (trackRotationDelta * (track.PreviousPoint - trackOldPosition));
            track.PreviousRawPoint = trackGroundPosition + (trackRotationDelta * (track.PreviousRawPoint - trackOldPosition));
            track.SmoothedEmissionPoint = trackGroundPosition + (trackRotationDelta * (track.SmoothedEmissionPoint - trackOldPosition));
            track.PreviousWidthDirection = trackRotationDelta * track.PreviousWidthDirection;
            track.GroundPosition = trackGroundPosition;
            track.GroundRotation = trackGroundRotation;
        }

        private static void RefreshLegacyMesh(WheelTrack track)
        {
            var now = Time.time;
            var markLifetime = MarkLifetime;
            var fullOpacityDuration = MarkFullOpacityDuration;
            for (var segment = 0; segment < LegacySegmentCount; segment++)
            {
                var age = now - track.Times[segment];
                var alpha = track.Times[segment] > 0f
                    ? Mathf.SmoothStep(0f, 1f, Mathf.Clamp01((markLifetime - age) / (markLifetime - fullOpacityDuration)))
                    : 0f;
                var color = new Color32(255, 255, 255, (byte)Mathf.RoundToInt(alpha * 255f));
                var vertex = segment * 4;
                track.Colors[vertex] = color;
                track.Colors[vertex + 1] = color;
                track.Colors[vertex + 2] = color;
                track.Colors[vertex + 3] = color;
            }
            track.Mesh.vertices = track.Vertices;
            track.Mesh.colors32 = track.Colors;
            track.Mesh.RecalculateBounds();
        }


        private static Transform GetSkidTransform(CarWheel wheel)
        {
            if (wheel.SkidVisual != null)
                return wheel.SkidVisual;
            if (wheel.Mesh != null)
                return wheel.Mesh.transform;
            return wheel.transform;
        }

        private static float GetSkidRadius(CarWheel wheel)
        {
            return wheel.SkidVisual != null && wheel.SkidVisualRadius > 0f ? wheel.SkidVisualRadius : wheel.MeshRadius;
        }

        private static float GetVisualWheelHalfWidth(CarWheel wheel)
        {
            var visual = GetSkidTransform(wheel);
            var fallback = Mathf.Clamp(GetSkidRadius(wheel) * 0.26f, 0.065f, 0.15f);
            if (visual == null)
                return fallback;

            var axle = visual.right;
            if (axle.sqrMagnitude < 0.0001f)
                return fallback;
            axle.Normalize();

            var renderers = visual.GetComponentsInChildren<Renderer>(true);
            if (renderers == null || renderers.Length == 0)
                return fallback;

            var halfWidth = 0f;
            var center = visual.position;
            for (var i = 0; i < renderers.Length; i++)
            {
                var renderer = renderers[i];
                if (renderer == null)
                    continue;
                var bounds = renderer.bounds;
                var projectedCenter = Mathf.Abs(Vector3.Dot(bounds.center - center, axle));
                var projectedExtent =
                    Mathf.Abs(axle.x) * bounds.extents.x +
                    Mathf.Abs(axle.y) * bounds.extents.y +
                    Mathf.Abs(axle.z) * bounds.extents.z;
                halfWidth = Mathf.Max(halfWidth, projectedCenter + projectedExtent);
            }

            if (halfWidth <= 0.001f)
                return fallback;
            return Mathf.Clamp(halfWidth * 0.68f, 0.06f, 0.17f);
        }

        private static Vector3 GetVisualGroundPoint(CarWheel wheel, Vector3 normal)
        {
            if (wheel.SkidVisual != null)
                return wheel.SkidVisual.position - (normal * GetSkidRadius(wheel));
            if (wheel.VisualGroundPoint != Vector3.zero)
                return wheel.VisualGroundPoint;
            if (wheel.Mesh != null)
                return wheel.Mesh.transform.position - (normal * wheel.MeshRadius);
            return wheel.GroundPoint;
        }

        private bool TryGetGroundHit(Vector3 origin, Vector3 direction, float distance, out RaycastHit groundHit)
        {
            groundHit = new RaycastHit();
            var hitCount = Physics.RaycastNonAlloc(origin, direction, _groundProbeHits, distance, _car.GroundMask, QueryTriggerInteraction.Ignore);
            var closestDistance = float.MaxValue;
            var found = false;
            var carRoot = _car.transform.root;
            for (var i = 0; i < hitCount; i++)
            {
                var hit = _groundProbeHits[i];
                if (hit.collider == null || hit.collider.transform.root == carRoot || !_car.IsRoadSurfaceNormal(hit.normal) || hit.distance >= closestDistance)
                    continue;
                closestDistance = hit.distance;
                groundHit = hit;
                found = true;
            }
            return found;

        }

        private void OnDestroy()
        {
            if (_legacyTracks == null)
                return;
            for (var i = 0; i < _legacyTracks.Length; i++)
            {
                var track = _legacyTracks[i];
                if (track == null)
                    continue;
                if (track.MarkObject != null)
                    Destroy(track.MarkObject);
                if (track.Mesh != null)
                    Destroy(track.Mesh);
            }
        }

    }
}
