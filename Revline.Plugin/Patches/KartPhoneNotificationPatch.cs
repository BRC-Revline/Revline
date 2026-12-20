using HarmonyLib;
using Reptile.Phone;
using Revline.Common;
using System.Collections;
using UnityEngine;

namespace Revline.Plugin.Patches
{
    [HarmonyPatch(typeof(Phone), "OpenNotification")]
    internal static class KartPhoneNotificationPatch
    {
        private static bool Prefix(Phone __instance, ref IEnumerator __result)
        {
            var controller = CarController.Instance;
            if (controller == null || controller.CurrentCar == null || CarController.AllowPhoneInCar || __instance.activeNotifications.Count == 0)
                return true;
            __result = OpenInKart(__instance);
            return false;
        }

        private static IEnumerator OpenInKart(Phone phone)
        {
            var info = phone.activeNotifications.Peek();
            var appType = info.notification.GetAppType();
            phone.PopNotification();
            if (!RevlineRaceMenuApp.OpenFromNotification(appType))
                yield break;
            yield return new WaitUntil(() => phone.state == Phone.PhoneState.ON);
            if (phone.m_CurrentApp != null && phone.m_CurrentApp.GetType() == appType)
                phone.m_CurrentApp.OpenContent(info.unlockable, false);
        }
    }
}
