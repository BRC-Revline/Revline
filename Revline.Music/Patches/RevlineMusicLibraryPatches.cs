using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
using Reptile;
using Reptile.Phone;

namespace Revline.Music.Patches
{
    [HarmonyPatch]
    internal static class RevlineMusicLibraryPatches
    {
        [HarmonyPostfix]
        [HarmonyPatch(typeof(App), nameof(App.Unlockables), MethodType.Getter)]
        private static void Unlockables_Postfix(App __instance, ref AUnlockable[] __result)
        {
            __result = RevlineMusicLibrary.GetUnlockables(__instance, __result);
        }

        [HarmonyPrefix]
        [HarmonyPatch(typeof(AUser), nameof(AUser.GetUnlockableSaveDataFor))]
        private static bool GetUnlockableSaveDataFor_Prefix(AUnlockable __0, ref UnlockableSaveData __result)
        {
            RevlineMusicTrack track = __0 as RevlineMusicTrack;
            if (track == null)
            {
                return true;
            }

            __result = RevlineMusicLibrary.GetSaveData(track);
            return false;
        }

        [HarmonyPrefix]
        [HarmonyPatch(typeof(MusicPlayerData), nameof(MusicPlayerData.Dispose))]
        private static bool Dispose_Prefix(MusicPlayerData __instance)
        {
            if (!RevlineMusicLibrary.IsLibraryClip(__instance.audioClip))
            {
                return true;
            }

            MusicPlayer musicPlayer = Core.Instance != null && Core.Instance.AudioManager != null ? Core.Instance.AudioManager.MusicPlayer as MusicPlayer : null;
            if (musicPlayer != null && musicPlayer.audioSource != null && musicPlayer.audioSource.clip == __instance.audioClip)
            {
                musicPlayer.audioSource.Stop();
            }

            return false;
        }

        [HarmonyPostfix]
        [HarmonyPatch(typeof(Pickup), nameof(Pickup.UnlockPickupUnlockable))]
        private static void UnlockPickupUnlockable_Postfix(AUnlockable __2)
        {
            RevlineMusicTrack track = __2 as RevlineMusicTrack;
            if (track != null)
            {
                RevlineMusicLibrary.Unlock(track);
            }
        }

        [HarmonyPostfix]
        [HarmonyPatch(typeof(AppMusicPlayer), nameof(AppMusicPlayer.PlaySong))]
        private static void PlaySong_Postfix(AppMusicPlayer __instance, int __0)
        {
            RevlineMusicTrack track = __instance.GetMusicTrack(__0) as RevlineMusicTrack;
            if (track != null)
            {
                RevlineMusicLibrary.MarkSeen(track);
            }
        }
    }

    [HarmonyPatch]
    internal static class RevlineMusicQueuePatch
    {
        private static bool Prepare()
        {
            return TargetMethod() != null;
        }

        private static MethodBase TargetMethod()
        {
            return AccessTools.Method(typeof(MusicPlayer), "RefreshMusicQueueForStage");
        }

        private static void Postfix()
        {
            RevlineMusicLibrary.RestoreRepeatable();
        }
    }

    [HarmonyPatch]
    internal static class RevlineMusicLoadPatch
    {
        private static bool Prepare()
        {
            return TargetMethod() != null;
        }

        private static MethodBase TargetMethod()
        {
            return AccessTools.Method(typeof(MusicPlayerBuffer), "LoadMusicPlayerData");
        }

        private static bool Prefix(MusicPlayerData __0)
        {
            if (__0 == null || !RevlineMusicLibrary.IsLibraryClip(__0.AudioClip))
            {
                return true;
            }

            __0.FinishedLoading();
            return false;
        }
    }

    [HarmonyPatch]
    internal static class RevlineMusicOrderPatch
    {
        private static bool Prepare()
        {
            return TargetMethod() != null;
        }

        private static MethodBase TargetMethod()
        {
            return AccessTools.Method(typeof(MusicTrackQueue), "UpdateMusicQueueForStage");
        }

        private static void Prefix(ref MusicTrack __0, List<MusicTrack> ___currentMusicTracks)
        {
            if (___currentMusicTracks == null || ___currentMusicTracks.Count == 0)
            {
                return;
            }

            if (__0 == null || !___currentMusicTracks.Contains(__0))
            {
                __0 = ___currentMusicTracks[0];
            }

            RevlineMusicLibrary.MoveToFront(___currentMusicTracks);
        }
    }

    [HarmonyPatch]
    internal static class RevlineMixtapeAutoPlayPatch
    {
        private static bool Prepare()
        {
            return TargetMethod() != null;
        }

        private static MethodBase TargetMethod()
        {
            return AccessTools.Method(typeof(StageManager), "GetCurrentNonChapterTrackToPlay");
        }

        private static void Postfix(StageManager __instance, int __0, ref int __1, ref MusicTrack __result)
        {
            MusicTrack mixtape = RevlineMusicLibrary.GetAutoPlayMixtape();
            if (mixtape == null)
            {
                return;
            }

            if (__result == mixtape)
            {
                __result = null;
            }

            if (__result != null || !RevlineMixtapeStageMusicPatch.ChapterMusicStage)
            {
                return;
            }

            __result = mixtape;
            if (__0 != 0)
            {
                return;
            }

            Traverse baseModule = Traverse.Create(__instance).Field("baseModule");
            if (baseModule.Field<int>("lastPlayingSongOnStageExistInstanceID").Value == mixtape.GetInstanceID())
            {
                __1 = baseModule.Field<int>("lastPlayingSongOnStageExistSamples").Value;
            }
        }
    }

    [HarmonyPatch]
    internal static class RevlineMixtapeStageMusicPatch
    {
        private const int HideoutStageMusic = 5;
        private const int FixedStageMusic = 8;

        internal static bool ChapterMusicStage;

        private static bool Prepare()
        {
            return TargetMethod() != null;
        }

        private static MethodBase TargetMethod()
        {
            return AccessTools.Method(typeof(StageManager), "StartMusicForStage", new[] { typeof(Stage), typeof(int) });
        }

        private static void Prefix(Stage __0)
        {
            ChapterMusicStage = (int)__0 != HideoutStageMusic && (int)__0 != FixedStageMusic;
        }

        private static void Postfix()
        {
            ChapterMusicStage = false;
        }
    }

    /*
    [HarmonyPatch]
    internal static class RevlineMixtapeNextPatch
    {
        private static bool Prepare()
        {
            return TargetMethod() != null;
        }

        private static MethodBase TargetMethod()
        {
            return AccessTools.Method(typeof(MusicPlayer), "AttemptSelectNextTrack");
        }

        private static bool Prefix(MusicPlayer __instance, bool ___isPlayingFromPlaylist)
        {
            IMusicPlayer musicPlayer = __instance;
            if (___isPlayingFromPlaylist || !RevlineMusicLibrary.ShouldPlayChapterMixtapeNext(musicPlayer.GetMusicTrack(musicPlayer.CurrentTrackIndex)))
            {
                return true;
            }

            Core core = Core.Instance;
            if (core == null || core.chapterMusic == null)
            {
                return true;
            }

            MusicTrack chapterMixtape = core.chapterMusic.GetChapterMusic(Story.GetCurrentObjectiveInfo().chapter);
            if (chapterMixtape == null)
            {
                return true;
            }

            for (int i = 0; i < musicPlayer.AmountOfTracks; i++)
            {
                if (musicPlayer.GetMusicTrack(i) == chapterMixtape)
                {
                    musicPlayer.PlayFrom(i, 0);
                    return false;
                }
            }

            return true;
        }
    }
    */
}
