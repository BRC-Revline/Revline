#if PLUGIN
using DG.Tweening;
using Rewired;
#endif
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
    public partial class DrivableCar
    {
#if PLUGIN
        public static Func<DrivableCar, StageTransition, bool> HandleStageTransition;

        private bool TryHandleTeleportTrigger(Collider other, bool force = false)
        {
            if ((!InputEnabled && !force) || !InCar || _respawning || IsSegmentTrigger(other))
                return false;

            var teleport = other.GetComponentInParent<Teleport>();
            if (teleport == null)
                return false;
            var stageTransition = teleport.GetComponent<StageTransition>();
            if (stageTransition != null && (!CarController.CanInteract || !other.CompareTag("StageExit")))
                return false;
            if (stageTransition != null && HandleStageTransition != null && HandleStageTransition(this, stageTransition))
                return true;

            var deathTeleport = IsDeathTeleport(teleport, other);
            if (RevlineDebugOptions && _deathPlaneDebugEnabled && deathTeleport)
                Debug.Log("[Revline] Death teleport '" + other.transform.name + "' found via " + (force ? "probe" : "physical trigger") + ". segmentMatch=" + DeathPlaneMatchesCurrentSegment(other) + " currentSegment=" + _currentTrackSegment);
            if (deathTeleport && !DeathPlaneMatchesCurrentSegment(other))
                return false;

            if (deathTeleport)
            {
                if (!TryConsumeDJMask(DJMaskConsumeReason.DeathPlane))
                    TryConsumeShield(false);
                EndPowerSlideBoostChain(true);
                if (CarController.Instance != null && CarController.Instance.CurrentCar == this && PlayerData.Instance != null)
                    PlayerData.Instance.RecordFall();
                OnDeathPlaneEntered?.Invoke(this, other);
                OnDeathPlaneTriggered?.Invoke(this);
                if (SuppressDeathRespawnAnimation != null && SuppressDeathRespawnAnimation(this))
                    return true;
            }
            _activeTeleportIsDeath = deathTeleport;
            _activeTeleportCoroutine = StartCoroutine(RunTeleport(teleport, deathTeleport));
            return true;
        }
#endif

        private void OnTriggerEnter(Collider other)
        {
#if PLUGIN
            TrackSurfaceRegionTrigger(other, true);
            UpdateTrackProgress(other);
            if (TryHandlePortalTrigger(other))
                return;
            if (TryHandleItemBox(other))
                return;
            if (TryHandleDamageTrigger(other))
                return;
            if (TryHandleBoostPanel(other, true))
                return;
            TryHitVendingMachine(other);
            TryHandleTeleportTrigger(other);
#endif
        }

        private void OnTriggerStay(Collider other)
        {
#if PLUGIN
            TrackSurfaceRegionTrigger(other, true);
            UpdateTrackProgress(other);
            if (TryHandlePortalTrigger(other))
                return;
            if (TryHandleDamageTrigger(other))
                return;
            if (TryHandleBoostPanel(other, false))
                return;
            if (TryHandleTeleportTrigger(other))
                return;

            if (other.CompareTag("MovingObject"))
            {
                other.GetComponentInParent<MoveAlongPoints>().TriggerDetectLayer(9);
                return;
            }
#endif
        }

        private void OnTriggerExit(Collider other)
        {
#if PLUGIN
            TrackSurfaceRegionTrigger(other, false);
            HandleItemBoxExit(other);
            HandleBoostPanelExit(other);
#endif
        }

        public void PlaceAt(Vector3 position, Quaternion rotation, bool keepSpeed = false)
        {
            var oldRightSpeed = Vector3.Dot(transform.right, Rigidbody.velocity);
            var oldUpSpeed = Vector3.Dot(transform.up, Rigidbody.velocity);
            var oldForwardSpeed = Vector3.Dot(transform.forward, Rigidbody.velocity);

            var oldAngularRightSpeed = Vector3.Dot(transform.right, Rigidbody.angularVelocity);
            var oldAngularUpSpeed = Vector3.Dot(transform.up, Rigidbody.angularVelocity);
            var oldAngularForwardSpeed = Vector3.Dot(transform.forward, Rigidbody.angularVelocity);

            ClearGroundPlatform();
            transform.position = position;
            transform.rotation = rotation;

            if (!keepSpeed)
            {
                Rigidbody.velocity = Vector3.zero;
                Rigidbody.angularVelocity = Vector3.zero;
            }
            else
            {
                Rigidbody.velocity = (oldRightSpeed * transform.right) + (oldUpSpeed * transform.up) + (oldForwardSpeed * transform.forward);
                Rigidbody.angularVelocity = (oldAngularRightSpeed * transform.right) + (oldAngularUpSpeed * transform.up) + (oldAngularForwardSpeed * transform.forward);
            }
        }

#if PLUGIN
        private IEnumerator DoTeleport(Teleport teleport, bool deathTeleport)
        {
            var transition = teleport.GetComponent<StageTransition>();
            if (transition == null || CarController.CanInteract)
            {
                if (deathTeleport)
                {
                    _respawning = true;
                    _respawnVoicePlayed = false;
                    _deathRespawnBoostLockedOut = false;
                    StopEngineAudioForDeathRespawn();
                    StopBoostAudioForDeathRespawn();
                    ResetMotionForRespawn();
                }
                DoForcedPause();
                InputEnabled = false;

                if (deathTeleport)
                {
                    teleport.fadeToBlackDuration = DeathRespawnFadeDuration;
                    teleport.blackDuration = DeathRespawnBlackDuration;
                    teleport.fadeOpenDuration = DeathRespawnFadeDuration;
                }
                else
                {
                    teleport.fadeToBlackDuration = teleport.fadeToBlackDurationDoor;
                    teleport.blackDuration = teleport.blackDurationDoor;
                    teleport.fadeOpenDuration = teleport.fadeOpenDurationDoor;
                }
                if (_respawning)
                    ResetMotionForRespawn();
                var carCamera = deathTeleport && CarCamera.Instance != null && CarCamera.Instance.Target == this
                    ? CarCamera.Instance
                    : null;
                var carCameraWasEnabled = carCamera != null && carCamera.enabled;
                if (carCameraWasEnabled)
                    carCamera.enabled = false;
                if (deathTeleport)
                {
                    var heldDeathAnimationStartPosition = _lastRenderedPosition;
                    Rigidbody.interpolation = RigidbodyInterpolation.None;
                    var preFallHoldDuration = Mathf.Max(0f, DeathRespawnPreFallHoldDuration - 0.02f);
                    var preFallHoldElapsed = 0f;
                    while (preFallHoldElapsed < preFallHoldDuration)
                    {
                        if (!_respawning)
                            yield break;
                        transform.position = heldDeathAnimationStartPosition;
                        Rigidbody.velocity = Vector3.zero;
                        preFallHoldElapsed += Time.unscaledDeltaTime;
                        yield return null;
                    }
                    transform.position = heldDeathAnimationStartPosition;
                    Rigidbody.velocity = Vector3.zero;
                    Physics.SyncTransforms();
                    PlayRevlineSfx("fall");
                    if (!_respawnVoicePlayed)
                    {
                        _respawnVoicePlayed = true;
                        PlayFallVoice();
                    }
                    yield return new WaitForSecondsRealtime(0.02f);
                    if (!_respawning)
                        yield break;
                    yield return AnimateDeathPlaneFall(DeathRespawnPreFadeAnimationDuration);
                    if (!_respawning)
                        yield break;
                }
                if (deathTeleport)
                {
                    _activeDeathRespawnFadeTween = Core.Instance.UIManager.effects.FadeToBlack(teleport.fadeToBlackDuration);
                    SetDeathFadeBelowPhone(true);
                    yield return _activeDeathRespawnFadeTween.WaitForCompletion();
                    _activeDeathRespawnFadeTween = null;
                    if (!_respawning)
                        yield break;
                }
                else
                {
                    var tween = Core.Instance.UIManager.effects.FadeToBlack(teleport.fadeToBlackDuration);
                    yield return tween.WaitForCompletion();
                }
                Core.Instance.UIManager.effects.fullScreenFade.gameObject.SetActive(true);
                Core.Instance.UIManager.effects.fullScreenFade.color = EffectsUI.niceBlack;
                yield return new WaitForSecondsRealtime(teleport.blackDuration);
                if (deathTeleport)
                {
                    if (!_respawning)
                        yield break;
                    var deathRespawnTarget = ResolveDeathTeleportTarget(teleport);
                    Vector3 targetPosition;
                    Quaternion targetRotation;
                    if (deathRespawnTarget != null)
                    {
                        targetPosition = deathRespawnTarget.position;
                        targetRotation = deathRespawnTarget.rotation;
                    }
                    else
                    {
                        targetPosition = _lastSafePosition;
                        targetRotation = _lastSafeRotation;
                    }
                    ResetMotionForRespawn();
                    if (carCameraWasEnabled && carCamera != null)
                        carCamera.enabled = true;
                    UndoForcedPause();
                    yield return AnimateDeathRespawnLanding(targetPosition, targetRotation, teleport.fadeOpenDuration, null, false);
                    if (!_respawning)
                        yield break;
                }
                else
                {
                    if (carCameraWasEnabled && carCamera != null)
                        carCamera.enabled = true;
                    UndoForcedPause();
                    if (teleport.teleportTo != null)
                        PlaceAt(teleport.teleportTo.position, teleport.teleportTo.rotation, teleport.giveSpeedAtSpawn);
                    Core.Instance.UIManager.effects.FadeOpen(teleport.fadeOpenDuration);
                }
                if (deathTeleport)
                {
                    _respawnVoicePlayed = false;
                    RestoreDeathRespawnControl();
                }
                else
                {
                    _respawning = false;
                    InputEnabled = true;
                }
                _respawnVoicePlayed = false;
            }
        }
#endif
    }
}
