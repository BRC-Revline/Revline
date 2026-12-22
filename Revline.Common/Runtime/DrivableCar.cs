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
    public enum NetworkKartSfxCue : byte
    {
        Jump = 0,
        FastFall = 1,
        FlameBurst1 = 2,
        FlameBurst2 = 3,
        FlameBurst3 = 4,
        Land1 = 5,
        Land2 = 6,
        Land3 = 7,
        Squished1 = 8,
        SquishedSweetener = 9,
        SquishedPop = 10,
        SkidChirp = 11
    }

    public partial class DrivableCar : MonoBehaviour
    {
        public static event Action<DrivableCar, byte, float> OnDamageAnimationStarted;
        public static event Action<DrivableCar> OnDeathPlaneTriggered;
        public static event Action<DrivableCar, Collider> OnDeathPlaneEntered;
        public static event Action<DrivableCar, AudioClipID, VoicePriority> OnDriverVoicePlayed;
        public static event Action<DrivableCar, float> OnCollisionSfxPlayed;
        public static event Action<DrivableCar, NetworkKartSfxCue> OnKartSfxPlayed;
        public static event Action<DrivableCar> OnDeathRespawnVisualStarted;
        public static event Action<DrivableCar> OnDeathRespawnLanded;
        public static event Action<DrivableCar> OnRemoteDeathRespawnMaskStarted;
        public static event Action<DrivableCar> OnRemoteDeathRespawnMaskEnded;
        public static event Action<DrivableCar> OnDeathRespawnControlRestoring;
        public static event Action<DrivableCar> OnPerfectPowerSlideBoost;
        public static event Action<DrivableCar> OnBoostPadTriggered;
        public static event Action<DrivableCar, Vector3, Vector3> OnPortalWarped;
        public static Func<DrivableCar, bool> SuppressDeathRespawnAnimation;
        public static bool TrackIntroEngineWorldAudio;
        private const int CurrentVersion = 1;

        [HideInInspector]
        [SerializeField]
        private int Version = 0;

        // CarJack config
        [Header("Unique identifier")]
        public string InternalName = "";
        [NonSerialized]
        public string SelectedKartNetworkId = string.Empty;

        [Header("How much the car should countersteer to avoid losing control")]
        public float CounterSteerMultiplier = 0.1f;

        [Header("How sensible the car is to sliding")]
        public float SlipMultiplier = 0.75f;

        public bool HasSurfaceAngleLimit = true;
        public float SurfaceAngleLimit = 60f;

        public bool AllowBufferedJumps = false;
        [NonSerialized]
        public bool PreventCrashHangtime = true;

        public float Deacceleration = 100f;
        public float DownForce = 0.5f;

        [Header("Curves based on the car's speed")]
        public AnimationCurve ReverseCurve;
        public float ReverseCurveMax = 50f;
        public float BrakeForce = 1000f;
        public AnimationCurve SteerCurve;
        public float SteerCurveMax = 50f;
        public AnimationCurve SpeedCurve;
        public float SpeedCurveMax = 50f;
        public AnimationCurve TractionCurve;
        public float TractionCurveMax = 50f;
        public LayerMask GroundMask;
        public Transform CenterOfMass;

        // Revline visual kart
        [Header("Visual handling")]
        public Transform VisualRoot;
        public bool DisableKartTilt = true;
        [NonSerialized]
        public float NitroFueledPitchMaximumAngle = 87f;
        [NonSerialized]
        public float NitroFueledRollMaximumAngle = 60f;
        [NonSerialized]
        public float NitroFueledRotationSpeed = 1f;
        [Header("Exhaust effects")]
        public Transform[] ExhaustPoints;
        public Transform[] SmokePoints;
        public GameObject[] ExhaustPreviews;
        public Vector3 DetectedExhaustDirection = new Vector3(0f, 0.64f, -0.768f);
        public Vector3 DetectedExhaustFlameOffset = new Vector3(0f, 0.055f, -0.055f);
        public Vector3 DetectedExhaustSmokeOffset = new Vector3(0f, 0.04f, 0f);
        public Vector3 FallbackExhaustDirection = Vector3.back;
        public float FallbackExhaustWidthRatio = 0.28f;
        public float FallbackExhaustMinimumHalfWidth = 0.12f;
        public float FallbackExhaustHeightOffset = -0.08f;
        public float FallbackExhaustRearOffset = -0.18f;
        public Vector3[] FallbackExhaustPositions = { new Vector3(-0.28f, 0.18f, -0.72f), new Vector3(0.28f, 0.18f, -0.72f) };
        public float ExhaustEffectScale = 1f;
        public bool UseCustomExhaustPoints;
        [Header("Visual wheel alignment (per-kart, set on the visual kart's own prefab)")]
        public float VisualWheelGroundClearanceLiftFront = -0.02f;
        public float VisualWheelGroundClearanceLiftRear = -0.02f;
        [NonSerialized]
        public bool ExhaustPointsDetected;
        public RuntimeAnimatorController CustomDriverAnimatorController;

        // CarJack runtime refs
        [NonSerialized]
        public Rigidbody Rigidbody;
        [NonSerialized]
        public CarWheel[] Wheels;
        [NonSerialized]
        public GameObject Chassis;
        [NonSerialized]
        public bool Driving = false;
        [NonSerialized]
        public bool InCar = false;

        // Input
        [NonSerialized]
        public bool InputEnabled = true;
        [NonSerialized]
        public float ThrottleAxis = 0f;
        [NonSerialized]
        public float SteerAxis = 0f;
        [NonSerialized]
        public bool BrakeHeld = false;
        [NonSerialized]
        public bool HornHeld = false;
        [NonSerialized]
        public bool GetOutOfCarButtonNew = false;

        // Input and hop tuning
        private const float QuickExitHoldDuration = 0.5f;
        private const float JoystickReverseThreshold = -0.5f;
        private const float HopVelocity = 7.5f;
        private const float RampHopVelocityCompensation = 2f;
        private const float HopRoadReleaseDuration = 0.14f; //0.28f;
        private const float HopCoyoteTimeDuration = 0.06f;
        private const float ArcadeSteeringMinimumSpeed = 0.75f;

        // Drift and powerslide tuning
        private const bool  AllowPowerslideSpinout = true;
        private const bool  AllowJumpStretch = true;
        private const float PowerSlideMinimumSpeedRatio = 0.5f;
        private const float PowerSlideSteerThreshold = 0.42f;
        private const float PowerSlideLandingGraceDuration = 0.28f;
        private const float PowerSlideBoostChargeDuration = 0.96f;
        private const float PowerSlideBoostMinimumCharge = 0.5f;
        private const int   PowerSlideMaximumBoosts = 3;
        private const float PowerSlideBoostDuration = 0.48f;
        private const float PowerSlideBoostInitialSpeedGain = 3.75f;
        private const float PowerSlideFullReserveGain = 1.92f;
        private const float PowerSlideBoostAcceleration = 18f;
        private const float PowerSlideBoostMaximumSpeed = 35f;
        private const float PowerSlideDriftAmount = 0.58f;
        private const float PowerSlideEntryLateralScale = 0.22f;
        private const float PowerSlideEntryMinimumSpeedFactor = 0.72f;
        private const float PowerSlideExitTractionBlendDuration = 0.32f;
        private const float PowerSlideExitInitialLateralResponse = 5.5f;
        private const float PowerSlideMaxYawRate = 2.4f;

        // game/Vehicle/VehPhysProc.c in VehPhysProc_PowerSlide_PhysAngular
        // game/zGlobal_DATA.c metaPhys
        // Drift frames 32 ms, fixed-point scales use /256 and angles use value * 360/4096
        private const float DriftStartupScale = 100f / 256f;
        private const float DriftRampDuration = 60f * 0.032f;
        private const float DriftStandardSteerLimit = 22f;
        private const float DriftSwitchWaySteerLimit = 10f;
        private const float DriftSpinRateAccelPointsPerSecond = 3000f * 1000f / (32f * 256f);
        private const float DriftSpinRateDecelPointsPerSecond = 500f * 1000f / (32f * 256f);
        private const float DriftDegreesPerSecondPerPoint = 256f * 1000f / 8192f * 360f / 4096f;
        private const float DriftTurnAngleScale = 768f * 360f / 4096f;
        private const float DriftSameDirectionAngle = 300f * 360f / 4096f;
        private const float DriftOppositeDirectionAngle = -128f * 360f / 4096f;
        private const float DriftVisualYawMaximum = 72f;
        private const float DriftReleaseAssistDur = 15f * 0.032f;
        private const float DriftBoostAxisKickDegreesPerSecond = 36f * 1000f / 32f * 360f / 4096f / 1.4f;
        private const float DriftFrameDuration = 0.032f;

        // Drift Spinout
        private const float DriftSpinoutFrames = 60f;
        private const float DriftWobbleStartFrames = 30f;
        private const float DriftWobbleStartAngle = 10f * 360f / 4096f;
        private const float DriftWobbleStartDuration = 8f * DriftFrameDuration;
        private const float DriftWobbleStartDegreesPerSecond = 20f * 360f / 4096f / DriftFrameDuration;
        private const float DriftWobbleMaximumAngle = 50f * 360f / 4096f;
        private const float DriftWobbleReturnDegreesPerSecond = 10f * 360f / 4096f / DriftFrameDuration;

        // game/Vehicle/VehPhysProc.c
        // VehPhysProc_PowerSlide_PhysAngular wobble uses 10/50 angle units and 20/10 units per 32 ms frame
        private const float DriftFacingCatchupFractionPerFrame = 1f / 8f;
        private const float DriftFacingCatchupMaximumDegreesPerSecond = 64f * 360f / 4096f / DriftFrameDuration;
        private const float DriftTractionLossMinimumVolume = 0.2f;
        private const float DriftTractionLossMaximumVolume = 1f;
        private const float DriftVisualTractionWobbleFrequency = 7.5f;
        private const float DriftVisualTractionWobbleMinimumYaw = 3.5f;
        private const float DriftVisualTractionWobbleMaximumYaw = 7f;
        private const float PowerSlidePhysicalYawResponse = 18f;
        private const float PowerSlidePhysicalYawSnapThreshold = 0.9f;
        private const float DriftVisualCounterSteerYawAngle = 28f;
        private const float DriftVisualNeutralYawAngle = 44f;
        private const float DriftVisualIntoSteerYawAngle = 60f;
        private const float DriftVisualTiltAngle = 36f;
        private const float DriftVisualMinimumSpeed = 6f;
        private const float DriftVisualTiltBeginSpeedRatio = 0.45f;
        private const float DriftVisualTiltPeakThreshold = 0.92f;
        private const float DriftVisualCounterSteerThreshold = 0.12f;
        private const float DriftVisualYawResponse = 6f;
        private const float DriftVisualTiltEnterSmoothTime = 0.3f;
        private const float DriftVisualTiltExitSmoothTime = 0.42f;
        private const float DriftVisualTiltMaximumSpeed = 140f;
        private const float DriftVisualReturnResponse = 9f;

        // Steering Build Up
        private const float ArcadeSteeringBuildupTime = 0.22f;
        private const float ArcadeSteeringInitialAuthority = 0.78f;
        private const float ArcadeSteeringBuildupExponent = 0.72f;
        private const float ArcadeSteeringDirectionDeadzone = 0.08f;

        // Landing and chassis stability
        private const float LandingStabilityDuration = 0.3f;
        private const float MaximumBodyTiltAngle = 62f;
        private const float BodyTiltAngularSpeedLimit = 1.75f;
        private const float BodyUprightCorrectionSpeed = 300f;
        private const float LandingTiltRetention = 0.08f;
        private const float LandingYawRetention = 0.2f;
        private const float LandingVelocityAlignment = 0.45f;
        private const float LandingNormalVelocityRetention = 0.15f;
        private const float LandingRotationAlignment = 0.45f;
        private const float HopInputBufferDuration = 6f / 30f;

        // CTR braking, reverse, and U-Turn tuning
        // game/Vehicle/VehPhysGeneral.c
        // VehPhysGeneral_PhysAngular uses const_TurnInputDelay for steering response while BACKWARD_TURN_RATE_OFFSET stays shared at 48
        private const float NormalBrakeSteerMultiplier = 0.5f;
        private const float AccelerateBrakeStrength = 0.65f;
        private const float ReverseEngageMaximumForwardSpeed = 2.5f;
        private const float ReverseForceMultiplier = 1.08f;
        private const float ReverseTopSpeedMultiplier = 1.08f;
        private const float ReverseSteeringMultiplier = 1.08f;
        private const float UTurnMinimumSpeed = 6f;
        private const float UTurnSteerThreshold = 0.35f;
        private const float UTurnHeldInputGraceDuration = 0.22f;
        private const float UTurnMinimumVelocityAlignment = -0.15f;
        private const float UTurnYawRate = 4f;
        private const float GroundBrakeTurnYawRate = 4f;

        // Revline Kart visual and steering tuning
        private const float RevKartGroundSteerMultiplier = 0.7f;
        private const float RevKartVisualWheelSteerMultiplier = 1.35f;
        private const float RevKartVisualWheelSteerSmoothTime = 0.055f;
        private const float RevKartVisualWheelSteerMaximumSpeed = 900f;
        private const float RevKartVisualWheelDriftToeDegrees = 3.25f;
        private const float RevKartVisualWheelDriftToeSmoothTime = 0.09f;
        private const float RevKartVisualWheelDriftToeMaximumSpeed = 180f;
        private const float RevKartLowSpeedStopThreshold = 1f;
        private const float RevKartJumpWheelVisualLift = 0.12f;
        private const float RevKartJumpWheelVisualLiftSpeed = 1.2f;
        private const float RevKartAirVisualLevelResponse = 13.5f;
        private const float RevKartAirVisualLevelReturnResponse = 30f;
        private const float RevKartAirVisualLevelMaximum = 0.92f;
        private const float RevKartJumpStretchResponse = 14f;
        private const float RevKartJumpStretchReturnResponse = 24f;
        private const float RevKartJumpStretchBodyLift = 0.045f;
        private const float RevKartJumpStretchBodySideSquish = 0.04f;
        private const float RevKartJumpStretchBodyVerticalStretch = 0.05f;
        private const float RevKartJumpStretchWheelCamber = 9f;
        private const float LandingBoostSquashDuration = 0.15f;
        private const float HardWallImpactSquashDuration = 0.16f;
        private const float HardWallImpactSquashMaximumDuration = 0.24f;
        private const float RevKartVisualWheelGroundTolerance = 0.075f;
        private const float RevKartVisualWheelProbeStart = 0.10f;
        private const float RevKartVisualWheelProbeExtraDistance = 0.24f;
        private const float RevKartVisualWheelContactMaximumCorrection = 0.11f;
        private const float RevKartVisualWheelContactSmoothTime = 0.035f;
        private const float RevKartVisualWheelContactReturnSmoothTime = 0.055f;
        private const float RevKartVisualWheelContactMaximumSpeed = 4.5f;
        private const float RevKartVisualWheelNormalPenalty = 0.16f;
        private const int   RevKartVisualWheelProbeHitCapacity = 8;
        private const float RevKartBodySuspensionFollowAmount = 0.75f;
        private const float PartialGroundSupport = 0.8f;
        private const float RevKartBodySuspensionMaximumOffset = 0.08f;
        private const float RevKartBodySuspensionResponse = 24f;
        private const float RevKartBodySuspensionPitchDegreesPerMeter = 18f;
        private const float RevKartBodySuspensionRollDegreesPerMeter = 20f;
        private const float RevKartBodySuspensionMaximumPitch = 4.5f;
        private const float RevKartBodySuspensionMaximumRoll = 5.5f;
        private const float RevKartBodySuspensionTiltSmoothTime = 0.09f;
        private const float RevKartBodySuspensionTiltReturnSmoothTime = 0.12f;
        private const float RevKartBodySuspensionTiltMaximumSpeed = 90f;
        private const float UTurnMaxYawAcceleration = 77f;
        private const float GroundUTurnPlanarDeceleration = 6f;
        private const float NitroFueledPitchProbeDistance = 12f;
        private const float NitroFueledPitchMinimumFallSpeed = 0.5f;
        private const float NitroFueledPitchFullDistance = 3f;
        private const float NitroFueledPitchProbeLeadTime = 0.1f;
        private const float NitroFueledPitchVisualReleaseAngle = 10f;
        private const float ArcadeSteerYawRate = 1.6f;
        private const float ArcadeSteerMaxAcceleration = 82f;
        private const float ArcadeVelocityTurnRate = 57.5f;
        private const float RevKartBrakePlanarDeceleration = 120f;
        private const float ArcadeSteeringNormalResponse = 16f;

        // Road/GroundFrame
        private const float RoadFrameSupportGraceDuration = 0.1f;
        private const float RoadFramePlaneBlendStrength = 0.75f;

        // Gravity and Speedghost
        private const float GroundGravityAcceleration = 28f;
        private const float NormalGravityAcceleration = 9.81f;
        private const float AirRiseGravityAcceleration = 28f;
        private const float AirFallGravityAcceleration = 32f;
        private const float RevKartAirGravityMultiplier = 1.15f;
        internal const float SlopeCoastGravityStartAngle = 5f;
        internal const float SlopeCoastGravityFullAngle = 20f;
        private const float CTRSlopeForwardSpeedBonus = 5120f * CTRMapNormalMaximumSpeed / 13140f; // const_SlopeForwardSpeedBonus
        private const float CTRSlopeRollbackSpeedLimit = CTRSlopeForwardSpeedBonus / 2f; // BACKWARD_SPEED_OFFSET

        // Boost and Speed
        private const float DebugBoostDuration = 0.96f;
        private const float DebugBoostInitialSpeedGain = 4f;
        private const float DebugBoostAcceleration = 21f;
        private const float BoostPadSpeedMultiplier = 1.3f;
        private const float BoostPadReserveGain = 0.96f;
        private const float TurboPadSpeedMultiplier = 1.65f;
        private const float TurboPadReserveGain = 2.08f;
        private const float TurboPadBoostDuration = 1.28f;
        private const float TurboPadInitialSpeedGain = 7f;
        private const float TurboPadAcceleration = 30f;
        private const float BoostSpeedScale = 1f;

        // CTR-Native game/zGlobal_DATA.c
        // PEDAL_FRICTION_FORWARD_OFFSET = 120 per 32 ms
        // SLOWGRASS/SLOWDIRT speedMultiplier = 100/256
        private const float CTRMapNormalMaximumSpeed = 32f;
        private const float CTRSpeedEnvelopeDeceleration = 120f * 1000f / 32f * CTRMapNormalMaximumSpeed / 13140f;
        private const float CTROffroadSpeedMultiplier = 100f / 256f;
        private const float CTROffroadDeceleration = 32f;
        private const float CTRIceAccelerationMultiplier = 100f / 256f;
        private const float CTRIceFrictionMultiplier = 32f / 256f;
        private const float CTRIceTurnAngleMultiplier = 128f / 256f;
        private const float CTRIceSteeringResponseMultiplier = 32f / 256f;
        private const float BoostVoiceCooldownDuration = 3f;
        private const float MoreVoiceCooldownDuration = BoostVoiceCooldownDuration * 2f;
        private const float NormalVoiceCooldownDuration = BoostVoiceCooldownDuration * 3f;
        private const float LessVoiceCooldownDuration = BoostVoiceCooldownDuration * 4f;
        private const float SacredFireLoopFadeDuration = 0.35f;

        // Reserves
        private const float ReserveMaximum = 9f;
        private const float GlobalReserveGainMultiplier = 1f;
        private const float BoostPanelReserveGainMultiplier = 0.845f;
        private const float PowerSlideReserveGainMultiplier = 0.9256f;
        private const bool  PauseReserveDrainOnBoostPads = true;
        private const bool  ForceHardVelocityLimit = true;
        private const float HardVelocityLimitMultiplier = 5.5f;
        private const float BoostPanelReserveSustainFloor = 0.25f;
        private const float ReserveBrakeDrainMultiplier = 2.25f;
        private const float WallReserveDrainInitialMultiplier = 2f;
        private const float WallReserveDrainMaximumMultiplier = 6f;
        private const float WallReserveDrainRampDuration = 2.5f;
        private const float WallReserveLossMinimumImpactSpeed = 8f;
        private const float WallReserveLossMinimumNormalSpeed = 5f;
        private const float WallReserveLossMaximumRemainingSpeedRatio = 0.4f;

        // Walls and seams
        private const float WallSurfaceMinimumAngle = 88.5f;
        private const float WallGroundedMinimumAngle = 50f;

        // OLD: 90.5f
        // NEW: 95f, walls leaning over the road up to 5 deg crash, anything facing further down is a ceiling
        // LEAVE THIS ALONE ITS PERFECT
        private const float WallCeilingMinimumAngle = 135f;

        // Fire Tiers
        private const float RedFireSpeedMultiplier = 1.177f;
        private const float OrangeFireSpeedMultiplier = 1.207f;
        private const float SacredFireSpeedMultiplier = 1.237f;
        private const float UltraSacredFireSpeedMultiplier = 1.65f;
        private const float RedFireAcceleration = 12f;
        private const float OrangeFireAcceleration = 16f;
        private const float SacredFireAcceleration = 21f;
        private const float UltraSacredFireAcceleration = 30f;

        // CTR Hangtime
        // game/UI/UI_Meter.c - UI_JumpMeter_Update thresholds are 640/960/1440 ms
        public const float HangtimeMinimumAirTime = 0.64f;
        private const float HangtimeMediumAirTime = 0.96f;
        private const float HangtimeLargeAirTime = 1.44f;
        private const float HangtimeHopArmDuration = 0.5f;
        private const float HangtimeMinimumLaunchSpeed = 8f;
        private const float HangtimeSpeedScale = 1f;

        private const float RampMinimumSlopeAngle = 8f;
        private const float RampMaximumSlopeAngle = 55f;
        private const float RampMomentumMaximum = 3.5f;

        // Road surface
        private const float RoadSurfaceMinimumUpDot = 0.6427876f;
        private const float MinimumSurfaceNormalAlignment = 0.15f;
        private const float AbsoluteMinimumWorldUpDot = 0.3f;
       internal const float ContinuousRoadSurfaceMinimumWorldUpDot = -0.08715574f;

        // Damage - Spinout
        private const float SpinoutControlDuration = 0.96f;
        private const float SpinoutVisualDuration = 1.16f;
        private const float SpinoutPlanarDeceleration = 7.5f;
        private const float SpinoutVisualTurns = 3f;

        // Damage - Squash
        private const float SquashControlDuration = 0.24f;
        private const float SquashVisualDuration = 3.84f;
        private const float SquashEnterDuration = 0.12f;
        private const float SquashRecoverDuration = 0.24f;
        private const float SquashRecoverPeak = 0.55f;
        private const float SquashRecoverHeightScale = 1.22f;
        private const float SquashRecoverWidthScale = 0.92f;
        private const float SquashPlanarDeceleration = 26f;
        private const float SquashHeightScale = 0.38f;
        private const float SquashWidthScale = 1.16f;
        private const float SquashBounceFrequency = 12f;
        private const float SquashBounceHeight = 0.06f;
        private const float SquashPitchAngle = 8f;
        private const float SquashYawAngle = 5f;
        private const float SquashRollAngle = 14f;
        private const float SquashSpeedMultiplier = 0.7f;

        // Damage - Tumble
        private const float TumbleControlDuration = 2.4f;
        private const float TumbleLaunchVelocity = 15f;
        private const float TumbleFirstBounceVelocity = 14f;
        private const float TumbleMinimumBounceVelocity = 12f;
        private const int   TumbleBounceCount = 3;
        private const float TumbleBouncePlanarMultiplier = 0.96f;
        private const float TumbleRoadReleaseDuration = 0.096f;
        private const float TumbleGravityGraceDuration = 0.02f;
        private const float TumbleGravityMultiplier = 1.7f;
        private const float TumbleVisualSpinDuration = 2.4f;
        private const float TumblePlanarSpeedMultiplier = 0.9f;
        private const float TumbleMaximumSpeedMultiplier = 0.7f;
        private const float TumblePlanarDeceleration = 1f;
        private const float TumbleStoppingDuration = 0.7f;

        // DeathPlanes and respawn
        private const float DeathRespawnFadeDuration = 0.5f;
        private const float DeathRespawnBlackDuration = 0.5f;
        private const float DeathRespawnPreFadeAnimationDuration = 0.55f;
        private const float DeathRespawnPreFadeDropDistance = 5.5f;
        private const float DeathRespawnSpawnDropHeight = 2.6f;
        private const float DeathRespawnPreFallHoldDuration = 0.16f;
        private const float DeathRespawnSpawnDropDuration = 0.34f;
        private const float DeathRespawnLandingRecoveryDuration = 0.46f;
        private const float DeathRespawnControlRestoreProgress = 0.46f;
        private const float DeathRespawnLandingBoostWindow = 0.18f;
        private const float DamageTriggerRetriggerDuration = 0.75f;
        private const float DamageInvincibilityDuration = 0.42f;
        private const float DeathRespawnInvincibilityDuration = 0.33f;
        // old deathplane
        //private const float DeathTeleportProbeDownwardBias = 0.75f;
        //private const float DeathTeleportProbeFallingThreshold = -0.25f;
        private const float DeathTeleportProbeMinimumTimestep = 0.02f;
        private static readonly Vector3 DeathTeleportProbeHalfExtents = new Vector3(0.55f, 0.5f, 0.85f);
        private const float DeathTeleportProbeVerticalOffset = 0.35f;

        private enum FireTier
        {
            None,
            Red,
            Orange,
            Sacred,
            UltraSacred
        }

        private enum FireVisualLevel
        {
            None,
            PowerSlideOne,
            PowerSlideTwo,
            PowerSlideThree,
            Sacred,
            UltraSacred
        }

        private enum DamageState
        {
            None,
            Spinout,
            Squash,
            Tumble
        }

        // Steering, adhesion, and collision probe
        private float _quickExitHoldTimer = 0f;
        private float _arcadeSteeringHoldTime = 0f;
        private float _arcadeSteeringHoldDirection = 0f;
        private SeamContactModifier _seamContactModifier;

        // DeathPlane probes
        private readonly Collider[] _deathTeleportProbeHits = new Collider[16];
        private readonly RaycastHit[] _deathTeleportProbeCastHits = new RaycastHit[16];

        // Powerslide materials
        private Collider[] _powerSlideSolidColliders = Array.Empty<Collider>();

        // Race trigger cache
        private string _currentCheckpointFlag;
        private string _currentTrackSegment;
        private string _currentRaceSplinePoint;
        private int _firstTrackSegmentIndex = -1;
        private int _lastTrackSegmentIndex = -1;
        private static int _cachedTrackSegmentSceneSignature = int.MinValue;
        private static int _cachedFirstTrackSegmentIndex = -1;
        private static int _cachedLastTrackSegmentIndex = -1;


        // Jump and powerslide
        private Vector3 _arcadeSteeringNormal = Vector3.up;
        private float _hopRoadReleaseTimer = 0f;
        private float _hopCoyoteTimeTimer = 0f;
        private bool _hopTakeoffPending = false;
        private Vector3 _hopTakeoffDirection = Vector3.up;
        private float _hopTakeoffTargetSpeed = 0f;
        private bool _hopRequested = false;
        private float _hopInputBufferTimer = 0f;
        private bool _hopSuppressedAfterRespawnBoost = false;
        private bool _powerSlideHeld = false;
        private bool _powerSlideArmed = false;
        private bool _powerSlideActive = false;
        private bool _powerSlideWasAirborne = false;
        private bool _powerSlideOpportunityActive = false;
        private bool _powerSlideBoostRequested = false;
        private int _powerSlideStarter = 0;
        private int _powerSlideBoostCount = 0;
        private int _totalBoostCount = 0;
        private int _powerSlideBoostAttempts = 0;
        private bool _powerSlideBoostWindowExpired = false;
        private float _powerSlideLandingTimer = 0f;
        private float _powerSlideBoostCharge = 0f;
        private float _powerSlideBoostTimer = 0f;
        private float _powerSlideDirection = 0f;
        private float _powerSlideRamp = 0f;
        private float _powerSlideSpinAssistPoints = 0f;
        private float _powerSlideVisualYaw = 0f;
        private float _powerSlideDriftFrames = 0f;
        private float _powerSlideWobbleAngle = 0f;
        private float _powerSlideWobbleVel = 0f;
        private float _powerSlideWobbleTimer = 0f;
        private float _powerSlideWobbleIntensity = 0f;
        private float _powerSlideVisualWobblePhase = 0f;
        private float _powerSlideReleaseAssistTimer = 0f;
        private float _powerSlideReleaseAssistYawRate = 0f;
        private float _powerSlideExitTractionTimer = 0f;
        private int _powerSlideMeterResetPulse = 0;

        // Driving input and U-Turn
        private bool _accelerateHeld = false;
        private bool _normalBrakeActive = false;
        private bool _reverseDirectionHeld = false;
        private bool _forwardDirectionHeld = false;
        private bool _uTurnEngaged = false;
        private bool _uTurning = false;
        private bool _uTurnSuppressedUntilChordRelease = false;
        private bool _groundBrakeTurning = false;
        private bool _airBrakeActive = false;
        private Vector3 _airBrakeLockedPlanarVelocity = Vector3.zero;
        private float _uTurnReverseInputGrace = 0f;
        private float _uTurnSteerInputGrace = 0f;
        private float _uTurnBufferedSteerAxis = 0f;

        // Boost
        private bool _testNitroBoostRequested = false;
        private float _testNitroBoostTimer = 0f;
        private float _testNitroBoostTargetSpeed = 0f;
        private float _testNitroBoostAcceleration = DebugBoostAcceleration;
        private readonly Dictionary<int, Dictionary<int, int>> _boostPanelOverlaps = new Dictionary<int, Dictionary<int, int>>();
        private float _boostPanelContactTime = -1f;
        private readonly HashSet<int> _triggeredBoostPanels = new HashSet<int>();
        private bool _genuineLandingThisStep;
        private bool _boostPanelWasBraking;

        // Damage states
        private DamageState _damageState = DamageState.None;
        private DamageState _networkDamageState = DamageState.None;
        private float _networkDamageElapsedTime = 0f;
        private float _networkDamageVisualDuration = 0f;
        private float _networkDamageSpinDirection = 1f;
        private float _damageElapsedTime = 0f;
        private float _damageControlTimer = 0f;
        private float _damageVisualDuration = 0f;
        private float _damageSpinDirection = 1f;
        private int _tumbleBounceCount = 0;
        private float _tumbleGravityGraceTimer = 0f;
        private bool _squashPopPlayed = false;
        private int _lastDamageTriggerInstanceId = 0;
        private float _damageTriggerRetriggerTimer = 0f;
        private float _damageInvincibilityTimer = 0f;

        // Reserves, fire, and boost state
        private int _boostPulse = 0;
        private int _powerSlidePerfectBoostCount = 0;
        private int _reserveGainPulse = 0;
        private float _boostVoiceCooldown = 0f;
        private float _reserves = 0f;
        private bool _wallContactActive = false;
        private float _wallContactDuration = 0f;
        private float _activeBoostTime = 0f;
        private FireTier _fireTier = FireTier.None;
        private FireVisualLevel _fireVisualLevel = FireVisualLevel.None;
        private float _fireSpeedScale = 1f;
        private float _normalMaximumSpeedEstimate = 0f;
        private float _ctrSpeedEnvelopeCeiling = 0f;
        private float _baseRigidbodyMass = 0f;
        private float _hangtimeBoostTimer = 0f;
        private float _hangtimeBoostAcceleration = 0f;
        private float _hangtimeBoostTargetSpeed = 0f;
        private float _airTime = 0f;
        private float _hangtimeHopArmTimer = 0f;
        private Vector3 _hangtimeLaunchSurfaceNormal = Vector3.up;
        private float _hangtimeLandingSupportCacheTime = -1f;
        private bool _hangtimeLandingSupportCached;
        private bool _eligibleForHangtimeBoost = false;
        private bool _hangtimeCancelledByCrash = false;
        private bool _airborneTracking = false;

        // DeathPlane and respawn state
        private bool _respawnVoicePlayed = false;
        private bool _respawning = false;
        private Coroutine _activeTeleportCoroutine;
        private Tween _activeDeathRespawnFadeTween;
        private bool _activeTeleportIsDeath;
        private int _respawnVisualPhase = 0;
        private float _respawnVisualProgress = 0f;
        private Vector3 _lastRenderedPosition;
        private bool _deathRespawnBoostLockedOut = false;

        // Landing and roadframe state
        private bool _wasAllWheelsOffGround = false;
        private bool _jumpAnimationActive = false;
        private bool _jumpAnimationWasAirborne = false;
        private bool _isRevKart = false;
        private float _landingStabilityTimer = 0f;
        private readonly RaycastHit[] _nitroFueledPitchProbeHits = new RaycastHit[8];
        private float _nitroFueledPitchVisualRelease;
        private float _nitroFueledRotationWeight;
        private Vector3 _landingStabilityNormal = Vector3.up;
        private Vector3 _lastGroundNormal = Vector3.up;
        private Vector3 _roadFrameNormal = Vector3.up;
        private Vector3 _roadFrameForward = Vector3.forward;
        private float _roadFrameSupportGraceTimer = 0f;
        private bool _roadFrameHasSupport = false;
        private bool _wasRoadFrameSupported = false;

        // Visual suspension and body state
        private Transform _visualPivot;
        private Transform _bodyVisualPivot;
        private float _jumpWheelVisualLift;
        private float _airVisualLevelAmount;
        private float _jumpStretchAmount;
        private float _landingBoostSquashTimer;
        private float _hardWallImpactSquashTimer;
        private float _hardWallImpactSquashDuration = HardWallImpactSquashDuration;
        private float _hardWallImpactSquashIntensity = 1f;
        private float _bodySuspensionOffset;
        private float _bodySuspensionPitch;
        private float _bodySuspensionRoll;
        private float _bodySuspensionPitchVelocity;
        private float _bodySuspensionRollVelocity;

        // Road surface state
        private bool _onOffroad;
        private bool _onIce;
        private readonly List<Collider> _offroadRegionTriggers = new List<Collider>();
        private readonly List<Collider> _iceRegionTriggers = new List<Collider>();

        // Drift and network visual state
        private float _driftVisualYaw = 0f;
        private float _driftVisualTilt = 0f;
        private float _driftVisualTiltVelocity = 0f;
        private bool _networkVisualStateActive;
        private bool _networkPowerSliding;
        private float _networkPowerSlideBoostCharge;
        private bool _networkPowerSlideBoostReady;
        private int _networkExhaustFireLevel;
        private bool _networkFlameActive;
        private float _networkDriftVisualYaw;
        private float _networkDriftVisualTilt;
        private bool _networkJumpAnimationActive;
        private bool _networkSpraypaintActive;
        private bool _networkBrakeActive;
        private bool _networkHornOverrideActive;
        private bool _networkHornHeld;
        private float _driftVisualLockedTiltFactor = 0f;
        private float _driftVisualTiltEnvelopeFactor = 0f;
        private bool _driftVisualTiltRising = false;
        private bool _driftVisualCounterSteering = false;

        // Visual wheel bindings
        private sealed class WheelVisualBinding
        {
            public CarWheel Wheel;
            public Transform Visual;
            public Transform Proxy;
            public float VisualSteerOffset;
            public float VisualSteerVelocity;
            public float DriftToeOffset;
            public float DriftToeVelocity;
            public float ContactOffset;
            public float ContactOffsetVelocity;
        }

        private WheelVisualBinding[] _wheelVisualBindings = new WheelVisualBinding[0];
        private readonly RaycastHit[] _revKartVisualWheelProbeHits = new RaycastHit[RevKartVisualWheelProbeHitCapacity];

#if PLUGIN
        // Controller and voice
        private IGamepadTemplate _gamepad;
        private float _nextGamepadSearchTime = 0f;
        private sealed class VoiceMethodBinding
        {
            public MethodInfo Method;
            public ParameterInfo[] Parameters;
            public int Score;
            public bool RequiresAudioSource;
        }

        private static Type _cachedPlayerReflectionType;
        private static VoiceMethodBinding[] _cachedPlayVoiceBindings = new VoiceMethodBinding[0];
        private static FieldInfo _cachedPlayerOneShotAudioSourceField;
        private static PropertyInfo _cachedPlayerOneShotAudioSourceProperty;
#endif

        // CarJack motion state
        private Vector3 _velocityBeforePause;
        private Vector3 _angularVelocityBeforePause;

        private Vector3 _previousVelocity = Vector3.zero;
        private Vector3 _previousAngularVelocity = Vector3.zero;
        private Vector3 _appliedGravityAcceleration = Vector3.zero;
        private Vector3 _expectedPostStepVelocity = Vector3.zero;
        private Vector3 _expectedPostStepAngularVelocity = Vector3.zero;
        private bool _hasBodyRoadContact;
        private Vector3 _bodyRoadContactNormal;

        // Audio
        private OneShotAudioSource _oneShotAudioSource;
        private AudioSource _driverAudioSource;
        private AudioSource _revlineDriverVoiceSource;
        private AudioSource _revlineSfxSource;
        private AudioSource _revlineCrowdSource;
        private AudioSource _revlineCollisionSource;
        private AudioSource _revlineBoostPadSource;
        private AudioSource _revlineBoostSweetenerSource;
        private AudioSource _revlineLoopSource;
        private AudioSource _revlineNetworkSfxSource;
        private AudioSource _revlineNetworkLoopSource;
        private AudioSource _powerSlideTractionLossSource;

        // Controller rumble
        private static MethodInfo _setVibrationOnCurrentControllerMethod;
        private static MethodInfo _stopVibrationOnCurrentControllerMethod;
        private static bool _controllerVibrationMethodsResolved;
        private static Type _resolvedRumbleControllerType;
        private static MethodInfo _setControllerMotorVibrationMethod;
        private static MethodInfo _stopControllerMotorVibrationMethod;
        private float _controllerRumblePulseTimer;
        private float _controllerRumblePulseLeft;
        private float _controllerRumblePulseRight;
        private float _controllerRumbleLeft = -1f;
        private float _controllerRumbleRight = -1f;

        private readonly List<AudioSource> _deathRespawnEngineSources = new List<AudioSource>();
        private readonly List<AudioSource> _damageEngineSources = new List<AudioSource>();
        private float _crashAudioCooldown = 0f;

        private ScrapeAudio _scrapeAudio;
        private CarExhaustEffects _exhaustEffects;
        private CarSkidMarks _skidMarks;
        private DamageCarSkidMarks _damageSkidMarks;

        // CarJack driver and camera configuration
        [NonSerialized]
        public CarDriverSeat DriverSeat;

        public Action OnHandleInput;

        [Header("How much you can alter the car's direction in the air.")]
        public float AirAerodynamics = 0f; // BEGONEEEE

        [Header("Camera")]
        public float ExtraDistance = 0f;
        public float ExtraHeight = 0f;
        public float ExtraPitch = 0f;

        public bool Grounded => _grounded;
        private bool _grounded = false;
        private bool _steep = false;
        private bool _resting = false;

        private const float LastSafeLocationInterval = 0.5f;
        private float _lastSafeLocationTimer = LastSafeLocationInterval;
        private Vector3 _prevLastSafePosition = Vector3.zero;
        private Quaternion _prevLastSafeRotation = Quaternion.identity;
        private Vector3 _lastSafePosition = Vector3.zero;
        private Quaternion _lastSafeRotation = Quaternion.identity;

        public const float MaximumSpeedForStill = 0.15f;
        private const float MaximumAngleForStill = 20f;
        private const float StillTime = 0.25f;
        public bool Still => _still;
        private bool _still = false;
        private float _stillTimer = 0f;


        // CarJack drifting
        public const float MinimumSidewaysVelocityForDrift = 1f;
        public const float DriftMinimumAngle = 20f;
        public const float DriftingLerp = 5f;
        public const float DriftTraction = 0.1f;

        [NonSerialized]
        public float DriftingAmount = 0f;
        [NonSerialized]
        public float CounterSteering = 0f;
        [NonSerialized]
        public bool AllWheelsOffGround = false;
        public bool LandingStabilityActive => _landingStabilityTimer > 0f;
        public bool UTurning => _uTurning;
        public bool GroundBrakeTurning => _groundBrakeTurning;
        public bool AuthoritativeBrakeActive => _isRevKart && _normalBrakeActive && !_reverseDirectionHeld && !_uTurning && !_groundBrakeTurning;
        public bool ReverseDirectionHeld => _reverseDirectionHeld;
        public bool ForwardDirectionHeld => _forwardDirectionHeld;
        public bool PowerSliding => _networkVisualStateActive ? _networkPowerSliding : _powerSlideActive;
        public bool IcePhysicsActive => _isRevKart && _onIce && !DJMaskAkuAkuActive;
        public float IceAccelerationMultiplier => CTRIceAccelerationMultiplier;
        public float IceFrictionMultiplier => CTRIceFrictionMultiplier;
        public static bool RevlineDebugOptions => CarController.Config != null && CarController.Config.DeveloperMode;
        public static Func<bool> SoloRaceActive;
        public static bool RevlineSoloRaceActive => SoloRaceActive != null && SoloRaceActive();
        public static bool RevlineContributorDebugOptions => RevlineDebugOptions && !CarController.TimeTrialActive && (RevlineKartUnlocks.IsContributor || RevlineSoloRaceActive);
        public bool DebugBoost = false;
        public bool Respawning => _respawning;
        public bool Damaged => _damageState != DamageState.None;
        public bool DamageAnimationActive => _damageState != DamageState.None || _networkDamageState != DamageState.None;
        public bool Squashed => _damageState == DamageState.Squash || _networkDamageState == DamageState.Squash;
        public bool DamageSkidding => _damageState == DamageState.Spinout || _damageState == DamageState.Squash;
        public bool SpinoutSkidding => _damageState == DamageState.Spinout;
        public bool TimeTrialControlLocked { get; set; }
        public bool TimeTrialRevInputEnabled { get; set; } = true;
        public string CurrentCheckpointFlag => string.IsNullOrEmpty(_currentCheckpointFlag) ? "None" : _currentCheckpointFlag;
        public string CurrentTrackSegment => string.IsNullOrEmpty(_currentTrackSegment) ? "None" : _currentTrackSegment;
        public string CurrentRaceSplinePoint => string.IsNullOrEmpty(_currentRaceSplinePoint) ? "None" : _currentRaceSplinePoint;
        public float DebugItemSelectionAxis
        {
            get
            {
#if PLUGIN
                var gamepad = GetGamepad();
                return gamepad != null ? gamepad.rightStick.value.y : 0f;
#else
                return 0f;
#endif
            }
        }
        public Vector2 ItemModeSelectionAxis
        {
            get
            {
#if PLUGIN
                var gamepad = GetGamepad();
                return gamepad != null ? gamepad.rightStick.value : Vector2.zero;
#else
                return Vector2.zero;
#endif
            }
        }
        public void SetCurrentRaceSplinePoint(string pointName)
        {
            _currentRaceSplinePoint = pointName;
        }
        public void HideExhaustPreviews()
        {
            if (ExhaustPreviews == null)
                return;

            foreach (var preview in ExhaustPreviews)
            {
                if (preview != null)
                    preview.SetActive(false);
            }
        }
        public bool TimeTrialAccelerateHeld => _accelerateHeld;

        // Time Trials
        private float _timeTrialRevCharge;
        private bool _timeTrialRevving;
        private bool _timeTrialRevOvercharged;
        private float _timeTrialRevVisualAmount;
        public bool TimeTrialRevMeterActive => TimeTrialControlLocked && TimeTrialRevInputEnabled;
        public float TimeTrialRevCharge => _timeTrialRevCharge;
        public bool TimeTrialRevving => TimeTrialControlLocked && TimeTrialRevInputEnabled && _timeTrialRevving && !_timeTrialRevOvercharged;
        public bool TimeTrialRevReady => TimeTrialControlLocked && TimeTrialRevInputEnabled && _timeTrialRevCharge >= 0.38f && _timeTrialRevCharge < 1f;
        public bool TimeTrialRevOvercharged => TimeTrialControlLocked && TimeTrialRevInputEnabled && _timeTrialRevOvercharged;
        public float PowerSlideBoostCharge => _networkVisualStateActive ? _networkPowerSlideBoostCharge : _powerSlideBoostCharge;
        public bool PowerSlideBoostReady => _networkVisualStateActive ? _networkPowerSlideBoostReady : _powerSlideActive && !_powerSlideBoostWindowExpired && _powerSlideBoostAttempts < PowerSlideMaximumBoosts && _powerSlideBoostCharge > PowerSlideBoostMinimumCharge && _powerSlideBoostCharge < 1f;
        public int PowerSlideBoostCount => _powerSlideBoostCount;
        public int TotalPowerSlideBoostCount => _totalBoostCount;
        public int PowerSlideBoostAttempts => _powerSlideBoostAttempts;
        public bool PowerSlideBoostWindowExpired => _powerSlideBoostWindowExpired;
        public bool PowerSlideBoostMeterActive => _networkVisualStateActive ? _networkPowerSliding : _powerSlideActive && (_powerSlideBoostAttempts < PowerSlideMaximumBoosts || _powerSlideBoostWindowExpired);
        public bool JumpMeterActive => _airborneTracking && _eligibleForHangtimeBoost;
        public bool JumpMeterCrashCleared => _hangtimeCancelledByCrash;
        public float JumpMeterTime => JumpMeterActive ? _airTime : 0f;
        public int FireTierLevel => (int)_fireTier;
        public int ExhaustFireLevel => _networkVisualStateActive ? _networkExhaustFireLevel : (int)_fireVisualLevel;
        public float ReserveAmount => _networkVisualStateActive && _networkFlameActive ? 1f : _reserves;
        public float ReserveMaximumAmount => ReserveMaximum;
        public Transform VisualEffectRoot => _bodyVisualPivot != null ? _bodyVisualPivot : transform;
        public Transform VisualPivot => _visualPivot;
        public float PowerSlideDirection => _powerSlideActive ? _powerSlideDirection : 0f;
        public bool ReserveFireActive => _reserves > 0f && _fireTier != FireTier.None;
        public bool SacredFireActive => ReserveFireActive && _fireVisualLevel >= FireVisualLevel.Sacred;
        public bool UltraSacredFireActive => ReserveFireActive && _fireVisualLevel == FireVisualLevel.UltraSacred;
        public bool Boosting => _networkVisualStateActive ? _networkFlameActive : _activeBoostTime > 0f || _testNitroBoostTimer > 0f || _powerSlideBoostTimer > 0f || _hangtimeBoostTimer > 0f || ReserveFireActive;
        public bool BoostAnimationActive => _networkVisualStateActive ? _networkFlameActive : _activeBoostTime > 0f || _testNitroBoostTimer > 0f || _powerSlideBoostTimer > 0f || _hangtimeBoostTimer > 0f;
        public int BoostPulse => _boostPulse;
        public int ReserveGainPulse => _reserveGainPulse;
        public int PowerSlideMeterResetPulse => _powerSlideMeterResetPulse;
        public float NormalMaximumSpeed => GetNormalMaximumSpeed();
        public float SacredMaximumSpeed => GetFireSpeedTarget(FireTier.Sacred);
        public float UltraSacredMaximumSpeed => GetFireSpeedTarget(FireTier.UltraSacred);
        public float FireSpeedTarget => GetActiveFireSpeedTarget();
        public float ExhaustFireSpeedRatio => ExhaustFireLevel <= 0 ? 0f : 1f;
        public float DriftVisualYaw => _driftVisualYaw;
        public float DriftVisualTilt => _driftVisualTilt;
        public bool JumpAnimationActive => _networkVisualStateActive ? _networkJumpAnimationActive : _jumpAnimationActive;
        public bool NetworkJumpVisualHold => _networkVisualStateActive && _networkJumpAnimationActive;
        public bool NetworkSpraypaintActive => _networkVisualStateActive && _networkSpraypaintActive;
        public bool HornActive => _networkHornOverrideActive ? _networkHornHeld : HornHeld;


        private bool _networkTransformControlled;
        private Vector3 _networkLinearVelocity;
        private Vector3 _networkAngularVelocity;


        public bool NetworkTransformControlled => _networkTransformControlled;
        public bool NetworkVisualStateActive => _networkVisualStateActive;
        public bool NetworkBrakeActive => _networkVisualStateActive && _networkBrakeActive;
        public Vector3 NetworkLinearVelocity => _networkLinearVelocity;


        public bool ForwardSpeedGateReached
        {
            get
            {
                if (!_isRevKart || Rigidbody == null)
                    return false;
                var normal = GetDrivingSurfaceNormal();
                return Vector3.ProjectOnPlane(Rigidbody.velocity, normal).magnitude >= GetCurrentSpeedGateTarget() - 0.01f;
            }
        }
        public float BoostVisualIntensity
        {
            get
            {
                var testIntensity = Mathf.Clamp01(_testNitroBoostTimer / DebugBoostDuration);
                var slideIntensity = Mathf.Clamp01(_powerSlideBoostTimer / (PowerSlideBoostDuration + 0.16f));
                var hangtimeIntensity = Mathf.Clamp01(_hangtimeBoostTimer / 0.74f);
                var pulseIntensity = Mathf.Clamp01(_activeBoostTime / 0.65f);
                var fireIntensity = 0f;
                if (ReserveFireActive)
                {
                    if (_fireTier == FireTier.Red)
                        fireIntensity = 0.35f;
                    else if (_fireTier == FireTier.Orange)
                        fireIntensity = 0.6f;
                    else if (_fireTier == FireTier.Sacred)
                        fireIntensity = 0.85f;
                    else if (_fireTier == FireTier.UltraSacred)
                        fireIntensity = 1f;
                }
                return Mathf.Max(Mathf.Max(testIntensity, slideIntensity), Mathf.Max(hangtimeIntensity, Mathf.Max(pulseIntensity, fireIntensity)));
            }
        }
        public bool HopTakeoffActive => _hopRoadReleaseTimer > 0f;

        public float WheelSteerAxis
        {
            get
            {
                if (_uTurning || _groundBrakeTurning || _airBrakeActive)
                    return 0f;
                return GetResolvedDriveSteerAxis() * (_isRevKart ? RevKartGroundSteerMultiplier : 1f);
            }
        }
        public float VisualWheelSteerAxis => Driving && InputEnabled && !_respawning ? _weightedSteerAxis : 0f;


        private CarPassengerSeat[] _passengerSeats;
        public bool CustomGravity { get; private set; } = false;
        public Vector3 CustomGravityInAir { get; private set; } = Vector3.zero;
        public Vector3 CustomGravityOnGround { get; private set; } = Vector3.zero;

        [NonSerialized]
        protected bool AllowAutoRecovery = true;
        private const float AutoRecoveryVelocityThreshold = 0.1f;
        private const float AutoRecoveryTime = 1f;
        private float _autoRecoveryTimer = AutoRecoveryTime;


        private bool _deathPlaneDebugEnabled;
        private GameObject _deathPlaneDebugContainer;
        private LineRenderer[] _deathPlaneDebugEdges;
        private Material _deathPlaneDebugMaterial;
        private static readonly int[] DeathPlaneDebugBoxEdges = { 0, 1, 1, 2, 2, 3, 3, 0, 4, 5, 5, 6, 6, 7, 7, 4, 0, 4, 1, 5, 2, 6, 3, 7 };
        public bool DisablePerWheelGroundCorrection = false;


        private bool _forcedPause = false;


        private void FixedUpdate()
        {
            if (Rigidbody == null)
                return;
            _seamContactModifier?.SetMotion(false, Vector3.zero, Vector3.zero, Vector3.zero, 0f, 0f);
            if (_networkTransformControlled)
            {
                ClearGroundPlatform();
                _seamContactModifier?.SetFloor(false, Vector3.zero, Vector3.up, 0f);
                foreach (var wheel in Wheels)
                    wheel.DoVisualGroundProbe();
                return;
            }
            ApplyHardVelocityLimit();
#if PLUGIN
            UpdateDeathTeleportVoiceProbe();
            UpdateControllerRumble();
            if (Core.Instance.IsCorePaused)
            {
                if (CarController.RaceMenuInputLocked)
                {
                    ResetInputs();
                    _quickExitHoldTimer = 0f;
                    _uTurnSuppressedUntilChordRelease = false;
                    _uTurnEngaged = false;
                    _uTurning = false;
                    _groundBrakeTurning = false;
                    _airBrakeActive = false;
                    StopPowerSlide();
                }
                return;
            }
            if (InCar && (_reserves > 0f || _fireVisualLevel != FireVisualLevel.None))
            {
                var sequencePlayer = WorldHandler.instance != null ? WorldHandler.instance.GetCurrentPlayer() : null;
                if (sequencePlayer != null && sequencePlayer.IsBusyWithSequence())
                    ClearReserveFire();
            }
#endif
            if (_respawning)
            {
                ClearGroundPlatform();
                _seamContactModifier?.SetFloor(false, Vector3.zero, Vector3.up, 0f);
                return;
            }
            RemoveGroundPlatformCarry();
#if PLUGIN
            UpdatePassThroughBreaking();
#endif
            _landingStabilityTimer = Mathf.Max(0f, _landingStabilityTimer - Time.fixedDeltaTime);
            if (_damageState != DamageState.None)
                _slopeTakeoffFromHop = false;
            var wasAllWheelsOffGround = _wasAllWheelsOffGround;
            var wasRoadFrameSupported = _wasRoadFrameSupported;
            _genuineLandingThisStep = false;
            _nitroFueledPitchVisualRelease = 0f;
            AllWheelsOffGround = true;
            _resting = true;
            _grounded = false;
            _steep = false;
            var groundNormalSum = Vector3.zero;
            var groundedWheelCount = 0;
            UpdateDamageState();
            PollInputs();
            UpdateCounterSteer();
            foreach (var wheel in Wheels)
            {
                wheel.DoPhysics(ref _resting);
                if (wheel.Grounded)
                {
                    AllWheelsOffGround = false;
                    groundNormalSum += wheel.GroundNormal;
                    groundedWheelCount++;
                }
            }
            if (groundedWheelCount > 0)
                _hopCoyoteTimeTimer = HopCoyoteTimeDuration;
            else
                _hopCoyoteTimeTimer = Mathf.Max(0f, _hopCoyoteTimeTimer - Time.fixedDeltaTime);
            UpdateRoadContact(groundNormalSum, groundedWheelCount);
            UpdateSurfaceGrip();
            UpdateFloorEdgeContactState();
            UpdateOrientation(groundedWheelCount);
            UpdateSurfaceState();
            UpdateGroundBrakeTurnState();
            UpdateAirBrakeState();
            var pendingHangtimeLanding = (_airborneTracking || _jumpAnimationWasAirborne)
                && groundedWheelCount > 0
                && HasValidHangtimeLandingSupport(groundedWheelCount);
            if (!pendingHangtimeLanding)
                UpdateHop(groundedWheelCount, groundedWheelCount > 0);
            UpdatePowerSlideState();
            var roadFrameSupported = _roadFrameHasSupport && _hopRoadReleaseTimer <= 0f;
            UpdateFastFall(groundedWheelCount);
            if (wasRoadFrameSupported && !roadFrameSupported)
            {
                if (_jumpAnimationActive)
                    _jumpAnimationWasAirborne = true;
                if (!_airborneTracking)
                    BeginAirborneTracking();
            }
            if (!wasRoadFrameSupported && roadFrameSupported && groundedWheelCount > 0)
            {
                _slopeTakeoffFromHop = false;
                if (_airborneTracking || _jumpAnimationWasAirborne)
                {
                    _genuineLandingThisStep = true;
                    _landingStabilityTimer = LandingStabilityDuration;
                    StabilizeLanding();
                }
            }
            if (_jumpAnimationActive && roadFrameSupported && groundedWheelCount > 0 && (_airborneTracking || _jumpAnimationWasAirborne))
            {
                if (_damageState == DamageState.None && _jumpAnimationWasAirborne)
                {
                    PlayNetworkedKartSfx(NetworkKartSfxCue.Land1, "land1");
                    if (ReserveFireActive && _fireTier >= FireTier.Sacred && UnityEngine.Random.Range(0, 3) == 0)
                        PlayNetworkedKartSfx(NetworkKartSfxCue.SkidChirp, "skid_chirp");
                }
                if (DriverSeat != null)
                    DriverSeat.BeginLandingAnimation();
                _jumpAnimationActive = false;
                _jumpAnimationWasAirborne = false;
                _hopTakeoffPending = false;
                _hopTakeoffDirection = Vector3.up;
                _hopTakeoffTargetSpeed = 0f;
            }
            if (_airborneTracking)
            {
                if (roadFrameSupported && groundedWheelCount > 0 && HasValidHangtimeLandingSupport(groundedWheelCount))
                    CompleteAirborneTracking(groundedWheelCount);
                else
                    UpdateAirborneTracking();
            }
            UpdateTumbleBounce(wasAllWheelsOffGround);
            _wasAllWheelsOffGround = AllWheelsOffGround;
            _wasRoadFrameSupported = roadFrameSupported;
            _previousAngularVelocity = Rigidbody.angularVelocity;
            _previousVelocity = Rigidbody.velocity;

            _grounded = CheckGrounded();

            if (_roadFrameHasSupport)
                _steep = Vector3.Angle(transform.up, _roadFrameNormal) >= SurfaceAngleLimit;
            else if (Vector3.Angle(Vector3.up, transform.up) >= 50f)
                _steep = true;

            _lastSafeLocationTimer = Mathf.Max(0f, _lastSafeLocationTimer - Time.deltaTime);

            if (_grounded && !_steep && _lastSafeLocationTimer <= 0f)
            {
                RecordLastSafeLocation();
            }

            if (!_grounded && !_roadFrameHasSupport)
                UpdateAirAero();

            UpdateWeightedSteerAxis();
            UpdateUTurn();
            UpdateArcadeSteering();
            if (_testNitroBoostRequested)
                TriggerTestNitroBoost();
            UpdateTestNitroBoost();
            UpdateStill();
            UpdateDrift();
            UpdatePowerSlideBoostMeter();
            UpdatePowerSlide();
            UpdatePowerSlideBoost();
            UpdateHangtimeBoost();
            UpdateReserveFire();
            UpdateDJMaskAkuAkuBoost();
            UpdateSacredFireLoop();
            UpdateCTRSpeedEnvelope();
            ApplyOffroadSpeedLimit();
            ApplyRevKartBrakeDeceleration();
            EnforceAirBrakeTrajectory();
            UpdateAutoRecovery();
            UpdateGravity(); // single gravity source
            ApplyHopTakeoffVelocity();
            ApplySquashSpeedCap();
            ApplyGroundContact(groundedWheelCount);
            ApplySuspension(groundedWheelCount);
            var unityGravity = Rigidbody.useGravity && !Still ? Physics.gravity : Vector3.zero;
            _expectedPostStepVelocity = Rigidbody.velocity + ((_appliedGravityAcceleration + unityGravity) * Time.fixedDeltaTime);
            UpdateGroundPlatform();
            _expectedPostStepAngularVelocity = Rigidbody.angularVelocity;
            if (!Rigidbody.isKinematic)
                _seamContactModifier?.SetMotion(true, Rigidbody.velocity + ((_appliedGravityAcceleration + unityGravity) * Time.fixedDeltaTime), Rigidbody.angularVelocity, Rigidbody.worldCenterOfMass, Rigidbody.mass, Rigidbody.maxDepenetrationVelocity + ContactKnockbackAllowance);
#if PLUGIN
            if (GetOutOfCarButtonNew && InCar)
            {
                CarController.Instance.ExitCar();
            }
#endif
        }

        private void Update()
        {
            _lastRenderedPosition = transform.position;
#if PLUGIN
            UpdateBumperPressLatches();
            UpdateHornPressLatch();
            if (Core.Instance.IsCorePaused) return;
#endif
            UpdateDamageDebugInput();
            UpdateDeathPlaneDebugInput();
            if (_deathPlaneDebugEnabled)
                RefreshDeathPlaneDebug();
            UpdateNetworkDamageAnimation();
            _crashAudioCooldown = Mathf.Max(0f, _crashAudioCooldown - Time.deltaTime);
            _boostVoiceCooldown = Mathf.Max(0f, _boostVoiceCooldown - Time.deltaTime);
            foreach (var wheel in Wheels)
            {
                wheel.DoUpdate();
            }
        }

        private void OnDestroy()
        {
            DisposeSeamContactModification();
            ClearDeathPlaneDebugVisuals();
#if PLUGIN
            StopControllerRumble();
            Core.OnCoreUpdatePaused -= OnPause;
            Core.OnCoreUpdateUnPaused -= OnUnPause;
            var carController = CarController.Instance;
            if (carController == null) return;
            if (carController.CurrentCar == this)
            {
                CarController.Instance.ExitCar();
            }
#endif
        }
    }
}
