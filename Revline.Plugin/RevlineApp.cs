using Revline.Common;
using Revline.Plugin.Ghost;
using Revline.Plugin.TrackSelect;
using CommonAPI;
using CommonAPI.Phone;
using Reptile;
using Reptile.Phone;
using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Threading.Tasks;
using UnityEngine;

namespace Revline.Plugin
{
    public class RevlineApp : CustomApp
    {
        private static Sprite Icon;
        internal static Sprite AppIcon => Icon;
        
        private static bool Ready;
        private static string InitializationError;
        
        private SimplePhoneButton _onlineRaceButton;
        private SimplePhoneButton _timeTrialButton;
        private SimplePhoneButton _settingsButton;
        private SimplePhoneButton _whipRemixButton;

        internal const string LockedMessage = "Find Revette. She's probably <color=\"yellow\">hiding out</color> somewhere. She'll tell you about Revline.";
        internal static bool Unlocked => Plugin.SkipRevetteTutorial || (PlayerData.Instance != null && PlayerData.Instance.RevetteTutorialComplete);
        
        public static void Initialize(string location)
        {
            Icon = TextureUtility.LoadSprite(Path.Combine(location, "Phone-App-Icon.png"));
            PhoneAPI.RegisterApp<RevlineApp>("revline", Icon);
            PhoneAPI.RegisterApp<RevlineFreeRoamApp>("revline.free-roam");
            PhoneAPI.RegisterApp<RevlineSpawnCarApp>("revline.spawn-car", Icon);

            // Karts
            PhoneAPI.RegisterApp<RevlineBaseKartsApp>("revline.base-karts", Icon);
            PhoneAPI.RegisterApp<RevlineSpawnCarByBundleApp>("revline.choose-bundle", Icon);
            PhoneAPI.RegisterApp<RevlineAddonKartsApp>("revline.addon-karts", Icon);
            PhoneAPI.RegisterApp<RevlineSpecialKartsApp>("revline.special-karts", Icon);
            PhoneAPI.RegisterApp<RevlineGemKartsApp>("revline.gem-karts", Icon);
            PhoneAPI.RegisterApp<RevlineRecolorApp>("revline.whipremix", Icon);

            // Challenges
            PhoneAPI.RegisterApp<RevlineChallengesApp>("revline.challenges");

            // Customization
            PhoneAPI.RegisterApp<RevlineCustomizationApp>("revline.customization");
            PhoneAPI.RegisterApp<RevlineEngineTypeApp>("revline.engine-type");
            PhoneAPI.RegisterApp<RevlineFavoriteColorApp>("revline.favorite-color");
            PhoneAPI.RegisterApp<RevlineBaseColorsApp>("revline.favorite-color.base");
            PhoneAPI.RegisterApp<RevlineSpecialColorsApp>("revline.favorite-color.special");

            // Settings Menu
            PhoneAPI.RegisterApp<RevlineSettingsApp>("revline.settings");
            PhoneAPI.RegisterApp<RevlineStatsApp>("revline.stats");
            PhoneAPI.RegisterApp<RevlineControlsApp>("revline.controls");
            PhoneAPI.RegisterApp<RevlineControlInputApp>("revline.controls.input");

            // Online Race
            PhoneAPI.RegisterApp<RevlineOnlineRaceApp>("revline.online-race");
            PhoneAPI.RegisterApp<RevlineQuickRaceApp>("revline.online-race.quick");
            PhoneAPI.RegisterApp<RevlineCustomRaceLobbyApp>("revline.online-race.custom-lobby");
            PhoneAPI.RegisterApp<RevlineCustomRaceJoinApp>("revline.online-race.custom-join");
            PhoneAPI.RegisterApp<RevlineCustomRaceKickApp>("revline.online-race.custom-kick");
            PhoneAPI.RegisterApp<RevlineCustomRacePlayersApp>("revline.online-race.custom-players");

            // Track Select
            PhoneAPI.RegisterApp<RevlineRaceTrackSelectApp>("revline.online-race.track-select");
            PhoneAPI.RegisterApp<RevlineRaceTracksApp>("revline.online-race.track-select.tracks");
            PhoneAPI.RegisterApp<RevlineRaceEncoreTracksApp>("revline.online-race.track-select.encore-tracks");
            PhoneAPI.RegisterApp<RevlineRaceCommunityTracksApp>("revline.online-race.track-select.community-tracks");
            PhoneAPI.RegisterApp<RevlineRaceTrackPacksApp>("revline.online-race.track-select.track-packs");
            PhoneAPI.RegisterApp<RevlineRaceCTRPortsApp>("revline.online-race.track-select.ctr-ports");
            PhoneAPI.RegisterApp<RevlineRaceMarioKartPortsApp>("revline.online-race.track-select.mario-kart-ports");
            PhoneAPI.RegisterApp<RevlineRaceCustomTracksApp>("revline.online-race.track-select.custom-tracks");

            RevlineRaceMenuApp.Initialize();
            RevlineFreeRoamApp.Initialize();
            AppRevlineGhosts.Initialize();
            AppRevlineDownloadGhosts.Initialize();
            AppRevlineCustomGhosts.Initialize();
            AppRevlineDeleteGhosts.Initialize();
            RevlineTimeTrialApp.Initialize();
            RevlineTrackSelectApp.Initialize();
        }

        public static void SetReady()
        {
            Ready = true;
            InitializationError = null;
        }

        public static void SetInitializationError(string message)
        {
            Ready = false;
            InitializationError = message;
        }

        public override void OnAppInit()
        {
            base.OnAppInit();
            CreateTitleBar("Revline", Icon);
            ScrollView = PhoneScrollView.Create(this);

            if (!Ready)
            {
                var errorButton = PhoneUIUtility.CreateSimpleButton("Revline failed to initialize");
                errorButton.OnConfirm += () =>
                {
                    var message = string.IsNullOrEmpty(InitializationError) ? "Check BepInEx/LogOutput.log for details." : InitializationError;
                    Core.Instance.UIManager.ShowNotification(message);
                };
                ScrollView.AddButton(errorButton);
                return;
            }

            BuildReadyMenu();
        }

        private void BuildReadyMenu()
        {
            ScrollView.RemoveAllButtons();
            _onlineRaceButton = null;
            _timeTrialButton = null;
            _settingsButton = null;
            _whipRemixButton = null;

            var spawnButton = PhoneUIUtility.CreateSimpleButton("Free Roam");
            spawnButton.OnConfirm += () =>
            {
                if (!Plugin.FreeRoamUnlocked)
                {
                    Core.Instance.UIManager.ShowNotification("Complete the adventure mode to unlock free roam.");
                    return;
                }
                MyPhone.OpenApp(typeof(RevlineFreeRoamApp));
            };
            ScrollView.AddButton(spawnButton);

            _onlineRaceButton = PhoneUIUtility.CreateSimpleButton("Online Race");
            _onlineRaceButton.OnConfirm += () =>
            {
                if (RevlineSpawnCarApp.IsInCarJackCar())
                {
                    Core.Instance.UIManager.ShowNotification("You're already in a car, dude. Stop it.");
                    return;
                }
                MyPhone.OpenApp(typeof(RevlineOnlineRaceApp));
            };
            ScrollView.AddButton(_onlineRaceButton);

            _timeTrialButton = PhoneUIUtility.CreateSimpleButton("Time Trial");
            _timeTrialButton.OnConfirm += () =>
            {
                if (RevlineSpawnCarApp.IsInCarJackCar())
                {
                    Core.Instance.UIManager.ShowNotification("You're already in a car, dude. Stop it.");
                    return;
                }
                MyPhone.OpenApp(typeof(RevlineTimeTrialApp));
            };
            ScrollView.AddButton(_timeTrialButton);

            var challengesButton = PhoneUIUtility.CreateSimpleButton("Challenges");
            challengesButton.OnConfirm += () =>
            {
                MyPhone.OpenApp(typeof(RevlineChallengesApp));
            };
            ScrollView.AddButton(challengesButton);

            var customizationButton = PhoneUIUtility.CreateSimpleButton("Customization...");
            customizationButton.OnConfirm += () =>
            {
                MyPhone.OpenApp(typeof(RevlineCustomizationApp));
            };
            ScrollView.AddButton(customizationButton);


            _settingsButton = PhoneUIUtility.CreateSimpleButton("Settings...");
            _settingsButton.OnConfirm += () =>
            {
                MyPhone.OpenApp(typeof(RevlineSettingsApp));
            };
            ScrollView.AddButton(_settingsButton);
        }

        private void UpdateWhipRemix()
        {
            if (RevlineRecolorApp.AvailableForCurrentCar() && _whipRemixButton == null)
                CreateWhipRemixButton();
            else if (!RevlineRecolorApp.AvailableForCurrentCar() && _whipRemixButton != null)
            {
                ScrollView.RemoveButton(_whipRemixButton);
                _whipRemixButton = null;
            }
        }

        private void CreateWhipRemixButton()
        {
            _whipRemixButton = PhoneUIUtility.CreateSimpleButton("WhipRemix");
            _whipRemixButton.OnConfirm += () =>
            {
                MyPhone.OpenApp(typeof(RevlineRecolorApp));
            };
            ScrollView.AddButton(_whipRemixButton);
        }

        public override void OnAppUpdate()
        {
            base.OnAppUpdate();
            if (!Ready)
                return;
            if (_onlineRaceButton == null || _timeTrialButton == null || _settingsButton == null)
                BuildReadyMenu();
            UpdateWhipRemix();
        }


    }
}
