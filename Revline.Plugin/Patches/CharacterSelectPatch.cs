using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Text;
using System.Threading.Tasks;
using Revline.Common;
using HarmonyLib;
using Reptile;

namespace Revline.Plugin.Patches
{
    [HarmonyPatch(typeof(CharacterSelect))]
    internal static class CharacterSelectPatch
    {
        [HarmonyPrefix]
        [HarmonyPatch("Init")]
        private static void Init_Prefix(Player p, CharacterSelect __instance)
        {
            if (p.isAI) return;
            var carController = CarController.Instance;
            if (carController.CurrentCar == null) return;
            carController.ExitCar();
        }

        private static readonly Guid RevetteGuid = new Guid("3865fdf1-c4d3-4f9b-81b6-ae865ddd6e11");
        private static readonly Guid EvilRevetteGuid = new Guid("c14f3ca2-29ec-4ca8-b880-03c9412559e4");
        private static MethodInfo getCharacterData;
        private static bool crewBoomLookedUp;

        [HarmonyPrefix]
        [HarmonyPatch("PopulateListOfSelectableCharacters")]
        private static void PopulateListOfSelectableCharacters_Prefix()
        {
            var data = PlayerData.Instance;
            var developerMode = CarController.Config != null && CarController.Config.DeveloperMode && RevlineKartUnlocks.IsContributor;
            SetUnlocked(RevetteGuid, developerMode || (data != null && data.RevetteUnlocked));
            SetUnlocked(EvilRevetteGuid, developerMode || (data != null && data.EvilRevetteUnlocked));
        }

        private static void SetUnlocked(Guid guid, bool unlocked)
        {
            if (!crewBoomLookedUp)
            {
                crewBoomLookedUp = true;
                foreach (var assembly in AppDomain.CurrentDomain.GetAssemblies())
                {
                    var saveSlots = assembly.GetType("CrewBoom.CharacterSaveSlots", false);
                    if (saveSlots == null)
                        continue;
                    getCharacterData = saveSlots.GetMethod("GetCharacterData", BindingFlags.Static | BindingFlags.Public);
                    break;
                }
            }
            if (getCharacterData == null)
                return;
            var args = new object[] { guid, null };
            if (!(bool)getCharacterData.Invoke(null, args))
                return;
            var progress = args[1] as CharacterProgress;
            if (progress != null)
                progress.unlocked = unlocked;
        }
    }
}
