using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using HarmonyLib;
using Reptile;
using Reptile.Phone;
using Revline.Common;
using Revline.UnlockedToolbox;
using UnityEngine;
using UnityEngine.Networking;

namespace Revline.Music
{
    internal sealed class RevlineMusicTrack : MusicTrack
    {
        public UnlockableSaveData SaveData;
        public string FilePath;
        public bool Mixtape;
        public bool Loading;
    }

    internal static class RevlineMusicLibrary
    {
        private const int MusicUnlockSfxCollection = 23;
        private const int MusicUnlockSfxClip = 371;

        private struct Definition
        {
            public RevlineMusicTrackId Id;
            public string Uid;
            public string File;
            public string Title;
            public string Artist;
            public bool Mixtape;

            public Definition(RevlineMusicTrackId id, string uid, string file, string title, string artist, bool mixtape = false)
            {
                Id = id;
                Uid = uid;
                File = file;
                Title = title;
                Artist = artist;
                Mixtape = mixtape;
            }
        }

        private static readonly Definition[] Definitions =
        {
            new Definition(RevlineMusicTrackId.SlipstreamShuffleMixtape, "revline.music.slipstreamshuffle", "Chapter 6 Mixtape.ogg", "Slipstream Shuffle Mixtape", "DJ Cyber", true),
            new Definition(RevlineMusicTrackId.Spectrum, "revline.music.spectrum", "wev, scruz - SPECTRUM.ogg", "SPECTRUM", "wev"),
            new Definition(RevlineMusicTrackId.ShePickedMeUp, "revline.music.shepickedmeup", "alex andre - she picked me up and put me in her pocket (feat shalfi and VI6NNA).ogg", "<size=80%>she picked me up and put me in her pocket</size>", "<size=80%>Alex Andre ft.\nshalfi & VI6NNA</size>"),
            new Definition(RevlineMusicTrackId.Whoa, "revline.music.whoa", "alex andre, britta raci - whoa.ogg", "whoa", "Alex Andre\n& Britta Raci"),
            new Definition(RevlineMusicTrackId.BrakeCheck, "revline.music.brakecheck", "SAM WAITIN - BRAKE CHECK.ogg", "BRAKE CHECK", "SAM WAITIN"),
            new Definition(RevlineMusicTrackId.Aeropolis, "revline.music.aeropolis", "System ST91 - Aeropolis.ogg", "Aeropolis", "System ST91"),
            new Definition(RevlineMusicTrackId.GetWThis, "revline.music.getwthis", "wev - GET W THIS.ogg", "GET W THIS", "wev"),
            new Definition(RevlineMusicTrackId.Flow, "revline.music.flow", "SAM WAITIN - FLOW.ogg", "FLOW", "SAM WAITIN")
        };

        private static readonly RevlineMusicTrack[] Tracks = new RevlineMusicTrack[Definitions.Length];
        private static readonly List<AUnlockable> CombinedBuffer = new List<AUnlockable>();
        private static MonoBehaviour _runner;
        private static AUnlockable[] _sourceUnlockables;
        private static AUnlockable[] _combinedUnlockables;
        private static int _loadedVersion;
        private static int _combinedVersion = -1;
        private static bool _autoPlayMixtape;

        private static bool DeveloperMode => CarController.Config != null && CarController.Config.DeveloperMode;
        private static bool VellaCityUnlocked => PlayerData.Instance != null && PlayerData.Instance.RevettePitStopUnlocked;

        internal static void Initialize(MonoBehaviour runner)
        {
            _runner = runner;
            string directory = Path.Combine(Path.GetDirectoryName(Assembly.GetExecutingAssembly().Location), "music", "mixtape");
            for (int i = 0; i < Definitions.Length; i++)
            {
                Definition definition = Definitions[i];
                RevlineMusicTrack track = ScriptableObject.CreateInstance<RevlineMusicTrack>();
                track.name = definition.Uid;
                track.hideFlags = HideFlags.DontUnloadUnusedAsset;
                track.Uid = definition.Uid;
                track.Title = definition.Title;
                track.Artist = definition.Artist;
                track.Mixtape = definition.Mixtape;
                track.isRepeatable = definition.Mixtape;
                track.FilePath = Path.Combine(directory, definition.File);
                track.SaveData = new UnlockableSaveData(definition.Uid);
                Tracks[i] = track;
                LoadTrack(track);
            }

            StageManager.OnStagePostInitialization += OnStagePostInitialization;
        }

        internal static void Shutdown()
        {
            StageManager.OnStagePostInitialization -= OnStagePostInitialization;
        }

        internal static RevlineMusicTrack GetTrack(RevlineMusicTrackId id)
        {
            for (int i = 0; i < Definitions.Length; i++)
            {
                if (Definitions[i].Id == id)
                {
                    return Tracks[i];
                }
            }

            return null;
        }

        internal static bool IsCollected(RevlineMusicTrack track)
        {
            return PlayerData.Instance != null && (PlayerData.Instance.IsMusicUnlocked(track.Uid) || (track.Mixtape && VellaCityUnlocked));
        }

        internal static bool IsUnlocked(RevlineMusicTrack track)
        {
            return (DeveloperMode && RevlineKartUnlocks.IsContributor) || IsCollected(track);
        }

        internal static UnlockableSaveData GetSaveData(RevlineMusicTrack track)
        {
            track.SaveData.IsUnlocked = IsUnlocked(track);
            track.SaveData.HasSeen = PlayerData.Instance != null && PlayerData.Instance.HasSeenMusic(track.Uid);
            return track.SaveData;
        }

        internal static void Unlock(RevlineMusicTrack track)
        {
            if (PlayerData.Instance != null && !PlayerData.Instance.IsMusicUnlocked(track.Uid))
            {
                PlayerData.Instance.UnlockMusic(track.Uid);
                PlayerData.Instance.Save();
            }

            LoadTrack(track);
        }

        internal static void MarkSeen(RevlineMusicTrack track)
        {
            if (PlayerData.Instance == null)
            {
                return;
            }

            PlayerData.Instance.SetMusicSeen(track.Uid, true);
            PlayerData.Instance.SaveIfDirty();
        }

        internal static void SetAutoPlayMixtape(bool enabled)
        {
            _autoPlayMixtape = enabled;
            RestoreRepeatable();
        }

        internal static MusicTrack GetAutoPlayMixtape()
        {
            if (!_autoPlayMixtape || !VellaCityUnlocked)
            {
                return null;
            }

            for (int i = 0; i < Tracks.Length; i++)
            {
                RevlineMusicTrack track = Tracks[i];
                if (track != null && track.Mixtape && track.AudioClip != null && IsUnlocked(track))
                {
                    return track;
                }
            }

            return null;
        }

        /*
        internal static bool ShouldPlayChapterMixtapeNext(MusicTrack currentTrack)
        {
            RevlineMusicTrack track = currentTrack as RevlineMusicTrack;
            return _autoPlayMixtape && track != null && track.Mixtape;
        }
        */

        internal static void MoveToFront(List<MusicTrack> musicTracks)
        {
            if (musicTracks == null)
            {
                return;
            }

            for (int i = Tracks.Length - 1; i >= 0; i--)
            {
                if (Tracks[i] != null && musicTracks.Remove(Tracks[i]))
                {
                    musicTracks.Insert(0, Tracks[i]);
                }
            }
        }

        internal static void RestoreRepeatable()
        {
            for (int i = 0; i < Tracks.Length; i++)
            {
                RevlineMusicTrack track = Tracks[i];
                if (track != null)
                {
                    track.isRepeatable = track.Mixtape;
                }
            }
        }

        internal static bool IsLibraryClip(AudioClip clip)
        {
            if (clip == null)
            {
                return false;
            }

            for (int i = 0; i < Tracks.Length; i++)
            {
                if (Tracks[i] != null && Tracks[i].AudioClip == clip)
                {
                    return true;
                }
            }

            return false;
        }

        internal static AUnlockable[] GetUnlockables(App app, AUnlockable[] source)
        {
            if (!(app is AppMusicPlayer) || source == null || Tracks[0] == null)
            {
                return source;
            }

            for (int i = 0; i < Tracks.Length; i++)
            {
                if (Tracks[i].AudioClip == null && IsUnlocked(Tracks[i]))
                {
                    LoadTrack(Tracks[i]);
                }
            }

            if (source != _sourceUnlockables || _combinedVersion != _loadedVersion)
            {
                CombinedBuffer.Clear();
                CombinedBuffer.AddRange(source);
                for (int i = 0; i < Tracks.Length; i++)
                {
                    if (Tracks[i].AudioClip != null)
                    {
                        CombinedBuffer.Add(Tracks[i]);
                    }
                }

                _sourceUnlockables = source;
                _combinedUnlockables = CombinedBuffer.ToArray();
                _combinedVersion = _loadedVersion;
            }

            return _combinedUnlockables;
        }

        internal static void LoadTrack(RevlineMusicTrack track)
        {
            if (_runner == null || track.AudioClip != null || track.Loading)
            {
                return;
            }

            if (!File.Exists(track.FilePath))
            {
                Plugin.LogSource.LogWarning($"Revline music file not found: '{track.FilePath}'.");
                return;
            }

            track.Loading = true;
            _runner.StartCoroutine(Load(track));
        }

        internal static void Collect(RevlineMusicTrack track, Vector3 position)
        {
            Core core = Core.Instance;
            Player player = WorldHandler.instance != null ? WorldHandler.instance.GetCurrentPlayer() : null;
            if (core == null || player == null)
            {
                return;
            }

            CarController controller = CarController.Instance;
            if ((controller == null || controller.CurrentCar == null) && player.gameObject.activeInHierarchy)
            {
                Pickup.ApplyPickupType(core.SaveManager, core.AudioManager, core.Platform.User, player, track, Pickup.PickUpType.MUSIC_UNLOCKABLE, position, null);
                return;
            }

            Unlock(track);
            try
            {
                AppMusicPlayer app = player.phone != null ? player.phone.GetAppInstance<AppMusicPlayer>() : null;
                if (app != null)
                {
                    app.PushNotification(track.Title, track);
                }
            }
            catch (Exception exception)
            {
                Plugin.LogSource.LogWarning($"Could not show the music unlock notification: {exception.Message}");
            }

            RefreshMusicQueue();
            core.AudioManager.PlaySfxGameplay((SfxCollectionID)MusicUnlockSfxCollection, (AudioClipID)MusicUnlockSfxClip, 0f);
        }

        private static IEnumerator Load(RevlineMusicTrack track)
        {
            using (UnityWebRequest request = UnityWebRequestMultimedia.GetAudioClip(new Uri(track.FilePath).AbsoluteUri, AudioType.OGGVORBIS))
            {
                DownloadHandlerAudioClip handler = request.downloadHandler as DownloadHandlerAudioClip;
                if (handler != null)
                {
                    handler.streamAudio = true;
                }

                yield return request.SendWebRequest();

                if (request.result != UnityWebRequest.Result.Success)
                {
                    Plugin.LogSource.LogWarning($"Could not load '{track.FilePath}': {request.error}");
                    track.Loading = false;
                    yield break;
                }

                AudioClip clip = DownloadHandlerAudioClip.GetContent(request);
                if (clip == null)
                {
                    track.Loading = false;
                    yield break;
                }

                clip.name = track.Title;
                clip.hideFlags = HideFlags.DontUnloadUnusedAsset;
                clip.LoadAudioData();
                while (clip.loadState == AudioDataLoadState.Loading)
                {
                    yield return null;
                }

                if (clip.loadState == AudioDataLoadState.Failed)
                {
                    Plugin.LogSource.LogWarning($"Unity could not finish loading '{track.FilePath}'.");
                    UnityEngine.Object.Destroy(clip);
                    track.Loading = false;
                    yield break;
                }

                track.AudioClip = clip;
                track.Loading = false;
                _loadedVersion++;
            }

            if (IsUnlocked(track))
            {
                RefreshMusicQueue();
            }
        }

        private static void RefreshMusicQueue()
        {
            Core core = Core.Instance;
            Player player = WorldHandler.instance != null ? WorldHandler.instance.GetCurrentPlayer() : null;
            if (core == null || player == null || player.phone == null)
            {
                return;
            }

            AppMusicPlayer app = player.phone.GetAppInstance<AppMusicPlayer>();
            IMusicPlayer musicPlayer = app != null ? app.GameMusicPlayer : null;
            if (musicPlayer == null || musicPlayer.AmountOfTracks <= 0)
            {
                return;
            }

            MethodInfo refresh = AccessTools.Method(musicPlayer.GetType(), "RefreshMusicQueueForStage");
            if (refresh == null)
            {
                return;
            }

            MusicTrack currentTrack = musicPlayer.GetMusicTrack(musicPlayer.CurrentTrackIndex);
            refresh.Invoke(musicPlayer, new object[] { core.chapterMusic, currentTrack, core.BaseModule.CurrentStage });
            app.OnAppRefresh();
        }

        private static void OnStagePostInitialization()
        {
            RevlineMusicCollectable[] collectables = UnityEngine.Object.FindObjectsOfType<RevlineMusicCollectable>(true);
            for (int i = 0; i < collectables.Length; i++)
            {
                RevlineMusicCollectable collectable = collectables[i];
                if (collectable.GetComponent<RevlineMusicCollectableRuntime>() == null)
                {
                    collectable.gameObject.AddComponent<RevlineMusicCollectableRuntime>().Initialize(collectable);
                }
            }
        }
    }
}
