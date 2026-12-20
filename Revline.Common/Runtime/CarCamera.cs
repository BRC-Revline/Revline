#if PLUGIN
using Reptile;
using Rewired;

#endif
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using UnityEngine;

namespace Revline.Common
{
    public class CameraBlocker
    {
        public bool Enabled = false;
    }
    public class CarCamera : MonoBehaviour
    {
        public static List<CameraBlocker> Blockers = new();
        public static bool Enabled => Blockers.Where((blocker) => { return blocker.Enabled; }).Count() == 0;
        public static CarCamera Instance { get; private set; }
        public float Radius = 0.1f;
        public float MaxLerpSpeed = 12f;
        public float MaxLerpSpeedJoystick = 4f;
        public float FreeCameraTimer = 1f;

        public LayerMask ObstructionMask;

        public float LerpMultiplier = 0.5f;
        public float Distance = 4.6f;
        public float Height = 1.5f;
        public float Pitch = 13f;
        public float Fov = 60f;

        public float NearDistance = 3.8f;
        public float NearHeight = 1.45f;
        public float NearPitch = 10f;

        public float SecondaryDistance = 7.25f;
        public float SecondaryHeight = 2.15f;
        public float SecondaryPitch = 11f;

        private CameraPreset _cameraPreset = CameraPreset.Normal;
        public float CameraDistanceAdjustment = -0.7f;
        public float BaseFovIncrease = 3f;
        public DrivableCar Target;
        private bool _controller = false;
        private float _xAxis = 0f;
        private float _yAxis = 0f;
        private bool _wasLookingBehind = false;
        private bool _lookBehind = false;
        public static bool ForceLookBehind;
        private float _currentFreeCameraTimer = 0f;

        public float ScrollZoomStep = 0.5f;
        public float MinimumScrollZoom = -2f;
        public float MaximumScrollZoom = 6f;
        private float _scrollZoom = 0f;

        private float _currentJumpAnimation = 0f;
        private bool _inJumpAnimation = false;

        public float JumpAnimationDistance = 0.45f;
        public float JumpAnimationHeight   = 0.2f;
        public float JumpAnimationMinSpeed = 10f;
        public float JumpAnimationBeginSpeed = 1f;
        public float JumpAnimationLandSpeed = 5f;
        public float JumpAnimationFov = 2f;

        private float _fallAirTime = 0f;
        private float _currentFallPan = 0f;

        public float FallPanPitch = 22f; //38f
        public float FallPanHeight = 1.1f;
        public float FallPanRampTime = 1.44f;
        public float FallPanBeginSpeed = 1.75f; //1.2
        public float FallPanEndSpeed = 4f;
        public float FallPanFastFallBeginSpeed = 1.75f; //1.45f

        private float _currentSpeedAnimation = 0f;

        public float SpeedAnimationDistance = 0.17f;
        public float SpeedAnimationFov      = 0.56f;
        public float SpeedAnimationMinSpeed = 22f;
        public float SpeedAnimationMaxSpeed = 55f;
        public float SpeedAnimationStartRatio = 0.82f;
        public float SpeedAnimationSpeed = 5f;

        private float _currentBoostAnimation = 0f;
        private float _boostLaunchLagTimer = 0f;
        private float _currentBoostLaunchLag = 0f;
        private int _lastBoostPulse = 0;
        private float _resolvedFov = 60f;
        private bool _customProjection;
        private float _originalFov = 60f;
        private float _boostFovOvershoot = 0f;
        private Vector3 _smoothedFollowDirection = Vector3.forward;
        private Vector3 _smoothedLookBehindDirection = Vector3.back;
        private float _currentPowerSlideLateralOffset = 0f;
        private float _currentPowerSlideOrbit = 0f;
        private float _currentPowerSlideOrbitRate = 0f;
        private float _currentSpeedShakeIntensity = 0f;
        private Quaternion _lastSpeedShakeRotation = Quaternion.identity;

        public float BoostAnimationDistance = 0.45f;
        public float BoostAnimationFov = 12f;
        public float BoostAnimationBeginSpeed = 12f;
        public float BoostAnimationEndSpeed = 3.4f;
        public float BoostFovBeginSpeed = 5.5f;
        public float BoostFovEndSpeed = 3.8f;
        public float BoostFovSpeedThreshold = 1f;
        public float BoostFovMaximumSpeed = 1.27f;
        public float BoostLaunchLagDuration = 0.28f;
        public float BoostLaunchLagMinimumDistance = 0.45f;
        public float BoostLaunchLagMaximumDistance = 1.25f;
        public float BoostLaunchLagBeginSpeed = 12.5f;
        public float BoostLaunchLagEndSpeed = 6.5f;
        public float BoostLaunchKickFov = 0f;
        public float MaximumFov = 71.5f;
        public float TemporaryMaximumFov = 84f;
        public float FovRubberBandReturnSpeed = 2.6f;
        public float TurnFollowResponse = 18f;
        public float PowerSlideTurnFollowResponse = 15f;
        public float VelocityFollowFullSpeed = 8f;
        public float PowerSlideOrbitAngle = 384f * 360f / 4096f;
        public float PowerSlideOrbitScale = 72f / ((768f + 300f) * 360f / 4096f);
        public float PowerSlideOrbitLerpFraction = 1f / 8f / 0.032f;
        public float PowerSlideOrbitMinimumRate = 1f * 360f / 4096f / 0.032f;
        public float PowerSlideOrbitMaximumRate = 16f * 360f / 4096f / 0.032f;
        public float PowerSlideOrbitRateLerp = 8f * 360f / 4096f / 0.032f / 0.032f;
        public float LookBehindFollowResponse = 24f;
        public float PowerSlideLateralOffset = 0.75f;
        public float PowerSlideLateralResponse = 2.4f;
        public float PowerSlideLateralReturnResponse = 3.8f;
        public float PowerSlideDistanceAdjustment = 0.2f;
        public float SacredSpeedShakePosition = 0.0075f;
        public float UltraSacredSpeedShakePosition = 0.0115f;
        public float SacredSpeedShakeRotation = 0.035f;
        public float UltraSacredSpeedShakeRotation = 0.055f;
        public float SpeedShakeResponse = 5.5f;
        public float SpeedShakeFrequency = 17f;

        private float _currentBrakeAnimation = 0f;
        private bool _onBrakeAnimation = false;

        public float BrakeAnimationThreshold = 0.5f;
        public float BrakeAnimationSpeed = 1f;
        public float BrakeAnimationStopSpeed = 0.2f;
        public float BrakeAnimationDistance = -1f;
        public float BrakeAnimationFov = -2f;


        private Camera _camera;
        private CarSpeedLines _speedLines;
        private MirrorModeCamera _mirrorModeCamera;
        private readonly RaycastHit[] _obstructionHits = new RaycastHit[64];

        private void Awake()
        {
            Instance = this;
            _camera = GetComponent<Camera>();
            _speedLines = GetComponent<CarSpeedLines>();
            if (_speedLines == null)
                _speedLines = gameObject.AddComponent<CarSpeedLines>();
            _mirrorModeCamera = GetComponent<MirrorModeCamera>();
            if (_mirrorModeCamera == null)
                _mirrorModeCamera = gameObject.AddComponent<MirrorModeCamera>();
            _mirrorModeCamera.enabled = CarController.MirrorModeActive;
            if (_camera != null)
            {
                _originalFov = _camera.fieldOfView;
                Fov = _originalFov + BaseFovIncrease;
                _resolvedFov = Fov;
            }
#if PLUGIN
            //_cameraPreset = CarController.Config.DefaultCameraPreset;
            _cameraPreset = PlayerData.Instance != null ? PlayerData.Instance.CameraPreset : CameraPreset.Near;
#endif
        }

        private void OnDestroy()
        {
            ResetProjection();
            if (_camera != null)
                _camera.fieldOfView = _originalFov;
            if (_speedLines != null)
                _speedLines.Release();
            if (_mirrorModeCamera != null)
                _mirrorModeCamera.enabled = false;
            if (Instance == this)
                Instance = null;
        }

        private void ResetInputs()
        {
            _controller = false;
            _xAxis = 0f;
            _yAxis = 0f;
            _lookBehind = ForceLookBehindActive();
        }

        private static bool ForceLookBehindActive()
        {
#if PLUGIN
            if (!ForceLookBehind)
                return false;
            var player = WorldHandler.instance != null ? WorldHandler.instance.GetCurrentPlayer() : null;
            return player != null && player.phone != null && player.phone.state == Reptile.Phone.Phone.PhoneState.ON;
#else
            return false;
#endif
        }

        private void PollInputs()
        {
            ResetInputs();
#if PLUGIN
            if (CarController.RaceMenuInputLocked || RevlineYesNoNotification.IsShowing)
                return;
            var gameInput = Core.Instance.GameInput;

            _xAxis = gameInput.GetAxis(13, 0);
            _yAxis = gameInput.GetAxis(14, 0);
            if (CarController.MirrorModeActive)
                _xAxis = -_xAxis;
            _lookBehind = _lookBehind || gameInput.GetButtonHeld(PlayerData.GetControlInput(RevlineControl.ReverseCamera), 0);

            if (gameInput.GetButtonNew(PlayerData.GetControlInput(RevlineControl.CameraDistance), 0))
            {
                _cameraPreset = GetNextCameraPreset(_cameraPreset);
                if (PlayerData.Instance != null)
                    PlayerData.Instance.CameraPreset = _cameraPreset;
            }

            if (gameInput.GetCurrentControllerType(0) == ControllerType.Joystick)
            {
                if (!CarController.Config.MouseCameraControlsOnController)
                    _currentFreeCameraTimer = 0f;

                if (!CarController.Config.EnableRightStickCameraControl)
                {
                    _xAxis = 0f;
                    _yAxis = 0f;
                    _currentFreeCameraTimer = 0f;
                }

                _controller = true;
            }

#else
            _xAxis = Input.GetAxisRaw("Mouse X");
            _yAxis = Input.GetAxisRaw("Mouse Y");
            _lookBehind = Input.GetKey(KeyCode.Mouse0);
#endif
            if ((_xAxis != 0f || _yAxis != 0f) && (!_controller || CarController.Config.MouseCameraControlsOnController))
                _currentFreeCameraTimer = FreeCameraTimer;
        }

        private static CameraPreset GetNextCameraPreset(CameraPreset preset)
        {
            switch (preset)
            {
                case CameraPreset.Near:
                    return CameraPreset.Normal;
                case CameraPreset.Normal:
                    return CameraPreset.Far;
                default:
                    return CameraPreset.Near;
            }
        }

        private float _lastFwSpeed = 0f;


        private void UpdateBrakeAnimation()
        {
            var fwSpeed = Target.DrivingVelocity.magnitude;
            var targetBrakeAnimation = 0f;

            var speedDiff = (fwSpeed - _lastFwSpeed);

            var negSpeedDiff = -speedDiff;
            var posSpeedDiff = speedDiff;

            if (posSpeedDiff <= 0f)
                posSpeedDiff = 0f;

            if (negSpeedDiff <= 0f)
                negSpeedDiff = 0f;

            if (negSpeedDiff >= BrakeAnimationThreshold)
                _onBrakeAnimation = true;
            else if (posSpeedDiff >= 0f)
                _onBrakeAnimation = false;

            if (fwSpeed > 10f && Target.ThrottleAxis < -0.5f)
                _onBrakeAnimation = true;

            if (Target.AllWheelsOffGround)
                _onBrakeAnimation = false;

            if (_onBrakeAnimation)
                targetBrakeAnimation = 1f;


            if (targetBrakeAnimation == 1f)
                _currentBrakeAnimation = Mathf.Lerp(_currentBrakeAnimation, targetBrakeAnimation, BrakeAnimationSpeed * Time.deltaTime);
            else
                _currentBrakeAnimation = Mathf.Lerp(_currentBrakeAnimation, targetBrakeAnimation, (BrakeAnimationStopSpeed + posSpeedDiff) * Time.deltaTime);
            _lastFwSpeed = fwSpeed;
        }

        private void UpdateSpeedAnimation()
        {
            var targetSpeedAnimation = 0f;
            var planarVelocity = Vector3.ProjectOnPlane(Target.DrivingVelocity, Target.transform.up);
            if (Vector3.Dot(planarVelocity, Target.transform.forward) > 0f)
            {
                var normalMaximum = Mathf.Max(1f, Target.NormalMaximumSpeed);
                var startSpeed = Mathf.Max(0f, normalMaximum * Mathf.Clamp01(SpeedAnimationStartRatio));
                targetSpeedAnimation = Mathf.InverseLerp(startSpeed, normalMaximum, planarVelocity.magnitude);
            }

            var blend = 1f - Mathf.Exp(-SpeedAnimationSpeed * Time.deltaTime);
            _currentSpeedAnimation = Mathf.Lerp(_currentSpeedAnimation, targetSpeedAnimation, blend);

            if (_currentSpeedAnimation <= 0.001f)
                _currentSpeedAnimation = 0f;
        }

        private void UpdateBoostAnimation()
        {
            if (_lastBoostPulse != Target.BoostPulse)
            {
                _lastBoostPulse = Target.BoostPulse;
                _boostLaunchLagTimer = BoostLaunchLagDuration;
                _currentBoostLaunchLag = 0f;
                _boostFovOvershoot = 1f;
            }

            _boostLaunchLagTimer = Mathf.Max(0f, _boostLaunchLagTimer - Time.deltaTime);
            var targetBoostLaunchLag = _boostLaunchLagTimer > 0f ? 1f : 0f;
            var boostLaunchLagSpeed = targetBoostLaunchLag > _currentBoostLaunchLag ? BoostLaunchLagBeginSpeed : BoostLaunchLagEndSpeed;
            var boostLaunchLagBlend = 1f - Mathf.Exp(-Mathf.Max(0.01f, boostLaunchLagSpeed) * Time.deltaTime);
            _currentBoostLaunchLag = Mathf.Lerp(_currentBoostLaunchLag, targetBoostLaunchLag, boostLaunchLagBlend);
            if (_currentBoostLaunchLag <= 0.001f && targetBoostLaunchLag <= 0f)
                _currentBoostLaunchLag = 0f;
            _boostFovOvershoot = Mathf.MoveTowards(_boostFovOvershoot, 0f, FovRubberBandReturnSpeed * Time.deltaTime);
            var planarSpeed = Vector3.ProjectOnPlane(Target.DrivingVelocity, Vector3.up).magnitude;
            var normalMaximum = Mathf.Max(1f, Target.NormalMaximumSpeed);
            var maximumBoostSpeed = Mathf.Max(normalMaximum + 1f, normalMaximum * BoostFovMaximumSpeed);
            var speedThreshold = normalMaximum * Mathf.Max(1f, BoostFovSpeedThreshold);
            var speedIntensity = Mathf.InverseLerp(speedThreshold, maximumBoostSpeed, planarSpeed);
            var targetBoostAnimation = Mathf.Max(Target.BoostVisualIntensity, speedIntensity);
            if (!Target.Boosting && planarSpeed <= normalMaximum)
                targetBoostAnimation = 0f;
            var speed = targetBoostAnimation > _currentBoostAnimation ? BoostAnimationBeginSpeed : BoostAnimationEndSpeed;
            var blend = 1f - Mathf.Exp(-speed * Time.deltaTime);
            _currentBoostAnimation = Mathf.Lerp(_currentBoostAnimation, targetBoostAnimation, blend);
            if (_currentBoostAnimation <= 0.001f && targetBoostAnimation <= 0f)
                _currentBoostAnimation = 0f;
        }

        private float GetBoostLaunchLagDistance(float planarSpeed)
        {
            var normalMaximum = Mathf.Max(1f, Target.NormalMaximumSpeed);
            var ultraMaximum = Mathf.Max(normalMaximum + 0.01f, Target.UltraSacredMaximumSpeed);
            var speedIntensity = Mathf.InverseLerp(normalMaximum, ultraMaximum, planarSpeed);
            var tierMultiplier = 0.7f;
            switch (Target.FireTierLevel)
            {
                case 1:
                    tierMultiplier = 0.85f;
                    break;
                case 2:
                    tierMultiplier = 1f;
                    break;
                case 3:
                    tierMultiplier = 1.15f;
                    break;
                case 4:
                    tierMultiplier = 1.3f;
                    break;
            }
            return Mathf.Lerp(BoostLaunchLagMinimumDistance, BoostLaunchLagMaximumDistance, speedIntensity) * tierMultiplier;
        }


        private static float GetCameraEffectMultiplier(BoostCameraLagStrength strength)
        {
            switch (strength)
            {
                case BoostCameraLagStrength.Strong:
                    return 0.75f;
                case BoostCameraLagStrength.Normal:
                    return 0.5f;
                case BoostCameraLagStrength.Weak:
                    return 0.5f * 2f / 3f;
                case BoostCameraLagStrength.Off:
                    return 0f;
                default:
                    return 1f;
            }
        }

        private float GetPowerSlideOrbitScale(CameraEffectStrength strength)
        {
            switch (strength)
            {
                case CameraEffectStrength.Strong:
                    return 1f;
                case CameraEffectStrength.Weak:
                    return (2f * PowerSlideOrbitScale) - 1f;
                case CameraEffectStrength.Off:
                    return 0f;
                default:
                    return PowerSlideOrbitScale;
            }
        }

        private static float GetScreenShakeMultiplier(CameraEffectStrength strength)
        {
            switch (strength)
            {
                case CameraEffectStrength.Normal:
                    return 0.75f;
                case CameraEffectStrength.Weak:
                    return 0.5f;
                case CameraEffectStrength.Off:
                    return 0f;
                default:
                    return 1f;
            }
        }

        private void UpdateSpeedShake(float planarSpeed)
        {
            var targetIntensity = 0f;
            var sacredMaximum = Mathf.Max(1f, Target.SacredMaximumSpeed);
            if (planarSpeed >= sacredMaximum)
            {
                var ultraMaximum = Mathf.Max(sacredMaximum + 0.01f, Target.UltraSacredMaximumSpeed);
                var speedRatio = Mathf.InverseLerp(sacredMaximum, ultraMaximum, planarSpeed);
                speedRatio = speedRatio * speedRatio * (3f - (2f * speedRatio));
                targetIntensity = Mathf.Lerp(0.75f, 1f, speedRatio);
            }

            var blend = 1f - Mathf.Exp(-Mathf.Max(0.01f, SpeedShakeResponse) * Time.deltaTime);
            _currentSpeedShakeIntensity = Mathf.Lerp(_currentSpeedShakeIntensity, targetIntensity, blend);
            if (_currentSpeedShakeIntensity <= 0.001f && targetIntensity <= 0f)
                _currentSpeedShakeIntensity = 0f;
        }

        private void ApplySpeedShake(float planarSpeed)
        {
            if (_currentSpeedShakeIntensity <= 0f)
                return;

            var sacredMaximum = Mathf.Max(1f, Target.SacredMaximumSpeed);
            var ultraMaximum = Mathf.Max(sacredMaximum + 0.01f, Target.UltraSacredMaximumSpeed);
            var speedRatio = Mathf.InverseLerp(sacredMaximum, ultraMaximum, planarSpeed);
            speedRatio = speedRatio * speedRatio * (3f - (2f * speedRatio));
#if PLUGIN
            var effectMultiplier = GetScreenShakeMultiplier(CarController.Config.ScreenShake);
#else
            var effectMultiplier = 1f;
#endif
            if (effectMultiplier <= 0f)
                return;
            var positionAmplitude = Mathf.Lerp(SacredSpeedShakePosition, UltraSacredSpeedShakePosition, speedRatio) * _currentSpeedShakeIntensity * effectMultiplier;
            var rotationAmplitude = Mathf.Lerp(SacredSpeedShakeRotation, UltraSacredSpeedShakeRotation, speedRatio) * _currentSpeedShakeIntensity * effectMultiplier;
            var time = Time.time * SpeedShakeFrequency;
            var horizontalNoise = (Mathf.PerlinNoise(time, 13.37f) * 2f) - 1f;
            var verticalNoise = (Mathf.PerlinNoise(31.73f, time * 1.13f) * 2f) - 1f;
            var rollNoise = (Mathf.PerlinNoise(time * 0.83f, 47.19f) * 2f) - 1f;

            transform.position += (transform.right * (horizontalNoise * positionAmplitude)) + (transform.up * (verticalNoise * positionAmplitude * 0.7f));
            _lastSpeedShakeRotation = Quaternion.Euler(verticalNoise * rotationAmplitude, horizontalNoise * rotationAmplitude * 0.65f, rollNoise * rotationAmplitude);
            transform.rotation *= _lastSpeedShakeRotation;
        }

        private void UpdateJumpAnimation()
        {
            if (Target.AllWheelsOffGround)
            {
                if (Target.DrivingVelocity.y >= JumpAnimationMinSpeed)
                {
                    _inJumpAnimation = true;
                }
            }
            else
            {
                _inJumpAnimation = false;
            }

            if (_inJumpAnimation)
                _currentJumpAnimation = Mathf.Lerp(_currentJumpAnimation, 1f, JumpAnimationBeginSpeed * Time.deltaTime);
            else
                _currentJumpAnimation = Mathf.Lerp(_currentJumpAnimation, 0f, JumpAnimationLandSpeed * Time.deltaTime);
        }

        private void UpdateFallPan()
        {
            var targetFallPan = 0f;
            var tiltMode = CarController.Config != null ? CarController.Config.FallingCameraTilt : FallingCameraTiltMode.Enabled;
            var fastFallTilt = Target.FastFalling && (tiltMode == FallingCameraTiltMode.Enabled || tiltMode == FallingCameraTiltMode.FastFallOnly);
            var jumpTilt = tiltMode == FallingCameraTiltMode.Enabled || tiltMode == FallingCameraTiltMode.JumpsOnly;
            if (Target.AllWheelsOffGround)
            {
                _fallAirTime += Time.deltaTime;
                if (fastFallTilt)
                    targetFallPan = 1f;
                else if (jumpTilt && Target.DrivingVelocity.y < 0f)
                    targetFallPan = Mathf.Clamp01((_fallAirTime - DrivableCar.HangtimeMinimumAirTime) / Mathf.Max(0.01f, FallPanRampTime));
            }
            else
            {
                _fallAirTime = 0f;
            }

            var speed = targetFallPan > _currentFallPan ? (fastFallTilt ? FallPanFastFallBeginSpeed : FallPanBeginSpeed) : FallPanEndSpeed;
            var blend = 1f - Mathf.Exp(-speed * Time.deltaTime);
            _currentFallPan = Mathf.Lerp(_currentFallPan, targetFallPan, blend);
            if (_currentFallPan <= 0.001f && targetFallPan <= 0f)
                _currentFallPan = 0f;
        }

        private void Update()
        {
            var mirrorModeActive = CarController.MirrorModeActive;
            if (_mirrorModeCamera != null && _mirrorModeCamera.enabled != mirrorModeActive)
                _mirrorModeCamera.enabled = mirrorModeActive;
            if (!Enabled) return;
#if PLUGIN
            if (Core.Instance.IsCorePaused) return;
#endif
            if (Target == null)
                return;

            if (_lastSpeedShakeRotation != Quaternion.identity)
            {
                transform.rotation *= Quaternion.Inverse(_lastSpeedShakeRotation);
                _lastSpeedShakeRotation = Quaternion.identity;
            }

            UpdateJumpAnimation();
            UpdateFallPan();
            UpdateBrakeAnimation();
            UpdateSpeedAnimation();
            UpdateBoostAnimation();

            PollInputs();
            var freecam = CarController.FreecamActive;
            if (freecam)
                _scrollZoom = Mathf.Clamp(_scrollZoom - (Input.mouseScrollDelta.y * ScrollZoomStep), MinimumScrollZoom, MaximumScrollZoom);
            else
                _scrollZoom = 0f;
#if PLUGIN
            var aimSensitivity = Core.Instance.SaveManager.Settings.gameplaySettings.aimSensitivity;
            var invertY = Core.Instance.SaveManager.Settings.gameplaySettings.invertY;
            var sensitivity = Mathf.Lerp(0.75f, 1.8f, aimSensitivity);
#else
            var sensitivity = Mathf.Lerp(0.75f, 1.8f, 0.5f);
            var invertY = false;
#endif
            var maxLerp = MaxLerpSpeed;
            _currentFreeCameraTimer = Mathf.Max(_currentFreeCameraTimer - Time.deltaTime, 0f);

            if (_controller)
            {
                _xAxis *= Time.deltaTime * 100f;
                _yAxis *= Time.deltaTime * 100f;
            }

            if (!_lookBehind && ((_controller && !CarController.Config.MouseCameraControlsOnController) || _currentFreeCameraTimer > 0f))
            {
                if (_controller && !CarController.Config.MouseCameraControlsOnController)
                {
                    if (_xAxis != 0f || _yAxis != 0f)
                        maxLerp = MaxLerpSpeedJoystick;
                }

                var euler = transform.rotation.eulerAngles;
                euler.y += _xAxis * sensitivity;
                euler.x += _yAxis * sensitivity * (invertY ? 1 : -1);
                euler.z = 0f;

                euler.x = ConvertTo180Rotation(euler.x);

                euler.x = Mathf.Max(-80f, euler.x);
                euler.x = Mathf.Min(80f, euler.x);

                transform.rotation = Quaternion.Euler(euler);
            }

            var vel = Target.DrivingVelocity;
            var planarVelocity = Vector3.ProjectOnPlane(vel, Vector3.up);
            UpdateSpeedShake(planarVelocity.magnitude);
            var carForward = Vector3.ProjectOnPlane(Target.transform.forward, Vector3.up) + Vector3.Cross(Target.transform.right, Vector3.up);
            if (carForward.sqrMagnitude < 0.001f)
                carForward = Vector3.ProjectOnPlane(transform.forward, Vector3.up);
            if (carForward.sqrMagnitude < 0.001f)
                carForward = Vector3.forward;
            var movementDirection = carForward.normalized;


            if (!Target.AllWheelsOffGround && planarVelocity.sqrMagnitude > 0.25f && Vector3.Dot(planarVelocity, movementDirection) > 0f)
                movementDirection = Vector3.Slerp(movementDirection, planarVelocity.normalized, 0.75f * Mathf.Clamp01(2f * planarVelocity.sqrMagnitude / vel.sqrMagnitude) * Mathf.Clamp01(planarVelocity.magnitude / VelocityFollowFullSpeed)).normalized;

            if (_smoothedFollowDirection.sqrMagnitude < 0.0001f)
                _smoothedFollowDirection = movementDirection;
            var turnResponse = Target.PowerSliding ? PowerSlideTurnFollowResponse : TurnFollowResponse;
            var turnBlend = 1f - Mathf.Exp(-Mathf.Max(0.01f, turnResponse) * Time.deltaTime);
            _smoothedFollowDirection = Vector3.Slerp(_smoothedFollowDirection, movementDirection, turnBlend);
            if (_smoothedFollowDirection.sqrMagnitude < 0.0001f)
                _smoothedFollowDirection = movementDirection;
            _smoothedFollowDirection.Normalize();


            var powerSlideOrbitScale = GetPowerSlideOrbitScale(CarController.Config.PowerSlideCameraLag);
            if (powerSlideOrbitScale <= 0f)
            {
                _currentPowerSlideOrbit = 0f;
                _currentPowerSlideOrbitRate = 0f;
            }
            else
            {
                var powerSlideOrbitTarget = Target.PowerSliding && Mathf.Abs(Target.PowerSlideDirection) > 0.01f
                    ? Mathf.Sign(Target.PowerSlideDirection) * PowerSlideOrbitAngle * powerSlideOrbitScale
                    : 0f;
                var powerSlideOrbitRemaining = Mathf.Abs(_currentPowerSlideOrbit - powerSlideOrbitTarget);
                var powerSlideOrbitStep = Mathf.Min(Mathf.Max(powerSlideOrbitRemaining * PowerSlideOrbitLerpFraction, PowerSlideOrbitMinimumRate * powerSlideOrbitScale), PowerSlideOrbitMaximumRate * powerSlideOrbitScale);
                _currentPowerSlideOrbitRate = Mathf.MoveTowards(_currentPowerSlideOrbitRate, powerSlideOrbitStep, PowerSlideOrbitRateLerp * powerSlideOrbitScale * Time.deltaTime);
                _currentPowerSlideOrbit = Mathf.MoveTowards(_currentPowerSlideOrbit, powerSlideOrbitTarget, _currentPowerSlideOrbitRate * Time.deltaTime);
            }

            var cameraDirection = _smoothedFollowDirection;
            if (Mathf.Abs(_currentPowerSlideOrbit) > 0.001f)
                cameraDirection = Quaternion.AngleAxis(_currentPowerSlideOrbit, Vector3.up) * cameraDirection;
            if (_lookBehind)
            {
                var lookBehindDirection = Vector3.ProjectOnPlane(-Target.transform.forward, Vector3.up);
                if (lookBehindDirection.sqrMagnitude < 0.0001f)
                    lookBehindDirection = -movementDirection;
                lookBehindDirection.Normalize();
                if (!_wasLookingBehind || _smoothedLookBehindDirection.sqrMagnitude < 0.0001f)
                    _smoothedLookBehindDirection = Vector3.ProjectOnPlane(transform.forward, Vector3.up);
                if (_smoothedLookBehindDirection.sqrMagnitude < 0.0001f)
                    _smoothedLookBehindDirection = lookBehindDirection;
                var lookBehindBlend = 1f - Mathf.Exp(-Mathf.Max(0.01f, LookBehindFollowResponse) * Time.deltaTime);
                _smoothedLookBehindDirection = Vector3.Slerp(_smoothedLookBehindDirection.normalized, lookBehindDirection, lookBehindBlend).normalized;
                cameraDirection = _smoothedLookBehindDirection;
                _wasLookingBehind = true;
            }
            else if (_wasLookingBehind)
            {
                _wasLookingBehind = false;
                _smoothedFollowDirection = movementDirection;
            }

            var targetRotation = Quaternion.LookRotation(cameraDirection, Vector3.up);
            var targetEuler = targetRotation.eulerAngles;
            var activePitch = _cameraPreset == CameraPreset.Near
                ? NearPitch
                : _cameraPreset == CameraPreset.Far ? SecondaryPitch : Pitch;
            targetEuler.x = activePitch + Target.ExtraPitch + (_currentFallPan * FallPanPitch);
            targetEuler.z = 0f;
            targetRotation = Quaternion.Euler(targetEuler);

            if ((_currentFreeCameraTimer <= 0f && !freecam && CarController.Config.CameraAutoRotate) || _lookBehind)
            {
                var minimumFollowSpeed = _lookBehind ? LookBehindFollowResponse : (Target.AllWheelsOffGround ? 10f : 6f);
                var followSpeed = _lookBehind ? LookBehindFollowResponse : Mathf.Max(minimumFollowSpeed, Mathf.Min(maxLerp, LerpMultiplier * vel.magnitude));
                var followAmount = 1f - Mathf.Exp(-Mathf.Max(0.01f, followSpeed) * Time.deltaTime);
                transform.rotation = Quaternion.Slerp(transform.rotation, targetRotation, followAmount);
            }

            var activeDistance = _cameraPreset == CameraPreset.Near
                ? NearDistance
                : _cameraPreset == CameraPreset.Far ? SecondaryDistance : Distance;
            var activeHeight = _cameraPreset == CameraPreset.Near
                ? NearHeight
                : _cameraPreset == CameraPreset.Far ? SecondaryHeight : Height;
            var distance = Mathf.Max(Radius, activeDistance + Target.ExtraDistance + CameraDistanceAdjustment + _scrollZoom);
            var height = activeHeight + Target.ExtraHeight;
            var fov = Fov;
            var boostLaunchIntensity = _currentBoostLaunchLag;
#if PLUGIN
            boostLaunchIntensity *= GetCameraEffectMultiplier(CarController.Config.BoostCameraLag);
#endif
            var boostLaunchDistance = boostLaunchIntensity > 0f ? GetBoostLaunchLagDistance(planarVelocity.magnitude) : 0f;

            distance += _currentJumpAnimation * JumpAnimationDistance;
            height += _currentJumpAnimation * JumpAnimationHeight;
            height += _currentFallPan * FallPanHeight;
            fov += _currentJumpAnimation * JumpAnimationFov;

            distance += _currentSpeedAnimation * SpeedAnimationDistance;
            fov += _currentSpeedAnimation * SpeedAnimationFov;

            distance += _currentBoostAnimation * BoostAnimationDistance;
            fov += _currentBoostAnimation * BoostAnimationFov;
            fov += boostLaunchIntensity * BoostLaunchKickFov;

            distance += _currentBrakeAnimation * BrakeAnimationDistance;
            fov += _currentBrakeAnimation * BrakeAnimationFov;

            var targetPowerSlideLateralOffset = 0f;
            if (Target.PowerSliding && !_lookBehind && _currentFreeCameraTimer <= 0f && !freecam && CarController.Config.CameraAutoRotate)
                targetPowerSlideLateralOffset = Mathf.Clamp(Target.PowerSlideDirection, -1f, 1f) * PowerSlideLateralOffset;
            var lateralResponse = Mathf.Abs(targetPowerSlideLateralOffset) > Mathf.Abs(_currentPowerSlideLateralOffset)
                ? PowerSlideLateralResponse
                : PowerSlideLateralReturnResponse;
            var lateralBlend = 1f - Mathf.Exp(-Mathf.Max(0.01f, lateralResponse) * Time.deltaTime);
            _currentPowerSlideLateralOffset = Mathf.Lerp(_currentPowerSlideLateralOffset, targetPowerSlideLateralOffset, lateralBlend);
            if (Mathf.Abs(_currentPowerSlideLateralOffset) <= 0.001f && Mathf.Abs(targetPowerSlideLateralOffset) <= 0.001f)
                _currentPowerSlideLateralOffset = 0f;

            var lateralIntensity = PowerSlideLateralOffset > 0.001f
                ? Mathf.Clamp01(Mathf.Abs(_currentPowerSlideLateralOffset) / PowerSlideLateralOffset)
                : 0f;
            distance += lateralIntensity * PowerSlideDistanceAdjustment;

            var lateralDirection = Vector3.ProjectOnPlane(Target.transform.right, Vector3.up);
            if (lateralDirection.sqrMagnitude < 0.0001f)
                lateralDirection = Vector3.ProjectOnPlane(transform.right, Vector3.up);
            if (lateralDirection.sqrMagnitude > 0.0001f)
                lateralDirection.Normalize();

            var boostLagDirection = planarVelocity.sqrMagnitude > 0.25f ? planarVelocity.normalized : movementDirection;
            var target = Target.transform.position + (height * Vector3.up)
                + (lateralDirection * _currentPowerSlideLateralOffset)
                - (boostLagDirection * (boostLaunchIntensity * boostLaunchDistance));
            var origin = target - (transform.forward * distance);

            var ray = new Ray(target, -transform.forward);
            var hitCount = Physics.RaycastNonAlloc(ray, _obstructionHits, distance + Radius, ObstructionMask);
            var nearestDistance = float.PositiveInfinity;
            for (var hitIndex = 0; hitIndex < hitCount; hitIndex++)
            {
                var hit = _obstructionHits[hitIndex];
                if (hit.collider == null || IsIgnoredCameraObstruction(hit.collider)) 
                    continue;

                if (hit.distance < nearestDistance)
                    nearestDistance = hit.distance;
            }

            if (!float.IsPositiveInfinity(nearestDistance))
                origin = target - (transform.forward * Mathf.Max(0f, nearestDistance - Radius));

            transform.position = origin;
            ApplySpeedShake(planarVelocity.magnitude);
            var baseFovOffset = Fov - _originalFov;
            var sustainedMaximumFov = Mathf.Max(Fov, MaximumFov + baseFovOffset);
            var temporaryMaximumFov = Mathf.Max(sustainedMaximumFov, TemporaryMaximumFov + baseFovOffset);
            var rubberBand = Mathf.SmoothStep(0f, 1f, _boostFovOvershoot);
            var dynamicMaximumFov = Mathf.Lerp(sustainedMaximumFov, temporaryMaximumFov, rubberBand);
            var targetFov = Mathf.Min(fov, dynamicMaximumFov);
            var fovSpeed = targetFov > _resolvedFov ? BoostFovBeginSpeed : BoostFovEndSpeed;
            var fovBlend = 1f - Mathf.Exp(-fovSpeed * Time.deltaTime);
            _resolvedFov = Mathf.Lerp(_resolvedFov, targetFov, fovBlend);
            ApplyResolvedFov();

        }

        private void LateUpdate()
        {
            if (_speedLines != null)
            {
#if PLUGIN
                if (CarController.Config.MotionSensitivity)
                    _speedLines.SetFireState(false, false);
                else
#endif
                    _speedLines.SetFireState(Target != null && Target.SacredFireActive, Target != null && Target.UltraSacredFireActive);

            }
            ApplyResolvedFov();
        }

        private void OnPreCull()
        {
            ApplyResolvedFov();
        }

        private void ApplyResolvedFov()
        {
            if (_camera == null)
                return;
            if (Target == null || !Enabled)
            {
                ResetProjection();
                return;
            }

            // keep the fucking fieldOfView fixed so shadow cascades on the stupid buildingTransfers don't refit on a FOV change
            _camera.fieldOfView = Fov;
            _camera.projectionMatrix = Matrix4x4.Perspective(_resolvedFov, _camera.aspect, _camera.nearClipPlane, _camera.farClipPlane);
            _customProjection = true;
        }

        private void ResetProjection()
        {
            if (!_customProjection || _camera == null)
                return;
            _camera.ResetProjectionMatrix();
            _customProjection = false;
        }


        private static bool IsIgnoredCameraObstruction(Collider hitCollider)
        {
            if (hitCollider.isTrigger)
                return true;

            for (var current = hitCollider.transform; current != null; current = current.parent)
            {
                var objectName = current.name;
                if (string.Equals(objectName, "DeathPlane", StringComparison.OrdinalIgnoreCase) ||
                    string.Equals(objectName, "Invisible Wall", StringComparison.OrdinalIgnoreCase) ||
                    IsCheckpointName(objectName))
                    return true;
            }
            return false;
        }

        private static bool IsCheckpointName(string objectName)
        {
            if (string.IsNullOrEmpty(objectName) || objectName.Length < 3 ||
                (objectName[0] != 'C' && objectName[0] != 'c') ||
                (objectName[1] != 'P' && objectName[1] != 'p'))
                return false;

            for (var characterIndex = 2; characterIndex < objectName.Length; characterIndex++)
            {
                if (!char.IsDigit(objectName[characterIndex]))
                    return false;
            }
            return true;

        }

        private float ConvertTo180Rotation(float rotation)
        {
            if (rotation > 180f)
            {
                rotation = rotation - 360f;
            }
            return rotation;
        }

        internal void ApplyPortalRotation(Quaternion rotationDelta)
        {
            transform.rotation = rotationDelta * transform.rotation;
            _smoothedFollowDirection = rotationDelta * _smoothedFollowDirection;
            _smoothedLookBehindDirection = rotationDelta * _smoothedLookBehindDirection;
        }

        public void SetTarget(DrivableCar target)
        {
            Target = target;
            _lastBoostPulse = target != null ? target.BoostPulse : 0;
            _boostLaunchLagTimer = 0f;
            _currentBoostLaunchLag = 0f;
            _boostFovOvershoot = 0f;
            _currentBoostAnimation = 0f;
            _fallAirTime = 0f;
            _currentFallPan = 0f;
            _currentPowerSlideLateralOffset = 0f;
            _currentPowerSlideOrbit = 0f;
            _currentPowerSlideOrbitRate = 0f;
            _currentSpeedShakeIntensity = 0f;
            _lastSpeedShakeRotation = Quaternion.identity;
            _smoothedLookBehindDirection = Vector3.back;
            _resolvedFov = Fov;

            if (target != null)
            {
                _smoothedFollowDirection = Vector3.ProjectOnPlane(target.transform.forward, Vector3.up);
                if (_smoothedFollowDirection.sqrMagnitude < 0.0001f)
                    _smoothedFollowDirection = Vector3.forward;
                else
                    _smoothedFollowDirection.Normalize();
            }

        }


    }
}
