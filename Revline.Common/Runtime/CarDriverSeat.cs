using UnityEngine;
#if PLUGIN
using Reptile;
using System;
using System.Collections.Generic;
#endif

namespace Revline.Common
{
    public partial class CarDriverSeat : CarSeat
    {
        public bool ShowNewAnimations = true;
        public bool ItemsCancelJumpAnim = false;
        public static bool UseNewBoostAnimations = false;

        public int HonkLayerIndex = -1;
        public int ReverseLayerIndex = -1;
        public float ReverseAnimationLerp = 10f;
        public float HonkAnimationLerp = 20f;
        public float SteerAnimationLerp = 5f;
        public float BoostAnimationLerp = 8f;
        public float BrakeAnimationLerp = 12f;
        public float DamageAnimationLerp = 20f;

        private float _currentSteer = 0.5f;
        private float _currentBoost;
        private float _currentBrake;
        private float _currentDamage;
        private float _currentHonk;
        private float _currentReverse;

#if PLUGIN

        private const string JumpLayerName = "Jump Layer";
        private const string BrakeLayerName = "Brake Layer";
        private const string DamageLayerName = "Damage Layer";
        private const string ItemLayerName = "Item Layer";
        private const int MaximumJumpAnimationSetIndex = 32;

        private static readonly int EmptyStateHash = Animator.StringToHash("Jump Layer.Empty");
        private static readonly int BoostParameterHash = Animator.StringToHash("Boost");
        private static readonly int HoldItemStateHash = Animator.StringToHash("Item Layer.HoldItem");
        private static readonly int HoldItemSpacedStateHash = Animator.StringToHash("Item Layer.Hold Item");
        private static readonly int ThrowDjForwardStateHash = Animator.StringToHash("Item Layer.ThrowDJ_F");
        private static readonly int ThrowDjBackwardStateHash = Animator.StringToHash("Item Layer.ThrowDJ_B");
        private static readonly int ThrowItemForwardStateHash = Animator.StringToHash("Item Layer.ThrowItem_F");
        private static readonly int ThrowItemBackwardStateHash = Animator.StringToHash("Item Layer.ThrowItem_B");
        private static readonly int SprayUseStateHash = Animator.StringToHash("Item Layer.SprayUse");
        private static readonly int SprayShakeStateHash = Animator.StringToHash("Item Layer.SprayShake");
        private static readonly int ItemEmptyStateHash = Animator.StringToHash("Item Layer.Empty");

        private struct JumpAnimationSet
        {
            public int Index;
            public int JumpHash;
            public int TrickHash;
            public int LandHash;
        }

        private static readonly JumpAnimationSet OriginalJumpAnimationSet = CreateJumpAnimationSet(0);
        private Animator _animator;
        private RuntimeAnimatorController _boostAnimationBaseController;
        private AnimatorOverrideController _boostDisabledController;
        private int _jumpLayerIndex = -1;
        private int _brakeLayerIndex = -1;
        private int _damageLayerIndex = -1;
        private int _itemLayerIndex = -1;

        private bool _boostParameterAvailable;
        private bool _brakeAnimationWasActive;
        private bool _damageAnimationWasActive;
        private bool _holdItemAnimationRequested;
        private bool _holdItemAnimationApplied;
        private bool _sprayShakeAnimationRequested;
        private bool _sprayShakeSfxEnabled = true;
        private bool _sprayShakeAnimationApplied;
        private int _itemActionRequestedHash;
        private int _itemActionActiveHash;
        private uint _itemActionRequestSerial;
        private uint _itemActionHandledSerial;
        private bool _sprayItemAnimationActive;

        private JumpAnimationSet _activeJumpAnimationSet = OriginalJumpAnimationSet;
        private JumpAnimationSet _requestedJumpAnimationSet = OriginalJumpAnimationSet;
        private int _lastJumpAnimationSetIndex = -1;
        private bool _jumpSequenceActive;
        private bool _landingAnimationPlaying;
        private bool _jumpRequested;
        private bool _landingRequested;
        private bool _jumpAfterLandingRequested;
        private bool _resetRequested;

        private bool _spraycanHeld;
        private bool _trickSpraycanHeld;
        private bool _localSpraycanStateMirrored;
        private Player.SpraycanState _localSpraycanStateBeforeMirror;
        private bool _sprayEasterEggActive;
        private ParticleSystem _spraypaintParticleSystem;
        private Quaternion _spraypaintBaseLocalRotation;
        private bool _spraypaintFlipped;
        private AudioSource _spraypaintAudioSource;
        private AudioSource _sprayShakeAudioSource;

        private Vector3 _driverAnimationBasePosition;
        private float _speedShakeStrength;
        private float _speedShakePhase;
        private float _staleJumpSequenceTimer;

        private const float StaleJumpSequenceTimeout = 0.2f;

        private const float SacredShakePosition = 0.008f;
        private const float UltraSacredShakePosition = 0.018f;
        private const float SacredShakeRotation = 0.55f;
        private const float UltraSacredShakeRotation = 1.3f;
        private const float SacredShakeFrequency = 18f;
        private const float UltraSacredShakeFrequency = 27f;

        private void Update()
        {
            if (CurrentVisual == null)
            {
                ResetRuntime();
                return;
            }

            var animator = CurrentVisual.anim;
            if (animator == null)
                return;

            UpdateBoostAnimationGate(animator);
            BindAnimator(animator);
            UpdateItemAnimation(animator);
            UpdateHoldItemAnimation(animator);

            var targetSteer = (Car.AnimationSteerAxis * 0.5f) + 0.5f;
            _currentSteer = Mathf.Lerp(_currentSteer, targetSteer, SteerAnimationLerp * Time.deltaTime);
            animator.SetFloat("Steer", _currentSteer);

            var targetBoost = UseNewBoostAnimations && Car.BoostAnimationActive ? 1f : 0f;
            _currentBoost = UseNewBoostAnimations ? Mathf.Lerp(_currentBoost, targetBoost, BoostAnimationLerp * Time.deltaTime) : 0f;
            if (_boostParameterAvailable)
                animator.SetFloat(BoostParameterHash, _currentBoost);

            var damageActive = Car.DamageAnimationActive;
            var brakeActive = !damageActive && (Car.NetworkBrakeActive || ((Car.AuthoritativeBrakeActive || Car.GroundBrakeTurning) && Car.Grounded));
            var targetBrake = brakeActive ? 1f : 0f;
            var targetDamage = damageActive ? 1f : 0f;
            _currentBrake = Mathf.Lerp(_currentBrake, targetBrake, BrakeAnimationLerp * Time.deltaTime);
            _currentDamage = Mathf.Lerp(_currentDamage, targetDamage, DamageAnimationLerp * Time.deltaTime);

            if (_brakeLayerIndex >= 0 && _brakeLayerIndex < animator.layerCount)
            {
                if (brakeActive && !_brakeAnimationWasActive)
                    animator.Play(0, _brakeLayerIndex, 0f);
                animator.SetLayerWeight(_brakeLayerIndex, _currentBrake);
            }

            if (_damageLayerIndex >= 0 && _damageLayerIndex < animator.layerCount)
            {
                if (damageActive && !_damageAnimationWasActive)
                    animator.Play(0, _damageLayerIndex, 0f);
                animator.SetLayerWeight(_damageLayerIndex, _currentDamage);
            }
            _brakeAnimationWasActive = brakeActive;
            _damageAnimationWasActive = damageActive;

            var targetHonk = Car.HornActive ? 1f : 0f;
            var targetReverse = 0f;
            var forwardVelocity = Vector3.Dot(Car.Rigidbody.velocity, Car.transform.forward);
            if (forwardVelocity <= -1f && Car.ThrottleAxis < 0f && Car.Grounded)
                targetReverse = 1f;

            _currentHonk = Mathf.Lerp(_currentHonk, targetHonk, HonkAnimationLerp * Time.deltaTime);
            _currentReverse = Mathf.Lerp(_currentReverse, targetReverse, ReverseAnimationLerp * Time.deltaTime);

            if (HonkLayerIndex >= 0 && HonkLayerIndex < animator.layerCount)
                animator.SetLayerWeight(HonkLayerIndex, _currentHonk);
            if (ReverseLayerIndex >= 0 && ReverseLayerIndex < animator.layerCount)
                animator.SetLayerWeight(ReverseLayerIndex, _currentReverse);

            UpdateJumpAnimation(animator);
            UpdateSpraypaintEasterEgg();
            UpdateSpeedShake();
        }

        // Animator SetUp
        private void UpdateBoostAnimationGate(Animator animator)
        {
            if (animator == null || animator.runtimeAnimatorController == null)
                return;

            if (UseNewBoostAnimations)
            {
                if (_boostAnimationBaseController != null && animator.runtimeAnimatorController == _boostDisabledController)
                    animator.runtimeAnimatorController = _boostAnimationBaseController;
                return;
            }

            if (animator.runtimeAnimatorController != _boostDisabledController)
            {
                _boostAnimationBaseController = animator.runtimeAnimatorController;
                _boostDisabledController = CreateBoostDisabledController(_boostAnimationBaseController);
                if (_boostDisabledController != null)
                    animator.runtimeAnimatorController = _boostDisabledController;
            }

        }

        private static AnimatorOverrideController CreateBoostDisabledController(RuntimeAnimatorController source)
        {
            if (source == null)
                return null;

            var overrideController = new AnimatorOverrideController(source);
            var overrides = new List<KeyValuePair<AnimationClip, AnimationClip>>();
            overrideController.GetOverrides(overrides);
            var clips = source.animationClips;
            AnimationClip normalDrive = null;
            AnimationClip normalLeft = null;
            AnimationClip normalRight = null;

            for (var i = 0; i < clips.Length; i++)
            {
                var clip = clips[i];
                if (clip == null)
                    continue;

                if (clip.name == "StadiumDrive")
                    normalDrive = clip;
                else if (clip.name == "StadiumSteerL")
                    normalLeft = clip;
                else if (clip.name == "StadiumSteerR")
                    normalRight = clip;
            }

            var changed = false;
            for (var i = 0; i < overrides.Count; i++)
            {
                var current = overrides[i].Value != null ? overrides[i].Value : overrides[i].Key;
                if (current == null)
                    continue;

                AnimationClip replacement = null;
                if (current.name == "StadiumDrive_BOOST")
                    replacement = normalDrive;
                else if (current.name == "StadiumSteerL_BOOST")
                    replacement = normalLeft;
                else if (current.name == "StadiumSteerR_BOOST")
                    replacement = normalRight;

                if (replacement == null)
                    continue;

                overrides[i] = new KeyValuePair<AnimationClip, AnimationClip>(overrides[i].Key, replacement);
                changed = true;
            }

            if (!changed)
                return null;

            overrideController.ApplyOverrides(overrides);
            return overrideController;
        }

        private void BindAnimator(Animator animator)
        {
            if (_animator == animator)
                return;

            ClearJumpLayer();
            _animator = animator;
            _jumpLayerIndex = animator.GetLayerIndex(JumpLayerName);
            _brakeLayerIndex = animator.GetLayerIndex(BrakeLayerName);
            _damageLayerIndex = animator.GetLayerIndex(DamageLayerName);
            _itemLayerIndex = animator.GetLayerIndex(ItemLayerName);
            _boostParameterAvailable = false;
            _currentBoost = 0f;
            _brakeAnimationWasActive = false;
            _damageAnimationWasActive = false;
            _holdItemAnimationApplied = false;
            SetSprayShakeAnimationApplied(false);
            _itemActionActiveHash = 0;
            _itemActionRequestSerial = 0;
            _itemActionHandledSerial = 0;
            SetSprayItemAnimationActive(false);
            if (_itemLayerIndex >= 0 && _itemLayerIndex < animator.layerCount)
                animator.SetLayerWeight(_itemLayerIndex, 0f);
            var parameters = animator.parameters;
            for (var i = 0; i < parameters.Length; i++)
            {
                if (parameters[i].nameHash != BoostParameterHash)
                    continue;
                _boostParameterAvailable = parameters[i].type == AnimatorControllerParameterType.Float;
                break;
            }
            if (_boostParameterAvailable)
                animator.SetFloat(BoostParameterHash, 0f);
        }


        // Item layer
        private void UpdateHoldItemAnimation(Animator animator)
        {
            if (_itemLayerIndex < 0 || _itemLayerIndex >= animator.layerCount || _itemActionHandledSerial != _itemActionRequestSerial || _itemActionActiveHash != 0)
                return;

            if (_sprayShakeAnimationRequested && animator.HasState(_itemLayerIndex, SprayShakeStateHash))
            {
                if (_sprayShakeAnimationApplied)
                    return;
                animator.SetLayerWeight(_itemLayerIndex, 1f);
                animator.CrossFadeInFixedTime(SprayShakeStateHash, 0.08f, _itemLayerIndex, 0f);
                _holdItemAnimationApplied = false;
                SetSprayShakeAnimationApplied(true);
                return;
            }
            SetSprayShakeAnimationApplied(false);

            if (!_holdItemAnimationRequested)
            {
                if (_holdItemAnimationApplied || animator.GetLayerWeight(_itemLayerIndex) != 0f)
                {
                    if (animator.HasState(_itemLayerIndex, ItemEmptyStateHash))
                        animator.Play(ItemEmptyStateHash, _itemLayerIndex, 0f);
                    animator.SetLayerWeight(_itemLayerIndex, 0f);
                }
                _holdItemAnimationApplied = false;
                return;
            }

            if (_holdItemAnimationApplied)
                return;

            var stateHash = animator.HasState(_itemLayerIndex, HoldItemStateHash) ? HoldItemStateHash : HoldItemSpacedStateHash;
            if (!animator.HasState(_itemLayerIndex, stateHash))
                return;

            animator.SetLayerWeight(_itemLayerIndex, 1f);
            animator.CrossFadeInFixedTime(stateHash, 0.08f, _itemLayerIndex, 0f);
            _holdItemAnimationApplied = true;
        }


        private void UpdateItemAnimation(Animator animator)
        {
            if (_itemLayerIndex < 0 || _itemLayerIndex >= animator.layerCount)
                return;

            if (_itemActionHandledSerial != _itemActionRequestSerial)
            {
                _itemActionHandledSerial = _itemActionRequestSerial;
                var requestedHash = _itemActionRequestedHash;
                if (requestedHash != 0 && animator.HasState(_itemLayerIndex, requestedHash))
                {
                    if (ItemsCancelJumpAnim)
                        CancelJumpAnimationForItem(animator);
                    if (_itemActionActiveHash == SprayUseStateHash && requestedHash != SprayUseStateHash)
                        SetSprayItemAnimationActive(false);
                    animator.SetLayerWeight(_itemLayerIndex, 1f);
                    animator.Play(requestedHash, _itemLayerIndex, 0f);
                    _itemActionActiveHash = requestedHash;
                    _holdItemAnimationApplied = false;
                    _sprayShakeAnimationApplied = false;
                    StopSprayShakeSfx();
                    SetSprayItemAnimationActive(requestedHash == SprayUseStateHash);
                }
            }

            if (_itemActionActiveHash == 0)
                return;

            var state = animator.GetCurrentAnimatorStateInfo(_itemLayerIndex);
            if (state.fullPathHash != _itemActionActiveHash || state.normalizedTime < 1f)
                return;

            var wasSpray = _itemActionActiveHash == SprayUseStateHash;
            _itemActionActiveHash = 0;
            if (wasSpray)
                SetSprayItemAnimationActive(false);

            if (_holdItemAnimationRequested)
            {
                var stateHash = animator.HasState(_itemLayerIndex, HoldItemStateHash) ? HoldItemStateHash : HoldItemSpacedStateHash;
                if (animator.HasState(_itemLayerIndex, stateHash))
                {
                    animator.CrossFadeInFixedTime(stateHash, 0.06f, _itemLayerIndex, 0f);
                    _holdItemAnimationApplied = true;
                    return;
                }
            }

            if (animator.HasState(_itemLayerIndex, ItemEmptyStateHash))
                animator.Play(ItemEmptyStateHash, _itemLayerIndex, 0f);
            animator.SetLayerWeight(_itemLayerIndex, 0f);
            _holdItemAnimationApplied = false;
        }

        private void CancelJumpAnimationForItem(Animator animator)
        {
            var useDefaultLanding = _jumpSequenceActive && !_landingAnimationPlaying;
            _jumpRequested = false;
            _landingRequested = false;
            _jumpAfterLandingRequested = false;
            _resetRequested = false;
            _jumpSequenceActive = false;
            _landingAnimationPlaying = false;
            _staleJumpSequenceTimer = 0f;
            _trickSpraycanHeld = false;
            if (useDefaultLanding)
                _activeJumpAnimationSet = OriginalJumpAnimationSet;
            SetSpraypaintEasterEgg(false);
            SetLocalSpraycanNetworkState(false);
            RefreshSpraycanVisual();
            if (_jumpLayerIndex >= 0 && _jumpLayerIndex < animator.layerCount)
            {
                animator.Play(EmptyStateHash, _jumpLayerIndex, 0f);
                animator.SetLayerWeight(_jumpLayerIndex, 0f);
            }
            ResetDriverMotionOffset();
        }

        // Jump layer
        private static JumpAnimationSet CreateJumpAnimationSet(int index)
        {
            var suffix = index > 0 ? index.ToString() : string.Empty;
            return new JumpAnimationSet
            {
                Index = index,
                JumpHash = Animator.StringToHash("Jump Layer.StadiumJump" + suffix),
                TrickHash = Animator.StringToHash("Jump Layer.StadiumTrick" + suffix),
                LandHash = Animator.StringToHash("Jump Layer.StadiumLand" + suffix)
            };
        }

        private JumpAnimationSet SelectJumpAnimationSet(Animator animator)
        {
            if (!ShowNewAnimations || animator == null || _jumpLayerIndex < 0)
                return OriginalJumpAnimationSet;

            var selected = OriginalJumpAnimationSet;
            var availableCount = _lastJumpAnimationSetIndex == 0 ? 0 : 1;
            for (var index = 1; index <= MaximumJumpAnimationSetIndex; index++)
            {
                if (index == _lastJumpAnimationSetIndex)
                    continue;
                var candidate = CreateJumpAnimationSet(index);
                if (!animator.HasState(_jumpLayerIndex, candidate.JumpHash) ||
                    !animator.HasState(_jumpLayerIndex, candidate.TrickHash) ||
                    !animator.HasState(_jumpLayerIndex, candidate.LandHash))
                    continue;

                availableCount++;
                if (UnityEngine.Random.Range(0, availableCount) == 0)
                    selected = candidate;

            }

            _lastJumpAnimationSetIndex = selected.Index;
            return selected;
        }

        private JumpAnimationSet ResolveRequestedJumpAnimationSet(Animator animator)
        {
            var requested = _requestedJumpAnimationSet;
            if (requested.Index == 0)
                return requested;
            if (!ShowNewAnimations || animator == null || _jumpLayerIndex < 0 ||
                !animator.HasState(_jumpLayerIndex, requested.JumpHash) ||
                !animator.HasState(_jumpLayerIndex, requested.TrickHash) ||
                !animator.HasState(_jumpLayerIndex, requested.LandHash))
                return OriginalJumpAnimationSet;
            return requested;
        }

        private void UpdateJumpAnimation(Animator animator)
        {
            if (_resetRequested)
            {
                _resetRequested = false;
                _jumpRequested = false;
                _landingRequested = false;
                _jumpAfterLandingRequested = false;
                ClearJumpLayer();
                BindAnimator(animator);
                return;
            }

            if (_jumpLayerIndex < 0 || _jumpLayerIndex >= animator.layerCount)
            {
                _jumpRequested = false;
                _landingRequested = false;
                _jumpAfterLandingRequested = false;
                return;
            }

            if (Car != null && Car.Squashed)
            {
                _jumpRequested = false;
                _landingRequested = false;
                _jumpAfterLandingRequested = false;
                if (_jumpSequenceActive || _landingAnimationPlaying ||  animator.GetLayerWeight(_jumpLayerIndex) > 0f)
                {
                    animator.Play(EmptyStateHash, _jumpLayerIndex, 0f);
                    animator.SetLayerWeight(_jumpLayerIndex, 0f);
                    _jumpSequenceActive = false;
                    _landingAnimationPlaying = false;
                    _staleJumpSequenceTimer = 0f;
                    ResetDriverMotionOffset();
                }
                return;
            }

            if (ItemsCancelJumpAnim && _itemActionActiveHash != 0)
                return;

            if (_landingRequested)
            {
                _landingRequested = false;
                _jumpRequested = false;
                animator.SetLayerWeight(_jumpLayerIndex, 1f);
                animator.Play(_activeJumpAnimationSet.LandHash, _jumpLayerIndex, 0f);
                _jumpSequenceActive = true;
                _landingAnimationPlaying = true;
            }

            else if (_jumpRequested)
            {
                _jumpRequested = false;
                _activeJumpAnimationSet = ResolveRequestedJumpAnimationSet(animator);
                animator.SetLayerWeight(_jumpLayerIndex, 1f);
                animator.Play(_activeJumpAnimationSet.JumpHash, _jumpLayerIndex, 0f);
                _jumpSequenceActive = true;
                _landingAnimationPlaying = false;
                ResetDriverMotionOffset();

            }

            var state = animator.GetCurrentAnimatorStateInfo(_jumpLayerIndex);
            UpdateSpraycanHold(state);

            if (_jumpSequenceActive && !_landingAnimationPlaying && !_landingRequested && Car != null && !Car.JumpAnimationActive)
            {
                _staleJumpSequenceTimer += Time.deltaTime;
                if (_staleJumpSequenceTimer >= StaleJumpSequenceTimeout)
                {
                    ClearJumpLayer();
                    return;
                }
            }
            else
            {
                _staleJumpSequenceTimer = 0f;
            }

            if (!_landingAnimationPlaying)
            {
                return;
            }

            if (state.fullPathHash != _activeJumpAnimationSet.LandHash || state.normalizedTime < 1f || animator.IsInTransition(_jumpLayerIndex))
                return;

            animator.Play(EmptyStateHash, _jumpLayerIndex, 0f);
            animator.SetLayerWeight(_jumpLayerIndex, 0f);
            _jumpSequenceActive = false;
            _landingAnimationPlaying = false;
            if (_jumpAfterLandingRequested)
            {
                _jumpAfterLandingRequested = false;
                _jumpRequested = true;
            }
            ResetDriverMotionOffset();
        }

        private void UpdateSpraycanHold(AnimatorStateInfo state)
        {
            var shouldHold = _activeJumpAnimationSet.TrickHash == OriginalJumpAnimationSet.TrickHash &&
                             state.fullPathHash == OriginalJumpAnimationSet.TrickHash;
            if (shouldHold == _trickSpraycanHeld)
                return;

            _trickSpraycanHeld = shouldHold;
            RefreshSpraycanVisual();
            if (!shouldHold)
                SetSpraypaintEasterEgg(false);
        }

        private void RefreshSpraycanVisual()
        {
            if (CurrentVisual == null)
                return;

            var shouldHold = _trickSpraycanHeld || _sprayItemAnimationActive || _sprayShakeAnimationApplied;
            if (shouldHold == _spraycanHeld)
                return;

            _spraycanHeld = shouldHold;
            CurrentVisual.SetSpraycan(shouldHold);
        }

        private void UpdateSpraypaintEasterEgg()
        {
            var baseTrickActive = _activeJumpAnimationSet.TrickHash == OriginalJumpAnimationSet.TrickHash;
            var sprayWindowActive = baseTrickActive && Player != null && Car != null && !Car.Grounded &&
                                    _jumpSequenceActive && _trickSpraycanHeld && CurrentVisual != null;
            var localPlayer = Player != null && WorldHandler.instance != null && WorldHandler.instance.GetCurrentPlayer() == Player;
            var gameInput = localPlayer && Core.Instance != null ? Core.Instance.GameInput : null;
            var localSprayHeld = sprayWindowActive && gameInput != null && Car.HornInputActive && gameInput.GetButtonHeld(PlayerData.GetControlInput(RevlineControl.HornItem), 0);
            SetLocalSpraycanNetworkState(localSprayHeld);

            var syncedSprayHeld = localPlayer
                ? IsNativeSpraycanHeld()
                : Car.NetworkVisualStateActive
                    ? Car.NetworkSpraypaintActive
                    : CarController.GetNetworkSprayCanHeld != null && CarController.GetNetworkSprayCanHeld(Player);
            SetSpraypaintEasterEgg(sprayWindowActive && syncedSprayHeld);
        }

        private bool IsNativeSpraycanHeld()
        {
            return Player != null && (Player.spraycanState == Player.SpraycanState.START ||
                                      Player.spraycanState == Player.SpraycanState.SHAKE);
        }

        private void SetLocalSpraycanNetworkState(bool active)
        {
            if (Player == null || WorldHandler.instance == null || WorldHandler.instance.GetCurrentPlayer() != Player)
                return;

            if (active)
            {
                if (!_localSpraycanStateMirrored)
                {
                    _localSpraycanStateBeforeMirror = Player.spraycanState;
                    _localSpraycanStateMirrored = true;
                }
                Player.spraycanState = Player.SpraycanState.START;
                return;
            }

            if (!_localSpraycanStateMirrored)
                return;

            Player.spraycanState = _localSpraycanStateBeforeMirror;
            _localSpraycanStateMirrored = false;

        }

        private void SetSpraypaintEasterEgg(bool active)
        {
            if (_sprayEasterEggActive == active)
                return;

            _sprayEasterEggActive = active;
            if (active)
                PlaySpraypaintSfx();
            else if (_spraypaintAudioSource != null)
                _spraypaintAudioSource.Stop();

            RefreshSpraypaintParticles();
        }

        private void SetSprayItemAnimationActive(bool active)
        {
            if (_sprayItemAnimationActive == active)
                return;

            _sprayItemAnimationActive = active;
            RefreshSpraycanVisual();
            RefreshSpraypaintParticles();
        }

        private void SetSprayShakeAnimationApplied(bool applied)
        {
            if (_sprayShakeAnimationApplied == applied)
                return;

            _sprayShakeAnimationApplied = applied;
            RefreshSpraycanVisual();
            if (applied && _sprayShakeSfxEnabled)
                PlaySprayShakeSfx();
            else
                StopSprayShakeSfx();
        }

        private void PlaySprayShakeSfx()
        {
            if (Player == null || Player.audioManager == null || CurrentVisual == null)
                return;

            if (_sprayShakeAudioSource == null)
            {
                _sprayShakeAudioSource = CurrentVisual.gameObject.AddComponent<AudioSource>();
                _sprayShakeAudioSource.playOnAwake = false;
                _sprayShakeAudioSource.spatialBlend = 1f;
                _sprayShakeAudioSource.rolloffMode = AudioRolloffMode.Linear;
                _sprayShakeAudioSource.minDistance = 3f;
                _sprayShakeAudioSource.maxDistance = 50f;
                _sprayShakeAudioSource.dopplerLevel = 0f;
                _sprayShakeAudioSource.volume = 1f;
            }

            Player.audioManager.PlaySfxGameplayLooping(SfxCollectionID.GraffitiSfx, AudioClipID.CanShakeLoop, _sprayShakeAudioSource, 0f, 0f);
        }

        private void StopSprayShakeSfx()
        {
            if (_sprayShakeAudioSource == null || _sprayShakeAudioSource.clip == null)
                return;

            if (Player != null && Player.audioManager != null)
                Player.audioManager.StopLoopingSfx(_sprayShakeAudioSource);
            else
                _sprayShakeAudioSource.Stop();
        }

        private void RefreshSpraypaintParticles()
        {
            var active = _sprayEasterEggActive || _sprayItemAnimationActive;
            CacheSpraypaintParticleSystem();
            if (_spraypaintParticleSystem == null)
                return;

            if (active && !_spraypaintParticleSystem.gameObject.activeSelf)
                _spraypaintParticleSystem.gameObject.SetActive(true);

            if (active)
                _spraypaintParticleSystem.Play(true);
            else if (_spraypaintParticleSystem.isPlaying || _spraypaintParticleSystem.particleCount > 0)
                _spraypaintParticleSystem.Stop(true, ParticleSystemStopBehavior.StopEmitting);
        }

        private void PlaySpraypaintSfx()
        {
            if (Player == null || Player.audioManager == null || CurrentVisual == null)
                return;

            if (_spraypaintAudioSource == null)
            {
                _spraypaintAudioSource = CurrentVisual.gameObject.AddComponent<AudioSource>();
                _spraypaintAudioSource.playOnAwake = false;
                _spraypaintAudioSource.loop = false;
                _spraypaintAudioSource.spatialBlend = 1f;
                _spraypaintAudioSource.rolloffMode = AudioRolloffMode.Linear;
                _spraypaintAudioSource.minDistance = 3f;
                _spraypaintAudioSource.maxDistance = 50f;
                _spraypaintAudioSource.dopplerLevel = 0f;
                _spraypaintAudioSource.volume = 1f;
                if (Core.Instance != null && Core.Instance.AudioManager != null)
                    _spraypaintAudioSource.outputAudioMixerGroup = Core.Instance.AudioManager.mixerGroups[(int)CarAudioSource.AudioTypes.SFX];
            
            }

            AudioClipID sprayClip;
            if (!Enum.TryParse("SPRAY", true, out sprayClip))
                return;

            Player.audioManager.PlaySfxGameplay(SfxCollectionID.GraffitiSfx, sprayClip, _spraypaintAudioSource, 0f);
        }

        public Material GetSpraypaintParticleMaterial()
        {
            CacheSpraypaintParticleSystem();
            if (_spraypaintParticleSystem == null)
                return null;

            var renderer = _spraypaintParticleSystem.GetComponent<ParticleSystemRenderer>();
            return renderer != null ? renderer.sharedMaterial : null;
        }

        private void CacheSpraypaintParticleSystem()
        {
            if (_spraypaintParticleSystem != null || CurrentVisual == null || CurrentVisual.VFX == null || CurrentVisual.VFX.spraypaint == null)
                return;

            _spraypaintParticleSystem = CurrentVisual.VFX.spraypaint.GetComponent<ParticleSystem>();
            if (_spraypaintParticleSystem != null)
                _spraypaintBaseLocalRotation = _spraypaintParticleSystem.transform.localRotation;
            _spraypaintFlipped = false;
        }

        protected override void LateUpdate()
        {
            base.LateUpdate();
            UpdateSpraypaintDirection();
        }

        private void UpdateSpraypaintDirection()
        {
            var flip = _sprayItemAnimationActive && !_sprayEasterEggActive && CarController.CanInteract && Car != null;
            if (!flip && !_spraypaintFlipped)
                return;
            if (_spraypaintParticleSystem == null)
            {
                _spraypaintFlipped = false;
                return;
            }

            var particles = _spraypaintParticleSystem.transform;
            particles.localRotation = _spraypaintBaseLocalRotation;
            if (flip)
                particles.rotation = Quaternion.AngleAxis(180f, Car.transform.up) * particles.rotation;
            _spraypaintFlipped = flip;
        }

        private void ClearJumpLayer()
        {
            if (_animator != null && _jumpLayerIndex >= 0 && _jumpLayerIndex < _animator.layerCount)
            {
                _animator.Play(EmptyStateHash, _jumpLayerIndex, 0f);
                _animator.SetLayerWeight(_jumpLayerIndex, 0f);
            }
            if (_animator != null && _brakeLayerIndex >= 0 && _brakeLayerIndex < _animator.layerCount)
                _animator.SetLayerWeight(_brakeLayerIndex, 0f);
            if (_animator != null && _damageLayerIndex >= 0 && _damageLayerIndex < _animator.layerCount)
                _animator.SetLayerWeight(_damageLayerIndex, 0f);
            if (_animator != null && _itemLayerIndex >= 0 && _itemLayerIndex < _animator.layerCount)
                _animator.SetLayerWeight(_itemLayerIndex, 0f);

            SetSpraypaintEasterEgg(false);
            SetSprayItemAnimationActive(false);
            SetLocalSpraycanNetworkState(false);
            _trickSpraycanHeld = false;
            if (_spraycanHeld && CurrentVisual != null)
                CurrentVisual.SetSpraycan(false);
            _spraycanHeld = false;
            _spraypaintParticleSystem = null;

            ResetDriverMotionOffset();
            _animator = null;
            _jumpLayerIndex = -1;
            _brakeLayerIndex = -1;
            _damageLayerIndex = -1;
            _itemLayerIndex = -1;
            _currentBoost = 0f;
            _currentBrake = 0f;
            _currentDamage = 0f;
            _brakeAnimationWasActive = false;
            _damageAnimationWasActive = false;
            _holdItemAnimationApplied = false;
            SetSprayShakeAnimationApplied(false);
            _itemActionRequestedHash = 0;
            _itemActionActiveHash = 0;
            _itemActionRequestSerial = 0;
            _itemActionHandledSerial = 0;
            SetSprayItemAnimationActive(false);
            _jumpSequenceActive = false;
            _landingAnimationPlaying = false;
            _activeJumpAnimationSet = OriginalJumpAnimationSet;
            _staleJumpSequenceTimer = 0f;
        }

        // Driver motion effects
        private void UpdateSpeedShake()
        {
            if (DriverAnimationOffset == null || Car == null)
                return;

            var ultraSacred = Car.UltraSacredFireActive;
            var sacred = !ultraSacred && Car.SacredFireActive;
            var targetStrength = ultraSacred ? 1f : sacred ? 0.45f : 0f;
            var response = targetStrength > _speedShakeStrength ? 6f : 4.5f;
            _speedShakeStrength = Mathf.MoveTowards(_speedShakeStrength, targetStrength, response * Time.deltaTime);

            if (_speedShakeStrength <= 0f)
            {
                DriverAnimationOffset.SetLocalPositionAndRotation(_driverAnimationBasePosition, Quaternion.identity);
                return;
            }

            var positionAmplitude = ultraSacred ? UltraSacredShakePosition : SacredShakePosition;
            var rotationAmplitude = ultraSacred ? UltraSacredShakeRotation : SacredShakeRotation;
            var frequency = ultraSacred ? UltraSacredShakeFrequency : SacredShakeFrequency;
            _speedShakePhase += Time.deltaTime * frequency;

            var seed = GetInstanceID() * 0.0137f;
            var x = (Mathf.PerlinNoise(seed, _speedShakePhase) - 0.5f) * 2f;
            var y = (Mathf.PerlinNoise(seed + 11.7f, _speedShakePhase * 1.17f) - 0.5f) * 2f;
            var z = (Mathf.PerlinNoise(seed + 23.4f, _speedShakePhase * 0.83f) - 0.5f) * 2f;
            var rx = (Mathf.PerlinNoise(seed + 31.1f, _speedShakePhase * 0.91f) - 0.5f) * 2f;
            var rz = (Mathf.PerlinNoise(seed + 47.8f, _speedShakePhase * 1.09f) - 0.5f) * 2f;

            var strength = _speedShakeStrength;
            var position = _driverAnimationBasePosition + new Vector3(x, y * 0.7f, z * 0.55f) * (positionAmplitude * strength);
            var rotation = Quaternion.Euler(rx * rotationAmplitude * strength, 0f, rz * rotationAmplitude * strength);
            DriverAnimationOffset.SetLocalPositionAndRotation(position, rotation);
        }

        private void ResetDriverMotionOffset()
        {
            _driverAnimationBasePosition = Vector3.zero;
            _speedShakeStrength = 0f;
            _speedShakePhase = 0f;
            ResetDriverAnimationOffset();
        }

        private void ResetRuntime()
        {
            ClearJumpLayer();
            _jumpRequested = false;
            _landingRequested = false;
            _jumpAfterLandingRequested = false;
            _resetRequested = false;
            _holdItemAnimationRequested = false;
            _sprayShakeAnimationRequested = false;
        }

        private void OnDisable()
        {
            ResetRuntime();
        }

        private void OnDestroy()
        {
            ResetRuntime();
        }
#endif

        public bool SpraypaintActive
        {
            get
            {
                return _sprayEasterEggActive;
            }
        }

        public bool SprayUseAnimationActive => _sprayItemAnimationActive || (_itemActionHandledSerial != _itemActionRequestSerial && _itemActionRequestedHash == SprayUseStateHash);

        public void PlaySprayUseSfx()
        {
            PlaySpraypaintSfx();
        }

        // Animation Requests
        public void SetHoldItemAnimation(bool active)
        {
            _holdItemAnimationRequested = active;
        }

        public bool SprayShakeAnimationRequested => _sprayShakeAnimationRequested;

        public void SetSprayShakeAnimation(bool active, bool playSfx = true)
        {
            _sprayShakeAnimationRequested = active;
            _sprayShakeSfxEnabled = playSfx;
        }

        public void PlayDJThrowAnimation(bool backward)
        {
            _itemActionRequestedHash = backward ? ThrowDjBackwardStateHash : ThrowDjForwardStateHash;
            _itemActionRequestSerial++;
        }

        public void PlayItemThrowAnimation(bool backward)
        {
            _itemActionRequestedHash = backward ? ThrowItemBackwardStateHash : ThrowItemForwardStateHash;
            _itemActionRequestSerial++;
        }

        public void PlaySprayUseAnimation()
        {
            _itemActionRequestedHash = SprayUseStateHash;
            _itemActionRequestSerial++;
        }

        public byte JumpAnimationSerial { get; private set; }

        public int JumpAnimationSetIndex => _requestedJumpAnimationSet.Index;

        public void BeginJumpAnimation()
        {
            JumpAnimationSerial++;
            BeginJumpAnimation(SelectJumpAnimationSet(_animator));
        }

        public void BeginJumpAnimation(int setIndex)
        {
            var set = setIndex > 0 && setIndex <= MaximumJumpAnimationSetIndex ? CreateJumpAnimationSet(setIndex) : OriginalJumpAnimationSet;
            _lastJumpAnimationSetIndex = set.Index;
            BeginJumpAnimation(set);
        }

        private void BeginJumpAnimation(JumpAnimationSet set)
        {
            _requestedJumpAnimationSet = set;
            _jumpRequested = true;
            _landingRequested = false;
            _jumpAfterLandingRequested = false;
            _resetRequested = false;
        }

        public void BeginLandingAnimation()
        {
            _jumpRequested = false;
            _landingRequested = true;
            _jumpAfterLandingRequested = false;
        }

        public void ResetJumpAnimation()
        {
            _jumpRequested = false;
            _landingRequested = false;
            _jumpAfterLandingRequested = false;
            _resetRequested = true;
            SetLocalSpraycanNetworkState(false);
        }

    }
}
