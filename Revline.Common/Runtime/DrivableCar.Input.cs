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
        public bool ReadTimeTrialAccelerateInput()
        {
#if PLUGIN
            var held = false;
            var accelerateInputId = PlayerData.GetControlInput(RevlineControl.Accelerate);
            try
            {
                var core = Core.Instance;
                if (core != null && core.GameInput != null)
                    held = core.GameInput.GetButtonHeld(accelerateInputId, 0);
            }
            catch
            {
            }

            try
            {
                var gamepad = accelerateInputId == TRInputId.jump ? GetGamepad() : null;
                if (gamepad != null && gamepad.actionBottomRow1 != null && gamepad.actionBottomRow1.value)
                    held = true;
            }
            catch
            {
            }

            if (Input.GetKey(KeyCode.Space))
                held = true;
            return held;
#else
            return Input.GetKey(KeyCode.Space);
#endif
        }

        private void ResetInputs()
        {
            ThrottleAxis = 0f;
            SteerAxis = 0f;
            BrakeHeld = false;
            HornHeld = false;
            GetOutOfCarButtonNew = false;
            _hopRequested = false;
            _powerSlideHeld = false;
            _powerSlideBoostRequested = false;
            _accelerateHeld = false;
            _normalBrakeActive = false;
            _reverseDirectionHeld = false;
            _forwardDirectionHeld = false;
            _uTurning = false;
            _testNitroBoostRequested = false;
            _fastFallRequested = false;
        }

#if PLUGIN
        private bool _leftBumperWasHeld;
        private bool _rightBumperWasHeld;
        private bool _leftBumperPressLatched;
        private bool _rightBumperPressLatched;
        private bool _leftBumperPressed;
        private bool _rightBumperPressed;
        private bool _hornButtonWasHeld;
        private bool _hornPressLatched;
        private float _hornPressTime = float.NegativeInfinity;
        private bool _hornInputActive;

        public bool HornInputActive => _hornInputActive;

        private static int ItemHornInputId => PlayerData.GetControlInput(RevlineControl.HornItem);
        private static int HopLeftInputId => PlayerData.GetControlInput(RevlineControl.HopLeft);
        private static int HopRightInputId => PlayerData.GetControlInput(RevlineControl.HopRight);

        private void LatchHornPress(bool held)
        {
            if (held && !_hornButtonWasHeld)
            {
                _hornPressLatched = true;
                _hornPressTime = Time.unscaledTime;
            }
            _hornButtonWasHeld = held;
        }

        private void UpdateHornPressLatch()
        {
            if (_networkTransformControlled)
                return;
            var gameInput = Core.Instance.GameInput;
            if (gameInput == null)
                return;
            var held = gameInput.GetButtonHeld(ItemHornInputId, 0);
            LatchHornPress(held);
            if (held && !Core.Instance.IsCorePaused && !_respawning)
                return;
            _hornPressLatched = false;
            _hornPressTime = float.NegativeInfinity;
            _hornInputActive = false;
            if (_respawning)
                HornHeld = false;
        }

        private void ConsumeHornPress()
        {
            if (!_hornPressLatched)
                return;
            _hornInputActive = CarController.LocalItemPressTime != _hornPressTime && !CarSpeedometerHud.DebugItemMenuVisible && !DebugBoost;
            _hornPressLatched = false;
            _hornPressTime = float.NegativeInfinity;
        }

        private void LatchBumperPresses(bool leftHeld, bool rightHeld)
        {
            if (leftHeld && !_leftBumperWasHeld)
                _leftBumperPressLatched = true;
            if (rightHeld && !_rightBumperWasHeld)
                _rightBumperPressLatched = true;
            _leftBumperWasHeld = leftHeld;
            _rightBumperWasHeld = rightHeld;
        }

        private void UpdateBumperPressLatches()
        {
            if (_networkTransformControlled)
                return;
            var gameInput = Core.Instance.GameInput;
            if (gameInput == null)
                return;
            LatchBumperPresses(gameInput.GetButtonHeld(HopLeftInputId, 0), gameInput.GetButtonHeld(HopRightInputId, 0));
            if (Core.Instance.IsCorePaused || _respawning)
            {
                _leftBumperPressLatched = false;
                _rightBumperPressLatched = false;
            }
        }

        private void ConsumeBumperPresses()
        {
            var gameInput = Core.Instance.GameInput;
            if (gameInput != null)
                LatchBumperPresses(gameInput.GetButtonHeld(HopLeftInputId, 0), gameInput.GetButtonHeld(HopRightInputId, 0));
            _leftBumperPressed = _leftBumperPressLatched;
            _rightBumperPressed = _rightBumperPressLatched;
            _leftBumperPressLatched = false;
            _rightBumperPressLatched = false;
        }

        private IGamepadTemplate GetGamepad()
        {
            if (_gamepad != null && _gamepad.controller != null && _gamepad.controller.isConnected)
                return _gamepad;
            if (Time.unscaledTime < _nextGamepadSearchTime)
                return null;

            _nextGamepadSearchTime = Time.unscaledTime + 1f;
            var rewiredPlayer = ReInput.players.GetPlayer(0);
            var controller = rewiredPlayer.controllers.GetFirstControllerWithTemplate<IGamepadTemplate>();
            _gamepad = controller?.GetTemplate<IGamepadTemplate>();
            return _gamepad;
        }

        public bool IsForwardDirectionInputHeld()
        {
            if (_forwardDirectionHeld)
                return true;

            var core = Core.Instance;
            if (core != null && core.GameInput != null && core.GameInput.GetAxis(TRInputId.moveY, 0) >= -JoystickReverseThreshold)
                return true;

            var gamepad = GetGamepad();
            if (gamepad != null && gamepad.leftStick.value.y >= -JoystickReverseThreshold)
                return true;

            return CarController.GetGamepadDPad().y > 0f;
        }

        private bool HasGroundContact()
        {
            foreach (var wheel in Wheels)
            {
                if (wheel.Grounded)
                    return true;
            }
            return false;
        }
#endif

        protected virtual void PollDrivingInputs()
        {
#if PLUGIN
            var gameInput = Core.Instance.GameInput;
            var leftBumperHeld = gameInput.GetButtonHeld(HopLeftInputId, 0);
            var rightBumperHeld = gameInput.GetButtonHeld(HopRightInputId, 0);
            var leftBumperNew = _leftBumperPressed;
            var rightBumperNew = _rightBumperPressed;
            var quickExitChord = leftBumperHeld && rightBumperHeld && gameInput.GetButtonHeld(PlayerData.GetControlInput(RevlineControl.CameraDistance), 0) && gameInput.GetButtonHeld(PlayerData.GetControlInput(RevlineControl.ReverseCamera), 0);
            var fastFallChordNew = !quickExitChord && TryRequestFastFallInput(leftBumperHeld, rightBumperHeld, leftBumperNew, rightBumperNew);

            if (_hopSuppressedAfterRespawnBoost && !leftBumperHeld && !rightBumperHeld)
                _hopSuppressedAfterRespawnBoost = false;

            SteerAxis = gameInput.GetAxis(TRInputId.moveX, 0);
            var moveY = gameInput.GetAxis(TRInputId.moveY, 0);
            _reverseDirectionHeld = moveY <= JoystickReverseThreshold;
            _forwardDirectionHeld = moveY >= -JoystickReverseThreshold;
            _accelerateHeld = gameInput.GetButtonHeld(PlayerData.GetControlInput(RevlineControl.Accelerate), 0);
            BrakeHeld = gameInput.GetButtonHeld(PlayerData.GetControlInput(RevlineControl.Brake), 0);
            HornHeld = _hornInputActive && gameInput.GetButtonHeld(ItemHornInputId, 0) && !_jumpAnimationActive;
            if (!RevlineDebugOptions || CarController.TimeTrialActive || CarController.OnlineRaceActive || CarSpeedometerHud.DebugItemMenuVisible)
                DebugBoost = false;
            // else if (Input.GetKeyDown(KeyCode.Alpha3))
            //     DebugBoost = !DebugBoost;
            _testNitroBoostRequested = DebugBoost && gameInput.GetButtonNew(ItemHornInputId, 0);

            var gamepad = GetGamepad();
            if (gamepad != null)
            {
                var leftStick = gamepad.leftStick.value;
                if (Mathf.Abs(leftStick.x) > Mathf.Abs(SteerAxis))
                    SteerAxis = leftStick.x;
                if (leftStick.y <= JoystickReverseThreshold)
                    _reverseDirectionHeld = true;
                if (leftStick.y >= -JoystickReverseThreshold)
                    _forwardDirectionHeld = true;
            }

            var dPad = CarController.GetGamepadDPad();
            if (dPad.x != 0f)
                SteerAxis = dPad.x;
            if (dPad.y < 0f)
                _reverseDirectionHeld = true;
            if (dPad.y > 0f)
                _forwardDirectionHeld = true;

            if (CarController.MirrorModeActive)
                SteerAxis = -SteerAxis;

            UpdateUTurnHeldInputBuffer();
            ApplyBumperInputs(leftBumperHeld, rightBumperHeld, leftBumperNew, rightBumperNew, quickExitChord || fastFallChordNew, fastFallChordNew);
            UpdateUTurnInputState();
            ResolveDriveThrottle();
#else
            var keyboardSteer = 0f;
            if (Input.GetKey(KeyCode.D))
                keyboardSteer += 1f;
            if (Input.GetKey(KeyCode.A))
                keyboardSteer -= 1f;

            if (_hopSuppressedAfterRespawnBoost && !Input.GetKey(KeyCode.LeftShift))
                _hopSuppressedAfterRespawnBoost = false;

            var leftBumperHeld = Input.GetKey(KeyCode.LeftShift);
            var rightBumperHeld = Input.GetKey(KeyCode.RightShift);
            var leftBumperNew = Input.GetKeyDown(KeyCode.LeftShift);
            var rightBumperNew = Input.GetKeyDown(KeyCode.RightShift);
            var fastFallChordNew = TryRequestFastFallInput(leftBumperHeld, rightBumperHeld, leftBumperNew, rightBumperNew);

            if (!_hopSuppressedAfterRespawnBoost && !fastFallChordNew && Input.GetKeyDown(KeyCode.LeftShift) && !_powerSlideActive)
            {
                if (HasGroundContact() || _hopCoyoteTimeTimer > 0f)
                {
                    _powerSlideStarter = -1;
                    _hopRequested = true;
                    _hopInputBufferTimer = 0f;
                    _uTurnSuppressedUntilChordRelease = true;
                    _uTurnEngaged = false;
                    _uTurning = false;
                }
                else if (Mathf.Abs(keyboardSteer) >= PowerSlideSteerThreshold)
                {
                    ArmAirbornePowerSlide(-1);
                }
                else
                {
                    _powerSlideStarter = -1;
                    if (AllowBufferedJumps)
                        _hopInputBufferTimer = HopInputBufferDuration;
                }
            }
            _powerSlideHeld = _powerSlideStarter < 0 && Input.GetKey(KeyCode.LeftShift);
            _powerSlideBoostRequested = !fastFallChordNew && _powerSlideActive && Input.GetKeyDown(KeyCode.RightShift);
            SteerAxis = keyboardSteer;

            _accelerateHeld = Input.GetKey(KeyCode.Space);
            BrakeHeld = Input.GetKey(KeyCode.LeftControl);
            _reverseDirectionHeld = Input.GetKey(KeyCode.S);
            _forwardDirectionHeld = Input.GetKey(KeyCode.W);
            if (!RevlineDebugOptions || CarController.TimeTrialActive || CarController.OnlineRaceActive || CarSpeedometerHud.DebugItemMenuVisible)
                DebugBoost = false;
            // else if (Input.GetKeyDown(KeyCode.Alpha3))
            //     DebugBoost = !DebugBoost;
            _testNitroBoostRequested = DebugBoost && Input.GetKeyDown(KeyCode.Y);

            UpdateUTurnHeldInputBuffer();
            UpdateUTurnInputState();
            ResolveDriveThrottle();

            HornHeld = Input.GetKey(KeyCode.B) && !_jumpAnimationActive;
#endif
        }

#if PLUGIN
        private void ApplyBumperInputs(bool leftBumperHeld, bool rightBumperHeld, bool leftBumperNew, bool rightBumperNew, bool hopBlocked, bool fastFallChordNew)
        {
            if (!_hopSuppressedAfterRespawnBoost && !hopBlocked && (leftBumperNew || rightBumperNew) && !_powerSlideActive)
            {
                var starter = rightBumperNew ? 1 : -1;
                if (HasGroundContact() || _hopCoyoteTimeTimer > 0f)
                {
                    _powerSlideStarter = starter;
                    _hopRequested = true;
                    _hopInputBufferTimer = 0f;
                    _uTurnSuppressedUntilChordRelease = true;
                    _uTurnEngaged = false;
                    _uTurning = false;
                }
                else if (Mathf.Abs(SteerAxis) >= PowerSlideSteerThreshold)
                {
                    ArmAirbornePowerSlide(starter);
                }
                else
                {
                    _powerSlideStarter = starter;
                    if (AllowBufferedJumps)
                        _hopInputBufferTimer = HopInputBufferDuration;
                }
            }

            if (_powerSlideArmed && !_powerSlideActive)
            {
                if (leftBumperHeld && !rightBumperHeld)
                    _powerSlideStarter = -1;
                else if (rightBumperHeld && !leftBumperHeld)
                    _powerSlideStarter = 1;
            }

            _powerSlideHeld = _powerSlideStarter < 0 ? leftBumperHeld : _powerSlideStarter > 0 && rightBumperHeld;
            _powerSlideBoostRequested = !fastFallChordNew && _powerSlideActive && ((_powerSlideStarter < 0 && rightBumperNew) || (_powerSlideStarter > 0 && leftBumperNew));
        }

        private bool _externalLeftBumperWasHeld;
        private bool _externalRightBumperWasHeld;

        public ICarDriver ExternalDriver { get; set; }
        public float PowerSlideMinimumSpeed => GetPowerSlideMinimumSpeed();
        public bool PowerSlideBoostsExhausted => _powerSlideBoostCount >= PowerSlideMaximumBoosts;

        private void ApplyExternalDriverInput(CarDriverInput input)
        {
            SteerAxis = Mathf.Clamp(input.Steer, -1f, 1f);
            _accelerateHeld = input.Accelerate;
            _reverseDirectionHeld = input.Reverse;
            _forwardDirectionHeld = !input.Reverse;
            BrakeHeld = false;

            var leftNew = input.LeftBumper && !_externalLeftBumperWasHeld;
            var rightNew = input.RightBumper && !_externalRightBumperWasHeld;
            _externalLeftBumperWasHeld = input.LeftBumper;
            _externalRightBumperWasHeld = input.RightBumper;

            if (_hopSuppressedAfterRespawnBoost && !input.LeftBumper && !input.RightBumper)
                _hopSuppressedAfterRespawnBoost = false;
            UpdateUTurnHeldInputBuffer();
            ApplyBumperInputs(input.LeftBumper, input.RightBumper, leftNew, rightNew, false, false);
            UpdateUTurnInputState();
            ResolveDriveThrottle();
        }
#endif

        private void ResolveDriveThrottle()
        {
            var airBrakeInputIntent = _wasAllWheelsOffGround && BrakeHeld && !_reverseDirectionHeld && Mathf.Abs(SteerAxis) >= UTurnSteerThreshold;
            var groundBrakeTurnIntent = !_wasAllWheelsOffGround && BrakeHeld && Mathf.Abs(SteerAxis) >= UTurnSteerThreshold;
            if (_uTurning || _groundBrakeTurning || _airBrakeActive || airBrakeInputIntent || groundBrakeTurnIntent)
            {
                _normalBrakeActive = false;
                ThrottleAxis = 0f;
                return;
            }

            _normalBrakeActive = BrakeHeld;
            if (_normalBrakeActive)
            {
                ThrottleAxis = _isRevKart ? 0f : _accelerateHeld ? -AccelerateBrakeStrength : -1f;
                if (HasGroundContact())
                    SteerAxis *= NormalBrakeSteerMultiplier;
                return;
            }

            if (_accelerateHeld)
            {
                ThrottleAxis = 1f;
                return;
            }

            if (!_reverseDirectionHeld || !HasGroundContact())
                return;

            var normal = _lastGroundNormal.sqrMagnitude > 0.0001f ? _lastGroundNormal.normalized : Vector3.up;
            var forward = Vector3.ProjectOnPlane(transform.forward, normal);
            var planarVelocity = Vector3.ProjectOnPlane(Rigidbody.velocity, normal);
            if (forward.sqrMagnitude < 0.0001f || Vector3.Dot(planarVelocity, forward.normalized) <= ReverseEngageMaximumForwardSpeed)
                ThrottleAxis = -ReverseForceMultiplier;
        }

        private void PollInputs()
        {
#if PLUGIN
            ConsumeBumperPresses();
            ConsumeHornPress();
#endif
            ResetInputs();
#if PLUGIN
            if (ExternalDriver == null && CarController.IsChatFocused != null && CarController.IsChatFocused())
            {
                _quickExitHoldTimer = 0f;
                _uTurnSuppressedUntilChordRelease = false;
                _uTurnEngaged = false;
                _uTurning = false;
                _groundBrakeTurning = false;
                _airBrakeActive = false;
                StopPowerSlide();
                return;
            }
#endif
            if (CarController.RaceMenuInputLocked)
            {
                _quickExitHoldTimer = 0f;
                _uTurnSuppressedUntilChordRelease = false;
                _uTurnEngaged = false;
                _uTurning = false;
                _groundBrakeTurning = false;
                _airBrakeActive = false;
                StopPowerSlide();
                return;
            }
            if (TimeTrialControlLocked)
            {
                _accelerateHeld = ReadTimeTrialAccelerateInput();
#if PLUGIN
                if (CarController.Instance != null && CarController.Instance.CurrentCar == this && !_networkTransformControlled)
                    HornHeld = _hornInputActive && Core.Instance.GameInput.GetButtonHeld(ItemHornInputId, 0) && !_jumpAnimationActive;
#endif
                _quickExitHoldTimer = 0f;
                _uTurnSuppressedUntilChordRelease = false;
                _uTurnEngaged = false;
                _uTurning = false;
                _groundBrakeTurning = false;
                _airBrakeActive = false;
                StopPowerSlide();
                return;
            }
            if (!InputEnabled)
            {
                _quickExitHoldTimer = 0f;
                _uTurnSuppressedUntilChordRelease = false;
                _uTurnEngaged = false;
                _uTurning = false;
                StopPowerSlide();
                return;
            }
            if (_damageControlTimer > 0f)
            {
                _quickExitHoldTimer = 0f;
                _uTurnEngaged = false;
                _uTurning = false;
                _groundBrakeTurning = false;
                _airBrakeActive = false;
                StopPowerSlide();
                return;
            }

            OnHandleInput?.Invoke();
#if PLUGIN
            var player = WorldHandler.instance.GetCurrentPlayer();
            if (player.IsBusyWithSequence() && InCar)
            {
                _quickExitHoldTimer = 0f;
                _powerSlideArmed = false;
                _uTurnSuppressedUntilChordRelease = false;
                _uTurnEngaged = false;
                _uTurning = false;
                return;
            }
#endif

#if PLUGIN
            var gameInput = Core.Instance.GameInput;

            if (InCar && CarController.Config != null && CarController.Config.QuickExit)
            {
                var quickExitHeld =
                    gameInput.GetButtonHeld(HopLeftInputId, 0) &&
                    gameInput.GetButtonHeld(HopRightInputId, 0) &&
                    gameInput.GetButtonHeld(PlayerData.GetControlInput(RevlineControl.CameraDistance), 0) &&
                    gameInput.GetButtonHeld(PlayerData.GetControlInput(RevlineControl.ReverseCamera), 0);

                if (quickExitHeld)
                {
                    _quickExitHoldTimer += Time.fixedDeltaTime;
                    GetOutOfCarButtonNew = _quickExitHoldTimer >= QuickExitHoldDuration;
                }
                else
                {
                    _quickExitHoldTimer = 0f;
                }
            }
            else
            {
                _quickExitHoldTimer = 0f;
            }
#endif
            if (!Driving)
            {
                _uTurnSuppressedUntilChordRelease = false;
                _uTurnEngaged = false;
                _uTurning = false;
                StopPowerSlide();
                return;
            }
#if PLUGIN
            if (ExternalDriver != null)
            {
                ApplyExternalDriverInput(ExternalDriver.Poll(this));
                return;
            }
            _externalLeftBumperWasHeld = false;
            _externalRightBumperWasHeld = false;
#endif
            PollDrivingInputs();
        }
    }
}
