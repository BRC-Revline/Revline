using Revline.Common;
using Revline.TrackToolbox;
using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace Revline.Plugin
{
    internal sealed partial class TimeTrialManager : MonoBehaviour
    {
        private sealed class ActivationObjectState
        {
            internal GameObject GameObject;
            internal bool DefaultActive;
        }

        private readonly List<ActivationObjectState>[] _activationTargets = CreateActivationStateLists();
        private readonly List<ActivationObjectState>[] _lapActivationTargets = CreateActivationStateLists();
        private readonly bool[] _activationTriggered = new bool[10];
        private readonly bool[] _activationWhilePressed = new bool[10];
        private readonly float[] _activationTriggeredAt = new float[10];
        private readonly float[] _activationResetAfter = new float[10];
        private readonly float[] _activationPressedUntil = new float[10];
        private bool _activationTimersActive;
        private const float ActivationPressedGraceSeconds = 0.15f;
        private int _activationSceneSignature = int.MinValue;

        private static List<ActivationObjectState>[] CreateActivationStateLists()
        {
            var lists = new List<ActivationObjectState>[10];
            for (var index = 1; index <= 9; index++)
                lists[index] = new List<ActivationObjectState>();
            return lists;
        }

        private void RegisterActivationObjects()
        {
            var sceneSignature = GetActivationSceneSignature();
            if (_activationSceneSignature != sceneSignature)
            {
                ClearActivationStateLists(_activationTargets);
                ClearActivationStateLists(_lapActivationTargets);
                ScanActivationObjects();
                RegisterActivationTriggerComponents();
                _activationSceneSignature = sceneSignature;
            }

            RestoreActivationDefaults();
            Array.Clear(_activationTriggered, 0, _activationTriggered.Length);
            _activationTimersActive = false;
        }

        private static void ClearActivationStateLists(List<ActivationObjectState>[] lists)
        {
            for (var index = 1; index <= 9; index++)
                lists[index].Clear();
        }

        private void ScanActivationObjects()
        {
            ForEachLoadedSceneTransform(candidate =>
            {
                int index;
                if (TryParseActivationName(candidate.name, "ACTIVATE", out index))
                    CaptureActivationChildren(candidate, _activationTargets[index]);
                else if (TryParseActivationName(candidate.name, "ACTLAP", out index))
                    CaptureActivationChildren(candidate, _lapActivationTargets[index]);
            });

            foreach (var activationGroup in FindObjectsOfType<RevlineActivationGroup>(true))
            {
                if (activationGroup.Group >= 1 && activationGroup.Group <= 9 && !TryParseActivationName(activationGroup.name, "ACTIVATE", out _))
                    CaptureActivationObjects(activationGroup.transform, activationGroup.Objects, _activationTargets[activationGroup.Group]);
            }
            foreach (var lapActivation in FindObjectsOfType<RevlineLapActivation>(true))
            {
                if (lapActivation.Lap >= 1 && lapActivation.Lap <= 9 && !TryParseActivationName(lapActivation.name, "ACTLAP", out _))
                    CaptureActivationObjects(lapActivation.transform, lapActivation.Objects, _lapActivationTargets[lapActivation.Lap]);
            }
        }

        private static void CaptureActivationObjects(Transform parent, GameObject[] objects, List<ActivationObjectState> targets)
        {
            if (objects == null || objects.Length == 0)
            {
                CaptureActivationChildren(parent, targets);
                return;
            }
            for (var index = 0; index < objects.Length; index++)
            {
                if (objects[index] == null)
                    continue;
                targets.Add(new ActivationObjectState
                {
                    GameObject = objects[index],
                    DefaultActive = objects[index].activeSelf
                });
            }
        }

        private static void CaptureActivationChildren(Transform parent, List<ActivationObjectState> targets)
        {
            for (var childIndex = 0; childIndex < parent.childCount; childIndex++)
            {
                var child = parent.GetChild(childIndex);
                if (child == null)
                    continue;
                targets.Add(new ActivationObjectState
                {
                    GameObject = child.gameObject,
                    DefaultActive = child.gameObject.activeSelf
                });
            }
        }

        private void RegisterActivationTriggerComponents()
        {
            ForEachLoadedSceneTransform(candidate =>
            {
                int index;
                if (TryParseActivationName(candidate.name, "ACT", out index))
                    ConfigureActivationTriggerColliders(candidate, index);
            });

            foreach (var activationTrigger in FindObjectsOfType<RevlineActivationTrigger>(true))
            {
                if (activationTrigger.Group >= 1 && activationTrigger.Group <= 9)
                    ConfigureActivationTriggerColliders(activationTrigger.transform, activationTrigger.Group, activationTrigger.FireOnlyWhilePressed, Mathf.Max(0f, activationTrigger.ResetAfter), activationTrigger.ExclusiveWithGroup);
            }
        }

        private void ConfigureActivationTriggerColliders(Transform root, int index, bool whilePressed = false, float resetAfter = 0f, int exclusiveWithGroup = 0)
        {
            var colliders = root.GetComponentsInChildren<Collider>(true);
            for (var colliderIndex = 0; colliderIndex < colliders.Length; colliderIndex++)
            {
                var collider = colliders[colliderIndex];
                if (collider == null || !collider.isTrigger)
                    continue;
                var trigger = collider.GetComponent<TimeTrialActivationTrigger>();
                if (trigger == null)
                    trigger = collider.gameObject.AddComponent<TimeTrialActivationTrigger>();
                trigger.Configure(this, index, whilePressed, resetAfter, exclusiveWithGroup,
                    root.GetComponentInChildren<AudioSource>(true));
            }
        }

        private static bool TryParseActivationName(string name, string prefix, out int index)
        {
            index = 0;
            if (string.IsNullOrEmpty(name))
                return false;
            var normalized = name.Trim();
            if (!normalized.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
                return false;
            var suffix = normalized.Substring(prefix.Length);
            if (suffix.Length != 1 || suffix[0] < '1' || suffix[0] > '9')
                return false;
            index = suffix[0] - '0';
            return true;
        }

        private static int GetActivationSceneSignature()
        {
            unchecked
            {
                var signature = SceneManager.sceneCount;
                for (var sceneIndex = 0; sceneIndex < SceneManager.sceneCount; sceneIndex++)
                {
                    var scene = SceneManager.GetSceneAt(sceneIndex);
                    signature = signature * 397 ^ scene.handle;
                    signature = signature * 397 ^ (scene.isLoaded ? 1 : 0);
                }
                return signature;
            }
        }

        private static void ForEachLoadedSceneTransform(Action<Transform> visitor)
        {
            for (var sceneIndex = 0; sceneIndex < SceneManager.sceneCount; sceneIndex++)
            {
                var scene = SceneManager.GetSceneAt(sceneIndex);
                if (!scene.isLoaded)
                    continue;
                var roots = scene.GetRootGameObjects();
                for (var rootIndex = 0; rootIndex < roots.Length; rootIndex++)
                    VisitTransformHierarchy(roots[rootIndex].transform, visitor);
            }
        }

        private static void VisitTransformHierarchy(Transform transform, Action<Transform> visitor)
        {
            if (transform == null)
                return;
            visitor(transform);
            for (var childIndex = 0; childIndex < transform.childCount; childIndex++)
                VisitTransformHierarchy(transform.GetChild(childIndex), visitor);
        }

        private void SetLapActivationState(int lapNumber)
        {
            for (var index = 1; index <= 9; index++)
            {
                var targets = _lapActivationTargets[index];
                var activateForLap = index == lapNumber;
                for (var targetIndex = 0; targetIndex < targets.Count; targetIndex++)
                {
                    var target = targets[targetIndex];
                    if (target.GameObject == null)
                        continue;
                    if (target.GameObject.activeSelf != activateForLap)
                        target.GameObject.SetActive(activateForLap);
                }
            }
        }

        internal bool EnterActivationTrigger(int index, bool whilePressed = false, float resetAfter = 0f, int exclusiveWithGroup = 0)
        {
            if (!_active || !_counting || _finished || index < 1 || index > 9)
                return false;
            if (exclusiveWithGroup >= 1 && exclusiveWithGroup <= 9 && exclusiveWithGroup != index)
            {
                if (!SetExclusiveActivationState(index, exclusiveWithGroup))
                    return false;
                if (_onlineRaceSessionActive && Revline.AllCityNetwork.OnlineRaceManager.Instance != null)
                    Revline.AllCityNetwork.OnlineRaceManager.Instance.BroadcastActivationGroup(index, exclusiveWithGroup);
                return true;
            }
            if (whilePressed)
                _activationPressedUntil[index] = Time.time + ActivationPressedGraceSeconds;
            if (_activationTriggered[index])
                return false;
            _activationTriggered[index] = true;
            _activationWhilePressed[index] = whilePressed;
            _activationTriggeredAt[index] = Time.time;
            _activationResetAfter[index] = resetAfter;
            if (whilePressed || resetAfter > 0f)
                _activationTimersActive = true;
            var targets = _activationTargets[index];
            for (var targetIndex = 0; targetIndex < targets.Count; targetIndex++)
            {
                var target = targets[targetIndex];
                if (target.GameObject != null)
                    target.GameObject.SetActive(!target.GameObject.activeSelf);
            }
            return true;
        }

        private void OnActivationGroupChanged(int activeGroup, int inactiveGroup)
        {
            if (_active && _onlineRaceSessionActive)
                SetExclusiveActivationState(activeGroup, inactiveGroup);
        }

        private bool SetExclusiveActivationState(int activeGroup, int inactiveGroup)
        {
            var changed = SetActivationTargetsActive(activeGroup, true);
            return SetActivationTargetsActive(inactiveGroup, false) || changed;
        }

        private bool SetActivationTargetsActive(int group, bool active)
        {
            var changed = false;
            var targets = _activationTargets[group];
            for (var index = 0; index < targets.Count; index++)
            {
                var target = targets[index].GameObject;
                if (target != null && target.activeSelf != active)
                {
                    target.SetActive(active);
                    changed = true;
                }
            }
            return changed;
        }

        private void UpdateActivationTriggers()
        {
            if (!_activationTimersActive)
                return;
            var now = Time.time;
            var timersActive = false;
            for (var index = 1; index <= 9; index++)
            {
                if (!_activationTriggered[index])
                    continue;
                var released = _activationWhilePressed[index] && now > _activationPressedUntil[index];
                var expired = _activationResetAfter[index] > 0f && now - _activationTriggeredAt[index] >= _activationResetAfter[index];
                if (released || expired)
                {
                    _activationTriggered[index] = false;
                    var targets = _activationTargets[index];
                    for (var targetIndex = 0; targetIndex < targets.Count; targetIndex++)
                    {
                        var target = targets[targetIndex];
                        if (target.GameObject != null && target.GameObject.activeSelf != target.DefaultActive)
                            target.GameObject.SetActive(target.DefaultActive);
                    }
                    continue;
                }
                if (_activationWhilePressed[index] || _activationResetAfter[index] > 0f)
                    timersActive = true;
            }
            _activationTimersActive = timersActive;
        }

        private void RestoreActivationDefaults()
        {
            RestoreActivationDefaults(_activationTargets);
            RestoreActivationDefaults(_lapActivationTargets);
        }

        private static void RestoreActivationDefaults(List<ActivationObjectState>[] groups)
        {
            for (var index = 1; index <= 9; index++)
            {
                var targets = groups[index];
                for (var targetIndex = 0; targetIndex < targets.Count; targetIndex++)
                {
                    var target = targets[targetIndex];
                    if (target.GameObject != null && target.GameObject.activeSelf != target.DefaultActive)
                        target.GameObject.SetActive(target.DefaultActive);
                }
            }
        }
    }

    internal sealed class TimeTrialActivationTrigger : MonoBehaviour
    {
        private TimeTrialManager _manager;
        private int _index;
        private bool _whilePressed;
        private float _resetAfter;
        private AudioSource _activationAudio;
        private int _exclusiveWithGroup;

        internal void Configure(TimeTrialManager manager, int index, bool whilePressed = false, float resetAfter = 0f,
            int exclusiveWithGroup = 0, AudioSource activationAudio = null)
        {
            _manager = manager;
            _index = index;
            _whilePressed = whilePressed;
            _resetAfter = resetAfter;
            _exclusiveWithGroup = exclusiveWithGroup;
            _activationAudio = activationAudio;
        }

        private void OnTriggerEnter(Collider other)
        {
            TryActivate(other, true);
        }

        private void OnTriggerStay(Collider other)
        {
            TryActivate(other, false);
        }

        private void TryActivate(Collider other, bool playAudio)
        {
            if (_manager == null)
                return;
            var car = other.GetComponentInParent<DrivableCar>();
            if (car == null || CarController.Instance == null || CarController.Instance.CurrentCar != car)
                return;
            if (_manager.EnterActivationTrigger(_index, _whilePressed, _resetAfter, _exclusiveWithGroup) &&
                playAudio && _activationAudio != null && _activationAudio.isActiveAndEnabled &&
                _activationAudio.clip != null)
                _activationAudio.Play();
        }
    }
}
