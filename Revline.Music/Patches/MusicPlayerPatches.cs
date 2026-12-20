using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
using Reptile;

namespace Revline.Music.Patches
{
    [HarmonyPatch]
    internal static class MusicPlayerPlaybackPatches
    {
        private static IEnumerable<MethodBase> TargetMethods()
        {
            foreach (MethodInfo method in AccessTools.GetDeclaredMethods(typeof(MusicPlayer)))
            {
                if (method.Name == nameof(MusicPlayer.Play) ||
                    method.Name == nameof(MusicPlayer.PlayFrom) ||
                    method.Name == nameof(MusicPlayer.PlayNext))
                {
                    yield return method;
                }
            }
        }

        private static bool Prefix()
        {
            return !LoopingMusicPlayer.ShouldSuppressVanillaMusic;
        }
    }
}

namespace Revline.Music.Patches
{
    [HarmonyPatch(typeof(MusicPlayer), "Update")]
    internal static class MusicPlayerUpdatePatch
    {
        private static bool Prefix(MusicPlayer __instance)
        {
            return LoopingMusicPlayer.HandleVanillaMusicPlayerUpdate(__instance);
        }
    }
}
