using Reptile;
using Revline.Common;
using System.Collections.Generic;
using UnityEngine;

namespace Revline.Plugin
{
    internal static class GraffitiVisibilityManager
    {
        private static bool? _lastMarkersHidden;
        private static readonly List<CanvasGroup> KartHudGroups = new List<CanvasGroup>();
        private static GameplayUI _kartHudUi;
        private static bool _kartHudShown;

        internal static bool MarkersHidden { get; private set; }

        public static void Update()
        {
            var raceSessionActive = PluginCarConfig.IsRaceSessionActive();
            var onlineRaceManager = Revline.AllCityNetwork.OnlineRaceManager.Instance;
            var canInteract = !raceSessionActive && (onlineRaceManager == null || !onlineRaceManager.InAnyLobby || onlineRaceManager.LeavingLobby) && !CarSpeedometerHud.DebugItemMenuVisible;
            CarController.CanInteract = canInteract;
            var world = WorldHandler.instance;
            UpdateKartHud(world, canInteract);

            MarkersHidden = raceSessionActive;
            if (_lastMarkersHidden == raceSessionActive)
                return;

            _lastMarkersHidden = raceSessionActive;
            var register = world != null ? world.SceneObjectsRegister : null;
            if (register == null || register.grafSpots == null)
                return;

            var spots = register.grafSpots;
            for (var index = 0; index < spots.Count; index++)
            {
                var spot = spots[index];
                if (spot == null || spot.marker == null || !spot.saveDataInitialized || spot.inGraffitiMode)
                    continue;
                if (raceSessionActive)
                    spot.ToggleMarker(false);
                else if (!(spot is GraffitiSpotFinisher))
                    spot.ToggleMarker(!spot.ClaimedByPlayableCrew());
            }
        }

        private static void UpdateKartHud(WorldHandler world, bool canInteract)
        {
            var controller = CarController.Instance;
            var player = controller != null && controller.CurrentCar != null && world != null ? world.GetCurrentPlayer() : null;
            var ui = player != null ? player.ui : null;
            var show = canInteract && ui != null;
            if (!show && !_kartHudShown)
                return;

            if (show && _kartHudUi != ui)
            {
                SetKartHudGroups(false);
                _kartHudUi = ui;
                KartHudGroups.Clear();
                AddKartHudGroup(ui.repGroup);
                AddKartHudGroup(ui.contextGraffitiIcon != null ? ui.contextGraffitiIcon.gameObject : null);
                AddKartHudGroup(ui.contextTalkIcon != null ? ui.contextTalkIcon.gameObject : null);
                AddKartHudGroup(ui.contextLabel != null ? ui.contextLabel.gameObject : null);
                AddKartHudGroup(ui.informationLabel != null ? ui.informationLabel.gameObject : null);
                AddKartHudGroup(ui.comboMascotIcon != null ? ui.comboMascotIcon.gameObject : null);
                AddKartHudGroup(ui.comboMascotLabel != null ? ui.comboMascotLabel.gameObject : null);
            }

            _kartHudShown = show;
            SetKartHudGroups(show);
        }

        private static void AddKartHudGroup(GameObject target)
        {
            if (target == null)
                return;
            var group = target.GetComponent<CanvasGroup>();
            if (group == null)
                group = target.AddComponent<CanvasGroup>();
            KartHudGroups.Add(group);
        }

        private static void SetKartHudGroups(bool show)
        {
            for (var index = 0; index < KartHudGroups.Count; index++)
            {
                var group = KartHudGroups[index];
                if (group != null && group.ignoreParentGroups != show)
                    group.ignoreParentGroups = show;
            }
        }
    }
}
