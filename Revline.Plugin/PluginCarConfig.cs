using BepInEx.Configuration;
using Revline.Common;
using Revline.Common.WhipRemix;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using UnityEngine;

namespace Revline.Plugin
{
    public class PluginCarConfig : ICarConfig
    {
        // CarJack config adapter exposes BepInEx settings through the shared car runtime interface
        private readonly ConfigFile _configFile;
        public bool QuickExit
        {
            get
            {
                if (!Plugin.QuickExit || IsRaceSessionActive())
                    return false;
                var quickRaceManager = Revline.AllCityNetwork.QuickRaceManager.Instance;
                return quickRaceManager == null || !quickRaceManager.IsActive;
            }
        }

        public bool DeveloperMode
        {
            get
            {
                if (Plugin.ForceDeveloperModeOff && IsDeveloperModeRestricted())
                    return false;
                return _developerMode.Value;
            }
            set
            {
                _developerMode.Value = value;
            }
        }

        public bool DeveloperModeEnabled => _developerMode.Value;

        private static bool IsDeveloperModeRestricted()
        {
            if (CarController.TimeTrialActive || TimeTrialManager.IsTimeTrialSessionActive)
                return true;
            var onlineRaceManager = Revline.AllCityNetwork.OnlineRaceManager.Instance;
            return onlineRaceManager != null && onlineRaceManager.InLobby && onlineRaceManager.MemberCount > 1;
        }

        internal static bool IsRaceSessionActive()
        {
            if (CarController.TimeTrialActive || CarController.OnlineRaceActive || TimeTrialManager.IsTimeTrialSessionActive || TimeTrialManager.IsRaceArrivalPending || Revline.AllCityNetwork.QuickRaceManager.IsRaceArrivalActive)
                return true;
            var onlineRaceManager = Revline.AllCityNetwork.OnlineRaceManager.Instance;
            return onlineRaceManager != null && onlineRaceManager.InLobby && !onlineRaceManager.LeavingLobby;
        }

        public KeyCode ReloadBundlesKey
        {
            get
            {
                return KeyCode.F8;
            }
            set
            {
            }
        }

        public bool DisableDeathPlanesInFreeRoam
        {
            get
            {
                return _disableDeathPlanesOnFoot.Value;
            }
            set
            {
                _disableDeathPlanesOnFoot.Value = value;
            }
        }

        public string SecretCode
        {
            get
            {
                return _secretCode.Value;
            }
            set
            {
                _secretCode.Value = value;
            }
        }

        public bool AllCityNetworkIntegration
        {
            get
            {
                return true;
            }
            set
            {
            }
        }


        public bool ShowRemoteKartEffects
        {
            get
            {
                return _showRemoteKartEffects.Value;
            }
            set
            {
                _showRemoteKartEffects.Value = value;
            }
        }

        public bool UseSprayIcons
        {
            get
            {
                return _useSprayIcons.Value;
            }
            set
            {
                _useSprayIcons.Value = value;
            }
        }

        public bool UseSprayIconsForMinimap
        {
            get
            {
                return true;
            }
            set
            {
            }
        }

        public bool HidePlayerNames
        {
            get
            {
                return _hidePlayerNames.Value;
            }
            set
            {
                _hidePlayerNames.Value = value;
            }
        }

        public bool DisableCops
        {
            get
            {
                return _disableCops.Value;
            }
            set
            {
                _disableCops.Value = value;
            }
        }

        public bool HidePlayerBadges
        {
            get
            {
                return _hidePlayerBadges.Value;
            }
            set
            {
                _hidePlayerBadges.Value = value;
            }
        }

        public PlacementMarkerMode PlacementMarkers
        {
            get
            {
                return _placementMarkers.Value;
            }
            set
            {
                _placementMarkers.Value = value;
            }
        }

        public VoiceFrequency VoiceFrequency
        {
            get
            {
                return _voiceFrequency.Value;
            }
            set
            {
                _voiceFrequency.Value = value;
            }
        }

        public MediumGraffitiReplacement MediumGraffitiReplacement
        {
            get
            {
                return _mediumGraffitiReplacement.Value;
            }
            set
            {
                _mediumGraffitiReplacement.Value = value;
            }
        }

        public VellaCityRepDisplay VellaCityRepDisplay
        {
            get
            {
                var index = System.Array.IndexOf(VellaCityRepDisplayNames, _vellaCityRepDisplay.Value);
                return index < 0 ? VellaCityRepDisplay.ShowTotalREP : (VellaCityRepDisplay)index;
            }
            set
            {
                _vellaCityRepDisplay.Value = VellaCityRepDisplayNames[(int)value];
            }
        }

        public bool CutsceneIsolation
        {
            get
            {
                return _cutsceneIsolation.Value;
            }
            set
            {
                _cutsceneIsolation.Value = value;
            }
        }

        public FavoriteColor PlayerIconColor
        {
            get
            {
                var playerData = PlayerData.Instance;
                return playerData != null && playerData.FavoriteColorInitialized ? playerData.FavoriteColor : _legacyFavoriteColor;
            }
            set
            {
                var playerData = PlayerData.Instance;
                if (playerData == null)
                    return;
                playerData.FavoriteColor = value;
                var car = CarController.Instance != null ? CarController.Instance.CurrentCar : null;
                if (car == null || !string.Equals(car.InternalName, "revline_kart", StringComparison.OrdinalIgnoreCase))
                    return;
                var recolorable = car.GetComponent<RecolorableCar>();
                if (recolorable != null)
                    recolorable.ApplySavedRecolor();
            }
        }

        public void RefreshFavoriteColor()
        {
            _configFile.Reload();
        }

        public bool IncreasedKartTickRate
        {
            get
            {
                return true;
            }
            set
            {
            }
        }

        public bool ContinuousCollisionDetection
        {
            get
            {
                return true;
            }
            set
            {
            }
        }


        public bool IgnorePlayerCollision
        {
            get
            {
                return true;
            }
            set
            {
            }
        }

        public TimeTrialIsolationMode TimeTrialIsolation
        {
            get
            {
                return _timeTrialIsolation.Value;
            }
            set
            {
                _timeTrialIsolation.Value = value;
            }
        }

        public OnlineRaceIsolationMode OnlineRaceIsolation
        {
            get
            {
                return _onlineRaceIsolation.Value;
            }
            set
            {
                _onlineRaceIsolation.Value = value;
            }
        }

        public FreeRoamIsolationMode FreeRoamIsolation
        {
            get
            {
                return _freeRoamIsolation.Value;
            }
            set
            {
                _freeRoamIsolation.Value = value;
            }
        }

        public bool TimeTrialLapDifference
        {
            get
            {
                return _timeTrialLapDifference.Value;
            }
            set
            {
                _timeTrialLapDifference.Value = value;
            }
        }

        public bool MouseCameraControlsOnController
        {
            get
            {
                return _mouseCameraControlsOnController.Value;
            }
            set
            {
                _mouseCameraControlsOnController.Value = value;
            }
        }

        public bool EnableRightStickCameraControl
        {
            get
            {
                return _enableRightStickCameraControl.Value;
            }
            set
            {
                _enableRightStickCameraControl.Value = value;
            }
        }

        public bool CameraAutoRotate
        {
            get
            {
                return _cameraAutoRotate.Value;
            }
            set
            {
                _cameraAutoRotate.Value = value;
            }
        }

        public bool ItemAndHornInput
        {
            get { return false; }
            set { }
        }

        public bool MotionSensitivity
        {
            get
            {
                return _motionSensitivity.Value;
            }
            set
            {
                _motionSensitivity.Value = value;
            }
        }

        public CameraEffectStrength ScreenShake
        {
            get
            {
                return _screenShake.Value;
            }
            set
            {
                _screenShake.Value = value;
            }
        }

        public BoostCameraLagStrength BoostCameraLag
        {
            get
            {
                return _boostCameraLag.Value;
            }
            set
            {
                _boostCameraLag.Value = value;
            }
        }

        public CameraEffectStrength PowerSlideCameraLag
        {
            get
            {
                return _powerSlideCameraLag.Value;
            }
            set
            {
                _powerSlideCameraLag.Value = value;
            }
        }

        public FallingCameraTiltMode FallingCameraTilt
        {
            get
            {
                return _fallingCameraTilt.Value;
            }
            set
            {
                _fallingCameraTilt.Value = value;
            }
        }

        public DefaultEngineType DefaultEngine
        {
            get
            {
                return DefaultEngineType.Balanced;
            }
            set
            {
            }
        }

        /*
        public CameraPreset DefaultCameraPreset
        {
            get
            {
                return _defaultCameraPreset.Value;
            }
            set
            {
                _defaultCameraPreset.Value = value;
            }
        }
        */

        private ConfigEntry<bool> _mouseCameraControlsOnController;
        private ConfigEntry<bool> _enableRightStickCameraControl;
        private ConfigEntry<bool> _cameraAutoRotate;
        //private ConfigEntry<bool> _itemAndHornInput;
        private ConfigEntry<bool> _motionSensitivity;
        private ConfigEntry<CameraEffectStrength> _screenShake;
        private ConfigEntry<BoostCameraLagStrength> _boostCameraLag;
        private ConfigEntry<CameraEffectStrength> _powerSlideCameraLag;
        private ConfigEntry<FallingCameraTiltMode> _fallingCameraTilt;
        //private ConfigEntry<CameraPreset> _defaultCameraPreset;
        //private ConfigEntry<DefaultEngineType> _defaultEngine;

        private ConfigEntry<bool> _showRemoteKartEffects;
        private ConfigEntry<bool> _useSprayIcons;
        //private ConfigEntry<bool> _useSprayIconsForMinimap;
        private ConfigEntry<bool> _hidePlayerBadges;
        private ConfigEntry<PlacementMarkerMode> _placementMarkers;
        private ConfigEntry<bool> _hidePlayerNames;
        private ConfigEntry<bool> _disableCops;
        private ConfigEntry<VoiceFrequency> _voiceFrequency;
        private ConfigEntry<MediumGraffitiReplacement> _mediumGraffitiReplacement;
        private ConfigEntry<string> _vellaCityRepDisplay;
        private ConfigEntry<bool> _cutsceneIsolation;
        private static readonly string[] VellaCityRepDisplayNames = { "Show Total REP", "Show Challenge REP", "Show Graffiti REP" };
        private readonly FavoriteColor _legacyFavoriteColor;
        //private ConfigEntry<bool> _increasedKartTickRate;
        //private ConfigEntry<bool> _ignorePlayerCollision;
        private ConfigEntry<TimeTrialIsolationMode> _timeTrialIsolation;
        private ConfigEntry<OnlineRaceIsolationMode> _onlineRaceIsolation;
        private ConfigEntry<FreeRoamIsolationMode> _freeRoamIsolation;
        private ConfigEntry<bool> _timeTrialLapDifference;

        private ConfigEntry<bool> _developerMode;
        private ConfigEntry<bool> _disableDeathPlanesOnFoot;
        private ConfigEntry<string> _secretCode;

        internal static readonly string[] FavoriteColorNames =
        {
            "Cyberhead Red",
            "Versum Orange",
            "Pyramid Yellow",
            "Eclipse Lemon",
            "Mall Green",
            "Brink Cyan",
            "Hideout Blue",
            "Berlage Navy",
            "Yo Dawg Purple",
            "Love Spectrum Pink",
            "Cyber White"
        };

        private static FavoriteColor ParseFavoriteColor(string value)
        {
            for (var index = 0; index < FavoriteColorNames.Length; index++)
            {
                if (string.Equals(FavoriteColorNames[index], value, StringComparison.OrdinalIgnoreCase))
                    return (FavoriteColor)index;
            }
            return (FavoriteColor)0;
        }

        public PluginCarConfig(ConfigFile configFile)
        {
            _configFile = configFile;

            /*
            _ignorePlayerCollision = configFile.Bind(
                "General",
                "IgnorePlayerCollision",
                false,
                "Prevents other player's karts from colliding with you. Saves you insurance money."
                );
            */

            _hidePlayerNames = configFile.Bind(
                "General",
                "Hide Player Names",
                false,
                "Hides the nameplates of other racers when in a kart."
                );

            _disableCops = configFile.Bind(
                "General",
                "Disable Cops",
                true,
                "Prevent cops from appearing and the wanted level from increasing while in a kart. Prevents cop-caused crashes."
                );

            _timeTrialIsolation = configFile.Bind(
                "Time Trial",
                "Time Trial Alone",
                TimeTrialIsolationMode.Hidden,
                "Temporarily hides other online players and prevents collision with them while a time trial is active."
                );

            _onlineRaceIsolation = configFile.Bind(
                "Online Race",
                "Online Race Isolation",
                OnlineRaceIsolationMode.Invisible,
                "When Invisible, players outside the lobby are invisible, but you can chat with them. When Hidden, players outside the lobby are fully gone."
                );

            _freeRoamIsolation = configFile.Bind(
                "Online Race",
                "Free Roam Isolation",
                FreeRoamIsolationMode.Invisible,
                "Hide players who are in an active race you're not part of, while in free roam or on foot. When Invisible, they are invisible, but you can chat with them. When Hidden, they are fully gone."
                );

            _timeTrialLapDifference = configFile.Bind(
                "Time Trial",
                "Time Trial Lap Difference",
                true,
                "Display the amount of time ahead or behind a ghost in time trial mode."
                );

            _showRemoteKartEffects = configFile.Bind(
                "Online Race",
                "Show Remote Kart Effects",
                true,
                "Show exhaust and drifting effects on remote karts on All City Network."
                );

            _useSprayIcons = configFile.Bind(
                "Online Race",
                "Use Spray Icons",
                false,
                "Replace character icons with spray icons for better performance on weaker hardware."
                );

            // needs improvement
            /*
            _useSprayIconsForMinimap = configFile.Bind(
                "Online Race",
                "UseSprayIconsForMinimap",
                true,
                "Show each character's spray icon as their icon in the track minimap."
                );
            */

            _hidePlayerBadges = configFile.Bind(
                "Online Race",
                "Hide Player Badges",
                true,
                "Hide all of a player's badges in the on-screen rank UI so there is more space to see a player's full username."
                );

            _placementMarkers = configFile.Bind(
                "Online Race",
                "Placement Markers",
                PlacementMarkerMode.Top3,
                "Show who's in the lead with a marker above the player's existing nameplate."
                );

            _voiceFrequency = configFile.Bind(
                "General",
                "Voice Frequency",
                VoiceFrequency.Normal,
                "Adjusts how often local and remote kart driver boost voices can be heard."
                );

            _mediumGraffitiReplacement = configFile.Bind(
                "General",
                "Medium Graffiti Replacement",
                MediumGraffitiReplacement.Hybrid,
                "Adjust how to use the unlockable Medium graffitis. If Hybrid is set, Revline Graffiti is preferred in the kart and when holding the spray input during execution."
                );

            _vellaCityRepDisplay = configFile.Bind(
                "General",
                "Vella City REP Display",
                VellaCityRepDisplayNames[0],
                new ConfigDescription(
                    "Toggle how REP is shown when in Vella City. Total REP combines Challenge and Graffiti Rep. Challenge REP shows only the challenge REP, and Graffiti REP uses vanilla graffiti-only REP behavior.",
                    new AcceptableValueList<string>(VellaCityRepDisplayNames))
                );

            _cutsceneIsolation = configFile.Bind(
                "General",
                "Cutscene Isolation",
                true,
                "Isolates you from other players during cutscenes and events by temporarily hiding and muting them."
                );

            var legacyFavoriteColor = configFile.Bind("General", "FavoriteColor", FavoriteColorNames[0]);
            _legacyFavoriteColor = ParseFavoriteColor(legacyFavoriteColor.Value);
            configFile.Remove(legacyFavoriteColor.Definition);
            configFile.Save();

            /*
            _increasedKartTickRate = configFile.Bind(
                "Online Race",
                "IncreasedKartTickRate",
                true,
                "Increases the All City Network kart synchronization rate for karts from 5 updates per second to 24 updates per second."
                );
            */

            _developerMode = configFile.Bind(
                "Development",
                "Developer Mode",
                false,
                "Enables development features."
                );

            _disableDeathPlanesOnFoot = configFile.Bind(
                "Development",
                "Disable Death Planes On Foot",
                true,
                "Disable segmented death planes on Revline tracks while walking around on foot. For track debugging and exploration."
                );

            _secretCode = configFile.Bind(
                "Development",
                "Secret Codes",
                string.Empty,
                "It is a mystery."
                );

            _mouseCameraControlsOnController = configFile.Bind(
                "Controls",
                "Mouse Camera Controls On Controller",
                true,
                "Makes controller camera controls equal to mouse ones."
                );

            _enableRightStickCameraControl = configFile.Bind(
                "Controls",
                "Enable Right Stick Camera Control",
                false,
                "Enables camera control from the right stick."
                );

            _cameraAutoRotate = configFile.Bind(
                "Controls",
                "Camera Auto Rotate",
                true,
                "Enables the camera's auto rotation while in a kart."
                );

            /*
            _itemAndHornInput = configFile.Bind(
                "Controls",
                "SwapItemAndHornInput",
                false,
                "Swaps the Item and Horn controls. By default, items are on Circle, and if you have no items, you will use the Horn."
                );
            */

            _motionSensitivity = configFile.Bind(
                "Accessibility",
                "Motion Sensitivity",
                true,
                "Disable speed lines and other effects that may be bothersome for players with motion sensitivity."
                );

            _screenShake = configFile.Bind(
                "Accessibility",
                "Screen Shake",
                CameraEffectStrength.Normal,
                "Adjusts the intensity of the screen shake when the kart is barreling down the road at high speeds."
                );

            _boostCameraLag = configFile.Bind(
                "Accessibility",
                "Boost Camera Lag",
                BoostCameraLagStrength.Normal,
                "Adjusts how far the camera lags when the kart is boosting."
                );

            _powerSlideCameraLag = configFile.Bind(
                "Accessibility",
                "Power Slide Camera Lag",
                CameraEffectStrength.Normal,
                "Adjusts how far the camera swings when the kart is power sliding."
                );

            _fallingCameraTilt = configFile.Bind(
                "Accessibility",
                "Falling Camera Tilt",
                FallingCameraTiltMode.Enabled,
                "Enable or disable the camera tilt that occurs when the kart jumps or fast falls from a high place."
                );

            /*
            _defaultEngine = configFile.Bind(
                "Controls",
                "DefaultEngine",
                DefaultEngineType.Balanced,
                "Swap the default engine preset of your kart to adjust your top speed, turn radius, and other handling attributes."
                );

            _defaultCameraPreset = configFile.Bind(
                "Controls",
                "DefaultCameraPreset",
                CameraPreset.Near,
                "Which camera distance is used by default: Near, Normal, or Far."
                );
            */

        }
    }
}
