#if PLUGIN
using HarmonyLib;
using Revline.Travel.Patches;

namespace Revline.Travel
{
    public static class RevlineTravel
    {
        private static Harmony harmony;

        public static void Initialize()
        {
            if (harmony != null)
                return;
            harmony = new Harmony("transrights.revline.travel");
            harmony.CreateClassProcessor(typeof(RevlineTaxiPatch.ArrivalPatch)).Patch();
            harmony.CreateClassProcessor(typeof(RevlineStageTransitions)).Patch();
            harmony.CreateClassProcessor(typeof(RevlineStageTransitions.ExitPatch)).Patch();
            harmony.CreateClassProcessor(typeof(RevlineVellaBundlePatch)).Patch();
            RevlineTaxiPatch.Initialize();
            RevlineStageTransitions.Initialize();
        }
    }
}
#endif
