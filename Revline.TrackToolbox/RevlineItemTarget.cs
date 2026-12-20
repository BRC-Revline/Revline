using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Events;

namespace Revline.TrackToolbox
{
    [DisallowMultipleComponent]
    [AddComponentMenu("Revline/Item Target")]
    public sealed class RevlineItemTarget : MonoBehaviour
    {
        private static readonly List<RevlineItemTarget> ActiveTargets = new List<RevlineItemTarget>();
        private static readonly List<RevlineItemTarget> NotifyScratch = new List<RevlineItemTarget>();
        private static readonly List<RevlineItemTarget> ResettableTargets = new List<RevlineItemTarget>();

        public bool AcceptDirectHits = true;
        public bool AcceptExplosions = true;
        public UnityEvent OnHit = new UnityEvent();
        [Tooltip("When a race starts, puts back everything On Hit changed: objects shown or hidden, moved, enabled or disabled, and Animators.")]
        public bool ResetBetweenRaces = true;
        public event Action<RevlineItemHit> Hit;

        private struct SavedState
        {
            public GameObject GameObject;
            public bool ActiveSelf;
            public Vector3 LocalPosition;
            public Quaternion LocalRotation;
            public Vector3 LocalScale;
            public UnityEngine.Object Target;
            public bool Enabled;
        }

        private Collider[] _colliders;
        private SavedState[] _savedStates;
        private bool _hit;

        internal static bool HasTargets => ActiveTargets.Count > 0;

        private void Awake()
        {
            var states = new List<SavedState>();
            SaveState(states, gameObject);
            if (OnHit != null)
            {
                for (var i = 0; i < OnHit.GetPersistentEventCount(); i++)
                    SaveState(states, OnHit.GetPersistentTarget(i));
            }
            _savedStates = states.ToArray();
            ResettableTargets.Add(this);
        }

        private void OnDestroy()
        {
            ResettableTargets.Remove(this);
        }

        private static void SaveState(List<SavedState> states, UnityEngine.Object target)
        {
            GameObject targetObject = null;
            var component = target as Component;
            if (component != null)
                targetObject = component.gameObject;
            else
                targetObject = target as GameObject;
            if (targetObject == null)
                return;
            var transform = targetObject.transform;
            states.Add(new SavedState
            {
                GameObject = targetObject,
                ActiveSelf = targetObject.activeSelf,
                LocalPosition = transform.localPosition,
                LocalRotation = transform.localRotation,
                LocalScale = transform.localScale,
                Target = component,
                Enabled = GetEnabled(component)
            });
        }

        private static bool GetEnabled(Component component)
        {
            var behaviour = component as Behaviour;
            if (behaviour != null)
                return behaviour.enabled;
            var collider = component as Collider;
            if (collider != null)
                return collider.enabled;
            var renderer = component as Renderer;
            return renderer == null || renderer.enabled;
        }

        private static void SetEnabled(UnityEngine.Object target, bool enabled)
        {
            var behaviour = target as Behaviour;
            if (behaviour != null)
            {
                behaviour.enabled = enabled;
                return;
            }
            var collider = target as Collider;
            if (collider != null)
            {
                collider.enabled = enabled;
                return;
            }
            var renderer = target as Renderer;
            if (renderer != null)
                renderer.enabled = enabled;
        }

        internal static void ResetAll()
        {
            for (var i = ResettableTargets.Count - 1; i >= 0; i--)
            {
                var target = ResettableTargets[i];
                if (target == null)
                {
                    ResettableTargets.RemoveAt(i);
                    continue;
                }
                if (target.ResetBetweenRaces)
                    target.RestoreState();
            }
        }

        private void RestoreState()
        {
            _hit = false;
            if (_savedStates == null)
                return;
            for (var i = 0; i < _savedStates.Length; i++)
            {
                var state = _savedStates[i];
                if (state.GameObject == null)
                    continue;
                var transform = state.GameObject.transform;
                transform.localPosition = state.LocalPosition;
                transform.localRotation = state.LocalRotation;
                transform.localScale = state.LocalScale;
                if (state.Target != null)
                    SetEnabled(state.Target, state.Enabled);
                if (state.GameObject.activeSelf != state.ActiveSelf)
                    state.GameObject.SetActive(state.ActiveSelf);
                var animator = state.Target as Animator;
                if (animator != null && animator.isActiveAndEnabled)
                {
                    animator.Rebind();
                    animator.Update(0f);
                }
            }
        }

        private void OnEnable()
        {
            RefreshColliders();
            ActiveTargets.Add(this);
        }

        private void OnDisable()
        {
            ActiveTargets.Remove(this);
        }

        public void RefreshColliders()
        {
            _colliders = GetComponentsInChildren<Collider>(true);
        }

        internal static void NotifyDirectHit(Collider collider, RevlineItemType item, Vector3 position, bool thrownByLocalPlayer)
        {
            if (ActiveTargets.Count == 0 || collider == null)
                return;
            var target = collider.GetComponentInParent<RevlineItemTarget>();
            if (target == null || !target.isActiveAndEnabled || !target.AcceptDirectHits)
                return;
            target.Raise(item, RevlineItemHitKind.Direct, position, thrownByLocalPlayer);
        }

        internal static void NotifyExplosion(Vector3 position, float radius, RevlineItemType item, bool thrownByLocalPlayer)
        {
            if (ActiveTargets.Count == 0)
                return;
            var radiusSquared = radius * radius;
            NotifyScratch.Clear();
            for (var i = 0; i < ActiveTargets.Count; i++)
            {
                var target = ActiveTargets[i];
                if (target != null && target.AcceptExplosions && target.IsWithin(position, radiusSquared))
                    NotifyScratch.Add(target);
            }
            for (var i = 0; i < NotifyScratch.Count; i++)
            {
                var target = NotifyScratch[i];
                if (target != null && target.isActiveAndEnabled)
                    target.Raise(item, RevlineItemHitKind.Explosion, position, thrownByLocalPlayer);
            }
            NotifyScratch.Clear();
        }

        internal static void FireAll()
        {
            if (ActiveTargets.Count == 0)
                return;
            NotifyScratch.Clear();
            NotifyScratch.AddRange(ActiveTargets);
            for (var i = 0; i < NotifyScratch.Count; i++)
            {
                var target = NotifyScratch[i];
                if (target == null || target._hit || !target.isActiveAndEnabled || (!target.AcceptDirectHits && !target.AcceptExplosions))
                    continue;
                target.Raise(RevlineItemType.Missile, target.AcceptDirectHits ? RevlineItemHitKind.Direct : RevlineItemHitKind.Explosion, target.transform.position, true);
            }
            NotifyScratch.Clear();
        }

        private bool IsWithin(Vector3 position, float radiusSquared)
        {
            var hasCollider = false;
            if (_colliders != null)
            {
                for (var i = 0; i < _colliders.Length; i++)
                {
                    var collider = _colliders[i];
                    if (collider == null || !collider.enabled || !collider.gameObject.activeInHierarchy)
                        continue;
                    hasCollider = true;
                    if ((collider.bounds.ClosestPoint(position) - position).sqrMagnitude <= radiusSquared)
                        return true;
                }
            }
            return !hasCollider && (transform.position - position).sqrMagnitude <= radiusSquared;
        }

        private void Raise(RevlineItemType item, RevlineItemHitKind kind, Vector3 position, bool thrownByLocalPlayer)
        {
            _hit = true;
            var handler = Hit;
            if (handler != null)
            {
                try
                {
                    handler(new RevlineItemHit
                    {
                        Item = item,
                        Kind = kind,
                        Position = position,
                        ThrownByLocalPlayer = thrownByLocalPlayer
                    });
                }
                catch (Exception exception)
                {
                    Debug.LogException(exception);
                }
            }
            if (OnHit == null)
                return;
            try
            {
                OnHit.Invoke();
            }
            catch (Exception exception)
            {
                Debug.LogException(exception);
            }
        }


    }
}
