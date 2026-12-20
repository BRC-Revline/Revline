#if PLUGIN
using DG.Tweening;
using Rewired;
#endif
using Reptile;
using Revline.TrackToolbox;
using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using Unity.Collections;
using UnityEngine;
using UnityEngine.Video;
using UnityEngine.SceneManagement;

namespace Revline.Common
{
    public partial class DrivableCar
    {
        private const float ItemBoxRespawnDelay = 2f;
        private static readonly WaitForSeconds ItemBoxRespawnWait = new WaitForSeconds(ItemBoxRespawnDelay);
        private static readonly string[] ItemBoxSfxNames =
        {
            "itembox1",
            "itembox2",
            "itembox3",
            "itembox4"
        };
        private static readonly AudioClip[] ItemBoxSfxClips = new AudioClip[ItemBoxSfxNames.Length];
        public static event Action<DrivableCar> OnItemBoxCollected;
        public static event Action<Vector3> OnItemBoxBroken;
        private static bool _itemBoxSfxCached;
        private static readonly List<Transform> NetworkItemBoxes = new List<Transform>();
        private static int _networkItemBoxSceneHandle = int.MinValue;
        private readonly Dictionary<int, int> _itemBoxOverlaps = new Dictionary<int, int>();

        private static void CacheItemBoxSfx()
        {
            if (_itemBoxSfxCached)
                return;

            _itemBoxSfxCached = true;
            for (var index = 0; index < ItemBoxSfxNames.Length; index++)
                ItemBoxSfxClips[index] = RevlineSfx.Get(ItemBoxSfxNames[index]);
        }

        private void PlayItemBoxSfx()
        {
            CacheItemBoxSfx();
            var clipIndex = UnityEngine.Random.Range(0, ItemBoxSfxClips.Length);
            var clip = ItemBoxSfxClips[clipIndex];
            if (clip == null && clipIndex != 0)
                clip = ItemBoxSfxClips[0];
            if (clip == null)
                return;

            CreateRevlineSfxSources();
            _revlineSfxSource.PlayOneShot(clip);
        }

        private static Transform FindNamedDescendant(Transform root, string name)
        {
            if (root == null)
                return null;

            for (var index = 0; index < root.childCount; index++)
            {
                var child = root.GetChild(index);
                if (string.Equals(child.name, name, StringComparison.OrdinalIgnoreCase))
                    return child;

                var nested = FindNamedDescendant(child, name);
                if (nested != null)
                    return nested;
            }

            return null;
        }

        private static void ResolveItemBoxParts(RevlineItemBox itemBox, Transform root, out Transform box, out Transform breakParticles)
        {
            TrackToolboxLookup.GetItemBoxParts(itemBox, root, out box, out breakParticles);
            if (box == null)
                box = FindNamedDescendant(root, "Box");
            if (breakParticles == null)
                breakParticles = FindNamedDescendant(root, "BreakParticles");
        }

        private static bool ShouldHideItemBoxes()
        {
            var controller = CarController.Instance;
            return controller != null && controller.CurrentCar != null && (!CarController.OnlineRaceActive || !CarController.OnlineRaceItemsEnabled);
        }

        private bool TryHandleItemBox(Collider other, bool trackOverlap = true)
        {
            if (!Driving || !InputEnabled || !InCar || _respawning || other == null || ShouldHideItemBoxes())
                return false;

            var itemBox = TrackToolboxLookup.Get(other.transform).ItemBox;
            var candidate = other.transform;
            while (candidate != null)
            {
                if ((itemBox != null && candidate == itemBox.transform) || candidate.name.IndexOf("ItemBox", StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    if (CarController.Instance != null && CarController.Instance.CurrentCar != this)
                        return true;

                    Transform box;
                    Transform breakParticlesTransform;
                    ResolveItemBoxParts(itemBox, candidate, out box, out breakParticlesTransform);
                    if (box != null && breakParticlesTransform != null)
                    {
                        if (trackOverlap)
                        {
                            var colliderInstanceId = other.GetInstanceID();
                            int overlapCount;
                            if (_itemBoxOverlaps.TryGetValue(colliderInstanceId, out overlapCount))
                                _itemBoxOverlaps[colliderInstanceId] = overlapCount + 1;
                            else
                                _itemBoxOverlaps.Add(colliderInstanceId, 1);
                        }

                        if (!box.gameObject.activeSelf)
                            return true;

                        box.gameObject.SetActive(false);
                        var breakParticles = breakParticlesTransform.GetComponent<ParticleSystem>();
                        if (breakParticles != null)
                        {
                            breakParticles.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
                            breakParticles.Play(true);
                        }

                        PlayItemBoxSfx();
                        if (CarController.Instance != null && CarController.Instance.CurrentCar == this && Driving)
                        {
                            OnItemBoxCollected?.Invoke(this);
                            OnItemBoxBroken?.Invoke(candidate.position);
                        }
                        StartCoroutine(RespawnItemBox(box, other));
                        return true;
                    }
                }
                candidate = candidate.parent;
            }

            return false;
        }


        public static bool TryBreakItemBoxFromProjectile(Collider other, DrivableCar ownerCar, bool awardItem)
        {
            if (other == null || ShouldHideItemBoxes())
                return false;

            var localCar = CarController.Instance != null ? CarController.Instance.CurrentCar : null;
            if (ownerCar == null || ownerCar != localCar)
                return false;

            var itemBox = TrackToolboxLookup.Get(other.transform).ItemBox;
            var candidate = other.transform;
            while (candidate != null)
            {
                if ((itemBox != null && candidate == itemBox.transform) || candidate.name.IndexOf("ItemBox", StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    Transform box;
                    Transform breakParticlesTransform;
                    ResolveItemBoxParts(itemBox, candidate, out box, out breakParticlesTransform);
                    if (box == null || breakParticlesTransform == null)
                        return false;
                    if (!box.gameObject.activeSelf)
                        return true;

                    box.gameObject.SetActive(false);
                    var breakParticles = breakParticlesTransform.GetComponent<ParticleSystem>();
                    if (breakParticles != null)
                    {
                        breakParticles.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
                        breakParticles.Play(true);
                    }

                    ownerCar.PlayItemBoxSfx();
                    RevlineChallenges.Complete(ownerCar, RevlineChallenges.KatamariReroll);
                    if (awardItem && ownerCar.Driving && !ownerCar.Respawning)
                        OnItemBoxCollected?.Invoke(ownerCar);
                    OnItemBoxBroken?.Invoke(candidate.position);
                    ownerCar.StartCoroutine(RespawnNetworkItemBox(box));
                    return true;
                }

                candidate = candidate.parent;
            }

            return false;
        }


        private static void CacheNetworkItemBoxes()
        {
            var activeScene = SceneManager.GetActiveScene();
            if (_networkItemBoxSceneHandle == activeScene.handle && NetworkItemBoxes.Count > 0)
                return;

            _networkItemBoxSceneHandle = activeScene.handle;
            NetworkItemBoxes.Clear();
            var transforms = UnityEngine.Object.FindObjectsOfType<Transform>();
            for (var i = 0; i < transforms.Length; i++)
            {
                var candidate = transforms[i];
                if (candidate == null)
                    continue;
                var itemBox = candidate.GetComponent<RevlineItemBox>();
                if (itemBox == null && candidate.name.IndexOf("ItemBox", StringComparison.OrdinalIgnoreCase) < 0)
                    continue;
                Transform box;
                Transform breakParticles;
                ResolveItemBoxParts(itemBox, candidate, out box, out breakParticles);
                if (box == null || breakParticles == null)
                    continue;
                NetworkItemBoxes.Add(candidate);
            }
        }

        public static bool ApplyNetworkItemBoxBreak(Vector3 position)
        {
            CacheNetworkItemBoxes();
            Transform bestCandidate = null;
            var bestDistanceSqr = 100f;
            for (var i = 0; i < NetworkItemBoxes.Count; i++)
            {
                var candidate = NetworkItemBoxes[i];
                if (candidate == null)
                    continue;
                var distanceSqr = (candidate.position - position).sqrMagnitude;
                if (distanceSqr >= bestDistanceSqr)
                    continue;
                bestDistanceSqr = distanceSqr;
                bestCandidate = candidate;
            }

            if (bestCandidate == null)
                return false;

            Transform box;
            Transform breakParticlesTransform;
            ResolveItemBoxParts(bestCandidate.GetComponent<RevlineItemBox>(), bestCandidate, out box, out breakParticlesTransform);
            if (box == null || breakParticlesTransform == null)
                return false;

            box.gameObject.SetActive(false);
            var breakParticles = breakParticlesTransform.GetComponent<ParticleSystem>();
            if (breakParticles != null)
            {
                breakParticles.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
                breakParticles.Play(true);
            }

            var controller = CarController.Instance;
            var runner = controller != null ? controller.CurrentCar : null;
            if (runner != null)
                runner.StartCoroutine(RespawnNetworkItemBox(box));
            return true;
        }

        private static IEnumerator RespawnNetworkItemBox(Transform box)
        {
            yield return ItemBoxRespawnWait;
            if (box != null)
                box.gameObject.SetActive(!ShouldHideItemBoxes());
        }

        private IEnumerator RespawnItemBox(Transform box, Collider trigger)
        {
            yield return ItemBoxRespawnWait;
            if (box == null)
                yield break;

            if (ShouldHideItemBoxes())
            {
                box.gameObject.SetActive(false);
                yield break;
            }

            box.gameObject.SetActive(true);
            if (trigger == null)
                yield break;

            var triggerId = trigger.GetInstanceID();
            if (IsActuallyOverlappingItemBox(trigger))
            {
                TryHandleItemBox(trigger, false);
                yield break;
            }

            _itemBoxOverlaps.Remove(triggerId);
        }

        private bool IsActuallyOverlappingItemBox(Collider trigger)
        {
            if (trigger == null || !trigger.enabled || !trigger.gameObject.activeInHierarchy)
                return false;

            if (_powerSlideSolidColliders == null || _powerSlideSolidColliders.Length == 0)
                CachePowerSlideSolidColliders();

            for (var i = 0; i < _powerSlideSolidColliders.Length; i++)
            {
                var carCollider = _powerSlideSolidColliders[i];
                if (carCollider == null || !carCollider.enabled || !carCollider.gameObject.activeInHierarchy)
                    continue;

                Vector3 direction;
                float distance;
                if (Physics.ComputePenetration(
                    carCollider, carCollider.transform.position, carCollider.transform.rotation,
                    trigger, trigger.transform.position, trigger.transform.rotation,
                    out direction, out distance))
                    return true;
            }

            return false;
        }

        private void HandleItemBoxExit(Collider other)
        {
            if (other == null)
                return;

            var colliderInstanceId = other.GetInstanceID();
            int overlapCount;
            if (!_itemBoxOverlaps.TryGetValue(colliderInstanceId, out overlapCount))
                return;

            if (overlapCount <= 1)
                _itemBoxOverlaps.Remove(colliderInstanceId);
            else
                _itemBoxOverlaps[colliderInstanceId] = overlapCount - 1;
        }

        private static bool TryGetTrackProgressName(Transform candidate, string prefix, out string progressName)
        {
            progressName = null;
            while (candidate != null)
            {
                var name = TrackToolboxLookup.NameOf(candidate).Trim();
                if (name.Length > prefix.Length && name.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
                {
                    var suffix = name.Substring(prefix.Length);
                    var numeric = true;
                    for (var index = 0; index < suffix.Length; index++)
                    {
                        if (!char.IsDigit(suffix[index]))
                        {
                            numeric = false;
                            break;
                        }
                    }
                    if (numeric)
                    {
                        progressName = prefix.ToUpperInvariant() + suffix;
                        return true;
                    }
                }
                candidate = candidate.parent;
            }
            return false;
        }

        private void UpdateTrackProgress(Collider other)
        {
            if (other == null)
                return;

            var markers = TrackToolboxLookup.Get(other.transform);
            string progressName;
            if (markers.CheckpointName != null)
                _currentCheckpointFlag = markers.CheckpointName;
            else if (TryGetTrackProgressName(other.transform, "CP", out progressName))
                _currentCheckpointFlag = progressName;
            progressName = null;
            if (markers.SegmentTrigger)
                progressName = markers.SegmentName;
            else if (IsSegmentTrigger(other))
                TryGetTrackProgressName(other.transform.parent, "S", out progressName);
            if (progressName != null)
            {
                _currentTrackSegment = progressName;
                int segmentIndex;
                if (TryGetSegmentIndex(progressName, out segmentIndex))
                {
                    if (_firstTrackSegmentIndex < 0 || segmentIndex < _firstTrackSegmentIndex)
                        _firstTrackSegmentIndex = segmentIndex;
                    if (segmentIndex > _lastTrackSegmentIndex)
                        _lastTrackSegmentIndex = segmentIndex;
                }
            }
        }

        private bool IsSegmentTrigger(Collider other)
        {
            return other != null && (TrackToolboxLookup.Get(other.transform).SegmentTrigger || TrackToolboxLookup.NameOf(other.transform).StartsWith("SegmentTrigger", StringComparison.OrdinalIgnoreCase));
        }

        private static bool TryGetSegmentIndex(string segmentName, out int segmentIndex)
        {
            segmentIndex = -1;
            return !string.IsNullOrEmpty(segmentName) &&
                segmentName.Length > 1 &&
                segmentName[0] == 'S' &&
                int.TryParse(segmentName.Substring(1), out segmentIndex);
        }

        private static int GetTrackSegmentSceneSignature()
        {
            unchecked
            {
                var signature = SceneManager.sceneCount;
                for (var index = 0; index < SceneManager.sceneCount; index++)
                {
                    var scene = SceneManager.GetSceneAt(index);
                    signature = signature * 397 ^ scene.handle;
                    signature = signature * 397 ^ (scene.isLoaded ? 1 : 0);
                }
                return signature;
            }
        }

        private void RefreshLastTrackSegmentIndex()
        {
            var sceneSignature = GetTrackSegmentSceneSignature();
            if (_cachedTrackSegmentSceneSignature != sceneSignature)
            {
                _cachedFirstTrackSegmentIndex = -1;
                _cachedLastTrackSegmentIndex = -1;
                var transforms = UnityEngine.Object.FindObjectsOfType<Transform>();
                for (var index = 0; index < transforms.Length; index++)
                {
                    int segmentIndex;
                    if (!transforms[index].gameObject.activeInHierarchy ||
                        (transforms[index].parent != null && transforms[index].parent.name == "Samples") ||
                        !TryGetSegmentIndex(transforms[index].name.Trim(), out segmentIndex))
                        continue;

                    if (_cachedFirstTrackSegmentIndex < 0 || segmentIndex < _cachedFirstTrackSegmentIndex)
                        _cachedFirstTrackSegmentIndex = segmentIndex;
                    if (segmentIndex > _cachedLastTrackSegmentIndex)
                        _cachedLastTrackSegmentIndex = segmentIndex;
                }
                var segments = UnityEngine.Object.FindObjectsOfType<RevlineDeathPlaneSegment>();
                for (var index = 0; index < segments.Length; index++)
                {
                    var segmentIndex = segments[index].Index;
                    if (_cachedFirstTrackSegmentIndex < 0 || segmentIndex < _cachedFirstTrackSegmentIndex)
                        _cachedFirstTrackSegmentIndex = segmentIndex;
                    if (segmentIndex > _cachedLastTrackSegmentIndex)
                        _cachedLastTrackSegmentIndex = segmentIndex;
                }
                _cachedTrackSegmentSceneSignature = sceneSignature;
            }

            _firstTrackSegmentIndex = _cachedFirstTrackSegmentIndex;
            _lastTrackSegmentIndex = _cachedLastTrackSegmentIndex;
            if (string.IsNullOrEmpty(_currentTrackSegment) && _firstTrackSegmentIndex >= 0)
                _currentTrackSegment = "S" + _firstTrackSegmentIndex;
        }


        private int GetBoostPanelType(Transform candidate, out Transform panel)
        {
            panel = null;
            var boostPad = TrackToolboxLookup.Get(candidate).BoostPad;
            if (boostPad != null)
            {
                panel = boostPad.transform;
                return (int)boostPad.Type;
            }
            while (candidate != null)
            {
                var name = TrackToolboxLookup.NameOf(candidate);
                if (NormalizedNameStartsWith(name, "turbopad"))
                {
                    panel = candidate;
                    return 2;
                }
                if (NormalizedNameStartsWith(name, "boostpad"))
                {
                    panel = candidate;
                    return 1;
                }
                candidate = candidate.parent;
            }
            return 0;
        }

        private static float GetBoostPanelReserveGain(RevlineBoostPad boostPad, int panelType)
        {
            var defaultGain = panelType == 2 ? TurboPadReserveGain : BoostPadReserveGain;
            if (boostPad == null)
                return defaultGain;
            var gain = panelType == 2 ? boostPad.TurboReserveSeconds : boostPad.BoostReserveSeconds;
            return gain > 0f ? gain : defaultGain;
        }

        private static float GetBoostPanelSpeedMultiplier(RevlineBoostPad boostPad, int panelType)
        {
            if (panelType != 2)
                return BoostPadSpeedMultiplier;
            if (boostPad == null || boostPad.TurboSpeedBonus <= 0f)
                return TurboPadSpeedMultiplier;
            return 1f + (Mathf.Clamp(boostPad.TurboSpeedBonus, RevlineBoostPad.MinimumTurboSpeedBonus, RevlineBoostPad.MaximumTurboSpeedBonus) / 100f);
        }

        private bool TryHandleBoostPanel(Collider other, bool entering)
        {
            if (!Driving || !InputEnabled || !InCar || _respawning || other == null)
                return false;

            Transform panel;
            var panelType = GetBoostPanelType(other.transform, out panel);
            if (panelType == 0)
                return false;

            var boostPad = TrackToolboxLookup.Get(other.transform).BoostPad;
            var panelInstanceId = panel.GetInstanceID();
            Dictionary<int, int> overlappingColliders;
            if (!_boostPanelOverlaps.TryGetValue(panelInstanceId, out overlappingColliders))
            {
                overlappingColliders = new Dictionary<int, int>();
                _boostPanelOverlaps.Add(panelInstanceId, overlappingColliders);
            }

            _boostPanelContactTime = Time.fixedTime;
            var colliderInstanceId = other.GetInstanceID();
            int overlapCount;
            if (overlappingColliders.TryGetValue(colliderInstanceId, out overlapCount))
            {
                if (entering)
                    overlappingColliders[colliderInstanceId] = overlapCount + 1;
            }
            else
                overlappingColliders.Add(colliderInstanceId, 1);

            if (_damageState != DamageState.None)
                return true;

            var grounded = HasGroundContact();
            var justLanded = grounded && _genuineLandingThisStep;
            var brakeReleased = grounded && _boostPanelWasBraking && !BrakeHeld;
            _boostPanelWasBraking = BrakeHeld;

            if (_triggeredBoostPanels.Contains(panelInstanceId))
            {
                if (grounded)
                {
                    if (justLanded || brakeReleased)
                    {
                        _boostPulse++;
                        PlayBoostPadSfx();
                    }
                    SustainBoostPanelSpeed(panelType, GetBoostPanelSpeedMultiplier(boostPad, panelType));
                }
                return true;
            }
            if (!grounded)
                return true;

            _triggeredBoostPanels.Add(panelInstanceId);
            if (panelType == 2)
                TriggerTurboPadBoost(true, BoostPanelReserveGainMultiplier, GetBoostPanelReserveGain(boostPad, panelType), GetBoostPanelSpeedMultiplier(boostPad, panelType));
            else
                TriggerTestNitroBoost(true, BoostPanelReserveGainMultiplier, GetBoostPanelReserveGain(boostPad, panelType));
            OnBoostPadTriggered?.Invoke(this);
            return true;
        }

        private void HandleBoostPanelExit(Collider other)
        {
            if (other == null)
                return;

            Transform panel;
            if (GetBoostPanelType(other.transform, out panel) == 0)
                return;

            var panelInstanceId = panel.GetInstanceID();
            Dictionary<int, int> overlappingColliders;
            if (!_boostPanelOverlaps.TryGetValue(panelInstanceId, out overlappingColliders))
                return;

            var colliderInstanceId = other.GetInstanceID();
            int overlapCount;
            if (!overlappingColliders.TryGetValue(colliderInstanceId, out overlapCount))
                return;
            if (overlapCount > 1)
            {
                overlappingColliders[colliderInstanceId] = overlapCount - 1;
                return;
            }

            overlappingColliders.Remove(colliderInstanceId);
            if (overlappingColliders.Count > 0)
                return;

            _boostPanelOverlaps.Remove(panelInstanceId);
            _triggeredBoostPanels.Remove(panelInstanceId);

        }

    }
}
