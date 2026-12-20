using UnityEngine;
using UnityEngine.Rendering;

namespace Revline.Common
{
    public sealed class CarSkidMarks : MonoBehaviour
    {
        private sealed class WheelSkidState
        {
            public CarWheel Wheel;
            public bool Rear;
            public int LastSkid = -1;
            public Vector3 LastSkidPos;
            public Vector3 LastSkidDir;
            public Vector3 LastGroundNormal = Vector3.up;
            public float LastSkidTime;
            public float HalfWidth;
            public Vector3 LivePoint;
            public Vector3 LiveNormal;
            public bool HasLivePoint;
        }
        private struct MarkSection
        {
            public Vector3 Position;
            public Vector3 Normal;
            public Vector3 Left;
            public Vector3 Right;
            public float Time;
            public int Sequence;
            public int PreviousSequence;
            public Transform Ground;
            public Vector3 GroundPosition;
            public Quaternion GroundRotation;
        }

        private const int MaxMarks = 256;
        private const float MinimumSpeed = 2.5f;
        private const float MinimumDistance = 0.03f;
        private const float MarkLifetime = 0.75f;
        private const float MarkFullOpacityDuration = 0.08f;
        private const float SurfaceOffset = 0.02f;
        private const float ChainGraceDuration = 0.12f;
        private const float GroundProbeStart = 0.15f;
        private const float GroundProbeDistance = 0.4f;
        private const int GroundProbeHitCapacity = 8;

        private static Texture2D _texture;
        private static Material _material;
        private DrivableCar _car;
        private WheelSkidState[] _wheelSkids;
        private MarkSection[] _marks;
        private Vector3[] _vertices;
        private Vector3[] _normals;
        private Vector4[] _tangents;
        private Color32[] _colors;
        private Vector2[] _uv;
        private int[] _triangles;
        private Mesh _mesh;
        private GameObject _markObject;
        private int _nextSequence;
        private int _visibleQuadCount;
        private bool _initialized;
        private readonly RaycastHit[] _groundProbeHits = new RaycastHit[GroundProbeHitCapacity];

        public void Initialize(DrivableCar car)
        {
            if (_initialized || car == null || car.Wheels == null)
                return;

            _initialized = true;
            _car = car;
            CreateResources();
            _marks = new MarkSection[MaxMarks];
            _vertices = new Vector3[MaxMarks * 4];
            _normals = new Vector3[MaxMarks * 4];
            _tangents = new Vector4[MaxMarks * 4];
            _colors = new Color32[MaxMarks * 4];
            _uv = new Vector2[MaxMarks * 4];
            _triangles = new int[MaxMarks * 6];

            _mesh = new Mesh();
            _mesh.name = "Revline CTR Tire Mark Mesh";
            _mesh.MarkDynamic();

            _markObject = new GameObject("Revline CTR Tire Marks");
            _markObject.transform.position = Vector3.zero;
            _markObject.transform.rotation = Quaternion.identity;
            _markObject.transform.localScale = Vector3.one;
            var filter = _markObject.AddComponent<MeshFilter>();
            filter.sharedMesh = _mesh;
            var renderer = _markObject.AddComponent<MeshRenderer>();
            renderer.sharedMaterial = _material;
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            renderer.receiveShadows = false;
            renderer.lightProbeUsage = LightProbeUsage.Off;
            renderer.reflectionProbeUsage = ReflectionProbeUsage.Off;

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
            _wheelSkids = new WheelSkidState[_car.Wheels.Length];
            for (var i = 0; i < _car.Wheels.Length; i++)
            {
                var wheel = _car.Wheels[i];
                _wheelSkids[i] = new WheelSkidState
                {
                    Wheel = wheel,
                    Rear = wheel != null && transform.InverseTransformPoint(GetSkidTransform(wheel).position).z <= rearSplit,
                    HalfWidth = wheel != null ? Mathf.Clamp(GetSkidRadius(wheel) * 0.34f, 0.085f, 0.19f) : 0.1f
                };
            }

        }

        private static void CreateResources()
        {
            if (_texture == null)
            {
                _texture = new Texture2D(1, 1, TextureFormat.RGBA32, false, true);
                _texture.name = "Revline CTR Tire Mark";
                _texture.hideFlags = HideFlags.HideAndDontSave;
                _texture.wrapMode = TextureWrapMode.Clamp;
                _texture.filterMode = FilterMode.Point;
                _texture.SetPixel(0, 0, Color.white);
                _texture.Apply(false, true);
            }

            if (_material == null)
            {
                var shader = Shader.Find("Sprites/Default");
                if (shader == null)
                    shader = Shader.Find("Legacy Shaders/Particles/Alpha Blended");
                if (shader == null)
                    shader = Shader.Find("Particles/Standard Unlit");
                _material = new Material(shader);
                _material.name = "Revline CTR Tire Marks";
                _material.hideFlags = HideFlags.HideAndDontSave;
                _material.mainTexture = _texture;
                _material.color = new Color(0f, 0f, 0f, 1f);
                _material.renderQueue = 3010;
            }
        }

        public void UpdateMarks()
        {
            if (!_initialized || _car == null || _wheelSkids == null)
                return;

            FollowMarkGrounds(Time.time);
            if (_car.DamageSkidding)
            {
                for (var i = 0; i < _wheelSkids.Length; i++)
                {
                    if (_wheelSkids[i] == null)
                        continue;
                    _wheelSkids[i].LastSkid = -1;
                    _wheelSkids[i].HasLivePoint = false;
                }
                UpdateSkidmarksMesh();
                return;
            }

            for (var i = 0; i < _wheelSkids.Length; i++)
                UpdateWheelSkid(_wheelSkids[i]);
            UpdateSkidmarksMesh();
        }

        private void UpdateWheelSkid(WheelSkidState state)
        {
            if (state == null || state.Wheel == null)
                return;

            var wheel = state.Wheel;
            var remote = _car.NetworkVisualStateActive;
            var pivotSkid = _car.GroundBrakeTurning || (_car.UTurning && !_car.AllWheelsOffGround);
            var kartSkid = remote ? _car.PowerSliding || _car.NetworkBrakeActive : _car.PowerSliding || _car.AuthoritativeBrakeActive || pivotSkid;

            Vector3 point;
            Vector3 normal;
            Transform ground;
            var hasGround = TryGetWheelSkidTarget(state, remote, out point, out normal, out ground);
            var speedNormal = hasGround ? normal : state.LastGroundNormal;
            var speed = remote
                ? Vector3.ProjectOnPlane(_car.NetworkLinearVelocity, speedNormal).magnitude
                : Vector3.ProjectOnPlane(_car.Rigidbody.GetPointVelocity(GetSkidTransform(wheel).position), speedNormal).magnitude;
            var shouldSkid = (remote || _car.Driving) && speed >= MinimumSpeed && kartSkid;

            if (hasGround && shouldSkid)
            {
                state.LastGroundNormal = normal;
                state.LivePoint = point;
                state.LiveNormal = normal;
                state.HasLivePoint = true;
                EmitWheelSkid(state, point, normal, ground);
                state.LastSkidTime = Time.time;
                return;

            }

            state.HasLivePoint = false;
            if (_car.AllWheelsOffGround || _car.HopTakeoffActive)
            {
                state.LastSkid = -1;
                return;
            }

            if (!shouldSkid && Time.time - state.LastSkidTime > ChainGraceDuration)
                state.LastSkid = -1;
        }

        private bool TryGetWheelSkidTarget(WheelSkidState state, bool remote, out Vector3 point, out Vector3 normal, out Transform ground)
        {
            point = Vector3.zero;
            ground = null;
            normal = state.LastGroundNormal.sqrMagnitude > 0.0001f ? state.LastGroundNormal.normalized : transform.up;
            var wheel = state.Wheel;

            if (!remote)
            {
                if (!wheel.VisualGrounded)
                    return false;
                normal = wheel.VisualGroundNormal.sqrMagnitude > 0.0001f ? wheel.VisualGroundNormal.normalized : (wheel.GroundNormal.sqrMagnitude > 0.0001f ? wheel.GroundNormal.normalized : transform.up);

                var visual = GetSkidTransform(wheel);
                var visualCenter = visual != null ? visual.position : wheel.VisualGroundPoint;
                var planeDistance = Vector3.Dot(visualCenter - wheel.VisualGroundPoint, normal);
                point = visualCenter - (normal * planeDistance) + (normal * SurfaceOffset);
                if (wheel.GroundCollider != null)
                    ground = wheel.GroundCollider.transform;
                return true;

            }

            var visualGroundPoint = GetVisualGroundPoint(wheel, normal);
            var probeHeight = (GetSkidRadius(wheel) * 2f) + GroundProbeStart;
            RaycastHit groundHit;

            if (!TryGetGroundHit(visualGroundPoint + (normal * probeHeight), -normal, probeHeight + GroundProbeDistance, out groundHit))
                return false;
            normal = groundHit.normal.normalized;
            point = groundHit.point + (normal * SurfaceOffset);
            ground = groundHit.collider.transform;
            return true;
        }

        private void EmitWheelSkid(WheelSkidState state, Vector3 point, Vector3 normal, Transform ground)
        {
            if (state.LastSkid >= 0)
            {
                MarkSection previous;
                if (!TryGetMark(state.LastSkid, out previous))
                {
                    state.LastSkid = -1;
                }
                else
                {
                    var displacement = Vector3.ProjectOnPlane(point - previous.Position, normal);
                    if (displacement.sqrMagnitude < MinimumDistance * MinimumDistance)
                        return;
                }
            }

            var previousSequence = state.LastSkid;
            var sequence = _nextSequence++;
            var slot = sequence % MaxMarks;
            var mark = new MarkSection
            {
                Position = point,
                Normal = normal,
                Left = point,
                Right = point,
                Time = Time.time,
                Sequence = sequence,
                PreviousSequence = previousSequence,
                Ground = ground
            };
            if (ground != null)
            {
                mark.GroundPosition = ground.position;
                mark.GroundRotation = ground.rotation;
            }

            if (previousSequence >= 0)
            {
                MarkSection previous;

                if (TryGetMark(previousSequence, out previous))
                {
                    var segment = point - previous.Position;
                    var previousDirection = Vector3.ProjectOnPlane(segment, previous.Normal);
                    var currentDirection = Vector3.ProjectOnPlane(segment, normal);
                    if (previousDirection.sqrMagnitude > 0.000001f && currentDirection.sqrMagnitude > 0.000001f)
                    {
                        previousDirection.Normalize();
                        currentDirection.Normalize();
                        var previousWidthDirection = Vector3.Cross(previous.Normal, previousDirection).normalized;
                        var currentWidthDirection = Vector3.Cross(normal, currentDirection).normalized;
                        if (state.LastSkidDir.sqrMagnitude > 0.0001f && Vector3.Dot(previousWidthDirection, state.LastSkidDir) < 0f)
                            previousWidthDirection = -previousWidthDirection;
                        if (Vector3.Dot(currentWidthDirection, previousWidthDirection) < 0f)
                            currentWidthDirection = -currentWidthDirection;
                        state.LastSkidDir = currentWidthDirection;
                        var halfWidth = state.HalfWidth;
                        previous.Left = previous.Position - (previousWidthDirection * halfWidth);
                        previous.Right = previous.Position + (previousWidthDirection * halfWidth);
                        mark.Left = point - (currentWidthDirection * halfWidth);
                        mark.Right = point + (currentWidthDirection * halfWidth);
                        _marks[previousSequence % MaxMarks] = previous;
                    }
                    else
                    {
                        mark.PreviousSequence = -1;
                    }
                }
                else
                {
                    mark.PreviousSequence = -1;
                }

            }

            _marks[slot] = mark;
            state.LastSkid = sequence;
            state.LastSkidPos = point;

        }

        private bool TryGetMark(int sequence, out MarkSection mark)
        {
            mark = new MarkSection();
            if (sequence < 0 || _marks == null)
                return false;
            var slot = sequence % MaxMarks;
            mark = _marks[slot];
            return mark.Sequence == sequence && Time.time - mark.Time <= MarkLifetime;
        }

        private bool TryGetLiveState(int sequence, out WheelSkidState state)
        {
            state = null;
            if (_wheelSkids == null)
                return false;
            for (var i = 0; i < _wheelSkids.Length; i++)
            {
                var candidate = _wheelSkids[i];
                if (candidate != null && candidate.HasLivePoint && candidate.LastSkid == sequence)
                {
                    state = candidate;
                    return true;
                }
            }
            return false;

        }

        private void UpdateSkidmarksMesh()
        {
            if (_mesh == null || _marks == null)
                return;

            var now = Time.time;
            var quad = 0;
            for (var i = 0; i < MaxMarks && quad < MaxMarks; i++)
            {
                var current = _marks[i];
                if (current.Time <= 0f || now - current.Time > MarkLifetime || current.PreviousSequence < 0)
                    continue;

                MarkSection previous;
                if (!TryGetMark(current.PreviousSequence, out previous))
                    continue;

                WheelSkidState liveState;
                if (TryGetLiveState(current.Sequence, out liveState))
                {
                    var liveNormal = liveState.LiveNormal.sqrMagnitude > 0.0001f ? liveState.LiveNormal.normalized : current.Normal;
                    var liveDirection = Vector3.ProjectOnPlane(liveState.LivePoint - previous.Position, liveNormal);
                    if (liveDirection.sqrMagnitude > 0.000001f)
                    {
                        liveDirection.Normalize();
                        var widthDirection = Vector3.Cross(liveNormal, liveDirection).normalized;
                        var storedWidth = current.Right - current.Left;
                        if (storedWidth.sqrMagnitude > 0.0001f && Vector3.Dot(widthDirection, storedWidth) < 0f)
                            widthDirection = -widthDirection;
                        current.Position = liveState.LivePoint;
                        current.Normal = liveNormal;
                        current.Left = current.Position - (widthDirection * liveState.HalfWidth);
                        current.Right = current.Position + (widthDirection * liveState.HalfWidth);
                    }
                }

                var age = now - current.Time;
                var alpha = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01((MarkLifetime - age) / (MarkLifetime - MarkFullOpacityDuration)));
                var color = new Color32(255, 255, 255, (byte)Mathf.RoundToInt(alpha * 255f));
                var vertex = quad * 4;
                var triangle = quad * 6;

                _vertices[vertex] = previous.Left;
                _vertices[vertex + 1] = previous.Right;
                _vertices[vertex + 2] = current.Left;
                _vertices[vertex + 3] = current.Right;

                _normals[vertex] = previous.Normal;
                _normals[vertex + 1] = previous.Normal;
                _normals[vertex + 2] = current.Normal;
                _normals[vertex + 3] = current.Normal;

                var tangentDirection = current.Position - previous.Position;
                if (tangentDirection.sqrMagnitude < 0.0001f)
                    tangentDirection = transform.forward;
                tangentDirection.Normalize();
                var tangent = new Vector4(tangentDirection.x, tangentDirection.y, tangentDirection.z, 1f);
                _tangents[vertex] = tangent;
                _tangents[vertex + 1] = tangent;
                _tangents[vertex + 2] = tangent;
                _tangents[vertex + 3] = tangent;

                _colors[vertex] = color;
                _colors[vertex + 1] = color;
                _colors[vertex + 2] = color;
                _colors[vertex + 3] = color;

                _uv[vertex] = new Vector2(0f, 0f);
                _uv[vertex + 1] = new Vector2(0f, 1f);
                _uv[vertex + 2] = new Vector2(1f, 0f);
                _uv[vertex + 3] = new Vector2(1f, 1f);

                _triangles[triangle] = vertex;
                _triangles[triangle + 1] = vertex + 2;
                _triangles[triangle + 2] = vertex + 1;
                _triangles[triangle + 3] = vertex + 1;
                _triangles[triangle + 4] = vertex + 2;
                _triangles[triangle + 5] = vertex + 3;
                quad++;
            }

            for (var i = quad * 6; i < _visibleQuadCount * 6 && i < _triangles.Length; i++)
                _triangles[i] = 0;
            _visibleQuadCount = quad;

            _mesh.Clear(false);
            _mesh.vertices = _vertices;
            _mesh.normals = _normals;
            _mesh.tangents = _tangents;
            _mesh.colors32 = _colors;
            _mesh.uv = _uv;
            _mesh.triangles = _triangles;
            _mesh.RecalculateBounds();
        }
        private void FollowMarkGrounds(float now)
        {
            Transform ground = null;
            var groundValid = false;
            var groundPosition = Vector3.zero;
            var groundRotation = Quaternion.identity;
            for (var i = 0; i < MaxMarks; i++)
            {
                var mark = _marks[i];
                if (ReferenceEquals(mark.Ground, null) || mark.Time <= 0f || now - mark.Time > MarkLifetime)
                    continue;
                if (!ReferenceEquals(mark.Ground, ground))
                {
                    ground = mark.Ground;
                    groundValid = ground != null;
                    if (groundValid)
                    {
                        groundPosition = ground.position;
                        groundRotation = ground.rotation;
                    }
                }
                if (!groundValid || (groundPosition.Equals(mark.GroundPosition) && groundRotation.Equals(mark.GroundRotation)))
                    continue;
                var rotationDelta = groundRotation * Quaternion.Inverse(mark.GroundRotation);
                mark.Position = groundPosition + (rotationDelta * (mark.Position - mark.GroundPosition));
                mark.Left = groundPosition + (rotationDelta * (mark.Left - mark.GroundPosition));
                mark.Right = groundPosition + (rotationDelta * (mark.Right - mark.GroundPosition));
                mark.Normal = rotationDelta * mark.Normal;
                mark.GroundPosition = groundPosition;
                mark.GroundRotation = groundRotation;
                _marks[i] = mark;
            }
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
            if (_mesh != null)
                Destroy(_mesh);
            if (_markObject != null)
                Destroy(_markObject);
        }


    }

}
