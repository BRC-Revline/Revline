using Revline.Common;
using Revline.AllCityNetwork;
using Revline.Common.WhipRemix;
using Reptile;
using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Text;
using System.Threading.Tasks;
using UnityEngine;

namespace Revline.Plugin
{
    public class ItemDebugController : MonoBehaviour
    {
        private enum DebugItem
        {
            Boost,
            USFBoost,
            SuperBoost,
            ProximityMine,
            OilSpill,
            Missile,
            DJVinyl,
            BowlingBomb,
            Shield,
            DJMask,
            SprayPaint,
            Lightning,
            BoomBox
        }

        private const int DebugItemCount = (int)DebugItem.BoomBox + 1;
        private const float ItemSelectionThreshold = 0.6f;
        private const float ItemSelectionReleaseThreshold = 0.3f;
        private bool _itemSelectionLatched;
        private DebugItem _selectedItem;

        private sealed class RuntimeMaterialCleanup : MonoBehaviour
        {
            private readonly List<Material> _materials = new List<Material>();

            public void Track(Material material)
            {
                if (material != null)
                    _materials.Add(material);
            }

            private void OnDestroy()
            {
                for (var i = 0; i < _materials.Count; i++)
                {
                    if (_materials[i] != null)
                        Destroy(_materials[i]);
                }
                _materials.Clear();
            }
        }

        public static ItemDebugController Create()
        {
            var gameObject = new GameObject("Item Debug Controller");
            DontDestroyOnLoad(gameObject);
            return gameObject.AddComponent<ItemDebugController>();
        }

        private void Awake()
        {
            CarController.OnPlayerExitingCar += OnPlayerExitingCar;
        }

        private void OnDestroy()
        {
            CarController.OnPlayerExitingCar -= OnPlayerExitingCar;
        }

        private void OnPlayerExitingCar()
        {
            if (CarController.TimeTrialActive || CarController.OnlineRaceActive)
                return;

            RemoveItems();
        }

        public static void RemoveItems()
        {
            var mines = FindObjectsOfType<ItemProximityMine>();
            for (var i = 0; i < mines.Length; i++)
            {
                if (mines[i] != null)
                    Destroy(mines[i].gameObject);
            }

            var missiles = FindObjectsOfType<ItemMissile>();
            for (var i = 0; i < missiles.Length; i++)
            {
                if (missiles[i] != null)
                    Destroy(missiles[i].gameObject);
            }

            var oilSpills = FindObjectsOfType<ItemOilSpill>();
            for (var i = 0; i < oilSpills.Length; i++)
            {
                if (oilSpills[i] != null)
                    Destroy(oilSpills[i].gameObject);
            }

            ItemVinyl.RemoveAll();
            ItemBowlingBomb.RemoveAll();
            ItemBoomBox.RemoveAll();

            var shields = FindObjectsOfType<ItemShield>();
            for (var i = 0; i < shields.Length; i++)
            {
                if (shields[i] != null)
                    shields[i].Remove();
            }

            var masks = FindObjectsOfType<ItemDJMask>();
            for (var i = 0; i < masks.Length; i++)
            {
                if (masks[i] != null)
                    masks[i].Remove();
            }
        }

        private void Update()
        {
            var itemMenuAllowed = DrivableCar.RevlineContributorDebugOptions;
            if (!itemMenuAllowed && CarSpeedometerHud.DebugItemMenuVisible)
                CarSpeedometerHud.SetDebugItemMenu(false, CarSpeedometerHud.DebugItemMenuName);
            if (CarController.Config == null || !CarController.Config.DeveloperMode)
                return;

            if (itemMenuAllowed && (Input.GetKeyDown(KeyCode.Equals) || Input.GetKeyDown(KeyCode.KeypadPlus)))
            {
                var itemMenuEnabled = !CarSpeedometerHud.DebugItemMenuVisible;
                _itemSelectionLatched = false;
                if (itemMenuEnabled && string.IsNullOrEmpty(CarSpeedometerHud.DebugItemMenuName))
                    _selectedItem = DebugItem.Boost;
                CarSpeedometerHud.SetDebugItemMenu(itemMenuEnabled, _selectedItem.ToString());
            }

            if (CarSpeedometerHud.DebugItemMenuVisible)
            {
                UpdateItemSelection();
                var gameInput = Core.Instance != null ? Core.Instance.GameInput : null;
                if (gameInput != null && gameInput.GetButtonNew(PlayerData.GetControlInput(RevlineControl.HornItem), 0))
                    ActivateSelectedItem();
            }

            /*
            if ((Input.GetKeyDown(KeyCode.Minus) || Input.GetKeyDown(KeyCode.KeypadMinus)) && (CarController.Instance == null || CarController.Instance.CurrentCar == null))
                RevetteMessages.SendDebug();
            */

            if (Input.GetKeyDown(CarController.Config.ReloadBundlesKey))
            {
                var stageManager = Core.Instance.BaseModule.StageManager;
                stageManager.ExitCurrentStage(Reptile.Utility.GetCurrentStage());
                CarAssets.Instance.UnloadAllBundles();
                CarAssets.Instance.LoadBundles();
                CarDatabase.Initialize();
                RecolorManager.UnloadRecolors();
                RecolorManager.LoadRecolors();
            }
            //

#if DEBUG
            if (DrivableCar.RevlineDebugOptions && Input.GetKeyDown(KeyCode.F9))
            {
                var player = WorldHandler.instance.GetCurrentPlayer();
                var carEntry = CarDatabase.PreferredRevKartEntry;
                var carGO = RevlineCarFactory.Instantiate(carEntry);
                var car = carGO.GetComponent<DrivableCar>();

                car.transform.position = player.transform.position;
                car.transform.rotation = player.transform.rotation;

                car.Initialize();
            }

            if (DrivableCar.RevlineDebugOptions && Input.GetKeyDown(KeyCode.F10))
            {
                var currentCar = CarController.Instance.CurrentCar;
                if (currentCar == null) return;
                Destroy(currentCar.gameObject);
            }
#endif
        }

        private void UpdateItemSelection()
        {
            var controller = CarController.Instance;
            var car = controller != null ? controller.CurrentCar : null;
            if (car == null)
                return;

            var keyboardDirection = Input.GetKeyDown(KeyCode.UpArrow) ? -1 : Input.GetKeyDown(KeyCode.DownArrow) ? 1 : 0;
            if (keyboardDirection != 0)
            {
                var keyboardIndex = (int)_selectedItem + keyboardDirection;
                if (keyboardIndex < 0)
                    keyboardIndex = DebugItemCount - 1;
                else if (keyboardIndex >= DebugItemCount)
                    keyboardIndex = 0;
                _selectedItem = (DebugItem)keyboardIndex;
                UpdateItemMenuText();
                return;
            }

            var vertical = car.DebugItemSelectionAxis;
            if (_itemSelectionLatched)
            {
                if (Mathf.Abs(vertical) <= ItemSelectionReleaseThreshold)
                    _itemSelectionLatched = false;
                return;
            }

            if (Mathf.Abs(vertical) < ItemSelectionThreshold)
                return;

            var index = (int)_selectedItem + (vertical > 0f ? -1 : 1);
            if (index < 0)
                index = DebugItemCount - 1;
            else if (index >= DebugItemCount)
                index = 0;

            _selectedItem = (DebugItem)index;
            _itemSelectionLatched = true;
            UpdateItemMenuText();
        }

        private void UpdateItemMenuText()
        {
            CarSpeedometerHud.SetDebugItemMenu(CarSpeedometerHud.DebugItemMenuVisible, _selectedItem.ToString());
        }

        private void ActivateSelectedItem()
        {
            var controller = CarController.Instance;
            var car = controller != null ? controller.CurrentCar : null;
            if (car != null)
            {
                if (ItemVinyl.LocalThrowConsumedThisFrame)
                    return;
                if (ItemVinyl.HasOrbiting(car))
                {
                    NetworkItemPlacement placement;
                    var state = ItemVinyl.Throw(car, ItemVinyl.IsBackwardThrowInputHeld(), out placement);
                    if (state != 0)
                        ItemRouletteHud.BroadcastDebugItemActivation(ItemRouletteHud.DebugVinylItemType, state, placement);
                    return;
                }
            }
            if (car != null && ItemRouletteHud.TryDeactivateDebugDefensiveItem(car))
                return;

            switch (_selectedItem)
            {
                case DebugItem.Boost:
                    if (car != null)
                    {
                        car.TriggerDebugItemBoost();
                        ItemSprayPaint.Cleanse(car);
                        ItemRouletteHud.BroadcastDebugItemActivation(0);
                    }
                    break;
                case DebugItem.USFBoost:
                    if (car != null)
                    {
                        car.TriggerDebugItemUSFBoost();
                        ItemSprayPaint.Cleanse(car);
                        ItemRouletteHud.BroadcastDebugItemActivation(ItemRouletteHud.DebugUSFBoostItemType);
                    }
                    break;
                case DebugItem.SuperBoost:
                    if (car != null)
                    {
                        car.TriggerDebugItemSuperBoost();
                        ItemSprayPaint.Cleanse(car);
                        ItemRouletteHud.BroadcastDebugItemActivation(1);
                    }
                    break;
                case DebugItem.ProximityMine:
                    if (car != null)
                    {
                        var forwardThrow = ItemProximityMine.IsForwardThrowInputHeld();
                        Vector3 position;
                        Quaternion rotation;
                        var hasPose = forwardThrow
                            ? ItemProximityMine.TryGetForwardThrowPose(car, out position, out rotation)
                            : ItemProximityMine.TryGetDropPose(car, out position, out rotation);
                        if (!hasPose)
                            break;
                        var instanceId = ItemRouletteHud.NextDebugNetworkInstanceId();
                        var placement = NetworkItemPlacement.FromPose(position, rotation);
                        if (car.DriverSeat != null)
                            car.DriverSeat.PlayItemThrowAnimation(!forwardThrow);
                        ItemProximityMine.SpawnAtPose(car, ItemRouletteHud.LocalNetworkPlayerId, instanceId, position, rotation, forwardThrow);
                        ItemRouletteHud.BroadcastDebugItemActivation(ItemRouletteHud.DebugProximityMineItemType, instanceId, placement, forwardThrow);
                    }
                    break;
                case DebugItem.OilSpill:
                    if (car != null)
                    {
                        Vector3 position;
                        Quaternion rotation;
                        if (!ItemOilSpill.TryGetDropPose(car, out position, out rotation))
                            break;
                        var instanceId = ItemRouletteHud.NextDebugNetworkInstanceId();
                        var placement = NetworkItemPlacement.FromPose(position, rotation);
                        if (car.DriverSeat != null)
                            car.DriverSeat.PlayItemThrowAnimation(true);
                        ItemOilSpill.SpawnAtPose(car, ItemRouletteHud.LocalNetworkPlayerId, instanceId, position, rotation);
                        ItemRouletteHud.BroadcastDebugItemActivation(2, instanceId, placement);
                    }
                    break;
                case DebugItem.Missile:
                    if (car != null)
                    {
                        Vector3 position;
                        Quaternion rotation;
                        if (!ItemMissile.TryGetSpawnPose(car, out position, out rotation))
                            break;
                        if (car.DriverSeat != null)
                            car.DriverSeat.PlayDJThrowAnimation(false);
                        ItemMissile.SpawnAtPose(car, position, rotation);
                        ItemRouletteHud.BroadcastDebugItemActivation(3, 0, NetworkItemPlacement.FromPose(position, rotation));
                    }
                    break;
                case DebugItem.DJVinyl:
                    if (car != null)
                    {
                        NetworkItemPlacement placement;
                        uint state;
                        if (ItemVinyl.HasOrbiting(car))
                            state = ItemVinyl.Throw(car, ItemVinyl.IsBackwardThrowInputHeld(), out placement);
                        else
                        {
                            state = ItemVinyl.Equip(car, ItemVinyl.DefaultCount);
                            placement = NetworkItemPlacement.None;
                        }
                        if (state != 0)
                            ItemRouletteHud.BroadcastDebugItemActivation(ItemRouletteHud.DebugVinylItemType, state, placement);
                    }
                    break;
                case DebugItem.BowlingBomb:
                    if (car != null)
                    {
                        uint activeInstanceId;
                        if (ItemBowlingBomb.TryDetonateLatest(car, out activeInstanceId))
                        {
                            ItemRouletteHud.BroadcastDebugBowlingBombDetonation(activeInstanceId);
                            break;
                        }

                        var backward = ItemBowlingBomb.IsBackwardThrowInputHeld();
                        Vector3 position;
                        Quaternion rotation;
                        if (!ItemBowlingBomb.TryGetThrowPose(car, backward, out position, out rotation))
                            break;
                        var instanceId = ItemRouletteHud.NextDebugNetworkInstanceId();
                        var placement = NetworkItemPlacement.FromPose(position, rotation);
                        var forwardThrow = !backward;
                        if (car.DriverSeat != null)
                            car.DriverSeat.PlayItemThrowAnimation(backward);
                        ItemBowlingBomb.SpawnAtPose(car, ItemRouletteHud.LocalNetworkPlayerId, instanceId, position, rotation);
                        ItemRouletteHud.BroadcastDebugItemActivation(ItemRouletteHud.DebugBowlingBombItemType, instanceId, placement, forwardThrow);
                    }
                    break;
                case DebugItem.Shield:
                    if (car != null)
                    {
                        ItemShield.Activate(car);
                        ItemRouletteHud.BroadcastDebugItemActivation(5);
                    }
                    break;
                case DebugItem.DJMask:
                    if (car != null)
                    {
                        ItemDJMask.Activate(car);
                        ItemRouletteHud.BroadcastDebugItemActivation(4);
                    }
                    break;
                case DebugItem.SprayPaint:
                    if (car != null)
                    {
                        if (car.DriverSeat != null)
                            car.DriverSeat.PlaySprayUseAnimation();
                        ItemSprayPaint.Activate(car, ItemRouletteHud.LocalNetworkPlayerId);
                        ItemRouletteHud.BroadcastDebugItemActivation(8);
                    }
                    break;
                case DebugItem.Lightning:
                    if (car != null)
                    {
                        ItemLightning.Activate(car, ItemRouletteHud.LocalNetworkPlayerId);
                        ItemRouletteHud.BroadcastDebugItemActivation(ItemRouletteHud.DebugLightningItemType);
                    }
                    break;
                case DebugItem.BoomBox:
                    if (car != null)
                    {
                        var forwardThrow = ItemBoomBox.IsForwardThrowInputHeld();
                        Vector3 position;
                        Quaternion rotation;
                        var hasPose = forwardThrow
                            ? ItemBoomBox.TryGetForwardThrowPose(car, out position, out rotation)
                            : ItemBoomBox.TryGetDropPose(car, out position, out rotation);
                        if (!hasPose)
                            break;
                        var instanceId = ItemRouletteHud.NextDebugNetworkInstanceId();
                        var placement = NetworkItemPlacement.FromPose(position, rotation);
                        if (car.DriverSeat != null)
                            car.DriverSeat.PlayItemThrowAnimation(!forwardThrow);
                        ItemBoomBox.SpawnAtPose(car, ItemRouletteHud.LocalNetworkPlayerId, instanceId, position, rotation, forwardThrow);
                        ItemRouletteHud.BroadcastDebugItemActivation(ItemRouletteHud.DebugBoomBoxItemType, instanceId, placement, forwardThrow);
                    }
                    break;
            }
        }
    }
}
