using HarmonyLib;
using Reptile.Phone;
using System;
using UnityEngine;

namespace Revline.Plugin.Patches
{
    [HarmonyPatch(typeof(Phone), nameof(Phone.PhoneUpdate))]
    internal static class RevlinePhoneUpdatePatch
    {
        private static int _lastFrame = -1;
        private static Phone _lastPhone;

        private static bool Prefix(Phone __instance)
        {
            if (!RevlineSpawnCarApp.IsInCarJackCar())
                return true;
            var app = __instance?.m_CurrentApp;
            var appNamespace = app?.GetType().Namespace;
            if (appNamespace == null || !appNamespace.StartsWith("Revline.Plugin", StringComparison.Ordinal))
                return true;
            if (ReferenceEquals(_lastPhone, __instance) && _lastFrame == Time.frameCount)
                return false;
            _lastPhone = __instance;
            _lastFrame = Time.frameCount;
            return true;
        }
    }
}
