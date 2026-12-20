using System;
using UnityEngine;

namespace Revline.Common
{
    [DefaultExecutionOrder(10010)]
    public sealed class CarPowerslideSpark : MonoBehaviour
    {
        public bool ShowPowerslideSpark = false;
        private const string MainBundleName = "revline-main";
        private const string FrictionEffectPath = "assets/revlinemain/frictioneffect/frictioneffect.prefab";
        private const float SparkScale = 0.05f;
        private const float GroundOffset = 0.025f;
        private const float ResolveRetryDelay = 1f;

        private static readonly int ColorProperty = Shader.PropertyToID("_Color");
        private static readonly int MainTexProperty = Shader.PropertyToID("_MainTex");
        private static readonly int ShadeEnvLightProperty = Shader.PropertyToID("_ShadeEnvLight");
        private static readonly int ShadeEnvShadowProperty = Shader.PropertyToID("_ShadeEnvShadow");
        private static readonly int ShadeLightTintProperty = Shader.PropertyToID("_ShadeLightTint");
        private static readonly int ShadeShadowTintProperty = Shader.PropertyToID("_ShadeShadowTint");
        private static readonly int ShadeSunLightProperty = Shader.PropertyToID("_ShadeSunLight");
        private static readonly int WorldSpaceLightPosProperty = Shader.PropertyToID("_WorldSpaceLightPos0");
        private static GameObject _template;
        private static Shader _characterShader;

        private DrivableCar _car;
        private CarWheel _leftRearWheel;
        private CarWheel _rightRearWheel;
        private SparkInstance _leftSpark;
        private SparkInstance _rightSpark;
        private Material _sparkMaterial;
        private Color _sparkColor = new Color(float.NaN, 0f, 0f, 0f);
        private float _nextResolveTime;

        public void Initialize(DrivableCar car)
        {
            _car = car;
            ResolveRearWheels();
            TryCreateSparks();
        }

        private void LateUpdate()
        {
            if (_car == null)
                return;

            if (_leftSpark == null || _rightSpark == null)
            {
                if (Time.unscaledTime >= _nextResolveTime)
                {
                    _nextResolveTime = Time.unscaledTime + ResolveRetryDelay;
                    TryCreateSparks();
                }
                return;
            }

            var active = ShowPowerslideSpark && _car.PowerSliding;
            var charge = Mathf.Clamp01(_car.PowerSlideBoostCharge);
            var color = GetSparkColor(charge, _car.PowerSlideBoostReady);
            SetSparkColor(color);
            UpdateSpark(_leftSpark, _leftRearWheel, active);
            UpdateSpark(_rightSpark, _rightRearWheel, active);
        }

        private void ResolveRearWheels()
        {
            _leftRearWheel = null;
            _rightRearWheel = null;
            if (_car == null || _car.Wheels == null)
                return;

            CarWheel rearA = null;
            CarWheel rearB = null;
            var rearAZ = float.PositiveInfinity;
            var rearBZ = float.PositiveInfinity;

            for (var pass = 0; pass < 2 && (rearA == null || rearB == null); pass++)
            {
                rearA = null;
                rearB = null;
                rearAZ = float.PositiveInfinity;
                rearBZ = float.PositiveInfinity;

                for (var i = 0; i < _car.Wheels.Length; i++)
                {
                    var wheel = _car.Wheels[i];
                    if (wheel == null || pass == 0 && wheel.Steer)
                        continue;

                    var localZ = _car.transform.InverseTransformPoint(wheel.transform.position).z;
                    if (localZ < rearAZ)
                    {
                        rearB = rearA;
                        rearBZ = rearAZ;
                        rearA = wheel;
                        rearAZ = localZ;
                    }
                    else if (localZ < rearBZ)
                    {
                        rearB = wheel;
                        rearBZ = localZ;
                    }
                }
            }

            if (rearA == null || rearB == null)
                return;

            var aX = _car.transform.InverseTransformPoint(rearA.transform.position).x;
            var bX = _car.transform.InverseTransformPoint(rearB.transform.position).x;
            if (aX <= bX)
            {
                _leftRearWheel = rearA;
                _rightRearWheel = rearB;
            }
            else
            {
                _leftRearWheel = rearB;
                _rightRearWheel = rearA;
            }
        }

        private void TryCreateSparks()
        {
            if (_leftRearWheel == null || _rightRearWheel == null)
                ResolveRearWheels();
            if (_leftRearWheel == null || _rightRearWheel == null)
                return;
            if (!ResolveTemplate())
                return;

            if (_leftSpark == null)
                _leftSpark = CreateSpark("Revline Powerslide Spark L", _leftRearWheel);
            if (_rightSpark == null)
                _rightSpark = CreateSpark("Revline Powerslide Spark R", _rightRearWheel);
        }

        private SparkInstance CreateSpark(string name, CarWheel wheel)
        {
            var root = Instantiate(_template);
            root.name = name;
            var visualWheel = GetVisualWheelTransform(wheel);
            root.transform.SetParent(visualWheel != null ? visualWheel : transform, false);
            SetSparkWorldScale(root.transform);

            var renderers = root.GetComponentsInChildren<SkinnedMeshRenderer>(true);
            SkinnedMeshRenderer renderer = null;
            for (var i = 0; i < renderers.Length; i++)
            {
                var candidate = renderers[i];
                var keep = renderer == null && string.Equals(candidate.gameObject.name, "Cylinder015", StringComparison.OrdinalIgnoreCase);
                if (keep)
                    renderer = candidate;
                candidate.enabled = false;
            }

            if (renderer == null && renderers.Length > 0)
                renderer = renderers[0];

            var animation = root.GetComponent<Animation>();
            if (animation != null)
            {
                animation.wrapMode = WrapMode.Loop;
                animation.Play();
            }

            if (renderer != null)
            {
                if (_sparkMaterial == null && renderer.sharedMaterial != null)
                {
                    var sourceMaterial = renderer.sharedMaterial;
                    var shader = ResolveCharacterShader();
                    _sparkMaterial = shader != null ? new Material(shader) : new Material(sourceMaterial);
                    _sparkMaterial.name = sourceMaterial.name + " Revline Powerslide";
                    if (_sparkMaterial.HasProperty(MainTexProperty) && sourceMaterial.HasProperty(MainTexProperty))
                    {
                        var texture = sourceMaterial.GetTexture(MainTexProperty);
                        if (texture != null)
                        {
                            _sparkMaterial.SetTexture(MainTexProperty, texture);
                            _sparkMaterial.SetTextureScale(MainTexProperty, sourceMaterial.GetTextureScale(MainTexProperty));
                            _sparkMaterial.SetTextureOffset(MainTexProperty, sourceMaterial.GetTextureOffset(MainTexProperty));
                        }
                    }
                    if (_sparkMaterial.HasProperty(ColorProperty))
                        _sparkMaterial.SetColor(ColorProperty, Color.white);
                    if (_sparkMaterial.HasProperty(ShadeEnvLightProperty))
                        _sparkMaterial.SetFloat(ShadeEnvLightProperty, 0f);
                    if (_sparkMaterial.HasProperty(ShadeEnvShadowProperty))
                        _sparkMaterial.SetFloat(ShadeEnvShadowProperty, 0f);
                    if (_sparkMaterial.HasProperty(ShadeLightTintProperty))
                        _sparkMaterial.SetColor(ShadeLightTintProperty, Color.white);
                    if (_sparkMaterial.HasProperty(ShadeShadowTintProperty))
                        _sparkMaterial.SetColor(ShadeShadowTintProperty, Color.white);
                    if (_sparkMaterial.HasProperty(ShadeSunLightProperty))
                        _sparkMaterial.SetFloat(ShadeSunLightProperty, 0f);
                }
                if (_sparkMaterial != null)
                {
                    renderer.sharedMaterial = _sparkMaterial;
                    var propertyBlock = new MaterialPropertyBlock();
                    renderer.GetPropertyBlock(propertyBlock);
                    propertyBlock.SetVector(WorldSpaceLightPosProperty, new Vector4(0f, 1f, 0f, 0f));
                    renderer.SetPropertyBlock(propertyBlock);
                }

            }

            return new SparkInstance(root, renderer);
        }

        private void UpdateSpark(SparkInstance spark, CarWheel wheel, bool active)
        {
            if (spark == null || spark.Root == null || wheel == null)
                return;

            var grounded = active && wheel.Grounded;
            if (spark.Renderer != null)
                spark.Renderer.enabled = grounded;

            var normal = wheel.Grounded && wheel.GroundNormal.sqrMagnitude > 0.0001f
                ? wheel.GroundNormal.normalized
                : _car.transform.up;
            var visualWheel = GetVisualWheelTransform(wheel);
            if (visualWheel != null && spark.Root.transform.parent != visualWheel)
            {
                spark.Root.transform.SetParent(visualWheel, true);
                SetSparkWorldScale(spark.Root.transform);
            }
            var position = GetVisualGroundPoint(wheel, normal) + normal * GroundOffset;
            var forward = GetVisualWheelForward(visualWheel, normal);
            if (forward.sqrMagnitude < 0.0001f)
                forward = Vector3.ProjectOnPlane(_car.transform.forward, normal);
            if (forward.sqrMagnitude < 0.0001f)
                forward = Vector3.ProjectOnPlane(_car.Rigidbody.velocity, normal);
            if (forward.sqrMagnitude < 0.0001f)
                forward = Vector3.Cross(_car.transform.right, normal);

            spark.Root.transform.position = position;
            spark.Root.transform.rotation = Quaternion.LookRotation(forward.normalized, normal);

        }


        private Vector3 GetVisualWheelForward(Transform visualWheel, Vector3 normal)
        {
            if (visualWheel == null)
                return Vector3.zero;

            var axle = Vector3.ProjectOnPlane(visualWheel.right, normal);
            if (axle.sqrMagnitude < 0.0001f)
                return Vector3.zero;

            var forward = Vector3.Cross(axle.normalized, normal).normalized;
            var carForward = Vector3.ProjectOnPlane(_car.transform.forward, normal);
            if (carForward.sqrMagnitude > 0.0001f && Vector3.Dot(forward, carForward) < 0f)
                forward = -forward;
            return forward;

        }

        private static Transform GetVisualWheelTransform(CarWheel wheel)
        {
            if (wheel == null)
                return null;
            if (wheel.SkidVisual != null)
                return wheel.SkidVisual;
            if (wheel.Mesh != null)
                return wheel.Mesh.transform;
            return wheel.transform;
        }

        private static float GetVisualWheelRadius(CarWheel wheel)
        {
            if (wheel == null)
                return 0f;
            return wheel.SkidVisual != null && wheel.SkidVisualRadius > 0f ? wheel.SkidVisualRadius : wheel.MeshRadius;
        }

        private static Vector3 GetVisualGroundPoint(CarWheel wheel, Vector3 normal)
        {
            var visualWheel = GetVisualWheelTransform(wheel);
            if (visualWheel != null)
                return visualWheel.position - normal * GetVisualWheelRadius(wheel);
            return wheel != null ? wheel.GroundPoint : Vector3.zero;
        }

        private static void SetSparkWorldScale(Transform spark)
        {
            if (spark == null)
                return;

            var parent = spark.parent;
            if (parent == null)
            {
                spark.localScale = Vector3.one * SparkScale;
                return;
            }

            var scale = parent.lossyScale;
            spark.localScale = new Vector3(
                Mathf.Abs(scale.x) > 0.0001f ? SparkScale / Mathf.Abs(scale.x) : SparkScale,
                Mathf.Abs(scale.y) > 0.0001f ? SparkScale / Mathf.Abs(scale.y) : SparkScale,
                Mathf.Abs(scale.z) > 0.0001f ? SparkScale / Mathf.Abs(scale.z) : SparkScale);

        }

        private void SetSparkColor(Color color)
        {
            if (_sparkMaterial == null || ColorApproximatelyEqual(_sparkColor, color))
                return;

            _sparkColor = color;
            if (_sparkMaterial.HasProperty(ColorProperty))
                _sparkMaterial.SetColor(ColorProperty, color);
        }

        private static bool ColorApproximatelyEqual(Color a, Color b)
        {
            return Mathf.Abs(a.r - b.r) < 0.002f &&
                   Mathf.Abs(a.g - b.g) < 0.002f &&
                   Mathf.Abs(a.b - b.b) < 0.002f &&
                   Mathf.Abs(a.a - b.a) < 0.002f;
        }
         
        private void OnDestroy()
        {
            if (_sparkMaterial != null)
                Destroy(_sparkMaterial);
        }


        private static Shader ResolveCharacterShader()
        {
            if (_characterShader != null)
                return _characterShader;

            _characterShader = Shader.Find("LD CrewBoom/Character");
            if (_characterShader != null)
                return _characterShader;

            var shaders = Resources.FindObjectsOfTypeAll<Shader>();
            for (var i = 0; i < shaders.Length; i++)
            {
                var shader = shaders[i];
                if (shader != null && string.Equals(shader.name, "LD CrewBoom/Character", StringComparison.OrdinalIgnoreCase))
                {
                    _characterShader = shader;
                    break;
                }
            }

            return _characterShader;
        }

        private static Color GetSparkColor(float charge, bool ready)
        {
            if (!ready)
                return Color.white;

            var amount = Mathf.InverseLerp(0.5f, 1f, charge);
            return Color.Lerp(Color.white, new Color(1.35f, 1.35f, 2.5f, 1f), amount);
        }


        private static bool ResolveTemplate()
        {
            if (_template != null)
                return true;

            foreach (var bundle in AssetBundle.GetAllLoadedAssetBundles())
            {
                if (bundle == null || !string.Equals(bundle.name, MainBundleName, StringComparison.OrdinalIgnoreCase))
                    continue;

                _template = bundle.LoadAsset<GameObject>(FrictionEffectPath);
                if (_template != null)
                    return true;
            }

            return false;
        }

        private sealed class SparkInstance
        {
            public readonly GameObject Root;
            public readonly SkinnedMeshRenderer Renderer;

            public SparkInstance(GameObject root, SkinnedMeshRenderer renderer)
            {
                Root = root;
                Renderer = renderer;
            }

        }

    }
}
