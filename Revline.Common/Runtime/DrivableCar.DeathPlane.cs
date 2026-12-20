using DG.Tweening;
using Rewired;
using Reptile;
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
    public partial class DrivableCar : MonoBehaviour
    {
        private sealed class RaycastHitDistanceComparer : IComparer<RaycastHit>
        {
            public int Compare(RaycastHit a, RaycastHit b)
            {
                return a.distance.CompareTo(b.distance);
            }
        }

        private static readonly RaycastHitDistanceComparer DeathTeleportProbeHitComparer = new RaycastHitDistanceComparer();
        private RaycastHit[] _deathTeleportObstructionHits = new RaycastHit[16];
        private RaycastHit[] _groundSnapHits = new RaycastHit[16];
        private bool _deathRespawnDropKinematic;
        // phone canvas is -1
        private const int DeathFadeSortingOrder = -2;
        private static Canvas _deathFadeCanvas;

        private bool DeathPlaneMatchesCurrentSegment(Collider trigger)
        {
            var deathPlaneSegment = TrackToolboxLookup.Get(trigger.transform).SegmentName;
            if (deathPlaneSegment == null && !TryGetTrackProgressName(trigger.transform, "S", out deathPlaneSegment))
                return true;

            int currentSegmentIndex;
            int deathPlaneSegmentIndex;
            if (!TryGetSegmentIndex(_currentTrackSegment, out currentSegmentIndex) ||
                !TryGetSegmentIndex(deathPlaneSegment, out deathPlaneSegmentIndex))
                return false;

            if (_lastTrackSegmentIndex < 0)
                RefreshLastTrackSegmentIndex();

            if (_lastTrackSegmentIndex < 1)
                return currentSegmentIndex == deathPlaneSegmentIndex;

            var previousSegmentIndex = currentSegmentIndex == 0 ? _lastTrackSegmentIndex : currentSegmentIndex - 1;
            var nextSegmentIndex = currentSegmentIndex == _lastTrackSegmentIndex ? 0 : currentSegmentIndex + 1;
            return deathPlaneSegmentIndex == previousSegmentIndex ||
                deathPlaneSegmentIndex == currentSegmentIndex ||
                deathPlaneSegmentIndex == nextSegmentIndex;
        }

        private bool IsDeathTeleportName(Transform candidate)
        {
            if (candidate == null)
                return false;
            return TrackToolboxLookup.NameOf(candidate).IndexOf("Death", StringComparison.OrdinalIgnoreCase) >= 0;
        }

        private bool TryHandleDeathTeleportProbe(Collider hit)
        {
            if (hit == null || hit.transform.IsChildOf(transform))
                return false;

            var teleport = hit.GetComponentInParent<Teleport>();
            if (teleport == null || !IsDeathTeleport(teleport, hit))
                return false;

            return TryHandleTeleportTrigger(hit, true);

        }

        private static void LogDeathPlaneProbeHits(int hitCount, Collider[] hits)
        {
            for (var index = 0; index < hitCount; index++)
            {
                var hit = hits[index];
                if (hit == null || hit.GetComponentInParent<Teleport>() == null)
                    continue;
                Debug.Log("[Revline] Death plane probe hit (Teleport): '" + hit.transform.name + "' layer=" + LayerMask.LayerToName(hit.gameObject.layer));
            }
        }

        // check if geometry can block the kart
        private bool IsDeathTeleportObstruction(Collider collider)
        {
            if (collider == null || collider.attachedRigidbody == Rigidbody || collider.transform.IsChildOf(transform) ||
                collider.gameObject.layer == Layers.Junk || SeamContactModifier.IsPassThroughSurface(collider) ||
                SeamContactModifier.IsKartCollider(collider))
                return false;

            for (var i = 0; i < _powerSlideSolidColliders.Length; i++)
            {
                var carCollider = _powerSlideSolidColliders[i];
                if (carCollider != null && carCollider.enabled && carCollider.gameObject.activeInHierarchy &&
                    !Physics.GetIgnoreLayerCollision(carCollider.gameObject.layer, collider.gameObject.layer) &&
                    !Physics.GetIgnoreCollision(carCollider, collider))
                    return true;
            }

            return false;
        }

        // check for solid geometry in the cast path
        private float LimitDeathProbeDistance(Vector3 center, Vector3 halfExtents, Vector3 direction, Quaternion rotation, float distance)
        {
            int hitCount;
            while (true)
            {
                hitCount = Physics.BoxCastNonAlloc(center, halfExtents, direction, _deathTeleportObstructionHits, rotation, distance, ~0, QueryTriggerInteraction.Ignore);
                if (hitCount < _deathTeleportObstructionHits.Length)
                    break;
                Array.Resize(ref _deathTeleportObstructionHits, _deathTeleportObstructionHits.Length * 2);
            }

            for (var i = 0; i < hitCount; i++)
            {
                var hit = _deathTeleportObstructionHits[i];
                if (hit.distance < distance && IsDeathTeleportObstruction(hit.collider))
                    distance = hit.distance;
            }

            return distance;
        }

        private void UpdateDeathTeleportVoiceProbe()
        {
            if (_respawnVoicePlayed || Rigidbody == null || GetDriverPlayer() == null)
                return;

            var center = Rigidbody.worldCenterOfMass + (transform.up * DeathTeleportProbeVerticalOffset);
            var halfExtents = DeathTeleportProbeHalfExtents;
            var rotation = transform.rotation;
            var triggerMask = 1 << Layers.TriggerDetectPlayer;
            var hitCount = Physics.OverlapBoxNonAlloc(center, halfExtents, _deathTeleportProbeHits, rotation, triggerMask, QueryTriggerInteraction.Collide);
            if (_deathPlaneDebugEnabled)
                LogDeathPlaneProbeHits(hitCount, _deathTeleportProbeHits);
            for (var index = 0; index < hitCount; index++)
            {
                var hit = _deathTeleportProbeHits[index];
                _deathTeleportProbeHits[index] = null;
                if (TryHandleDeathTeleportProbe(hit))
                    return;
            }

            var motion = Rigidbody.velocity * Mathf.Max(Time.fixedDeltaTime, DeathTeleportProbeMinimumTimestep);
            var castDistance = motion.magnitude;
            if (castDistance <= 0.0001f)
                return;
            var castDirection = motion / castDistance;
            hitCount = Physics.BoxCastNonAlloc(center, halfExtents, castDirection, _deathTeleportProbeCastHits, rotation, castDistance, triggerMask, QueryTriggerInteraction.Collide);
            if (hitCount == 0)
                return;
            // limit probe distance
            castDistance = LimitDeathProbeDistance(center, halfExtents, castDirection, rotation, castDistance);
            if (hitCount > 1)
                Array.Sort(_deathTeleportProbeCastHits, 0, hitCount, DeathTeleportProbeHitComparer);
            for (var index = 0; index < hitCount; index++)
            {
                var hit = _deathTeleportProbeCastHits[index];
                _deathTeleportProbeCastHits[index] = default(RaycastHit);
                // reject deathplane if cast hits solid geometry first
                if (hit.distance > castDistance || castDistance <= 0f)
                    continue;
                if (TryHandleDeathTeleportProbe(hit.collider))
                    return;
            }
        }

        private bool IsDeathTeleport(Teleport teleport, Collider trigger)
        {
            return trigger != null && (TrackToolboxLookup.Get(trigger.transform).DeathPlane != null || IsDeathTeleportName(trigger.transform));
        }

        private void UpdateDeathPlaneDebugInput()
        {
            if (!RevlineContributorDebugOptions)
                return;

            if (Input.GetKeyDown(KeyCode.Alpha0))
                SetDeathPlaneDebug(!_deathPlaneDebugEnabled);
        }

        private void SetDeathPlaneDebug(bool enabled)
        {
            _deathPlaneDebugEnabled = enabled;
            if (!enabled)
                ClearDeathPlaneDebugVisuals();
        }

        private void ClearDeathPlaneDebugVisuals()
        {
            if (_deathPlaneDebugContainer != null)
                Destroy(_deathPlaneDebugContainer);
            _deathPlaneDebugContainer = null;
            _deathPlaneDebugEdges = null;
        }

        private void CreateDeathPlaneDebugVisuals()
        {
            if (_deathPlaneDebugMaterial == null)
                _deathPlaneDebugMaterial = new Material(Shader.Find("Sprites/Default")) { color = Color.red };

            _deathPlaneDebugContainer = new GameObject("DeathPlaneProbeDebugBox");
            var edgeCount = DeathPlaneDebugBoxEdges.Length / 2;
            _deathPlaneDebugEdges = new LineRenderer[edgeCount];
            for (var i = 0; i < edgeCount; i++)
            {
                var edgeObject = new GameObject("Edge");
                edgeObject.transform.SetParent(_deathPlaneDebugContainer.transform, false);
                var line = edgeObject.AddComponent<LineRenderer>();
                line.material = _deathPlaneDebugMaterial;
                line.useWorldSpace = true;
                line.widthMultiplier = 0.05f;
                line.positionCount = 2;
                line.startColor = Color.red;
                line.endColor = Color.red;
                _deathPlaneDebugEdges[i] = line;
            }
        }

        private void RefreshDeathPlaneDebug()
        {
            if (Rigidbody == null)
                return;

            if (_deathPlaneDebugContainer == null)
                CreateDeathPlaneDebugVisuals();

            var center = Rigidbody.worldCenterOfMass + (transform.up * DeathTeleportProbeVerticalOffset);
            var rotation = transform.rotation;
            var corners = GetBoxWorldCorners(center, DeathTeleportProbeHalfExtents * 2f, rotation);
            for (var i = 0; i < DeathPlaneDebugBoxEdges.Length; i += 2)
            {
                var edgeIndex = i / 2;
                _deathPlaneDebugEdges[edgeIndex].SetPosition(0, corners[DeathPlaneDebugBoxEdges[i]]);
                _deathPlaneDebugEdges[edgeIndex].SetPosition(1, corners[DeathPlaneDebugBoxEdges[i + 1]]);
            }
        }

        private static Vector3[] GetBoxWorldCorners(Vector3 center, Vector3 size, Quaternion rotation)
        {
            var half = size * 0.5f;
            return new[]
            {
                center + (rotation * new Vector3(-half.x, -half.y, -half.z)),
                center + (rotation * new Vector3(half.x, -half.y, -half.z)),
                center + (rotation * new Vector3(half.x, half.y, -half.z)),
                center + (rotation * new Vector3(-half.x, half.y, -half.z)),
                center + (rotation * new Vector3(-half.x, -half.y, half.z)),
                center + (rotation * new Vector3(half.x, -half.y, half.z)),
                center + (rotation * new Vector3(half.x, half.y, half.z)),
                center + (rotation * new Vector3(-half.x, half.y, half.z)),
            };
        }

        private Transform ResolveDeathTeleportTarget(Teleport teleport)
        {
            if (teleport == null)
                return null;
            if (teleport.teleportTo != null)
                return teleport.teleportTo;

            var current = teleport.transform;
            while (current != null)
            {
                var groupTeleport = current.GetComponent<Teleport>();
                if (groupTeleport != null && groupTeleport.teleportTo != null)
                    return groupTeleport.teleportTo;

                var descendants = current.GetComponentsInChildren<Transform>(true);
                for (var index = 0; index < descendants.Length; index++)
                {
                    var candidate = descendants[index];
                    if (candidate == null || candidate == teleport.transform)
                        continue;
                    var normalizedName = candidate.name.Replace(" ", string.Empty).Replace("_", string.Empty).Replace("-", string.Empty).ToLowerInvariant();
                    if (normalizedName == "exitspawner")
                        return candidate;
                }

                current = current.parent;
            }

            return null;
        }

        private IEnumerator AnimateDeathPlaneFall(float duration)
        {
            var startPosition = transform.position;
            _respawnVisualPhase = 1;
            _respawnVisualProgress = 0f;
            var elapsed = 0f;
            while (elapsed < duration)
            {
                if (!_respawning)
                    yield break;
                elapsed += Time.unscaledDeltaTime;
                var fallProgress = Mathf.Clamp01(elapsed / Mathf.Max(0.01f, duration));
                _respawnVisualProgress = fallProgress;
                var acceleratedFall = fallProgress * fallProgress;
                transform.position = startPosition + (Vector3.down * DeathRespawnPreFadeDropDistance * acceleratedFall);
                yield return null;
            }
            if (!_respawning)
                yield break;
            _respawnVisualProgress = 1f;
            transform.position = startPosition + (Vector3.down * DeathRespawnPreFadeDropDistance);
        }

        private bool ReadDeathRespawnBoostChord()
        {
            try
            {
                var gameInput = Core.Instance != null ? Core.Instance.GameInput : null;
                if (gameInput == null)
                    return false;
                var leftHeld = gameInput.GetButtonHeld(HopLeftInputId, 0);
                var rightHeld = gameInput.GetButtonHeld(HopRightInputId, 0);
                var leftNew = gameInput.GetButtonNew(HopLeftInputId, 0);
                var rightNew = gameInput.GetButtonNew(HopRightInputId, 0);
                return leftHeld && rightHeld && (leftNew || rightNew);
            }
            catch
            {
                return false;
            }

        }


        private Vector3 ResolveDeathRespawnGroundPosition(Vector3 exitSpawnerPosition)
        {
            return ResolveGroundPosition(exitSpawnerPosition, 12f);
        }

        // fix for reugen's stupid very gay (homosexual) fling
        public void PlaceOnGroundAt(Vector3 position, Quaternion rotation)
        {
            if (TryResolveGroundHeight(position, StepHeight, out var groundHeight))
                position = new Vector3(position.x, groundHeight, position.z) + (rotation * Vector3.up * GetWheelRestHeight());
            PlaceAt(position, rotation, false);
        }

        private float GetWheelRestHeight()
        {
            var total = 0f;
            var count = 0;
            foreach (var wheel in Wheels)
            {
                if (wheel == null)
                    continue;
                var wheelTransform = wheel.transform;
                var restContact = wheelTransform.position + (wheelTransform.up * (wheel.StartLength - wheel.RestDistance));
                total += Vector3.Dot(transform.position - restContact, transform.up);
                count++;
            }
            return count > 0 ? total / count : 0f;
        }

        private Vector3 ResolveGroundPosition(Vector3 position, float lift)
        {
            if (TryResolveGroundHeight(position, lift, out var groundHeight))
                return new Vector3(position.x, groundHeight, position.z);
            return position;
        }

        private bool TryResolveGroundHeight(Vector3 position, float lift, out float groundHeight)
        {
            var rayOrigin = position + (Vector3.up * lift);
            var rayDistance = lift + 24f;
            var groundMask = GroundMask.value != 0 ? GroundMask.value : Physics.DefaultRaycastLayers;
            int hitCount;
            while (true)
            {
                hitCount = Physics.RaycastNonAlloc(rayOrigin, Vector3.down, _groundSnapHits, rayDistance, groundMask, QueryTriggerInteraction.Ignore);
                if (hitCount < _groundSnapHits.Length)
                    break;
                Array.Resize(ref _groundSnapHits, _groundSnapHits.Length * 2);
            }

            var nearest = -1;
            for (var i = 0; i < hitCount; i++)
            {
                var collider = _groundSnapHits[i].collider;
                if (collider == null || collider.attachedRigidbody == Rigidbody)
                    continue;
                if (nearest < 0 || _groundSnapHits[i].distance < _groundSnapHits[nearest].distance)
                    nearest = i;
            }
            groundHeight = nearest >= 0 ? _groundSnapHits[nearest].point.y : 0f;
            return nearest >= 0;
        }

        private static void SetDeathFadeBelowPhone(bool belowPhone)
        {
            var effects = Core.Instance != null && Core.Instance.UIManager != null ? Core.Instance.UIManager.effects : null;
            if (effects == null || effects.fullScreenFade == null)
                return;
            var fadeObject = effects.fullScreenFade.gameObject;
            if (_deathFadeCanvas == null || _deathFadeCanvas.gameObject != fadeObject)
            {
                if (!belowPhone)
                    return;
                _deathFadeCanvas = fadeObject.GetComponent<Canvas>();
                if (_deathFadeCanvas == null)
                    _deathFadeCanvas = fadeObject.AddComponent<Canvas>();
            }
            _deathFadeCanvas.overrideSorting = belowPhone;
            if (belowPhone)
                _deathFadeCanvas.sortingOrder = DeathFadeSortingOrder;
        }

        private void SetDeathRespawnDropKinematic(bool kinematic)
        {
            if (Rigidbody == null)
                return;
            if (!kinematic)
                Rigidbody.interpolation = RigidbodyInterpolation.Interpolate;
            if (_deathRespawnDropKinematic == kinematic)
                return;
            _deathRespawnDropKinematic = kinematic;
            Rigidbody.isKinematic = kinematic;
        }

        private void RestoreDeathRespawnControl()
        {
            SetDeathRespawnDropKinematic(false);
            OnDeathRespawnControlRestoring?.Invoke(this);
            _respawning = false;
            InputEnabled = true;
            _damageInvincibilityTimer = Mathf.Max(_damageInvincibilityTimer, DeathRespawnInvincibilityDuration);
            RestoreEngineAudioAfterDeathRespawn();
        }

        private IEnumerator AnimateDeathRespawnLanding(Vector3 targetPosition, Quaternion targetRotation, float fadeDuration, CarCamera carCamera, bool restoreCamera)
        {
            if (!_respawning)
                yield break;
            targetPosition = ResolveDeathRespawnGroundPosition(targetPosition);
            var startPosition = targetPosition + (Vector3.up * DeathRespawnSpawnDropHeight);
            _respawnVisualPhase = 0;
            _respawnVisualProgress = 0f;
            SetDeathRespawnDropKinematic(true);
            PlaceAt(startPosition, targetRotation, false);
            ResetMotionForRespawn();
            Physics.SyncTransforms();

            _activeDeathRespawnFadeTween = Core.Instance.UIManager.effects.FadeOpen(fadeDuration);
            OnDeathRespawnVisualStarted?.Invoke(this);

            var elapsed = 0f;
            while (elapsed < DeathRespawnSpawnDropDuration)
            {
                if (!_respawning)
                    yield break;
                if (!_deathRespawnBoostLockedOut && ReadDeathRespawnBoostChord())
                {
                    _deathRespawnBoostLockedOut = true;
                    PlayRevlineSfx("driftmeterfail3", 1.75f);
                }
                elapsed += Time.unscaledDeltaTime;
                var dropProgress = Mathf.Clamp01(elapsed / DeathRespawnSpawnDropDuration);
                var easedDrop = dropProgress * dropProgress;
                transform.position = Vector3.LerpUnclamped(startPosition, targetPosition, easedDrop);
                yield return null;
            }

            if (!_respawning)
                yield break;
            PlaceAt(targetPosition, targetRotation, false);
            ResetMotionForRespawn();
            Physics.SyncTransforms();
            SetDeathRespawnDropKinematic(false);
            PlayNetworkedKartSfx(NetworkKartSfxCue.Land1, "land1");
            OnDeathRespawnLanded?.Invoke(this);
            if (restoreCamera && carCamera != null)
                carCamera.enabled = true;

            _respawnVisualPhase = 2;
            _respawnVisualProgress = 0f;
            elapsed = 0f;
            var controlRestored = false;
            while (true)
            {
                elapsed += Time.unscaledDeltaTime;
                _respawnVisualProgress = Mathf.Clamp01(elapsed / DeathRespawnLandingRecoveryDuration);
                if (!_deathRespawnBoostLockedOut && elapsed <= DeathRespawnLandingBoostWindow && ReadDeathRespawnBoostChord())
                {
                    ApplyDeathRespawnLandingBoost();
                    RestoreDeathRespawnControl();
                    _hopRequested = false;
                    _hopInputBufferTimer = 0f;
                    _hopSuppressedAfterRespawnBoost = true;
                    TriggerControllerRumblePulse(0.75f, 0.75f, 0.12f);
                    controlRestored = true;
                    break;
                }
                if (!controlRestored && _respawnVisualProgress >= DeathRespawnControlRestoreProgress)
                {
                    RestoreDeathRespawnControl();
                    controlRestored = true;
                }
                if (_respawnVisualProgress >= 1f)
                    break;
                yield return null;

            }

            _respawnVisualPhase = 0;
            _respawnVisualProgress = 0f;
            if (!controlRestored)
            {
                RestoreDeathRespawnControl();
            }

            yield return _activeDeathRespawnFadeTween.WaitForCompletion();
            _activeDeathRespawnFadeTween = null;
            SetDeathFadeBelowPhone(false);

        }

        private IEnumerator RunTeleport(Teleport teleport, bool deathTeleport)
        {
            yield return DoTeleport(teleport, deathTeleport);
            _activeTeleportCoroutine = null;
            _activeTeleportIsDeath = false;
        }

        private void CancelTeleportForRestart()
        {
            if (!_activeTeleportIsDeath && !_respawning && (_activeDeathRespawnFadeTween == null || !_activeDeathRespawnFadeTween.IsActive()))
                return;
            if (_activeDeathRespawnFadeTween != null)
            {
                if (_activeDeathRespawnFadeTween.IsActive())
                    _activeDeathRespawnFadeTween.Kill(false);
                _activeDeathRespawnFadeTween = null;
            }
            SetDeathFadeBelowPhone(false);
            if (_activeTeleportCoroutine != null)
            {
                StopCoroutine(_activeTeleportCoroutine);
                _activeTeleportCoroutine = null;
            }
            _activeTeleportIsDeath = false;
            if (_forcedPause)
                UndoForcedPause();
            SetDeathRespawnDropKinematic(false);
            _respawning = false;
            _deathRespawnBoostLockedOut = false;
            _respawnVisualPhase = 0;
            _respawnVisualProgress = 0f;
            _respawnVoicePlayed = false;
            OnDeathRespawnControlRestoring?.Invoke(this);
            InputEnabled = true;
            if (CarCamera.Instance != null && CarCamera.Instance.Target == this)
                CarCamera.Instance.enabled = true;
            if (Core.Instance != null && Core.Instance.UIManager != null && Core.Instance.UIManager.effects != null)
            {
                var effects = Core.Instance.UIManager.effects;
                effects.FadeOpen(0f);
                if (effects.fullScreenFade != null)
                {
                    var color = effects.fullScreenFade.color;
                    color.a = 0f;
                    effects.fullScreenFade.color = color;
                    effects.fullScreenFade.gameObject.SetActive(false);
                }
            }

        }
    }
}
