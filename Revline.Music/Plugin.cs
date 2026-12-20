using BepInEx;
using BepInEx.Logging;
using BepInEx.Configuration;
using HarmonyLib;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using System.IO;
using UnityEngine;
using UnityEngine.SceneManagement;
using Revline.Common;

namespace Revline.Music
{
    [BepInPlugin(PluginGuid, PluginName, PluginVersion)]
    [BepInDependency("Revline.Plugin", BepInDependency.DependencyFlags.HardDependency)]
    [BepInDependency("MapStation.Plugin", BepInDependency.DependencyFlags.SoftDependency)]
    public sealed class Plugin : BaseUnityPlugin
    {
        public const string PluginGuid = "transrights.revline.music";
        public const string PluginName = "Revline.Music";
        public const string PluginVersion = "1.0.0";

        internal static ManualLogSource LogSource { get; private set; }
        private static readonly System.Type ForceLoadRevlineUnlockedToolboxAssembly = typeof(Revline.UnlockedToolbox.RevlineUnlockCollectable);

        private LoopingMusicPlayer musicPlayer;
        private int lastStageId = int.MinValue;
        private readonly Dictionary<int, string> brcMapPathByStageId = new Dictionary<int, string>();
        private Coroutine pendingLoad;
        private ConfigFile revlineConfig;
        private ConfigEntry<bool> overwriteMusic;
        private ConfigEntry<bool> musicNotification;
        private ConfigEntry<bool> autoPlayNewMixtape;
        private Harmony harmony;
        private Coroutine pendingPostRaceLoad;
        private Coroutine pendingPostRacePreload;

        private void Awake()
        {
            LogSource = Logger;
            revlineConfig = new ConfigFile(Path.Combine(Paths.ConfigPath, "Revline.Music.cfg"), true);
            overwriteMusic = revlineConfig.Bind("Music", "Music Priority", true, "When enabled, music for Revline tracks will be prioritized over background music audio sources.");
            musicNotification = revlineConfig.Bind("Music", "Music Notification", true, "Displays the name of the music playing at the start of each race.");
            autoPlayNewMixtape = revlineConfig.Bind("Music", "Auto Play New Mixtape", true, "Autoplay the Slipstream Shuffle Mixtape instead of the latest chapter mixtape you've unlocked.");
            RevlineMusicLibrary.SetAutoPlayMixtape(autoPlayNewMixtape.Value);
            musicPlayer = gameObject.AddComponent<LoopingMusicPlayer>();
            musicPlayer.SetRaceStartRefresh(RefreshCurrentMapForRaceStart);
            musicPlayer.SetPostRaceMusicRequested(PlayPostRaceMusic);
            musicPlayer.SetOverwriteMusic(overwriteMusic.Value);
            musicPlayer.SetMusicNotification(musicNotification.Value);
            overwriteMusic.SettingChanged += OnOverwriteMusicChanged;
            musicNotification.SettingChanged += OnMusicNotificationChanged;
            autoPlayNewMixtape.SettingChanged += OnAutoPlayNewMixtapeChanged;
            harmony = new Harmony(PluginGuid);
            harmony.PatchAll();
            RevlineMusicLibrary.Initialize(this);
            MapStationIntegration.Initialize();
            SceneManager.sceneLoaded += OnSceneLoaded;
            SceneManager.sceneUnloaded += OnSceneUnloaded;
            RevlineRaceEvents.SessionExited += OnRevlineSessionExited;
            CarController.OnPlayerExitingCar += OnPlayerExitingCar;
            CarController.OnPlayerEnteredCar += OnPlayerEnteredCar;
            Logger.LogInfo($"{PluginName} {PluginVersion} loaded.");
            pendingPostRacePreload = StartCoroutine(PreloadPostRaceMusic());
            BeginCurrentMapCheck();
        }

        private void OnDestroy()
        {
            SceneManager.sceneLoaded -= OnSceneLoaded;
            SceneManager.sceneUnloaded -= OnSceneUnloaded;
            RevlineRaceEvents.SessionExited -= OnRevlineSessionExited;
            CarController.OnPlayerExitingCar -= OnPlayerExitingCar;
            CarController.OnPlayerEnteredCar -= OnPlayerEnteredCar;
            if (overwriteMusic != null)
            {
                overwriteMusic.SettingChanged -= OnOverwriteMusicChanged;
            }
            if (musicNotification != null)
            {
                musicNotification.SettingChanged -= OnMusicNotificationChanged;
            }
            if (autoPlayNewMixtape != null)
            {
                autoPlayNewMixtape.SettingChanged -= OnAutoPlayNewMixtapeChanged;
            }
            if (pendingPostRacePreload != null)
            {
                StopCoroutine(pendingPostRacePreload);
                pendingPostRacePreload = null;
            }
            MapStationIntegration.Shutdown();
            RevlineMusicLibrary.Shutdown();
            harmony?.UnpatchSelf();
        }

        private void OnRevlineSessionExited()
        {
            if (pendingPostRaceLoad != null)
            {
                StopCoroutine(pendingPostRaceLoad);
                pendingPostRaceLoad = null;
            }
        }

        private void OnPlayerEnteredCar()
        {
            revlineConfig.Reload();
        }

        private void OnPlayerExitingCar()
        {
            revlineConfig.Reload();
            if (pendingPostRaceLoad != null)
            {
                StopCoroutine(pendingPostRaceLoad);
                pendingPostRaceLoad = null;
            }
        }


        private void OnOverwriteMusicChanged(object sender, System.EventArgs eventArgs)
        {
            musicPlayer.SetOverwriteMusic(overwriteMusic.Value);
        }

        private void OnMusicNotificationChanged(object sender, System.EventArgs eventArgs)
        {
            musicPlayer.SetMusicNotification(musicNotification.Value);
        }

        private void OnAutoPlayNewMixtapeChanged(object sender, System.EventArgs eventArgs)
        {
            RevlineMusicLibrary.SetAutoPlayMixtape(autoPlayNewMixtape.Value);
        }

        private void OnSceneLoaded(Scene scene, LoadSceneMode mode)
        {
            StopCurrentMapMusic();
            BeginCurrentMapCheck();
        }

        private void OnSceneUnloaded(Scene scene)
        {
            StopCurrentMapMusic();
        }

        private void StopCurrentMapMusic()
        {
            if (pendingPostRaceLoad != null)
            {
                StopCoroutine(pendingPostRaceLoad);
                pendingPostRaceLoad = null;
            }
            if (pendingLoad != null)
            {
                StopCoroutine(pendingLoad);
                pendingLoad = null;
            }

            lastStageId = int.MinValue;
            musicPlayer.StopMusic();
        }


        private void PlayPostRaceMusic(bool onlineRace, int placement, bool newPersonalBest)
        {
            bool playReplay = onlineRace ? placement == 1 : newPersonalBest;
            if (!musicPlayer.PlayPreloadedPostRaceTrack(playReplay))
            {
                if (pendingPostRaceLoad != null)
                {
                    StopCoroutine(pendingPostRaceLoad);
                }

                pendingPostRaceLoad = StartCoroutine(LoadPostRaceMusicFallback(playReplay, onlineRace, placement, newPersonalBest));
                return;
            }

            Logger.LogDebug($"Started post-race music '{(playReplay ? "REPLAY" : "THE MOMENT")}'. Online race: {onlineRace}. Placement: {placement}. New PB: {newPersonalBest}.");
        }

        private IEnumerator PreloadPostRaceMusic()
        {
            string pluginDirectory = Path.GetDirectoryName(Assembly.GetExecutingAssembly().Location);
            string musicDirectory = Path.Combine(pluginDirectory, "music");
            string replayMetadataPath = Path.Combine(musicDirectory, "replay.music.json");
            string momentMetadataPath = Path.Combine(musicDirectory, "themoment.music.json");

            yield return musicPlayer.PreloadPostRaceTracks(replayMetadataPath, momentMetadataPath);
            yield return musicPlayer.PreloadTrackIntroTrack(Path.Combine(musicDirectory, "trackintro.music.json"));
            pendingPostRacePreload = null;
        }

        private IEnumerator LoadPostRaceMusicFallback(bool playReplay, bool onlineRace, int placement, bool newPersonalBest)
        {
            string metadataName = playReplay ? "replay.music.json" : "themoment.music.json";
            string pluginDirectory = Path.GetDirectoryName(Assembly.GetExecutingAssembly().Location);
            string metadataPath = Path.Combine(pluginDirectory, "music", metadataName);

            if (!File.Exists(metadataPath))
            {
                Logger.LogWarning($"Post-race music metadata not found: '{metadataPath}'.");
                pendingPostRaceLoad = null;
                yield break;
            }

            if (!MusicMetadataLoader.TryLoad(metadataPath, out MusicMetadata metadata, out string error))
            {
                Logger.LogWarning(error);
                pendingPostRaceLoad = null;
                yield break;
            }

            metadata.playOnBoot = true;
            yield return musicPlayer.LoadAndPlay(metadataPath, metadata, true);
            Logger.LogDebug($"Started fallback post-race music '{metadata.trackName}'. Online race: {onlineRace}. Placement: {placement}. New PB: {newPersonalBest}.");
            pendingPostRaceLoad = null;
        }

        private void BeginCurrentMapCheck()
        {
            if (pendingLoad != null)
            {
                StopCoroutine(pendingLoad);
            }

            pendingLoad = StartCoroutine(CheckCurrentMap(false));
        }

        private bool RefreshCurrentMapForRaceStart()
        {
            if (!MapStationIntegration.IsAvailable)
            {
                return false;
            }

            if (pendingLoad != null)
            {
                StopCoroutine(pendingLoad);
                pendingLoad = null;
            }

            pendingLoad = StartCoroutine(CheckCurrentMap(false));
            return true;
        }

        private IEnumerator CheckCurrentMap(bool raceAlreadyStarted)
        {
            const int attempts = 40;

            for (int attempt = 0; attempt < attempts; attempt++)
            {
                if (TryStartCurrentMapMusic(raceAlreadyStarted))
                {
                    pendingLoad = null;
                    yield break;
                }

                yield return new WaitForSecondsRealtime(0.5f);
            }

            pendingLoad = null;
        }

        private bool TryStartCurrentMapMusic(bool raceAlreadyStarted)
        {
            if (!CurrentStageResolver.TryGetCurrentStageId(out int stageId))
            {
                return false;
            }

            if (stageId == lastStageId)
            {
                return true;
            }

            if (!MapStationIntegration.IsAvailable)
            {
                return true;
            }

            if (!MapStationIntegration.TryGetStage(stageId, out MapStationStageInfo stage))
            {
                return false;
            }

            string brcmapPath;
            if (!brcMapPathByStageId.TryGetValue(stageId, out brcmapPath))
            {
                brcmapPath = CurrentMapFileResolver.FindBrcMap(stage);
                brcMapPathByStageId[stageId] = brcmapPath;
            }
            if (string.IsNullOrEmpty(brcmapPath))
            {
                Logger.LogWarning($"Couldn't find the .brcmap for MapStation stage '{stage.InternalName}' ({stage.DisplayName}).");
                lastStageId = stageId;
                musicPlayer.StopMusic();
                return true;
            }

            string mapDirectory = Path.GetDirectoryName(brcmapPath);
            string mapName = Path.GetFileNameWithoutExtension(brcmapPath);
            string metadataPath = Path.Combine(mapDirectory, mapName + ".json");

            if (!File.Exists(metadataPath))
            {
                metadataPath = Path.Combine(mapDirectory, mapName + ".music.json");
            }

            if (!File.Exists(metadataPath))
            {
                Logger.LogDebug($"No music metadata found for '{Path.GetFileName(brcmapPath)}'.");
                lastStageId = stageId;
                musicPlayer.StopMusic();
                return true;
            }

            if (!MusicMetadataLoader.TryLoad(metadataPath, out MusicMetadata metadata, out string error))
            {
                Logger.LogWarning(error);
                lastStageId = stageId;
                musicPlayer.StopMusic();
                return true;
            }

            lastStageId = stageId;
            StartCoroutine(musicPlayer.LoadAndPlay(metadataPath, metadata, raceAlreadyStarted, () =>
            {
                if (lastStageId == stageId)
                    lastStageId = int.MinValue;
            }));
            Logger.LogDebug($"Loading music for MapStation stage '{stage.DisplayName}' from '{metadataPath}'.");
            return true;
        }
    }
}
