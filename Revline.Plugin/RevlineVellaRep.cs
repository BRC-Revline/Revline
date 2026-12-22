using HarmonyLib;
using Reptile;
using Revline.Common;
using Revline.Revette;

namespace Revline.Plugin
{
    [HarmonyPatch]
    internal static class RevlineVellaRep
    {
        private static bool inVella;

        internal static bool InVella => inVella;

        internal static int ChallengeRep => PlayerData.Instance != null ? PlayerData.Instance.Rep : 0;

        internal static int GraffitiRep
        {
            get
            {
                var saveManager = Core.Instance != null ? Core.Instance.SaveManager : null;
                var progress = saveManager != null && saveManager.CurrentSaveSlot != null ? saveManager.CurrentSaveSlot.GetCurrentStageProgress() : null;
                return progress != null ? progress.reputation : 0;
            }
        }

        private static VellaCityRepDisplay Mode => CarController.Config != null ? CarController.Config.VellaCityRepDisplay : VellaCityRepDisplay.ShowTotalREP;

        internal static int DisplayRep(int graffitiRep)
        {
            switch (Mode)
            {
                case VellaCityRepDisplay.ShowChallengeREP:
                    return ChallengeRep;
                case VellaCityRepDisplay.ShowGraffitiREP:
                    return graffitiRep;
                default:
                    return ChallengeRep + graffitiRep;
            }
        }

        private static int DisplayTotal(int graffitiTotal)
        {
            switch (Mode)
            {
                case VellaCityRepDisplay.ShowChallengeREP:
                    return RevlineChallenges.MaxRep;
                case VellaCityRepDisplay.ShowGraffitiREP:
                    return graffitiTotal;
                default:
                    return RevlineChallenges.MaxRep + graffitiTotal;
            }
        }

        private static bool PhoneOn(Player player)
        {
            return player.phone != null && player.phone.state == Reptile.Phone.Phone.PhoneState.ON;
        }

        internal static void Refresh()
        {
            var data = PlayerData.Instance;
            if (!inVella || data == null || WorldHandler.instance == null)
                return;
            var total = WorldHandler.instance.totalREPInCurrentStage;
            if (total <= 0)
                return;
            var rep = GraffitiRep;
            if (data.SetVellaGraffiti(rep, total))
                data.SaveIfDirty();
            if (rep >= total && RevetteManager.PitStopUnlocked && !RevetteManager.VellaIntroPending)
                RevlineChallenges.Complete(RevlineChallenges.MarkYourTerritory);
        }

        [HarmonyPrefix]
        [HarmonyPatch(typeof(Player), "InitUIDisplay")]
        private static void InitUIDisplay_Prefix()
        {
            inVella = Utility.GetCurrentStage() == RevetteManager.PitStopStage;
        }

        [HarmonyPostfix]
        [HarmonyPatch(typeof(Player), "InitUIDisplay")]
        private static void InitUIDisplay_Postfix()
        {
            Refresh();
        }

        [HarmonyPostfix]
        [HarmonyPatch(typeof(StageProgress), nameof(StageProgress.AddRep))]
        private static void AddRep_Postfix()
        {
            Refresh();
            var player = inVella && WorldHandler.instance != null ? WorldHandler.instance.GetCurrentPlayer() : null;
            if (player != null && PhoneOn(player))
                player.SetRepLabel(player.rep);
        }

        [HarmonyPrefix]
        [HarmonyPatch(typeof(Player), "SetRepLabel")]
        private static void SetRepLabel_Prefix(Player __instance, ref float __0)
        {
            if (!inVella || __instance.isAI)
                return;
            if (PhoneOn(__instance))
                __0 = GraffitiRep;
            var mode = Mode;
            if (mode == VellaCityRepDisplay.ShowChallengeREP)
                __0 = ChallengeRep;
            else if (mode == VellaCityRepDisplay.ShowTotalREP)
                __0 += ChallengeRep;
        }

        [HarmonyPostfix]
        [HarmonyPatch(typeof(PauseMenu), "RefreshCurrentRepText")]
        private static void RefreshCurrentRepText_Postfix(PauseMenu __instance, StageProgress __0)
        {
            Refresh();
            if (!inVella || __0 == null || Mode == VellaCityRepDisplay.ShowGraffitiREP || __instance.currentRepText == null)
                return;
            var graffitiTotal = WorldHandler.instance != null ? WorldHandler.instance.totalREPInCurrentStage : 0;
            __instance.currentRepText.text = string.Format(__instance.currentCulture, "{0:000}/{1:000}", DisplayRep(__0.reputation), DisplayTotal(graffitiTotal));
        }
    }
}
