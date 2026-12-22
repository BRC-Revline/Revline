using HarmonyLib;
using Reptile;
using Revline.Common;
using Revline.UnlockedToolbox;
using System.Collections.Generic;
using UnityEngine;

namespace Revline.Plugin.Patches
{
    [HarmonyPatch]
    internal static class KartOnlyComboMascotPatch
    {
        internal static bool ForceComboMascotEnable = false;

        [HarmonyPatch(typeof(ComboMascotSystem), "OnStageInitialized")]
        [HarmonyPostfix]
        private static void InitializeVisibility(ComboMascotSystem __instance)
        {
            var marker = __instance.GetComponent<RevlineKartOnlyMascots>();
            var force = ForceComboMascotEnable || (marker != null && PlayerData.Instance != null && !PlayerData.Instance.IsChallengeCompleted(RevlineChallenges.RoboPostReserves));
            if (force && __instance.comboMascots != null &&
                __instance.door1 != null && !__instance.door1.isActive)
            {
                __instance.door1.MakeActive();
                if (__instance.door2 != null)
                    __instance.door2.MakeActive();
                foreach (var mascot in __instance.comboMascots)
                {
                    if (mascot != null && mascot.transform.parent != null)
                        mascot.transform.parent.gameObject.SetActive(true);
                }
            }

            if (marker == null || !marker.isActiveAndEnabled || __instance.comboMascots == null)
                return;

            var runtime = __instance.GetComponent<KartOnlyMascotRuntime>();
            if (runtime == null)
                __instance.gameObject.AddComponent<KartOnlyMascotRuntime>().Initialize(__instance);
        }

        [HarmonyPatch(typeof(ComboMascot), "OnTriggerEnter")]
        [HarmonyPrefix]
        private static bool PreventOnFootHits(ComboMascot __instance)
        {
            var system = __instance.comboMascotSystem;
            if (system == null)
                return true;

            var marker = system.GetComponent<RevlineKartOnlyMascots>();
            return marker == null || !marker.isActiveAndEnabled;
        }
    }

    internal sealed class KartOnlyMascotRuntime : MonoBehaviour
    {
        private ComboMascotSystem system;
        private readonly List<GameObject> visuals = new List<GameObject>();
        private bool? shown;

        internal void Initialize(ComboMascotSystem mascotSystem)
        {
            system = mascotSystem;
            foreach (var mascot in system.comboMascots)
            {
                if (mascot == null || mascot.anim == null)
                    continue;

                foreach (var renderer in mascot.anim.GetComponentsInChildren<Renderer>(true))
                {
                    if (renderer.gameObject.activeSelf)
                        visuals.Add(renderer.gameObject);
                }
            }

            CarController.OnPlayerEnteredCar += OnEnterCar;
            CarController.OnPlayerExitingCar += OnExitCar;
            OnEnterCar();
        }

        private void OnEnterCar()
        {
            RefreshVisibility();
        }

        private void LateUpdate()
        {
            RefreshVisibility();
        }

        private void RefreshVisibility()
        {
            var controller = CarController.Instance;
            var inKart = controller != null && controller.CurrentCar != null;
            if (!inKart && shown == true)
            {
                OnExitCar();
                return;
            }

            SetShown(inKart);
        }

        private void OnExitCar()
        {
            if (system != null && system.door1 != null && system.door1.isActive &&
                system.state == ComboMascotSystem.State.CHECKING_COMBO)
                system.SetState(ComboMascotSystem.State.STANDBY);

            SetShown(false);
        }

        private void SetShown(bool value)
        {
            if (shown == value)
                return;

            shown = value;
            foreach (var visual in visuals)
            {
                if (visual != null)
                    visual.SetActive(value);
            }
        }

        private void OnDestroy()
        {
            CarController.OnPlayerEnteredCar -= OnEnterCar;
            CarController.OnPlayerExitingCar -= OnExitCar;
        }
    }
}
