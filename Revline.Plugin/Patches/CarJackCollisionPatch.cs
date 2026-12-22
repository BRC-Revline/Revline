using System;
using System.Collections.Generic;
using System.Reflection;
using BepInEx.Bootstrap;
using HarmonyLib;
using Revline.Common;
using UnityEngine;

namespace Revline.Plugin.Patches
{
    [HarmonyPatch]
    internal static class CarJackCollisionPatch
    {
        private const string CarJackPluginGuid = "CarJack.Plugin";
        private static Type _carJackCarType;
        private static readonly List<Entry> RevlineCars = new List<Entry>();
        private static readonly List<Entry> CarJackCars = new List<Entry>();

        private struct Entry
        {
            public Component Car;
            public Collider[] Colliders;
        }

        private static bool Prepare()
        {
            if (!Chainloader.PluginInfos.ContainsKey(CarJackPluginGuid))
                return false;
            _carJackCarType = AccessTools.TypeByName("CarJack.Common.DrivableCar");
            return _carJackCarType != null;
        }

        private static IEnumerable<MethodBase> TargetMethods()
        {
            yield return AccessTools.Method(_carJackCarType, "Awake");
            yield return AccessTools.Method(typeof(DrivableCar), "Awake");
        }

        private static void Postfix(Component __instance)
        {
            if (__instance is DrivableCar)
                Register(__instance, RevlineCars, CarJackCars);
            else if (__instance.GetComponent<DrivableCar>() == null)
                Register(__instance, CarJackCars, RevlineCars);
        }

        private static void Register(Component car, List<Entry> own, List<Entry> other)
        {
            var colliders = car.GetComponentsInChildren<Collider>(true);
            if (colliders.Length == 0)
                return;
            own.RemoveAll(entry => entry.Car == null);
            other.RemoveAll(entry => entry.Car == null);
            foreach (var entry in other)
            {
                foreach (var collider in colliders)
                {
                    if (collider == null)
                        continue;
                    foreach (var otherCollider in entry.Colliders)
                    {
                        if (otherCollider != null)
                            Physics.IgnoreCollision(collider, otherCollider, true);
                    }
                }
            }
            own.Add(new Entry { Car = car, Colliders = colliders });
        }
    }
}
