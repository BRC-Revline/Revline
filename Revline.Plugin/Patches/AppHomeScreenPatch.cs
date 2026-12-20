using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using Revline.Common;
using HarmonyLib;
using Reptile;
using Reptile.Phone;

namespace Revline.Plugin.Patches
{
    [HarmonyPatch(typeof(AppHomeScreen))]
    internal static class AppHomeScreenPatch
    {
        [HarmonyPrefix]
        [HarmonyPatch(nameof(AppHomeScreen.OnPressRight))]
        private static bool OnPressRight_Prefix(AppHomeScreen __instance)
        {
            var selectedApp = __instance.m_ScrollView.SelectedButtton as HomescreenButton;
            if (selectedApp != null && selectedApp.AssignedApp != null && selectedApp.AssignedApp.AppName == nameof(RevlineApp) && !RevlineApp.Unlocked)
            {
                __instance.m_AudioManager.PlaySfxGameplay(SfxCollectionID.MenuSfx, AudioClipID.ui_phoneBack);
                Core.Instance.UIManager.ShowNotification(RevlineApp.LockedMessage);
                return false;
            }
            if (CarController.Instance == null) return true;
            var inVehicle = CarController.Instance.CurrentCar != null;
            if (!inVehicle) return true;
            var appToOpen = __instance.m_ScrollView.SelectedButtton as HomescreenButton;
            if (appToOpen.AssignedApp.appType != Reptile.HomeScreenApp.HomeScreenAppType.CAMERA) return true;
            __instance.m_AudioManager.PlaySfxGameplay(SfxCollectionID.PhoneSfx, AudioClipID.FlipPhone_Back);
            return false;
        }
    }
}
