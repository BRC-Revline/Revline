#if PLUGIN
using BepInEx;
using Reptile;
#endif
using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using UnityEngine;

namespace Revline.Common
{
    public sealed partial class CarExhaustEffects
    {
        public static GameObject CreateT1FireEffect(Transform parent, int layer, float scale, out Material material)
        {
            material = null;
            if (parent == null || !LoadBrcExhaustTemplates())
                return null;

            LoadFireTextures();
            if (_boostEffectTemplate == null || _fireTextures[0] == null)
                return null;

            var instance = Instantiate(_boostEffectTemplate);
            instance.name = "Revline Missile T1 Fire";
            instance.layer = layer;
            instance.transform.SetParent(parent, false);
            instance.transform.localPosition = Vector3.zero;
            instance.transform.localRotation = Quaternion.Euler(0f, 90f, 0f);
            instance.transform.localScale = Vector3.one * Mathf.Max(0.0001f, scale);

            var allTransforms = instance.GetComponentsInChildren<Transform>(true);
            for (var index = 0; index < allTransforms.Length; index++)
                allTransforms[index].gameObject.layer = layer;

            var renderers = instance.GetComponentsInChildren<Renderer>(true);
            SkinnedMeshRenderer boostRenderer = null;
            for (var index = 0; index < renderers.Length; index++)
            {
                var renderer = renderers[index];
                var keep = boostRenderer == null && renderer is SkinnedMeshRenderer && string.Equals(renderer.gameObject.name, "boostMesh", StringComparison.OrdinalIgnoreCase);
                renderer.enabled = keep;
                if (keep)
                    boostRenderer = (SkinnedMeshRenderer)renderer;
            }

            var systems = instance.GetComponentsInChildren<ParticleSystem>(true);
            for (var index = 0; index < systems.Length; index++)
            {
                systems[index].Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
                var systemRenderer = systems[index].GetComponent<ParticleSystemRenderer>();
                if (systemRenderer != null)
                    systemRenderer.enabled = false;
            }

            if (boostRenderer != null && boostRenderer.sharedMaterial != null)
            {
                material = new Material(boostRenderer.sharedMaterial);
                material.name = instance.name;
                material.hideFlags = HideFlags.HideAndDontSave;
                SetBrcBoostTexture(material, _fireTextures[0]);
                boostRenderer.sharedMaterial = material;
                boostRenderer.sortingOrder = 8;
            }

            var animation = instance.GetComponent<Animation>();
            if (animation != null)
            {
                animation.Stop();
                var idle = animation["boostIdle"];
                if (idle != null)
                {
                    idle.wrapMode = WrapMode.Loop;
                    idle.speed = 1.35f;
                    animation.Play("boostIdle");
                }
                else
                {
                    animation.wrapMode = WrapMode.Loop;
                    animation.Play();
                }
            }

            return instance;
        }

        private void UpdateBRCFlameEffects(float fireScale)
        {
            var effectScale = Mathf.Max(0.1f, _car.ExhaustEffectScale);
            var visibleFlame = _flameIntensity * _fireVisibility;
            if (_reserveGainPulseTimer > 0f && visibleFlame > 0f)
            {
                var reserveGainPulse = _reserveGainPulseTimer / 0.24f;
                reserveGainPulse *= reserveGainPulse;
                fireScale *= 1f + (reserveGainPulse * 0.55f);
                visibleFlame *= 1f + (reserveGainPulse * 0.2f);
            }

            var fireLevel = Mathf.Clamp(_car.ExhaustFireLevel, 1, 5);

            for (var index = 0; index < _emitters.Count; index++)
            {
                var emitter = _emitters[index];
                if (emitter.BoostEffect == null)
                    continue;

                UpdateBrcBoostTexture(emitter, fireLevel);
                var flameScale = effectScale * fireScale * 0.30f * Mathf.Lerp(0.82f, 1f, Mathf.Clamp01(visibleFlame));
                UpdateBrcBoostLayer(emitter.BoostEffect, emitter.BoostRenderer, emitter.BoostAnimation, emitter.FlameOffset, flameScale, visibleFlame);
                UpdateBoostPulse(emitter, visibleFlame > 0.01f);
                SetIdleParticlesPlaying(emitter, visibleFlame > 0.01f);
            }

        }
        private void CreateBrcBoostEffect(ExhaustEmitter emitter)
        {
            var instance = Instantiate(_boostEffectTemplate);
            instance.name = "Revline BRC Boost Flame";
            instance.layer = _car.gameObject.layer;
            instance.transform.SetParent(emitter.Anchor, false);
            instance.transform.localPosition = Vector3.zero;
            instance.transform.localRotation = Quaternion.Euler(0f, 90f, 0f);
            instance.transform.localScale = Vector3.one;

            var allTransforms = instance.GetComponentsInChildren<Transform>(true);
            for (var index = 0; index < allTransforms.Length; index++)
                allTransforms[index].gameObject.layer = _car.gameObject.layer;

            var renderers = instance.GetComponentsInChildren<Renderer>(true);
            SkinnedMeshRenderer boostRenderer = null;
            SkinnedMeshRenderer sparkRenderer = null;
            for (var index = 0; index < renderers.Length; index++)
            {
                var renderer = renderers[index];
                var keep = boostRenderer == null && renderer is SkinnedMeshRenderer && string.Equals(renderer.gameObject.name, "boostMesh", StringComparison.OrdinalIgnoreCase);
                renderer.enabled = keep;
                if (keep)
                    boostRenderer = (SkinnedMeshRenderer)renderer;
                else if (sparkRenderer == null && renderer is SkinnedMeshRenderer && string.Equals(renderer.gameObject.name, "sparkMesh", StringComparison.OrdinalIgnoreCase))
                    sparkRenderer = (SkinnedMeshRenderer)renderer;
            }
            if (sparkRenderer != null && (sparkRenderer.sharedMaterial == null || sparkRenderer.sharedMaterial.name.StartsWith("Default-Material", StringComparison.Ordinal)))
            {
                if (!_sparkMaterialWarningLogged)
                {
                    _sparkMaterialWarningLogged = true;
                    Debug.LogWarning("[Revline] boostEffect sparkMesh has no material in revline-main, so boost sparks are disabled.");
                }
                sparkRenderer = null;
            }

            ParticleSystem idleParticles = null;
            var systems = instance.GetComponentsInChildren<ParticleSystem>(true);
            for (var index = 0; index < systems.Length; index++)
            {
                var system = systems[index];
                system.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
                var systemName = system.gameObject.name;
                var keep = false;
                if (idleParticles == null && string.Equals(systemName, "ParticleIdle", StringComparison.OrdinalIgnoreCase))
                {
                    idleParticles = system;
                    keep = true;
                }
                var systemRenderer = system.GetComponent<ParticleSystemRenderer>();
                if (systemRenderer != null)
                    systemRenderer.enabled = keep;
            }

            Material material = null;
            if (boostRenderer != null)
            {
                var sourceMaterial = boostRenderer.sharedMaterial;
                if (sourceMaterial != null)
                {
                    material = new Material(sourceMaterial);
                    material.name = instance.name;
                    material.hideFlags = HideFlags.HideAndDontSave;
                    boostRenderer.sharedMaterial = material;
                }
                boostRenderer.sortingOrder = 8;
            }

            var animation = instance.GetComponent<Animation>();
            if (animation != null)
            {
                animation.Stop();
                var idle = animation["boostIdle"];
                if (idle != null)
                {
                    idle.wrapMode = WrapMode.Loop;
                    idle.speed = 1f;
                    animation.Play("boostIdle");
                }
                else
                {
                    animation.wrapMode = WrapMode.Loop;
                    animation.Play();
                }
            }

            emitter.BoostEffect = instance;
            emitter.BoostAnimation = animation;
            emitter.BoostRenderer = boostRenderer;
            emitter.BoostMaterial = material;
            emitter.SparkRenderer = sparkRenderer;
            emitter.IdleParticles = idleParticles;
            emitter.SparkRoot = instance.transform.Find("sparkRoot");
            CreateBoostRing(emitter);

        }

        private void CreateBoostRing(ExhaustEmitter emitter)
        {
            if (_boostRingTemplate == null || emitter.BoostEffect == null)
                return;

            var instance = Instantiate(_boostRingTemplate, emitter.BoostEffect.transform, false);
            instance.name = "Revline Boost Ring";
            instance.transform.localPosition = Vector3.zero;
            instance.transform.localRotation = Quaternion.Euler(0f, 90f, 0f);
            instance.transform.localScale = Vector3.one;

            var allTransforms = instance.GetComponentsInChildren<Transform>(true);
            for (var index = 0; index < allTransforms.Length; index++)
                allTransforms[index].gameObject.layer = _car.gameObject.layer;

            var ring = instance.GetComponentInChildren<ParticleSystem>(true);
            if (ring == null)
            {
                Destroy(instance);
                return;
            }

            var main = ring.main;
            main.simulationSpace = ParticleSystemSimulationSpace.Local;
            main.scalingMode = ParticleSystemScalingMode.Hierarchy;
            main.startSizeMultiplier *= BoostRingSize;
            var limitVelocity = ring.limitVelocityOverLifetime;
            limitVelocity.enabled = false;
            var start = BoostRingFireStart - ((BoostRingFireTip - BoostRingFireStart) * BoostRingStartUnder);
            var baseLifetime = Mathf.Max(0.01f, main.startLifetime.constant);
            var travel = (BoostRingFireTip - start) * (1f + BoostRingTravelExtra);
            main.startSpeed = travel / baseLifetime;
            var fireLength = BoostRingFireTip - BoostRingFireStart;
            var growEnd = Mathf.Clamp((BoostRingFireStart + (fireLength * BoostRingShrinkStart) - start) / travel, 0.01f, 0.98f);
            var goneTime = Mathf.Clamp((BoostRingFireStart + (fireLength * BoostRingGone) - start) / travel, growEnd + 0.01f, 1f);
            var sizeOverLifetime = ring.sizeOverLifetime;
            var size = sizeOverLifetime.size;
            if (size.mode == ParticleSystemCurveMode.Curve && size.curve != null)
            {
                var sourceKeys = size.curve.keys;
                var keys = new Keyframe[sourceKeys.Length + 1];
                for (var index = 0; index < sourceKeys.Length; index++)
                {
                    var key = sourceKeys[index];
                    key.time *= growEnd;
                    key.inTangent /= growEnd;
                    key.outTangent /= growEnd;
                    keys[index] = key;
                }
                var shrinkSlope = -keys[sourceKeys.Length - 1].value / (goneTime - growEnd);
                keys[sourceKeys.Length] = new Keyframe(goneTime, 0f, shrinkSlope, 0f);
                sizeOverLifetime.size = new ParticleSystem.MinMaxCurve(size.curveMultiplier, new AnimationCurve(keys));
            }
            var customData = ring.customData;
            var fadeSlope = -0.51f / (goneTime - growEnd);
            var fade = new AnimationCurve(
                new Keyframe(0f, 1f, 0f, 0f),
                new Keyframe(growEnd, 1f, 0f, fadeSlope),
                new Keyframe(goneTime, 0.49f, fadeSlope, 0f));
            customData.SetVector(ParticleSystemCustomData.Custom1, 0, new ParticleSystem.MinMaxCurve(1f, fade));
            var shape = ring.shape;
            shape.position = new Vector3(0f, 0f, -start);
            shape.rotation = new Vector3(0f, 180f, 0f);
            var emission = ring.emission;
            emission.rateOverTime = 0f;
            ring.Play(true);
            emitter.Ring = ring;
        }

        private void TriggerBoostPulseEffects()
        {
            for (var index = 0; index < _emitters.Count; index++)
            {
                var emitter = _emitters[index];
                if (emitter.SparkRenderer != null)
                {
                    emitter.BoostPulseTimer = BoostSparkDuration;
                    emitter.SparkRenderer.enabled = true;
                }
                if (emitter.Ring != null)
                    emitter.Ring.Emit(1);
            }
        }

        private void UpdateBoostPulse(ExhaustEmitter emitter, bool flameVisible)
        {
            if (emitter.BoostPulseTimer <= 0f)
                return;

            emitter.BoostPulseTimer -= Time.deltaTime;
            if (!flameVisible || emitter.BoostPulseTimer <= 0f)
            {
                StopBoostPulse(emitter);
                return;
            }

            var camera = Camera.main;
            if (emitter.SparkRoot != null && camera != null)
                emitter.SparkRoot.rotation = camera.transform.rotation;
        }

        private static void SetIdleParticlesPlaying(ExhaustEmitter emitter, bool playing)
        {
            if (emitter.IdleParticles == null || emitter.IdleParticlesPlaying == playing)
                return;
            emitter.IdleParticlesPlaying = playing;
            if (playing)
                emitter.IdleParticles.Play(true);
            else
                emitter.IdleParticles.Stop(true, ParticleSystemStopBehavior.StopEmitting);
        }

        private static void StopBoostPulse(ExhaustEmitter emitter)
        {
            emitter.BoostPulseTimer = 0f;
            if (emitter.SparkRenderer != null)
                emitter.SparkRenderer.enabled = false;
        }

        private static void UpdateBrcBoostTexture(ExhaustEmitter emitter, int fireLevel)
        {
            if (emitter.BoostFireTextureLevel == fireLevel)
                return;

            var texture = _fireTextures[fireLevel - 1];
            if (texture == null)
                return;

            SetBrcBoostTexture(emitter.BoostMaterial, texture);
            emitter.BoostFireTextureLevel = fireLevel;
        }

        private static void SetBrcBoostTexture(Material material, Texture texture)
        {
            if (material == null)
                return;

            if (material.HasProperty("_ScreenSpaceTexture"))
                material.SetTexture("_ScreenSpaceTexture", texture);
            else
            {
                material.mainTexture = texture;
                if (material.HasProperty("_MainTex"))
                    material.SetTexture("_MainTex", texture);
            }
        }

        private void UpdateBrcBoostLayer(GameObject effect, SkinnedMeshRenderer renderer, Animation animation, Vector3 position, float scale, float visibility)
        {
            if (effect == null)
                return;

            effect.transform.localPosition = position;
            effect.transform.localRotation = Quaternion.Euler(0f, 90f, 0f);
            effect.transform.localScale = Vector3.one * Mathf.Max(0.0001f, scale);

            if (renderer != null)
                renderer.enabled = visibility > 0.01f;
            if (animation != null)
            {
                var idle = animation["boostIdle"];
                if (idle != null)
                    idle.speed = Mathf.Lerp(0.9f, 1.7f, Mathf.Clamp01(_car.ExhaustFireSpeedRatio));
            }
        }

        // game/Vehicle/VehFire.c VehFire_Increment converts fireLevel to size with (fireLevel >> 6) + 5 capped at 8
        // maps those tiers to its own flame prefab
        private float GetCTRFireSizeScale()
        {
            if (_car.ExhaustFireLevel == 1)
                return 6f / 8f;
            if (_car.ExhaustFireLevel == 2)
                return 1.5f;
            if (_car.ExhaustFireLevel == 3)
                return 2f;
            if (_car.ExhaustFireLevel == 4)
                return 2.65f;
            if (_car.ExhaustFireLevel >= 5)
                return 3.3f;
            return 0f;
        }


    }
}
