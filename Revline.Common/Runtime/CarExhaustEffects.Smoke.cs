#if PLUGIN
using BepInEx;
using Reptile;
#endif
using System;
using System.IO;
using UnityEngine;

namespace Revline.Common
{
    public sealed partial class CarExhaustEffects
    {
        private static Texture2D _brcSmokeRampTexture;
        private static bool _brcSmokeRampLoadAttempted;
        
        private void UpdateBRCSmokeEffects(float smokeRiseMultiplier, float groundedSmokeSpeed)
        {
            var effectScale = Mathf.Max(0.1f, _car.ExhaustEffectScale);
            var smokeColor = GetBRCSmokeColor(_readyBlend);
            var smokePulse = 1f + (_readyBlend * (0.08f + (Mathf.Sin(Time.time * 18f) * 0.06f)));
            var fallingSmoke = !_car.Grounded && _car.Rigidbody.velocity.y < -0.1f;

            for (var index = 0; index < _emitters.Count; index++)
            {
                var emitter = _emitters[index];
                if (emitter.Smoke == null)
                    continue;

                if (emitter.SmokeMaterial != null && emitter.SmokeMaterial.HasProperty("_Color"))
                    emitter.SmokeMaterial.SetColor("_Color", smokeColor);

                var smokeMain = emitter.Smoke.main;
                smokeMain.startLifetime = new ParticleSystem.MinMaxCurve(0.29f, 0.38f + (_smokeIntensity * 0.12f));
                var smokeRearwardSpeedScale = _car.Grounded ? Mathf.Lerp(0.65f, 0.38f, groundedSmokeSpeed) : 0.55f;
                smokeMain.startSpeed = new ParticleSystem.MinMaxCurve(
                    0.07f * smokeRearwardSpeedScale,
                    (0.155f + (_smokeIntensity * 0.105f)) * smokeRearwardSpeedScale);
                smokeMain.startSize = fallingSmoke
                    ? new ParticleSystem.MinMaxCurve(
                        effectScale * (0.176f + (_smokeIntensity * 0.0605f)),
                        effectScale * (0.275f + (_smokeIntensity * 0.165f)) * smokePulse)
                    : new ParticleSystem.MinMaxCurve(
                        effectScale * (0.1595f + (_smokeIntensity * 0.0495f)),
                        effectScale * (0.253f + (_smokeIntensity * 0.132f)) * smokePulse);
                smokeMain.startColor = smokeColor;
                var smokeInheritVelocity = emitter.Smoke.inheritVelocity;
                smokeInheritVelocity.enabled = false;
                var smokeVelocity = emitter.Smoke.velocityOverLifetime;
                smokeVelocity.enabled = false;
                var smokeEmission = emitter.Smoke.emission;
                smokeEmission.rateOverTime = _smokeIntensity > 0.01f && _powerSlideMeterResetSuppressionTimer <= 0f ? (40f + (_smokeIntensity * 84f)) * smokePulse : 0f;
                var smokeShape = emitter.Smoke.shape;
                smokeShape.angle = 2f;
                smokeShape.radius = effectScale * (0.016f + (_smokeIntensity * 0.010f));
                UpdateBRCSmokeParticleMotion(emitter, smokeRiseMultiplier, groundedSmokeSpeed);

            }

        }

        private void UpdateBRCSmokeParticleMotion(ExhaustEmitter emitter, float smokeRiseMultiplier, float groundedSmokeSpeed)
        {
            var system = emitter.Smoke;
            if (system == null || _car.Rigidbody == null)
                return;

            var anchorPosition = emitter.SmokeAnchor.position;
            var anchorRotation = emitter.SmokeAnchor.rotation;
            var hadLastAnchorPose = emitter.HasLastAnchorPosition;
            var lastAnchorPosition = emitter.LastAnchorPosition;
            var lastAnchorRotation = emitter.LastAnchorRotation;
            var anchorDelta = hadLastAnchorPose
                ? anchorPosition - lastAnchorPosition
                : Vector3.zero;
            var anchorRotationDelta = hadLastAnchorPose
                ? anchorRotation * Quaternion.Inverse(lastAnchorRotation)
                : Quaternion.identity;
            emitter.LastAnchorPosition = anchorPosition;
            emitter.LastAnchorRotation = anchorRotation;
            emitter.HasLastAnchorPosition = true;

            var maxParticles = system.main.maxParticles;
            if (emitter.SmokeParticles == null || emitter.SmokeParticles.Length < maxParticles)
                emitter.SmokeParticles = new ParticleSystem.Particle[maxParticles];

            var particleCount = system.GetParticles(emitter.SmokeParticles);
            if (particleCount <= 0)
                return;

            var frameDeltaTime = Time.deltaTime;
            var deltaTime = Mathf.Min(frameDeltaTime, 0.05f);
            var planarAnchorDelta = Vector3.ProjectOnPlane(anchorDelta, Vector3.up);
            var verticalAnchorDelta = Vector3.up * anchorDelta.y;
            var speedTrail = Mathf.Clamp01(groundedSmokeSpeed);

            for (var index = 0; index < particleCount; index++)
            {
                var particle = emitter.SmokeParticles[index];
                var lifetime = Mathf.Max(0.0001f, particle.startLifetime);
                var age = Mathf.Clamp01(1f - (particle.remainingLifetime / lifetime));
                if (age >= 1f)
                {
                    particle.remainingLifetime = 0f;
                    emitter.SmokeParticles[index] = particle;
                    continue;
                }

                var bornThisFrame = particle.startLifetime - particle.remainingLifetime < frameDeltaTime;
                var visibleAge = Mathf.Clamp01(age);
                var followAge = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(visibleAge / 0.78f));
                var worldSpeed = _car.Rigidbody.velocity.magnitude;
                var speedFollow = Mathf.InverseLerp(2f, 28f, worldSpeed);
                var freshPlanarFollow = Mathf.Lerp(0.995f, 0.985f, speedTrail);
                var oldPlanarFollow = Mathf.Lerp(0.24f, 0.94f, speedFollow);
                var planarFollow = Mathf.Lerp(freshPlanarFollow, oldPlanarFollow, followAge);
                var oldVerticalFollow = Mathf.Lerp(0.10f, 0.48f, speedFollow);
                var verticalFollow = Mathf.Lerp(0.96f, oldVerticalFollow, followAge);
                var oldRotationFollow = Mathf.Lerp(0f, 0.40f, speedFollow);
                var rotationFollow = Mathf.Lerp(0.98f, oldRotationFollow, followAge);
                var rotationDisplacement = Vector3.zero;
                if (hadLastAnchorPose && !bornThisFrame && rotationFollow > 0f)
                {
                    var previousRelativePosition = particle.position - lastAnchorPosition;
                    rotationDisplacement = (anchorRotationDelta * previousRelativePosition) - previousRelativePosition;
                }

                var seed = (particle.randomSeed & 65535u) / 65535f;
                var driftAngle = seed * Mathf.PI * 2f;
                var driftDirection = new Vector3(Mathf.Cos(driftAngle), 0f, Mathf.Sin(driftAngle));
                var driftStrength = Mathf.Lerp(0.10f, 0.055f, speedFollow) * Mathf.Lerp(0.25f, 0.8f, visibleAge);
                var smokeDrift = driftDirection * driftStrength * deltaTime;

                var riseAge = Mathf.Pow(visibleAge, 1.35f);
                var idleRiseBoost = Mathf.Lerp(1.65f, 1f, speedFollow);
                var riseScale = Mathf.Lerp(1f, 1.12f, Mathf.Clamp01(smokeRiseMultiplier - 1f));
                var rise = Mathf.Lerp(0.55f, 1.65f, riseAge) * riseScale * idleRiseBoost;
                var additionalRise = Mathf.Lerp(0f, 1.1f, Mathf.Pow(visibleAge, 1.8f)) * riseScale;
                var exhaustDirection = Vector3.Slerp(emitter.SmokeAnchor.forward.normalized, Vector3.up, 0.25f).normalized;
                if (!bornThisFrame)
                {
                    particle.position +=
                        (planarAnchorDelta * planarFollow) +
                        (verticalAnchorDelta * verticalFollow) +
                        (rotationDisplacement * rotationFollow);
                }

                particle.position +=
                    smokeDrift +
                    (exhaustDirection * rise * deltaTime) +
                    (Vector3.up * additionalRise * deltaTime);

                var planarOffset = Vector3.ProjectOnPlane(particle.position - anchorPosition, Vector3.up);
                var planarDistance = planarOffset.magnitude;
                if (planarDistance > 0.0001f)
                {
                    var softDistance = Mathf.Lerp(0.92f, 0.56f, speedFollow);
                    var hardDistance = Mathf.Lerp(1.20f, 0.82f, speedFollow);
                    if (planarDistance > softDistance)
                    {
                        var tether = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(softDistance, hardDistance, planarDistance));
                        var pullDistance = (planarDistance - softDistance) * tether * Mathf.Min(1f, deltaTime * 8f);
                        particle.position -= (planarOffset / planarDistance) * pullDistance;
                    }

                    planarOffset = Vector3.ProjectOnPlane(particle.position - anchorPosition, Vector3.up);
                    planarDistance = planarOffset.magnitude;
                    if (planarDistance > hardDistance)
                    {
                        var verticalOffset = Vector3.up * (particle.position.y - anchorPosition.y);
                        particle.position = anchorPosition + ((planarOffset / planarDistance) * hardDistance) + verticalOffset;
                    }
                }

                emitter.SmokeParticles[index] = particle;
            }

            system.SetParticles(emitter.SmokeParticles, particleCount);
        }

        private void CreateBrcSmokeEffect(ExhaustEmitter emitter, Vector3 smokeOffset)
        {
            var instance = Instantiate(_dustCloudsTemplate);
            instance.name = "Revline BRC Exhaust Smoke";
            instance.layer = _car.gameObject.layer;
            instance.transform.SetParent(emitter.Anchor, false);
            instance.transform.localPosition = smokeOffset;
            instance.transform.localRotation = Quaternion.identity;
            instance.transform.localScale = Vector3.one;

            var system = instance.GetComponent<ParticleSystem>();
            if (system == null)
            {
                Destroy(instance);
                return;
            }

            var main = system.main;
            main.loop = true;
            main.playOnAwake = false;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.scalingMode = ParticleSystemScalingMode.Hierarchy;
            main.maxParticles = 160;
            main.startLifetime = new ParticleSystem.MinMaxCurve(0.29f, 0.41f);
            main.startSpeed = new ParticleSystem.MinMaxCurve(0.04f, 0.16f);
            main.startSize = new ParticleSystem.MinMaxCurve(0.121f, 0.22f);
            main.startColor = new ParticleSystem.MinMaxGradient(GetBRCSmokeColor(0f));
            main.startRotation = new ParticleSystem.MinMaxCurve(0f, 360f * Mathf.Deg2Rad);

            var emission = system.emission;
            emission.enabled = true;
            emission.rateOverTime = 0f;

            var shape = system.shape;
            shape.enabled = true;
            shape.shapeType = ParticleSystemShapeType.Cone;
            shape.angle = 11f;
            shape.radius = 0.018f;
            shape.radiusThickness = 1f;

            var inheritVelocity = system.inheritVelocity;
            inheritVelocity.enabled = false;

            var velocity = system.velocityOverLifetime;
            velocity.enabled = false;

            var rotationOverLifetime = system.rotationOverLifetime;
            rotationOverLifetime.enabled = true;
            rotationOverLifetime.z = new ParticleSystem.MinMaxCurve(-180f * Mathf.Deg2Rad, 180f * Mathf.Deg2Rad);

            var size = system.sizeOverLifetime;
            size.enabled = true;
            size.separateAxes = false;
            size.size = new ParticleSystem.MinMaxCurve(1f, new AnimationCurve(
                new Keyframe(0f, 0.16f),
                new Keyframe(0.32f, 0.36f),
                new Keyframe(0.58f, 0.66f),
                new Keyframe(0.80f, 1.02f),
                new Keyframe(0.92f, 1.20f),
                new Keyframe(0.97f, 1.28f),
                new Keyframe(1f, 0f)));

            var color = system.colorOverLifetime;
            color.enabled = false;

            var customData = system.customData;
            customData.enabled = true;
            customData.SetMode(ParticleSystemCustomData.Custom1, ParticleSystemCustomDataMode.Vector);
            customData.SetVectorComponentCount(ParticleSystemCustomData.Custom1, 4);
            customData.SetVector(ParticleSystemCustomData.Custom1, 0, new ParticleSystem.MinMaxCurve(1f, new AnimationCurve(
                new Keyframe(0f, 7.4f),
                new Keyframe(0.35f, 5f),
                new Keyframe(0.65f, 2.5f),
                new Keyframe(0.82f, 1.3f),
                new Keyframe(0.88f, 1.05f),
                new Keyframe(0.92f, 0.80f),
                new Keyframe(0.95f, 0.60f),
                new Keyframe(0.97f, 0.49f),
                new Keyframe(1f, 0f))));
            customData.SetVector(ParticleSystemCustomData.Custom1, 1, new ParticleSystem.MinMaxCurve(0f));
            customData.SetVector(ParticleSystemCustomData.Custom1, 2, new ParticleSystem.MinMaxCurve(0f));
            customData.SetVector(ParticleSystemCustomData.Custom1, 3, new ParticleSystem.MinMaxCurve(0f));

            var renderer = instance.GetComponent<ParticleSystemRenderer>();
            Material material = null;
            if (renderer != null && renderer.sharedMaterial != null)
            {
                material = new Material(renderer.sharedMaterial);
                material.name = "Revline BRC Exhaust Smoke";
                material.hideFlags = HideFlags.HideAndDontSave;
                var rampTexture = ResolveBrcSmokeRampTexture();
                if (rampTexture != null && material.HasProperty("_Ramp"))
                    material.SetTexture("_Ramp", rampTexture);
                if (material.HasProperty("_Color"))
                    material.SetColor("_Color", GetBRCSmokeColor(0f));
                renderer.sharedMaterial = material;
                renderer.sortingOrder = 6;
                renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                renderer.receiveShadows = false;
            }
            system.Play(true);
            emitter.Smoke = system;
            emitter.SmokeMaterial = material;

        }


        private static Texture2D ResolveBrcSmokeRampTexture()
        {
            if (_brcSmokeRampTexture != null)
                return _brcSmokeRampTexture;
            if (_brcSmokeRampLoadAttempted)
                return null;
            _brcSmokeRampLoadAttempted = true;

            var assemblies = AppDomain.CurrentDomain.GetAssemblies();
            for (var index = 0; index < assemblies.Length; index++)
            {
                var assembly = assemblies[index];
                if (!string.Equals(assembly.GetName().Name, "Revline.Plugin", StringComparison.OrdinalIgnoreCase))
                    continue;
                var directory = Path.GetDirectoryName(assembly.Location);
                if (string.IsNullOrEmpty(directory))
                    break;
                var path = Path.Combine(directory, "assets", "boostcharges", "gameplayRamp.png");
                if (!File.Exists(path))
                    break;
                var texture = new Texture2D(2, 2, TextureFormat.RGBA32, false)
                {
                    name = "gameplayRamp",
                    filterMode = FilterMode.Bilinear,
                    wrapMode = TextureWrapMode.Clamp,
                    hideFlags = HideFlags.HideAndDontSave
                };
                if (!texture.LoadImage(File.ReadAllBytes(path), false))
                {
                    Destroy(texture);
                    break;
                }
                _brcSmokeRampTexture = texture;
                return _brcSmokeRampTexture;
            }

            var loadedTextures = Resources.FindObjectsOfTypeAll<Texture2D>();
            for (var index = 0; index < loadedTextures.Length; index++)
            {
                var texture = loadedTextures[index];
                if (texture == null || !string.Equals(texture.name, "gameplayRamp", StringComparison.OrdinalIgnoreCase))
                    continue;
                texture.wrapMode = TextureWrapMode.Clamp;
                _brcSmokeRampTexture = texture;
                return _brcSmokeRampTexture;
            }
            return null;

        }

        private void ClearStaleSmoke()
        {
            for (var index = 0; index < _emitters.Count; index++)
            {
                var emitter = _emitters[index];
                if (emitter.Smoke != null)
                    emitter.Smoke.Clear(true);
            }
        }

        private void RecolorSmokeParticles(bool darkSmoke)
        {
            RecolorSmokeParticles(darkSmoke ? 1f : 0f);
        }

        private void RecolorSmokeParticles(float darkBlend)
        {
            var targetColor = GetSmokeColor(darkBlend);
            foreach (var emitter in _emitters)
            {
                if (emitter.Smoke == null)
                    continue;

                var particleColor = emitter.SmokeMaterial != null && emitter.SmokeMaterial.shader != null && emitter.SmokeMaterial.shader.name == "Shader Forge/DisolveEffect"
                    ? GetBRCSmokeColor(darkBlend)
                    : targetColor;
                var maxParticles = emitter.Smoke.main.maxParticles;
                if (emitter.SmokeParticles == null || emitter.SmokeParticles.Length < maxParticles)
                    emitter.SmokeParticles = new ParticleSystem.Particle[maxParticles];
                var particleCount = emitter.Smoke.GetParticles(emitter.SmokeParticles);
                for (var index = 0; index < particleCount; index++)
                    emitter.SmokeParticles[index].startColor = particleColor;
                if (particleCount > 0)
                    emitter.Smoke.SetParticles(emitter.SmokeParticles, particleCount);

            }
        }

        private static Color GetBRCSmokeColor(float darkBlend)
        {
            var color = GetSmokeColor(darkBlend);
            color.a = 1f;
            return color;
        }

        private static Color GetSmokeColor(float darkBlend)
        {
            return Color.Lerp(
                new Color(118f / 255f, 118f / 255f, 126f / 255f, 0.88f),
                new Color(0.05f, 0.05f, 0.055f, 0.94f),
                Mathf.Clamp01(darkBlend));
        }

    }
}
