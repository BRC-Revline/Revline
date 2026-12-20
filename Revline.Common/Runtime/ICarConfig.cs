using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using UnityEngine;

namespace Revline.Common
{
    public enum CameraPreset
    {
        Near = 2,
        Normal = 0,
        Far = 1
    }

    public enum SpeedometerLayout
    {
        Default,
        PowerSlideOnly
    }

    public enum CameraEffectStrength
    {
        Off = 3,
        Weak = 2,
        Normal = 1,
        Strong = 0
    }

    public enum BoostCameraLagStrength
    {
        Off = 4,
        Weak = 3,
        Normal = 2,
        Strong = 1,
        VeryStrong = 0
    }

    public enum FallingCameraTiltMode
    {
        Enabled,
        Disabled,
        JumpsOnly,
        FastFallOnly
    }

    public enum PlacementMarkerMode
    {
        Top4,
        Top3,
        FirstOnly,
        Off
    }

    public enum FavoriteColor
    {
        Red,
        Blue,
        Yellow,
        Green,
        Purple,
        Cyan,
        Pink,
        Orange
    }

    public enum TimeTrialIsolationMode
    {
        // Off,
        Invisible,
        Hidden
    }

    public enum OnlineRaceIsolationMode
    {
        // Off,
        Invisible,
        Hidden
    }

    public enum FreeRoamIsolationMode
    {
        Off,
        Invisible,
        Hidden
    }

    public enum VoiceFrequency
    {
        Off,
        Less,
        Normal,
        More,
        MuchMore
    }

    public enum MediumGraffitiReplacement
    {
        Hybrid,
        Always,
        Never
    }

    public enum VellaCityRepDisplay
    {
        ShowTotalREP,
        ShowChallengeREP,
        ShowGraffitiREP
    }

    public interface ICarConfig
    {
        public bool AllCityNetworkIntegration { get; set; }
        public bool ShowRemoteKartEffects { get; set; }
        public bool UseSprayIcons { get; set; }
        public bool UseSprayIconsForMinimap { get; set; }
        public bool HidePlayerBadges { get; set; }
        public PlacementMarkerMode PlacementMarkers { get; set; }
        public bool HidePlayerNames { get; set; }
        public bool DisableCops { get; set; }
        public VoiceFrequency VoiceFrequency { get; set; }
        public MediumGraffitiReplacement MediumGraffitiReplacement { get; set; }
        public VellaCityRepDisplay VellaCityRepDisplay { get; set; }
        public bool CutsceneIsolation { get; set; }
        public FavoriteColor PlayerIconColor { get; set; }
        public void RefreshFavoriteColor();
        public bool IncreasedKartTickRate { get; set; }
        public bool ContinuousCollisionDetection { get; set; }
        public bool IgnorePlayerCollision { get; set; }
        public TimeTrialIsolationMode TimeTrialIsolation { get; set; }
        public OnlineRaceIsolationMode OnlineRaceIsolation { get; set; }
        public FreeRoamIsolationMode FreeRoamIsolation { get; set; }
        public bool TimeTrialLapDifference { get; set; }
        public bool DeveloperMode { get; set; }
        public bool DeveloperModeEnabled { get; }
        public bool DisableDeathPlanesInFreeRoam { get; set; }
        public KeyCode ReloadBundlesKey { get; set; }
        public string SecretCode { get; set; }
        public bool MouseCameraControlsOnController { get; set; }
        public bool EnableRightStickCameraControl { get; set; }
        public bool CameraAutoRotate { get; set; }
        public bool ItemAndHornInput { get; set; }
        public bool MotionSensitivity { get; set; }
        public CameraEffectStrength ScreenShake { get; set; }
        public BoostCameraLagStrength BoostCameraLag { get; set; }
        public CameraEffectStrength PowerSlideCameraLag { get; set; }
        public FallingCameraTiltMode FallingCameraTilt { get; set; }
        //public CameraPreset DefaultCameraPreset { get; set; }
        public DefaultEngineType DefaultEngine { get; set; }
        public bool QuickExit { get; }
    }
}
