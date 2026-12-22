using BepInEx;
using BepInEx.Bootstrap;
using HarmonyLib;
using Revline.Common;
using Revline.Common.WhipRemix;
using Revline.Revette;
using Revline.CPURacer;
using Revline.Plugin.Ghost;
using System;
using System.IO;

namespace Revline.Plugin
{
    [BepInPlugin(PluginInfo.PLUGIN_GUID, PluginInfo.PLUGIN_NAME, PluginInfo.PLUGIN_VERSION)]
    [BepInDependency("CommonAPI", BepInDependency.DependencyFlags.HardDependency)]
    [BepInDependency(ExpansionPakGuid, BepInDependency.DependencyFlags.SoftDependency)]
    [BepInDependency(CarJackPluginGuid, BepInDependency.DependencyFlags.SoftDependency)]
    [BepInDependency("BombRushMP.Plugin", BepInDependency.DependencyFlags.SoftDependency)]
    [BepInDependency("BombRushCamera", BepInDependency.DependencyFlags.SoftDependency)]
    [BepInDependency("MapStation.Plugin", BepInDependency.DependencyFlags.SoftDependency)]
    [BepInDependency("CrewBoom", BepInDependency.DependencyFlags.SoftDependency)]
    [BepInDependency("dance.tari.bombrushcyberfunk.customgraffiti", BepInDependency.DependencyFlags.SoftDependency)]
    internal class Plugin : BaseUnityPlugin
    {
        private const string CarJackPluginGuid = "CarJack.Plugin";
        private const string CarJackCommonAssemblyName = "CarJack.Common";
        private const string CarJackCompatFileName = "Revline.CarJackCompat.dll";
        internal const string ExpansionPakGuid = "Revline.ExpansionPak";
        private const string ExpansionPakWarning = "You're missing the Revline Expansion Pak!";
        private static bool _expansionPakWarningPending;
        private static float _expansionPakWarningTime;
        internal const bool QuickExit = true;
        internal const bool UseRandomItems = true;
        internal const bool UseHoldItemAnimation = false;
        internal const bool ShowOutfitUnlocks = true; // PR MERGED LETS FUCKING GOOOOOOOOOOOOOOOOOOOOOOOOOOOOOOOOOOO
        internal const bool ForceDeveloperModeOff = true; // DONT FORGET TO FLIP THIS BACK
        internal static bool FreeRoamUnlocked = true; // DONT FORGET TO FLIP THIS BACK
        private static BepInEx.Configuration.ConfigEntry<bool> _skipRevetteTutorial;
        private static BepInEx.Configuration.ConfigEntry<bool> _timeTrialQuickRetry;
        internal static bool SkipRevetteTutorial => _skipRevetteTutorial != null && _skipRevetteTutorial.Value;
        private static BepInEx.Configuration.ConfigEntry<string> _timeTrialGhostSaving;
        private static BepInEx.Configuration.ConfigEntry<bool> _timeTrialPBAutoUpload;
        internal static bool TimeTrialQuickRetry => _timeTrialQuickRetry != null && _timeTrialQuickRetry.Value;
        internal static bool TimeTrialGhostSavingAlways => _timeTrialGhostSaving != null && _timeTrialGhostSaving.Value == "Always";
        internal static bool TimeTrialPBAutoUpload => _timeTrialPBAutoUpload != null && _timeTrialPBAutoUpload.Value;
        private static Type ForceLoadRevlineCommonAssembly = typeof(DrivableCar);
        private static Type ForceLoadRevlineTrackToolboxAssembly = typeof(Revline.TrackToolbox.RevlineTrackMarker);
        private static BepInEx.Logging.ManualLogSource _log;

        internal static void LogInfo(string message)
        {
            _log?.LogInfo(message);
        }

        internal static void LogWarning(string message)
        {
            _log?.LogWarning(message);
        }

        private static readonly string[] LoadingMessages =
        {
            "Start your engines!",
            "Are you the fastest kart racer in New Amsterdam?",
            "Use the boost to get through!",
            "If you're not powersliding, you're not racing!",
            "Bigger air, bigger boost!",
            "Turn up, tune in, and lock in!",
            "Building reserves since October 19th, 1999.",
            "Try using the MIRRORMODE secret code!",
            "Whoa, nice dice! You got these in pink?",
            "Sony Hawk ain't got nothin' on this!",
            "I'm a chuckster!",
            "Now gluten free!",
            "As seen on TV!",
            "Microtransactions not included!",
            "Save the animals!",
            "Save the frames!",
            "Start your engines and fasten your seatbelts!",
            "REVETTE PUNCCCCHHHH!!",
            "To tell you the truth, there are no universal forces.",
            "Does anyone actually read these?",
            "No matter how difficult things seem, just know they can get worse!",
            "Trans Rights are Human Rights!",
            "Rev it to the max, baby!",
            "Put the pedal to the metal!",
            "Please support Team Reptile!",
            "Buy HYPERFUNK on Steam!",
            "Play. Create. Share.",
            "Booyah, cyberhead! Booyah!",
            "Don't give Revette any caffeine. Ever.",
            "shoutout to simpleflips",
            "Celine has a pet seal named Jeff.",
            "Good luck, and drive fast!",
            "Weeeeeeeeeeeeeeeeeeeeeeeeeeeeeeeeeeeee!",
            "Speedometer? But I hardly know 'er!",
            "Wishlist All Japan Touring Cars on Steam!",
            "Wishlist Frutiger Space on Steam!",
            "Shoutout to sboczek!",
            "Find the computer room!",
            "No items, Rev Kart only, Reugen destination!",
            "SURVIVAL OF THE FASTESTTTTT!!",
            "Spinning... spinning...",
            "No weak shit.",
            "Was that the byte of Cyberhead87!?",
            "glorp glorp glorp glorp glorp glorp glorp glorp",
            "Every corner is drift-shaped if you're brave enough.",
            "A Cyberhead Entertainment New Amsterdam Production!",
            "I hear they're gonna make RevKart: Double Dash next!",
            "No, Dion. I don't want to go outside. I'm having fun."
        };

        private static readonly string[] LoadingBanner =
        {
            "                                                                 ######    ######    ######    ######",
            "                                                        ##################################################",
            "                                                      #                                                ##",
            "#################################################   #  #################################################",
            " ##                           ##          ##   #####  ##   #########   ##       ######  ##           ##",
            "   #########     #########   ##   #########   #####  ##   #########   ##  #     #####  ##   ##########",
            "      ##        #########   ##   #########   #####  ##   #########   ##  ##     ####  ##   ##########",
            "       ##                  ##         ###    ####  ##   #########   ##  ####    ###  ##          ###",
            "        ####   #####    ####    #########    ##  ###   #########   ##  #####    ##  ##   ##########",
            "          #   #######    ##    ##########       ###   #########   ##  ######       ##   ##########",
            "         #   #########    #         #####     ####          ##   ##  ########     ##           ##",
            "        ###############    #####################################################################",
            "       ##              #   #                     ###",
            "      ############################################",
            "            ######    ######    ######    ######",
            ""
        };


        private float _nextStatsSaveTime;

        private void Update()
        {
            if (UnityEngine.Time.unscaledTime >= _nextStatsSaveTime)
            {
                _nextStatsSaveTime = UnityEngine.Time.unscaledTime + 10f;
                PlayerData.Instance?.SaveIfDirty();
            }
            BoostChargeVisibilityManager.Update();
            ItemBoxVisibilityManager.Update();
            GraffitiVisibilityManager.Update();
            if (!Patches.KartTalkPatch.Update())
                Patches.KartGraffitiPatch.Update();
            Patches.KartCameraZonePatch.Update();
            RevetteMessages.Update();
            RevlineOutfitLibrary.Update();
            UpdateExpansionPakWarning();
        }

        private static void UpdateExpansionPakWarning()
        {
            if (!_expansionPakWarningPending)
                return;
            if (!RevetteMessages.CanDeliver())
            {
                _expansionPakWarningTime = 0f;
                return;
            }
            _expansionPakWarningTime += UnityEngine.Time.deltaTime;
            var core = Reptile.Core.Instance;
            if (_expansionPakWarningTime < 1f || core == null || core.UIManager == null)
                return;
            _expansionPakWarningPending = false;
            core.UIManager.ShowNotification(ExpansionPakWarning);
        }

        private void Awake()
        {
            _log = Logger;
            var loadingMessage = LoadingMessages[UnityEngine.Random.Range(0, LoadingMessages.Length)];

            Logger.LogInfo("\n" + string.Join("\n", LoadingBanner) + "\n\n" + loadingMessage.PadLeft((LoadingBanner[0].Length + loadingMessage.Length) / 2) + "\n\n");
            Logger.LogInfo($"Loading {PluginInfo.PLUGIN_NAME} {PluginInfo.PLUGIN_VERSION}... this might take a sec!");

            if (!Chainloader.PluginInfos.ContainsKey(ExpansionPakGuid))
            {
                Logger.LogWarning(ExpansionPakWarning);
                _expansionPakWarningPending = true;
            }

            var directory = Path.GetDirectoryName(Info.Location);
            RevlineItemAssets.Initialize();
            try
            {
                _skipRevetteTutorial = Config.Bind(
                    "General",
                    "Skip Revette Intro",
                    false, // DONT FORGET TO FLIP THIS BACK IF USED
                    "Skip needing to find Revette to access the Revline app."
                    );
                _timeTrialQuickRetry = Config.Bind(
                    "Time Trial",
                    "Time Trial Quick Retry",
                    false,
                    "Automatically restart time trial attempts when the kart falls off the track or takes damage."
                    );
                _timeTrialGhostSaving = Config.Bind(
                    "Time Trial",
                    "Time Trial Ghost Saving",
                    "PBs Only",
                    new BepInEx.Configuration.ConfigDescription(
                        "Choose whether time trial ghosts are saved locally for every finished attempt, or only for personal bests.",
                        new BepInEx.Configuration.AcceptableValueList<string>("Always", "PBs Only"))
                    );
                _timeTrialPBAutoUpload = Config.Bind(
                    "Time Trial",
                    "Time Trial PB Auto Upload",
                    true,
                    "Automatically uploads personal best ghost data to the Revline leaderboard."
                    );

                var harmony = new Harmony(PluginInfo.PLUGIN_GUID);
                harmony.PatchAll();
                RevlineApp.Initialize(directory);
            }
            catch (Exception e)
            {
                Logger.LogError($"Failed to register {PluginInfo.PLUGIN_NAME} with the phone!{Environment.NewLine}{e}");
                return;
            }

            var stage = "loading the Revline asset bundle";
            try
            {
                RevlineSfx.Load(Path.Combine(directory, "assets", "gfx", "revline-audio"));
                ItemMissile.PrewarmLockWarningResources();
                RespawnDJMaskEffect.Initialize();

                var carAssets = new CarAssets
                {
                    MainBundlePath = ResolveMainBundlePath(directory),
                    AddonBundlePath = Paths.PluginPath,
                    KartsBundlePath = Path.Combine(directory, "karts"),
                    PluginDirectoryName = Path.GetFileName(directory)
                };
                LoadCarJackCompat(directory);
                carAssets.LoadBundles();

                stage = "indexing Revline vehicles";
                CarDatabase.Initialize();

                stage = "initializing the vehicle controller";
                CarController.Initialize(new PluginCarConfig(Config));
                TimeTrialManager.Initialize();
                CpuRacerManager.Initialize();
                RevlineGhostManager.Initialize(directory);
                RevlineGhostShaders.Initialize();
                RacerPortraitHud.Initialize();
                RevlineConfetti.Initialize();
                OnlineItemModeHud.Initialize();
                ItemRouletteHud.Initialize(directory);
                ItemDebugController.Create();
                DrivableCar.IgnoreDamageTrigger = ItemHazardInteraction.IsNonAuthoritativeDamageTrigger;

                stage = "loading player settings";
                var playerData = new PlayerData();
                playerData.LoadOrCreate();
                RevetteMessages.Initialize(directory);
                RevlineGraffitiLibrary.Initialize(directory);
                RevlineOutfitLibrary.Initialize();
                RevlineKartLibrary.Initialize();
                RevlineChallengeTriggerRuntime.Initialize();
                Revline.Travel.RevlineTravel.Initialize();

                InitializeRecolors();
                LoadCompatibilityPlugins();

                RevetteManager.IntroFont = TimeTrialManager.GetPlasticAlp50Font;
                RevetteManager.Initialize(this, Config, Logger, RevetteMessages.QueueIntroduction, RevetteMessages.QueueStoryMessage, pitStop => TimeTrialManager.GoToTrackInKart((int)pitStop));
                RevlineApp.SetReady();
                if (!playerData.IsKartUnlocked(RevlineKartUnlocks.ContributorKart))
                    StartCoroutine(RevlineGhostOnline.CheckContributorKart());
                Logger.LogInfo($"Loaded {PluginInfo.PLUGIN_NAME} {PluginInfo.PLUGIN_VERSION} with {CarDatabase.CarByInternalName.Count} karts!");

            }
            catch (Exception e)
            {
                var message = $"{stage}: {e.GetType().Name}: {e.Message}";
                RevlineApp.SetInitializationError(message);
                Logger.LogError($"Failed to initialize {PluginInfo.PLUGIN_NAME} {PluginInfo.PLUGIN_VERSION} while {stage}!{Environment.NewLine}{e}");
            }
        }

        private void OnDestroy()
        {
            RevetteManager.Shutdown();
        }

        private void InitializeRecolors()
        {
            try
            {
                if (RecolorSaveData.Instance == null)
                    new RecolorSaveData();
                RecolorManager.Initialize(Paths.PluginPath);
                RecolorManager.LoadRecolors();
                RevlineRecolorApp.Initialize();
            }
            catch (Exception e)
            {
                Logger.LogWarning($"Revline recolors were disabled because initialization failed.{Environment.NewLine}{e}");
            }
        }

        private static void LoadCarJackCompat(string directory)
        {
            if (Chainloader.PluginInfos.ContainsKey(CarJackPluginGuid))
                return;
            foreach (var assembly in AppDomain.CurrentDomain.GetAssemblies())
            {
                if (assembly.GetName().Name == CarJackCommonAssemblyName)
                    return;
            }
            var path = Path.Combine(directory, CarJackCompatFileName);
            if (File.Exists(path))
                System.Reflection.Assembly.LoadFile(path);
        }

        private static string ResolveMainBundlePath(string directory)
        {
            var revlinePath = Path.Combine(directory, "revline");
            if (File.Exists(revlinePath))
                return revlinePath;

            throw new FileNotFoundException($"The required Revline asset bundle was not found at {revlinePath}.", revlinePath);
        }

        private void LoadCompatibilityPlugins()
        {
            if (Chainloader.PluginInfos.ContainsKey("BombRushMP.Plugin"))
            {
                Logger.LogInfo("Loading Revline All City Network Plugin!");
                try
                {
                    new Revline.AllCityNetwork.Plugin();
                }
                catch (Exception e)
                {
                    Logger.LogError($"Failed to load Revline All City Network Plugin!{Environment.NewLine}{e}");
                }
            }

            if (Chainloader.PluginInfos.ContainsKey("BombRushCamera"))
            {
                Logger.LogInfo("Loading Revline BombRushCamera Plugin!");
                try
                {
                    new Revline.BombRushCamera.Plugin();
                }
                catch (Exception e)
                {
                    Logger.LogError($"Failed to load Revline BombRushCamera Plugin!{Environment.NewLine}{e}");
                }
            }
        }
    }
}
