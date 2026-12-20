using Reptile;
using Revline.AllCityNetwork;
using Revline.Common;
using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;
using UnityEngine.UI;

namespace Revline.Plugin
{
    internal sealed class ItemRouletteHud : MonoBehaviour
    {
        private enum RouletteItem : byte
        {
            Boost,
            SuperBoost,
            OilSpill,
            Missile,
            DJMask,
            Shield,
            BowlingBomb,
            BoomBox,
            Spray,
            Vinyl,
            CyberMine,
            Lightning = 12
        }

        private static readonly RouletteItem[] EnabledItems =
        {
            RouletteItem.Boost,
            RouletteItem.SuperBoost,
            RouletteItem.OilSpill,
            RouletteItem.Missile,
            RouletteItem.DJMask,
            RouletteItem.Shield,
            RouletteItem.CyberMine,
            RouletteItem.Vinyl,
            RouletteItem.BowlingBomb,
            RouletteItem.BoomBox,
            RouletteItem.Lightning,
            RouletteItem.Spray,
        };

        // game/231/RB_Crate.c - itemRollTimer = 90
        // VEH_PHYS_PROC_ITEM_ROLL_FAST_STOP_FRAMES = 70; 90/30 = 3 sec and (90 - 70)/30 = 0.667 sec
        private const float RouletteDuration = 3f;
        private const float FastStopUnlockTime = 20f / 30f;
        private const float IconCycleInterval = 2f / 30f;
        private const float FauxHeadRouletteChance = 0.001f; // someone's gonna see this and think their game is haunted lol
        private const float SelectedBounceDuration = 0.26f;
        private const float SelectedBounceScale = 1.24f;
        private const float PlatePopDuration = 0.14f;
        private const float PlatePopScale = 1.14f;
        private const float PlateDisappearDuration = 0.28f;
        private const float IconSize = 128f;
        private const float ItemPlateSize = 140f;
        private const float ItemSlotCenterY = -120f;
        private const float ItemPlateAngle = -6f;
        private static readonly Vector2 ItemPlateShadowOffset = new Vector2(5f, -6f);
        private const float DefensiveItemDeactivateLockout = 0.24f;
        private const float SuperBoostActiveDuration = 7.5f;
        private const float SprayCooldownDuration = 15f;
        private const float LightningCooldownDuration = 30f;
        private const float ItemAudioVolume = 1.5f;
        private const float PausedAudioVolume = 0.375f;
        private const float RemoteBoostAudioVolume = 0.7f;
        private const float RemoteSuperBoostAudioVolume = 0.7f;
        private const byte ItemDeactivateFlag = 0x80;
        private const byte ItemForwardThrowFlag = 0x40;
        private static readonly Color32 HeldPlateColor = new Color32(0xff, 0xd9, 0x3d, 0xff);
        private static ItemRouletteHud _instance;
        private readonly Dictionary<RouletteItem, Sprite> _sprites = new Dictionary<RouletteItem, Sprite>();
        private Sprite _fauxHeadSprite;
        private Canvas _canvas;
        private RawImage _plateShadow;
        private RawImage _plate;
        private Image _icon;
        private float _platePopTimer;
        private float _plateDisappearTimer;
        private AudioSource _audioSource;
        private AudioClip _rouletteClip;
        private AudioClip _selectedClip;
        private RouletteItem _heldItem;
        private RouletteItem _displayItem;
        private RouletteItem _lastAwardedItem;
        private bool _hasHeldItem;
        private bool _hasLastAwardedItem;
        private bool _rolling;
        private float _rollTimer;
        private float _cycleTimer;
        private int _rouletteCycleIndex;
        private int _fauxHeadRevealCycle;
        private bool _fauxHeadPending;
        private float _bounceTimer;
        private float _defensiveDeactivateLockout;
        private float _superBoostTimeRemaining;
        private bool _superBoostActive;
        private float _sprayCooldownRemaining;
        private float _lightningCooldownRemaining;
        private DrivableCar _holdAnimationCar;
        private bool _holdAnimationActive;
        private string _assetDirectory;
        private static uint _nextItemInstanceId;
        internal const byte DebugProximityMineItemType = 10;
        internal const byte DebugVinylItemType = 11;
        internal const byte DebugBowlingBombItemType = 6;
        internal const byte DebugLightningItemType = 12;
        internal const byte DebugBoomBoxItemType = 7;
        internal const byte DebugUSFBoostItemType = 13;
        private const float PendingNetworkItemLifetime = 3f;

        private struct PendingNetworkItemActivation
        {
            public ushort PlayerId;
            public byte ItemType;
            public uint InstanceId;
            public NetworkItemPlacement Placement;
            public float ExpiresAt;
        }

        private readonly List<PendingNetworkItemActivation> _pendingNetworkItemActivations = new List<PendingNetworkItemActivation>();

        internal static void Initialize(string pluginDirectory)
        {
            if (_instance != null)
                return;
            var gameObject = new GameObject("Revline Item Roulette HUD");
            DontDestroyOnLoad(gameObject);
            _instance = gameObject.AddComponent<ItemRouletteHud>();
            _instance._assetDirectory = Path.Combine(pluginDirectory, "assets", "items");
            _instance.LoadSprites();
            ItemSprayPaint.Prewarm(_instance._assetDirectory);
            ItemLightning.Prewarm(_instance._assetDirectory);
            _instance._rouletteClip = RevlineSfx.Get("itemroulette");
            _instance._selectedClip = RevlineSfx.Get("itemselected");
            DrivableCar.OnItemBoxCollected += _instance.OnItemBoxCollected;
            NetworkController.PlayerItemActivated += _instance.OnNetworkItemActivated;
            NetworkController.LocalItemHitByPlayer += _instance.OnLocalItemHitByPlayer;
            NetworkController.LocalProjectileHitApplied += _instance.OnLocalProjectileHitApplied;
            OnlineRaceManager.MissileTargetLocked += _instance.OnMissileTargetLocked;
            OnlineRaceManager.LocalRaceEnded += _instance.ResetForRaceTransition;
            OnlineRaceManager.LocalRaceGridWaiting += _instance.OnRaceGridWaiting;
            OnlineRaceManager.SpecialItemCooldownReset += _instance.ResetSpecialItemCooldowns;
            RevlineRaceEvents.RaceStarted += _instance.OnRaceStarted;
        }

        private void OnDestroy()
        {
            DrivableCar.OnItemBoxCollected -= OnItemBoxCollected;
            NetworkController.PlayerItemActivated -= OnNetworkItemActivated;
            NetworkController.LocalItemHitByPlayer -= OnLocalItemHitByPlayer;
            NetworkController.LocalProjectileHitApplied -= OnLocalProjectileHitApplied;
            OnlineRaceManager.MissileTargetLocked -= OnMissileTargetLocked;
            OnlineRaceManager.LocalRaceEnded -= ResetForRaceTransition;
            OnlineRaceManager.LocalRaceGridWaiting -= OnRaceGridWaiting;
            OnlineRaceManager.SpecialItemCooldownReset -= ResetSpecialItemCooldowns;
            RevlineRaceEvents.RaceStarted -= OnRaceStarted;
            foreach (var sprite in _sprites.Values)
            {
                if (sprite != null)
                    Destroy(sprite);
            }
            _sprites.Clear();
            if (_fauxHeadSprite != null)
            {
                Destroy(_fauxHeadSprite);
                _fauxHeadSprite = null;
            }
            if (_instance == this)
                _instance = null;
        }

        private void Update()
        {
            ProcessPendingItemActivations();
            var onlineRaceManager = OnlineRaceManager.Instance;
            var onlineRaceActive = onlineRaceManager != null && onlineRaceManager.RaceActive;
            if (onlineRaceManager != null && onlineRaceManager.RaceStarted)
            {
                _sprayCooldownRemaining = Mathf.Max(0f, _sprayCooldownRemaining - Time.deltaTime);
                _lightningCooldownRemaining = Mathf.Max(0f, _lightningCooldownRemaining - Time.deltaTime);
            }
            if (!Plugin.UseRandomItems || CarController.TimeTrialActive || !onlineRaceActive)
            {
                CancelRoulette();
                _hasHeldItem = false;
                SetHoldItemAnimation(null, false);
                _superBoostActive = false;
                _superBoostTimeRemaining = 0f;
                SetVisible(false);
                return;
            }

            var controller = CarController.Instance;
            var car = controller != null ? controller.CurrentCar : null;
            if (car == null || !car.Driving)
            {
                CancelRoulette();
                _hasHeldItem = false;
                SetHoldItemAnimation(null, false);
                _superBoostActive = false;
                _superBoostTimeRemaining = 0f;
                SetVisible(false);
                return;
            }

            if (_defensiveDeactivateLockout > 0f)
                _defensiveDeactivateLockout = Mathf.Max(0f, _defensiveDeactivateLockout - Time.unscaledDeltaTime);

            SetHoldItemAnimation(car, _hasHeldItem && UsesHoldItemAnimation(_heldItem));

            var paused = IsPaused();
            var itemInputAllowed = !car.Respawning;
            UpdateAudioVolume(paused);

            if (!paused && itemInputAllowed && ItemButtonPressed() && (_rolling || _hasHeldItem || car.ShieldActive || car.DJMaskInvincibilityActive || ItemVinyl.LocalThrowConsumedThisFrame || ItemVinyl.HasOrbiting(car)))
                CarController.LocalItemPressTime = Time.unscaledTime;

            if (!paused && itemInputAllowed && ItemButtonPressed())
            {
                if (ItemVinyl.LocalThrowConsumedThisFrame)
                    return;
                if (ItemVinyl.HasOrbiting(car) && !car.DJMaskInvincibilityActive)
                {
                    UsePriorityVinyl(car);
                    return;
                }
            }

            if (!_rolling && !_hasHeldItem && !paused && itemInputAllowed && ItemButtonPressed())
            {
                if (TryManualDeactivateDefensiveItem(car) || car.DJMaskInvincibilityActive)
                    return;
                uint bowlingBombInstanceId;
                if (ItemBowlingBomb.TryDetonateLatest(car, out bowlingBombInstanceId))
                {
                    CarController.LocalItemPressTime = Time.unscaledTime;
                    NetworkController.Instance?.BroadcastItemActivation((byte)((byte)RouletteItem.BowlingBomb | ItemDeactivateFlag), bowlingBombInstanceId);
                    return;
                }
            }

            CreateUi();
            UpdatePlateAnimation();
            SetVisible(!CarSpeedometerHud.DebugHudHidden && !paused);

            if (_rolling)
                UpdateRoulette(!paused && itemInputAllowed);
            else if (!paused)
            {
                UpdateSuperBoostTimer();
                UpdateHeldItem();
            }
        }

        private void OnItemBoxCollected(DrivableCar car)
        {
            var onlineRaceManager = OnlineRaceManager.Instance;
            if (!Plugin.UseRandomItems || CarController.TimeTrialActive || onlineRaceManager == null || !onlineRaceManager.RaceActive || _rolling || _hasHeldItem)
                return;
            if (CarController.Instance == null || car != CarController.Instance.CurrentCar || !car.Driving)
                return;
            StartRoulette();
        }

        // Roulette State
        private void StartRoulette()
        {
            CreateUi();
            _rolling = true;
            _rollTimer = 0f;
            _cycleTimer = 0f;
            _rouletteCycleIndex = 0;
            _fauxHeadPending = _fauxHeadSprite != null && UnityEngine.Random.value < FauxHeadRouletteChance;
            _fauxHeadRevealCycle = _fauxHeadPending ? UnityEngine.Random.Range(1, Mathf.Max(2, Mathf.FloorToInt(FastStopUnlockTime / IconCycleInterval))) : -1;
            _bounceTimer = 0f;
            _plateDisappearTimer = 0f;
            _platePopTimer = PlatePopDuration;
            SetPlateActive(true);
            SetPlateScale(PlatePopScale);
            _displayItem = EnabledItems[UnityEngine.Random.Range(0, EnabledItems.Length)];
            SetIcon(_displayItem);
            CreateAudioSource();
            if (_rouletteClip != null)
            {
                _audioSource.clip = _rouletteClip;
                _audioSource.loop = true;
                _audioSource.Play();
            }
        }

        private void UpdateRoulette(bool allowInput)
        {
            _rollTimer += Time.unscaledDeltaTime;
            _cycleTimer += Time.unscaledDeltaTime;
            while (_cycleTimer >= IconCycleInterval)
            {
                _cycleTimer -= IconCycleInterval;
                var next = _displayItem;
                if (EnabledItems.Length > 1)
                {
                    while (next == _displayItem)
                        next = EnabledItems[UnityEngine.Random.Range(0, EnabledItems.Length)];
                }
                _displayItem = next;
                _rouletteCycleIndex++;
                if (_fauxHeadPending && _rouletteCycleIndex == _fauxHeadRevealCycle)
                {
                    SetFauxHeadIcon();
                    _fauxHeadPending = false;
                }
                else
                {
                    SetIcon(_displayItem);
                }
            }

            var itemPressed = allowInput && ItemButtonPressed();
            if (itemPressed)
            {
                var controller = CarController.Instance;
                var car = controller != null ? controller.CurrentCar : null;
                if (car != null && (car.DJMaskInvincibilityActive || car.ShieldActive))
                {
                    if (!(Plugin.UseRandomItems && car.DJMaskAkuAkuActive))
                    {
                        TryManualDeactivateDefensiveItem(car);
                        return;
                    }
                }
            }

            if (_rollTimer >= RouletteDuration || (itemPressed && _rollTimer >= FastStopUnlockTime))
                FinishRoulette();
        }

        private void FinishRoulette()
        {
            _rolling = false;
            _hasHeldItem = true;
            _heldItem = PickAwardedItem();
            if (_heldItem == RouletteItem.Spray || _heldItem == RouletteItem.Lightning)
                OnlineRaceManager.Instance?.BroadcastSpecialItemCooldownReset();
            _superBoostActive = false;
            _superBoostTimeRemaining = 0f;
            _lastAwardedItem = _heldItem;
            _hasLastAwardedItem = true;
            _displayItem = _heldItem;
            _bounceTimer = SelectedBounceDuration;
            var controller = CarController.Instance;
            SetHoldItemAnimation(controller != null ? controller.CurrentCar : null, UsesHoldItemAnimation(_heldItem));
            SetIcon(_heldItem);
            StopRouletteAudio();
            CreateAudioSource();
            if (_selectedClip != null)
                _audioSource.PlayOneShot(_selectedClip);
        }

        private static float GetItemWeight(RouletteItem item, bool firstPlace, bool secondPlace, bool backOfPack)
        {
            if (item == RouletteItem.Lightning)
                return 0.35f;
            if (backOfPack && (item == RouletteItem.SuperBoost || item == RouletteItem.DJMask))
                return 1.5f;
            if (item == RouletteItem.Spray || item == RouletteItem.Shield)
                return firstPlace ? 0.5f : secondPlace ? 1f / 1.5f : 1f;
            return 1f;
        }

        private RouletteItem PickAwardedItem()
        {
            var raceManager = OnlineRaceManager.Instance;
            var racePosition = raceManager != null ? raceManager.CurrentRacePosition : 0;
            var racerCount = raceManager != null ? raceManager.MemberCount : 0;
            var firstPlace = racePosition == 1;
            var secondPlace = racePosition == 2;
            var backOfPack = racePosition > 1 && racerCount > 1 && racePosition > Mathf.CeilToInt(racerCount * (2f / 3f));

            var controller = CarController.Instance;
            var car = controller != null ? controller.CurrentCar : null;
            var vinylOrbiting = ItemVinyl.HasOrbiting(car);

            var totalWeight = 0f;
            for (var i = 0; i < EnabledItems.Length; i++)
            {
                var item = EnabledItems[i];
                if (_hasLastAwardedItem && EnabledItems.Length > 1 && item == _lastAwardedItem)
                    continue;
                if ((item == RouletteItem.Spray && _sprayCooldownRemaining > 0f) || (item == RouletteItem.Lightning && _lightningCooldownRemaining > 0f))
                    continue;
                if (firstPlace && (item == RouletteItem.Missile || item == RouletteItem.SuperBoost || item == RouletteItem.DJMask))
                    continue;
                if (item == RouletteItem.Lightning && !backOfPack)
                    continue;
                if (item == RouletteItem.Vinyl && vinylOrbiting)
                    continue;
                totalWeight += GetItemWeight(item, firstPlace, secondPlace, backOfPack);
            }

            if (totalWeight <= 0f)
                return RouletteItem.Boost;

            var roll = UnityEngine.Random.value * totalWeight;
            for (var i = 0; i < EnabledItems.Length; i++)
            {
                var item = EnabledItems[i];
                if (_hasLastAwardedItem && EnabledItems.Length > 1 && item == _lastAwardedItem)
                    continue;
                if ((item == RouletteItem.Spray && _sprayCooldownRemaining > 0f) || (item == RouletteItem.Lightning && _lightningCooldownRemaining > 0f))
                    continue;
                if (firstPlace && (item == RouletteItem.Missile || item == RouletteItem.SuperBoost || item == RouletteItem.DJMask))
                    continue;
                if (item == RouletteItem.Lightning && !backOfPack)
                    continue;
                if (item == RouletteItem.Vinyl && vinylOrbiting)
                    continue;

                roll -= GetItemWeight(item, firstPlace, secondPlace, backOfPack);
                if (roll <= 0f)
                    return item;
            }

            return RouletteItem.Boost;
        }

        // Held Item State
        private void UpdateSuperBoostTimer()
        {
            if (!_hasHeldItem || _heldItem != RouletteItem.SuperBoost || !_superBoostActive)
                return;

            _superBoostTimeRemaining = Mathf.Max(0f, _superBoostTimeRemaining - Time.deltaTime);
            if (_superBoostTimeRemaining > 0f)
                return;

            _superBoostActive = false;
            _hasHeldItem = false;
            SetHoldItemAnimation(CarController.Instance != null ? CarController.Instance.CurrentCar : null, false);
            if (_icon != null)
                _icon.enabled = false;
            _platePopTimer = 0f;
            _plateDisappearTimer = PlateDisappearDuration;
        }

        private void ActivateHeldSuperBoost(DrivableCar car)
        {
            RevlineChallenges.RecordItemUsed((int)RouletteItem.SuperBoost);
            if (!_superBoostActive)
            {
                _superBoostActive = true;
                _superBoostTimeRemaining = SuperBoostActiveDuration;
            }

            var onlineRaceManager = OnlineRaceManager.Instance;
            var ownerPlayerId = onlineRaceManager != null ? onlineRaceManager.LocalPlayerId : (ushort)0;
            ActivateItem(RouletteItem.SuperBoost, car, ownerPlayerId);
            _bounceTimer = SelectedBounceDuration;
            var network = NetworkController.Instance;
            if (network != null)
                network.BroadcastItemActivation((byte)RouletteItem.SuperBoost);
        }

        private void UpdateHeldItem()
        {
            if (_icon != null)
            {
                if (_bounceTimer > 0f)
                {
                    _bounceTimer = Mathf.Max(0f, _bounceTimer - Time.unscaledDeltaTime);
                    var progress = 1f - (_bounceTimer / SelectedBounceDuration);
                    var scale = progress < 0.5f
                        ? Mathf.Lerp(1f, SelectedBounceScale, progress * 2f)
                        : Mathf.Lerp(SelectedBounceScale, 1f, (progress - 0.5f) * 2f);
                    _icon.rectTransform.localScale = Vector3.one * scale;
                }
                else
                {
                    _icon.rectTransform.localScale = Vector3.one;
                }
            }

            var controller = CarController.Instance;
            var car = controller != null ? controller.CurrentCar : null;
            if (car == null || car.Respawning || !ItemButtonPressed())
                return;
            if (car != null && (car.DJMaskInvincibilityActive || car.ShieldActive))
            {
                if (!(Plugin.UseRandomItems && car.DJMaskAkuAkuActive))
                {
                    TryManualDeactivateDefensiveItem(car);
                    return;
                }
                if (car.DJMaskInvincibilityActive)
                    return;
            }

            UseHeldItem();
        }

        private void UseHeldItem()
        {
            if (!_hasHeldItem)
                return;

            var controller = CarController.Instance;
            var car = controller != null ? controller.CurrentCar : null;
            if (car == null)
                return;
            if (car.DJMaskInvincibilityActive || car.ShieldActive)
            {
                if (!(Plugin.UseRandomItems && car.DJMaskAkuAkuActive))
                {
                    TryManualDeactivateDefensiveItem(car);
                    return;
                }
                if (car.DJMaskInvincibilityActive)
                    return;
            }

            var item = _heldItem;
            if (item == RouletteItem.SuperBoost)
            {
                ActivateHeldSuperBoost(car);
                return;
            }
            if (item == RouletteItem.Vinyl)
            {
                UseHeldVinyl(car);
                return;
            }

            _hasHeldItem = false;
            SetHoldItemAnimation(car, false);
            if (_icon != null)
                _icon.enabled = false;
            _platePopTimer = 0f;
            _plateDisappearTimer = PlateDisappearDuration;
            var onlineRaceManager = OnlineRaceManager.Instance;
            var ownerPlayerId = onlineRaceManager != null ? onlineRaceManager.LocalPlayerId : (ushort)0;
            var instanceId = item == RouletteItem.OilSpill || item == RouletteItem.CyberMine || item == RouletteItem.BowlingBomb || item == RouletteItem.BoomBox || item == RouletteItem.Missile ? NextItemInstanceId() : 0u;
            var placement = NetworkItemPlacement.None;
            var backwardBowlingBomb = item == RouletteItem.BowlingBomb && ItemBowlingBomb.IsBackwardThrowInputHeld();
            var forwardThrow = item == RouletteItem.CyberMine
                ? ItemProximityMine.IsForwardThrowInputHeld()
                : item == RouletteItem.BoomBox
                    ? ItemBoomBox.IsForwardThrowInputHeld()
                    : item == RouletteItem.BowlingBomb && !backwardBowlingBomb;
            if (item == RouletteItem.OilSpill)
            {
                Vector3 position;
                Quaternion rotation;
                if (ItemOilSpill.TryGetDropPose(car, out position, out rotation))
                    placement = NetworkItemPlacement.FromPose(position, rotation);
            }
            else if (item == RouletteItem.CyberMine)
            {
                Vector3 position;
                Quaternion rotation;
                var hasPose = forwardThrow
                    ? ItemProximityMine.TryGetForwardThrowPose(car, out position, out rotation)
                    : ItemProximityMine.TryGetDropPose(car, out position, out rotation);
                if (hasPose)
                    placement = NetworkItemPlacement.FromPose(position, rotation);
            }
            else if (item == RouletteItem.BowlingBomb)
            {
                Vector3 position;
                Quaternion rotation;
                if (ItemBowlingBomb.TryGetThrowPose(car, backwardBowlingBomb, out position, out rotation))
                    placement = NetworkItemPlacement.FromPose(position, rotation);
            }
            else if (item == RouletteItem.BoomBox)
            {
                Vector3 position;
                Quaternion rotation;
                var hasPose = forwardThrow
                    ? ItemBoomBox.TryGetForwardThrowPose(car, out position, out rotation)
                    : ItemBoomBox.TryGetDropPose(car, out position, out rotation);
                if (hasPose)
                    placement = NetworkItemPlacement.FromPose(position, rotation);
            }
            else if (item == RouletteItem.Missile)
            {
                Vector3 position;
                Quaternion rotation;
                if (ItemMissile.TryGetSpawnPose(car, out position, out rotation))
                    placement = NetworkItemPlacement.FromPose(position, rotation);
            }
            ActivateItem(item, car, ownerPlayerId, instanceId, placement, forwardThrow);
            RevlineChallenges.RecordItemUsed((int)item);
            if (item == RouletteItem.DJMask || item == RouletteItem.Shield)
                _defensiveDeactivateLockout = DefensiveItemDeactivateLockout;
            var network = NetworkController.Instance;
            if (network != null)
            {
                var itemType = (byte)item;
                if (forwardThrow)
                    itemType |= ItemForwardThrowFlag;
                network.BroadcastItemActivation(itemType, instanceId, placement);
            }
        }

        private void UseHeldVinyl(DrivableCar car)
        {
            if (!ItemVinyl.HasOrbiting(car))
            {
                var state = ItemVinyl.Equip(car, ItemVinyl.DefaultCount);
                if (state != 0)
                {
                    RevlineChallenges.RecordItemUsed((int)RouletteItem.Vinyl);
                    _bounceTimer = SelectedBounceDuration;
                    NetworkController.Instance?.BroadcastItemActivation((byte)RouletteItem.Vinyl, state);
                    _hasHeldItem = false;
                    if (_icon != null)
                        _icon.enabled = false;
                    _platePopTimer = 0f;
                    _plateDisappearTimer = PlateDisappearDuration;
                }
                return;
            }

            UsePriorityVinyl(car);
        }

        private void UsePriorityVinyl(DrivableCar car)
        {
            var backward = ItemVinyl.IsBackwardThrowInputHeld();
            NetworkItemPlacement placement;
            var state = ItemVinyl.Throw(car, backward, out placement);
            if (state == 0)
            {
                ClearHeldVinylSlot();
                return;
            }

            if (!_rolling && (!_hasHeldItem || _heldItem == RouletteItem.Vinyl))
                _bounceTimer = SelectedBounceDuration;
            NetworkController.Instance?.BroadcastItemActivation((byte)RouletteItem.Vinyl, state, placement);
            if (!ItemVinyl.HasOrbiting(car))
                ClearHeldVinylSlot();
        }

        private void ClearHeldVinylSlot()
        {
            if (!_hasHeldItem || _heldItem != RouletteItem.Vinyl)
                return;

            _hasHeldItem = false;
            SetHoldItemAnimation(null, false);
            if (_icon != null)
                _icon.enabled = false;
            _platePopTimer = 0f;
            _plateDisappearTimer = PlateDisappearDuration;
        }

        private void OnLocalItemHitByPlayer(ushort playerId)
        {
            var controller = CarController.Instance;
            var car = controller != null ? controller.CurrentCar : null;
            if (car == null || !ItemVinyl.HasOrbiting(car))
                return;

            var state = ItemVinyl.Clear(car);
            ClearHeldVinylSlot();
            if (state != 0)
                NetworkController.Instance?.BroadcastItemActivation((byte)RouletteItem.Vinyl, state);
        }

        // Network item replication
        private void OnNetworkItemActivated(ushort playerId, byte itemType, uint instanceId, NetworkItemPlacement placement)
        {
            if (TryApplyNetworkItemActivation(playerId, itemType, instanceId, placement))
                return;

            for (var i = 0; i < _pendingNetworkItemActivations.Count; i++)
            {
                var pending = _pendingNetworkItemActivations[i];
                if (pending.PlayerId == playerId && pending.ItemType == itemType && pending.InstanceId == instanceId)
                    return;
            }

            _pendingNetworkItemActivations.Add(new PendingNetworkItemActivation
            {
                PlayerId = playerId,
                ItemType = itemType,
                InstanceId = instanceId,
                Placement = placement,
                ExpiresAt = Time.unscaledTime + PendingNetworkItemLifetime
            });
        }

        private bool TryApplyNetworkItemActivation(ushort playerId, byte itemType, uint instanceId, NetworkItemPlacement placement)
        {
            var network = NetworkController.Instance;
            var car = network != null ? network.GetPlayersCar(playerId) : null;
            if (car == null)
                return false;

            var deactivate = (itemType & ItemDeactivateFlag) != 0;
            var forwardThrow = (itemType & ItemForwardThrowFlag) != 0;
            var rawItemType = (byte)(itemType & ~(ItemDeactivateFlag | ItemForwardThrowFlag));
            if (deactivate)
            {
                if (rawItemType == (byte)RouletteItem.DJMask && car.DJMaskInvincibilityActive)
                    car.TryDeactivateDefensiveItem();
                else if (rawItemType == (byte)RouletteItem.Shield && car.ShieldActive)
                    car.TryDeactivateDefensiveItem();
                else if (rawItemType == (byte)RouletteItem.BowlingBomb && forwardThrow)
                    return ItemBowlingBomb.TryDetonateAt(car, instanceId, placement);
                else if (rawItemType == (byte)RouletteItem.Missile && forwardThrow)
                    return ItemMissile.TryDetonateAt(car, instanceId, placement);
                else if (rawItemType == (byte)RouletteItem.BowlingBomb)
                    ItemBowlingBomb.TryDetonate(car, instanceId);
                return true;
            }
            if (rawItemType == DebugProximityMineItemType)
            {
                if (car.DriverSeat != null)
                    car.DriverSeat.PlayItemThrowAnimation(!forwardThrow);
                if (placement.HasValue)
                    ItemProximityMine.SpawnAtPose(car, playerId, instanceId, placement.Position, placement.Rotation, forwardThrow);
                else
                    ItemProximityMine.Spawn(car, playerId, instanceId, forwardThrow);
                return true;
            }
            if (rawItemType == DebugVinylItemType)
            {
                ItemVinyl.ApplyNetworkState(car, instanceId, placement);
                return true;
            }
            if (rawItemType == (byte)RouletteItem.Vinyl)
            {
                ItemVinyl.ApplyNetworkState(car, instanceId, placement);
                return true;
            }
            if (rawItemType == DebugUSFBoostItemType)
            {
                if (CarController.Instance != null && car == CarController.Instance.CurrentCar)
                    car.TriggerDebugItemUSFBoost();
                else
                    PlayRemoteBoostAudio(car, true);
                ItemSprayPaint.Cleanse(car);
                return true;
            }
            if (!Enum.IsDefined(typeof(RouletteItem), rawItemType))
                return true;
            ActivateItem((RouletteItem)rawItemType, car, playerId, instanceId, placement, forwardThrow);
            return true;
        }

        private void ProcessPendingItemActivations()
        {
            for (var i = _pendingNetworkItemActivations.Count - 1; i >= 0; i--)
            {
                var pending = _pendingNetworkItemActivations[i];
                if (Time.unscaledTime >= pending.ExpiresAt || TryApplyNetworkItemActivation(pending.PlayerId, pending.ItemType, pending.InstanceId, pending.Placement))
                    _pendingNetworkItemActivations.RemoveAt(i);
            }
        }

        internal static void BroadcastDebugItemActivation(byte itemType, uint instanceId = 0, NetworkItemPlacement placement = default, bool forwardThrow = false)
        {
            if (forwardThrow)
                itemType |= ItemForwardThrowFlag;
            NetworkController.Instance?.BroadcastItemActivation(itemType, instanceId, placement);
        }

        internal static void BroadcastBowlingBombImpact(uint instanceId, Vector3 position, Quaternion rotation)
        {
            NetworkController.Instance?.BroadcastItemActivation((byte)((byte)RouletteItem.BowlingBomb | ItemDeactivateFlag | ItemForwardThrowFlag), instanceId, NetworkItemPlacement.FromPose(position, rotation));
        }

        internal static void BroadcastMissileImpact(uint instanceId, Vector3 position, Quaternion rotation)
        {
            NetworkController.Instance?.BroadcastItemActivation((byte)((byte)RouletteItem.Missile | ItemDeactivateFlag | ItemForwardThrowFlag), instanceId, NetworkItemPlacement.FromPose(position, rotation));
        }

        private void OnMissileTargetLocked(ushort ownerPlayerId, uint instanceId, ushort targetPlayerId)
        {
            var network = NetworkController.Instance;
            if (network == null)
                return;
            ItemMissile.LockNetworkTarget(network.GetPlayersCar(ownerPlayerId), instanceId, network.GetPlayersCar(targetPlayerId));
        }

        private void OnLocalProjectileHitApplied(DrivableCar ownerCar, byte item)
        {
            if (ownerCar == null || item != (byte)Revline.TrackToolbox.RevlineItemType.DJMask)
                return;
            var mask = ownerCar.GetComponent<ItemDJMask>();
            if (mask != null)
                mask.PlayHitVoice();
        }

        internal static void BroadcastDebugBowlingBombDetonation(uint instanceId)
        {
            NetworkController.Instance?.BroadcastItemActivation((byte)(DebugBowlingBombItemType | ItemDeactivateFlag), instanceId);
        }

        internal static void BroadcastDJMaskDeactivation()
        {
            NetworkController.Instance?.BroadcastItemActivation((byte)((byte)RouletteItem.DJMask | ItemDeactivateFlag));
        }

        internal static void BroadcastShieldDeactivation()
        {
            NetworkController.Instance?.BroadcastItemActivation((byte)((byte)RouletteItem.Shield | ItemDeactivateFlag));
        }

        internal static bool TryDeactivateDebugDefensiveItem(DrivableCar car)
        {
            if (car == null)
                return false;

            RouletteItem activeItem;
            if (car.DJMaskInvincibilityActive)
                activeItem = RouletteItem.DJMask;
            else if (car.ShieldActive)
                activeItem = RouletteItem.Shield;
            else
                return false;

            if (!car.TryDeactivateDefensiveItem())
                return false;

            if (activeItem == RouletteItem.DJMask)
                BroadcastDebugItemActivation((byte)((byte)activeItem | ItemDeactivateFlag));
            return true;
        }

        internal static uint NextDebugNetworkInstanceId()
        {
            return NextItemInstanceId();
        }

        internal static ushort LocalNetworkPlayerId
        {
            get
            {
                var network = NetworkController.Instance;
                return network != null ? network.LocalPlayerId : (ushort)0;
            }
        }

        private bool TryManualDeactivateDefensiveItem(DrivableCar car)
        {
            if (car == null || _defensiveDeactivateLockout > 0f)
                return false;

            RouletteItem activeItem;
            if (car.DJMaskInvincibilityActive)
                activeItem = RouletteItem.DJMask;
            else if (car.ShieldActive)
                activeItem = RouletteItem.Shield;
            else
                return false;

            if (!car.TryDeactivateDefensiveItem())
                return false;

            if (activeItem == RouletteItem.DJMask)
            {
                var network = NetworkController.Instance;
                if (network != null)
                    network.BroadcastItemActivation((byte)((byte)activeItem | ItemDeactivateFlag));
            }
            return true;
        }

        private static void ActivateItem(RouletteItem item, DrivableCar car, ushort ownerPlayerId = 0, uint instanceId = 0, NetworkItemPlacement placement = default, bool forwardThrow = false)
        {
            switch (item)
            {
                case RouletteItem.Boost:
                    if (CarController.Instance != null && car == CarController.Instance.CurrentCar)
                        car.TriggerDebugItemBoost();
                    else
                        PlayRemoteBoostAudio(car, false);
                    ItemSprayPaint.Cleanse(car);
                    break;
                case RouletteItem.SuperBoost:
                    if (CarController.Instance != null && car == CarController.Instance.CurrentCar)
                        car.TriggerDebugItemSuperBoost();
                    else
                        PlayRemoteBoostAudio(car, true);
                    ItemSprayPaint.Cleanse(car);
                    break;
                case RouletteItem.OilSpill:
                    if (car.DriverSeat != null)
                        car.DriverSeat.PlayItemThrowAnimation(true);
                    if (placement.HasValue)
                        ItemOilSpill.SpawnAtPose(car, ownerPlayerId, instanceId, placement.Position, placement.Rotation);
                    else
                        ItemOilSpill.Spawn(car, ownerPlayerId, instanceId);
                    break;
                case RouletteItem.Missile:
                    if (car.DriverSeat != null)
                        car.DriverSeat.PlayDJThrowAnimation(false);
                    if (placement.HasValue)
                        ItemMissile.SpawnAtPose(car, placement.Position, placement.Rotation, ownerPlayerId, instanceId);
                    else
                        ItemMissile.Spawn(car, ownerPlayerId, instanceId);
                    break;
                case RouletteItem.DJMask:
                    ItemDJMask.Activate(car);
                    if (CarController.Instance != null && car == CarController.Instance.CurrentCar && car.DJMaskInvincibilityActive)
                        ItemSprayPaint.CleanseLocal();
                    break;
                case RouletteItem.Shield:
                    ItemShield.Activate(car);
                    break;
                case RouletteItem.CyberMine:
                    if (car.DriverSeat != null)
                        car.DriverSeat.PlayItemThrowAnimation(!forwardThrow);
                    if (placement.HasValue)
                        ItemProximityMine.SpawnAtPose(car, ownerPlayerId, instanceId, placement.Position, placement.Rotation, forwardThrow);
                    else
                        ItemProximityMine.Spawn(car, ownerPlayerId, instanceId, forwardThrow);
                    break;
                case RouletteItem.BowlingBomb:
                    if (car.DriverSeat != null)
                        car.DriverSeat.PlayItemThrowAnimation(!forwardThrow);
                    if (placement.HasValue)
                        ItemBowlingBomb.SpawnAtPose(car, ownerPlayerId, instanceId, placement.Position, placement.Rotation);
                    else
                        ItemBowlingBomb.Spawn(car, ownerPlayerId, instanceId);
                    break;
                case RouletteItem.BoomBox:
                    if (car.DriverSeat != null)
                        car.DriverSeat.PlayItemThrowAnimation(!forwardThrow);
                    if (placement.HasValue)
                        ItemBoomBox.SpawnAtPose(car, ownerPlayerId, instanceId, placement.Position, placement.Rotation, forwardThrow);
                    else
                        ItemBoomBox.Spawn(car, ownerPlayerId, instanceId, forwardThrow);
                    break;
                case RouletteItem.Spray:
                    if (car.DriverSeat != null)
                        car.DriverSeat.PlaySprayUseAnimation();
                    ItemSprayPaint.Activate(car, ownerPlayerId);
                    break;
                case RouletteItem.Lightning:
                    ItemLightning.Activate(car, ownerPlayerId);
                    break;
            }
        }


        private static void PlayRemoteBoostAudio(DrivableCar car, bool superBoost)
        {
            if (car == null)
                return;

            var sourceTransform = car.transform.Find("Revline Remote Item Audio");
            if (sourceTransform == null)
            {
                var sourceObject = new GameObject("Revline Remote Item Audio");
                sourceTransform = sourceObject.transform;
                sourceTransform.SetParent(car.Chassis != null ? car.Chassis.transform : car.transform, false);
            }

            var source = sourceTransform.GetComponent<AudioSource>();
            if (source == null)
            {
                source = sourceTransform.gameObject.AddComponent<AudioSource>();
                source.playOnAwake = false;
                ItemMissile.ConfigureWorldAudioSource(source);
            }

            if (superBoost)
            {
                var sweetener = RevlineSfx.Get("boost_sweetener");
                var boostPad = RevlineSfx.Get("boostpad");
                if (sweetener != null)
                    source.PlayOneShot(sweetener, RemoteSuperBoostAudioVolume);
                if (boostPad != null)
                    source.PlayOneShot(boostPad, RemoteSuperBoostAudioVolume);
            }
            else
            {
                var clip = RevlineSfx.Get("flameburst2");
                if (clip != null)
                    source.PlayOneShot(clip, RemoteBoostAudioVolume);
            }
        }

        private static uint NextItemInstanceId()
        {
            _nextItemInstanceId++;
            if (_nextItemInstanceId == 0)
                _nextItemInstanceId = 1;
            return _nextItemInstanceId;
        }

        private static bool UsesHoldItemAnimation(RouletteItem item)
        {
            return item == RouletteItem.OilSpill ||
                   item == RouletteItem.CyberMine ||
                   item == RouletteItem.BowlingBomb ||
                   item == RouletteItem.BoomBox;
        }

        private void SetHoldItemAnimation(DrivableCar car, bool active)
        {
            if (!Plugin.UseHoldItemAnimation)
                active = false;

            if (_holdAnimationCar == car && _holdAnimationActive == active)
                return;

            if (_holdAnimationCar != null && _holdAnimationCar != car && _holdAnimationCar.DriverSeat != null)
                _holdAnimationCar.DriverSeat.SetHoldItemAnimation(false);

            _holdAnimationCar = car;
            _holdAnimationActive = active;
            if (_holdAnimationCar != null && _holdAnimationCar.DriverSeat != null)
                _holdAnimationCar.DriverSeat.SetHoldItemAnimation(active);
        }

        private static bool ItemButtonPressed()
        {
            try
            {
                var gameInput = Core.Instance != null ? Core.Instance.GameInput : null;
                return gameInput != null && gameInput.GetButtonNew(PlayerData.GetControlInput(RevlineControl.HornItem), 0);
            }
            catch
            {
                return false;
            }
        }

        // Item HUD Assets
        private void LoadSprites()
        {
            LoadSprite(RouletteItem.Boost, "boost.png");
            LoadSprite(RouletteItem.SuperBoost, "superBoost.png");
            LoadSprite(RouletteItem.OilSpill, "oilSpill.png");
            LoadSprite(RouletteItem.Missile, "missile.png");
            LoadSprite(RouletteItem.DJMask, "djMask.png");
            LoadSprite(RouletteItem.Shield, "shield.png");
            LoadSprite(RouletteItem.BowlingBomb, "dotBall.png");
            LoadSprite(RouletteItem.BoomBox, "radio.png");
            LoadSprite(RouletteItem.Spray, "spray.png");
            LoadSprite(RouletteItem.Vinyl, "vinyl.png");
            LoadSprite(RouletteItem.CyberMine, "mine.png");
            LoadSprite(RouletteItem.Lightning, "lightning.png");
            _fauxHeadSprite = LoadStandaloneSprite("fauxHead.png");
        }

        private Sprite LoadStandaloneSprite(string fileName)
        {
            var texture = RevlineItemAssets.GetHudTexture(fileName);
            if (texture == null)
                return null;
            return Sprite.Create(texture, new Rect(0f, 0f, texture.width, texture.height), new Vector2(0.5f, 0.5f), 100f);
        }

        private void LoadSprite(RouletteItem item, string fileName)
        {
            var texture = RevlineItemAssets.GetHudTexture(fileName);
            if (texture == null)
                return;
            _sprites[item] = Sprite.Create(texture, new Rect(0f, 0f, texture.width, texture.height), new Vector2(0.5f, 0.5f), 100f);
        }

        // Item HUD
        private void CreateUi()
        {
            if (_canvas != null)
                return;

            var canvasObject = new GameObject("Revline Item Roulette", typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler));
            canvasObject.transform.SetParent(transform, false);
            _canvas = canvasObject.GetComponent<Canvas>();
            _canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            _canvas.sortingOrder = 453;
            var scaler = canvasObject.GetComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920f, 1080f);
            scaler.matchWidthOrHeight = 0.5f;

            var slotCenter = new Vector2(0f, ItemSlotCenterY);

            var plateShadowObject = new GameObject("Item Plate Shadow", typeof(RectTransform), typeof(CanvasRenderer), typeof(RawImage));
            plateShadowObject.transform.SetParent(_canvas.transform, false);
            _plateShadow = plateShadowObject.GetComponent<RawImage>();
            _plateShadow.texture = Texture2D.whiteTexture;
            _plateShadow.color = Color.black;
            _plateShadow.raycastTarget = false;
            var plateShadowRect = _plateShadow.rectTransform;
            plateShadowRect.anchorMin = new Vector2(0.5f, 1f);
            plateShadowRect.anchorMax = new Vector2(0.5f, 1f);
            plateShadowRect.pivot = new Vector2(0.5f, 0.5f);
            plateShadowRect.anchoredPosition = slotCenter + ItemPlateShadowOffset;
            plateShadowRect.sizeDelta = new Vector2(ItemPlateSize + 2f, ItemPlateSize + 2f);
            plateShadowRect.localRotation = Quaternion.Euler(0f, 0f, ItemPlateAngle);
            _plateShadow.gameObject.SetActive(false);

            var plateObject = new GameObject("Item Plate", typeof(RectTransform), typeof(CanvasRenderer), typeof(RawImage));
            plateObject.transform.SetParent(_canvas.transform, false);
            _plate = plateObject.GetComponent<RawImage>();
            _plate.texture = Texture2D.whiteTexture;
            _plate.raycastTarget = false;
            var plateRect = _plate.rectTransform;
            plateRect.anchorMin = new Vector2(0.5f, 1f);
            plateRect.anchorMax = new Vector2(0.5f, 1f);
            plateRect.pivot = new Vector2(0.5f, 0.5f);
            plateRect.anchoredPosition = slotCenter;
            plateRect.sizeDelta = new Vector2(ItemPlateSize, ItemPlateSize);
            plateRect.localRotation = Quaternion.Euler(0f, 0f, ItemPlateAngle);
            var plateMaterial = CarSpeedometerHud.GetColorSwirlMaterial(HeldPlateColor);
            _plate.material = plateMaterial;
            _plate.color = plateMaterial != null ? Color.white : HeldPlateColor;
            _plate.gameObject.SetActive(false);

            var iconObject = new GameObject("Item Icon", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
            iconObject.transform.SetParent(_canvas.transform, false);
            _icon = iconObject.GetComponent<Image>();
            _icon.preserveAspect = true;
            _icon.raycastTarget = false;
            _icon.enabled = false;
            var rect = _icon.rectTransform;
            rect.anchorMin = new Vector2(0.5f, 1f);
            rect.anchorMax = new Vector2(0.5f, 1f);
            rect.pivot = new Vector2(0.5f, 0.5f);
            rect.anchoredPosition = slotCenter;
            rect.sizeDelta = new Vector2(IconSize, IconSize);
        }


        private void UpdatePlateAnimation()
        {
            if (_plate == null)
                return;

            if (_plateDisappearTimer > 0f)
            {
                _plateDisappearTimer = Mathf.Max(0f, _plateDisappearTimer - Time.unscaledDeltaTime);
                var progress = 1f - (_plateDisappearTimer / PlateDisappearDuration);
                float scale;
                if (progress < 0.5f)
                {
                    var growProgress = progress * 2f;
                    var eased = 1f - Mathf.Pow(1f - growProgress, 3f);
                    scale = Mathf.Lerp(1f, PlatePopScale, eased);
                }
                else
                {
                    var shrinkProgress = (progress - 0.5f) * 2f;
                    var eased = 1f - Mathf.Pow(1f - shrinkProgress, 3f);
                    scale = Mathf.Lerp(PlatePopScale, 0f, eased);
                }
                SetPlateScale(scale);
                if (_plateDisappearTimer <= 0f)
                {
                    SetPlateScale(1f);
                    SetPlateActive(false);
                }
                return;
            }

            if (_platePopTimer > 0f)
            {
                _platePopTimer = Mathf.Max(0f, _platePopTimer - Time.unscaledDeltaTime);
                var progress = 1f - (_platePopTimer / PlatePopDuration);
                var eased = 1f - Mathf.Pow(1f - progress, 3f);
                SetPlateScale(Mathf.Lerp(PlatePopScale, 1f, eased));
            }
            else if (_rolling || _hasHeldItem)
            {
                SetPlateScale(1f);
            }
        }

        private void SetPlateActive(bool active)
        {
            if (_plate != null && _plate.gameObject.activeSelf != active)
                _plate.gameObject.SetActive(active);
            if (_plateShadow != null && _plateShadow.gameObject.activeSelf != active)
                _plateShadow.gameObject.SetActive(active);
        }

        private void SetPlateScale(float scale)
        {
            var localScale = Vector3.one * scale;
            if (_plate != null)
                _plate.rectTransform.localScale = localScale;
            if (_plateShadow != null)
                _plateShadow.rectTransform.localScale = localScale;
        }

        private void SetIcon(RouletteItem item)
        {
            CreateUi();
            _sprites.TryGetValue(item, out var sprite);
            _icon.sprite = sprite;
            _icon.enabled = sprite != null;
        }

        private void SetFauxHeadIcon()
        {
            CreateUi();
            _icon.sprite = _fauxHeadSprite;
            _icon.enabled = _fauxHeadSprite != null;
        }

        private void CreateAudioSource()
        {
            if (_audioSource != null)
                return;
            _audioSource = gameObject.AddComponent<AudioSource>();
            _audioSource.playOnAwake = false;
            _audioSource.spatialBlend = 0f;
            _audioSource.volume = IsPaused() ? PausedAudioVolume : ItemAudioVolume;
            _audioSource.outputAudioMixerGroup = Core.Instance.AudioManager.mixerGroups[(int)CarAudioSource.AudioTypes.SFX];
        }

        private void UpdateAudioVolume(bool paused)
        {
            if (_audioSource != null)
                _audioSource.volume = paused ? PausedAudioVolume : ItemAudioVolume;
        }

        private void StopRouletteAudio()
        {
            if (_audioSource == null)
                return;
            if (_audioSource.isPlaying && _audioSource.clip == _rouletteClip)
                _audioSource.Stop();
            _audioSource.loop = false;
            _audioSource.clip = null;
        }

        private void OnRaceStarted()
        {
            _sprayCooldownRemaining = SprayCooldownDuration;
            _lightningCooldownRemaining = LightningCooldownDuration;
        }

        private void ResetSpecialItemCooldowns()
        {
            _sprayCooldownRemaining = SprayCooldownDuration;
            _lightningCooldownRemaining = LightningCooldownDuration;
        }

        private void OnRaceGridWaiting(DrivableCar car, double countdownStartMonotonic)
        {
            ResetForRaceTransition();
        }

        private void ResetForRaceTransition()
        {
            var controller = CarController.Instance;
            var car = controller != null ? controller.CurrentCar : null;
            if (car != null)
            {
                if (car.DJMaskInvincibilityActive)
                {
                    if (car.TryDeactivateDefensiveItem())
                        BroadcastDJMaskDeactivation();
                }
                else if (car.ShieldActive)
                {
                    car.TryDeactivateDefensiveItem();
                }
            }

            CancelRoulette();
            _hasHeldItem = false;
            SetHoldItemAnimation(null, false);
            _hasLastAwardedItem = false;
            _superBoostActive = false;
            _superBoostTimeRemaining = 0f;
            _sprayCooldownRemaining = 0f;
            _lightningCooldownRemaining = 0f;
            _defensiveDeactivateLockout = 0f;
            _pendingNetworkItemActivations.Clear();
            ItemVinyl.RemoveAll();
            ItemBowlingBomb.RemoveAll();
            ItemBoomBox.RemoveAll();
            SetVisible(false);
        }

        private void CancelRoulette()
        {
            if (_rolling)
                StopRouletteAudio();
            _rolling = false;
            _rollTimer = 0f;
            _cycleTimer = 0f;
            _bounceTimer = 0f;
            _platePopTimer = 0f;
            _plateDisappearTimer = 0f;
            if (_icon != null)
                _icon.enabled = false;
            SetPlateScale(1f);
            SetPlateActive(false);
        }

        private static bool IsPaused()
        {
            return Core.Instance != null && Core.Instance.IsCorePaused;
        }

        private void SetVisible(bool visible)
        {
            if (_canvas != null && _canvas.gameObject.activeSelf != visible)
                _canvas.gameObject.SetActive(visible);
        }

    }
}
