using BombRushMP.Plugin;
using Revline.Common;
using Revline.Common.WhipRemix;
using Reptile;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using UnityEngine;

namespace Revline.AllCityNetwork
{
    public struct NetworkItemPlacement
    {
        public bool HasValue;
        public Vector3 Position;
        public Quaternion Rotation;

        public static NetworkItemPlacement None => default;

        public static NetworkItemPlacement FromPose(Vector3 position, Quaternion rotation)
        {
            return new NetworkItemPlacement
            {
                HasValue = true,
                Position = position,
                Rotation = rotation
            };
        }
    }

    // Remote kart and race event synchronization
    public partial class NetworkController : MonoBehaviour
    {
        public List<PlayerCarData> PlayerCars;
        public static NetworkController Instance { get; private set; }
        public ushort LocalPlayerId => ClientController.Instance != null ? ClientController.Instance.LocalID : (ushort)0;

        // Network state and packet IDs
        private static CameraBlocker _specCameraBlocker = new();
        private static uint _nextOutgoingSequence = unchecked((uint)DateTime.UtcNow.Ticks);
        private static Type _carJackNetworkControllerType;
        private static System.Reflection.PropertyInfo _carJackInstanceProperty;
        private static System.Reflection.MethodInfo _carJackPlayerHasCarMethod;
        private static bool _carJackReflectionResolved;
        // private const byte KickPassengersPacketVersion = 0;
        private const byte DeathPlaneVisualEvent = 0;
        // private const string KickPassengersPacketGUID = "Revline-KickPassengers";
        private const string ItemActivationPacketGUID = "Revline-ItemActivation";
        private const string OilSpillConsumedPacketGUID = "Revline-OilSpillConsumed";
        private const string ProximityMineConsumedPacketGUID = "Revline-ProximityMineConsumed";
        private const string HazardStackRemovedPacketGUID = "Revline-HazardStackRemoved";
        private const string DriverVoicePacketGUID = "Revline-DriverVoice";
        private const string CollisionSfxPacketGUID = "Revline-CollisionSfx";
        private const string KartSfxPacketGUID = "Revline-KartSfx";
        private const string RespawnMaskPacketGUID = "Revline-RespawnMask";
        private const string ItemHitConfirmPacketGUID = "Revline-ItemHitConfirm";
        private const string ProjectileHitClaimPacketGUID = "Revline-ProjectileHitClaim";
        private const string BoomBoxAttachPacketGUID = "Revline-BoomBoxAttach";
        private const string BoomBoxDetachPacketGUID = "Revline-BoomBoxDetach";
        private const byte ItemActivationPacketVersion = 1;
        private const byte OilSpillConsumedPacketVersion = 0;
        private const byte ProximityMineConsumedPacketVersion = 0;
        private const byte HazardStackRemovedPacketVersion = 0;
        private const byte DriverVoicePacketVersion = 0;
        private const byte CollisionSfxPacketVersion = 0;
        private const byte KartSfxPacketVersion = 0;
        private const byte RespawnMaskPacketVersion = 0;
        private const byte ItemHitConfirmPacketVersion = 0;
        private const byte ProjectileHitClaimPacketVersion = 0;
        private const byte BoomBoxAttachPacketVersion = 1;
        private const byte BoomBoxDetachPacketVersion = 0;
        public static event Action<ushort> PlayerCarVisualImpact;
        public static event Action<ushort, byte, uint, NetworkItemPlacement> PlayerItemActivated;
        public static event Action<ushort, byte> LocalItemHitPlayer;
        public static event Action<ushort> LocalItemHitByPlayer;
        public static event Action<DrivableCar, byte> LocalProjectileHitApplied;
        public const byte ProjectileDamageSpinout = 1;
        public const byte UnknownHitItem = byte.MaxValue;
        public const byte ProjectileDamageTumble = 3;
        public static event Action<ushort, uint, ushort> BoomBoxAttached;
        public static event Action<ushort, uint, Vector3> BoomBoxDetached;
        public static event Action<ushort, uint> OilSpillConsumed;
        public static event Action<ushort, uint> ProximityMineConsumed;
        public static event Action<byte, ushort, uint> HazardStackRemoved;
        private const float LerpMaxDistance = 20f;
        private const float Lerp = 5f;
        private const float MaximumExtrapolationTime = 0.05f;
        private const float InterpolationBackTime = 0.1f;
        private const float DefaultTickInterval = 0.2f;
        private const float IncreasedTickInterval = 1f / 24f;
        private const int ProjectileLagHistoryCapacity = 128;
        private const float ProjectileLagHistoryDuration = 1f;
        private const float ProjectileLagValidationRadius = 2.75f;
        private Dictionary<ushort, PlayerCarData> _playerCarsById;
        private readonly Dictionary<ushort, FavoriteColor> _lastPlayerIconColors = new();
        private readonly List<MinimapMarkerInfo> _minimapMarkers = new List<MinimapMarkerInfo>();
        private readonly Dictionary<ulong, ushort> _pendingBoomBoxAttachTargets = new();
        private readonly HashSet<ulong> _pendingBoomBoxStackRemovals = new();
        private readonly Dictionary<Renderer, bool> _remoteRendererStates = new();
        private readonly Dictionary<Collider, bool> _remoteColliderStates = new();
        private readonly Dictionary<long, RemoteCollisionPair> _remoteCollisionPairs = new();
        private readonly HashSet<ushort> _isolationCustomVisibilityPlayers = new();
        private readonly HashSet<ushort> _isolationCustomTransformPlayers = new();
        private readonly Dictionary<ushort, GameObject> _isolatedPlayerRoots = new();
        private bool _remotePlayersHidden;
        private bool _timeTrialNameplatesOverridden;
        private bool _timeTrialPreviousShowNameplates;
        private const string PlacementMarkerSuffixMaterialName = "RevlinePlacementMarkerSuffix";
        private const int PlacementMarkerCount = 4;
        private const float PlacementMarkerFontSize = 3f;
        private const float PlacementMarkerHeight = 0.15f;
        private const float PlacementMarkerOutline = PlacementMarkerFontSize * 3f * 1.7f / 84.25f;
        private static readonly Vector2 PlacementMarkerShadow = new Vector2(3f, -4f) * (PlacementMarkerFontSize / 84.25f);
        private const float PlacementMarkerTriangleWidth = 0.14f;
        private const float PlacementMarkerTriangleHeight = 0.08f;
        private const float PlacementMarkerTextGap = 0.1f;
        private const float PlacementMarkerReferenceDistance = 10f;
        private const float PlacementMarkerMinScale = 0.6f;
        private const float PlacementMarkerMaxScale = 6f;
        private static readonly string[] PlacementMarkerTexts =
        {
            "<size=130%>1</size><size=70%><material=\"" + PlacementMarkerSuffixMaterialName + "\">st</material></size>",
            "<size=130%>2</size><size=70%><material=\"" + PlacementMarkerSuffixMaterialName + "\">nd</material></size>",
            "<size=130%>3</size><size=70%><material=\"" + PlacementMarkerSuffixMaterialName + "\">rd</material></size>",
            "<size=130%>4</size><size=70%><material=\"" + PlacementMarkerSuffixMaterialName + "\">th</material></size>"
        };
        private static readonly Color32[] PlacementMarkerTopColors =
        {
            new Color32(0xff, 0xe3, 0x6a, 0xff),
            new Color32(0xf8, 0xf8, 0xf8, 0xff),
            new Color32(0xe0, 0xa0, 0x6a, 0xff),
            new Color32(0xdf, 0xff, 0x73, 0xff)
        };
        private static readonly Color32[] PlacementMarkerBottomColors =
        {
            new Color32(0xd9, 0x9a, 0x00, 0xff),
            new Color32(0xa8, 0xa8, 0xa8, 0xff),
            new Color32(0x8f, 0x4f, 0x2a, 0xff),
            new Color32(0x7b, 0xcb, 0x3b, 0xff)
        };
        private readonly PlacementMarker[] _placementMarkers = new PlacementMarker[PlacementMarkerCount];
        private readonly Transform[] _placementMarkerNameplates = new Transform[PlacementMarkerCount];
        private readonly List<ushort> _raceLeaders = new List<ushort>();
        private readonly List<ushort> _appliedRaceLeaders = new List<ushort>();
        private readonly List<ushort> _pendingRaceLeaders = new List<ushort>();
        private float _raceLeadersPendingSince = -1f;

        private sealed class PlacementMarker
        {
            public GameObject Root;
            public Mesh Triangle;
            public Color32[] TriangleColors;
            public FavoriteColor Color = (FavoriteColor)(-1);
        }
        private static readonly HarmonyLib.AccessTools.FieldRef<MPSettings, BepInEx.Configuration.ConfigEntry<bool>> ShowNamePlatesEntry = HarmonyLib.AccessTools.FieldRefAccess<MPSettings, BepInEx.Configuration.ConfigEntry<bool>>("_showNamePlates");
        private bool _remoteCollisionIgnored;
        private bool _onlineRaceIsolationActive;
        private bool _hiddenIsolationActive;
        private bool _hiddenIsolationIgnoresLobby;
        private const int ChatCanvasSortingOrder = 454;
        private ChatUI _sortedChatUI;
        private readonly HashSet<string> _hiddenIsolationNames = new();
        private int _onlineRaceMemberCount = -1;
        private bool _freeRoamIsolationActive;
        private bool _freeRoamHiddenActive;
        private int _freeRoamIsolationVersion = -1;
        private DrivableCar _collisionLocalCar;
        private float _currentTick = DefaultTickInterval;
        private readonly LagCompensationSnapshot[] _projectileLagHistory = new LagCompensationSnapshot[ProjectileLagHistoryCapacity];
        private readonly Dictionary<ushort, float> _localItemHitTimes = new Dictionary<ushort, float>();
        private int _projectileLagHistoryHead;
        private int _projectileLagHistoryCount;
        private DrivableCar _projectileLagHistoryCar;

        private struct LagCompensationSnapshot
        {
            public Vector3 Position;
            public float Time;
        }

        private struct RemoteCollisionPair
        {
            public Collider Local;
            public Collider Remote;
        }
        // Controller lifecycle
        public static void Initialize()
        {
            StageManager.OnStageInitialized += StageManager_OnStageInitialized;
            CarCamera.Blockers.Add(_specCameraBlocker);
        }

        private static void StageManager_OnStageInitialized()
        {
            Create();
        }

        private static NetworkController Create()
        {
            var gameObject = new GameObject("Revline Network Controller");
            var controller = gameObject.AddComponent<NetworkController>();
            return controller;
        }

        private void Awake()
        {
            Instance = this;
            PlayerCars = new();
            _playerCarsById = new();
            CarController.GetOnlineMinimapMarkers = CollectMinimapMarkers;
            CarController.GetLocalRacePosition = GetLocalRacePosition;
            CarController.GetChatCanvasSortingOrder = GetChatCanvasSortingOrder;
            CarController.IsChatFocused = GetIsChatFocused;
            CarController.GetNetworkSprayCanHeld = GetNetworkSprayCanHeld;
            // ClientController.RegisterCustomPacketHandler(KickPassengersPacketGUID, OnKickPassengersPacketReceived);
            ClientController.RegisterCustomPacketHandler(PlayerCarPacket.GUID, OnPlayerCarDataPacketReceived);
            ClientController.RegisterCustomPacketHandler(PlayerCarDamagePacket.GUID, OnPlayerCarDamagePacketReceived);
            ClientController.RegisterCustomPacketHandler(ItemActivationPacketGUID, OnItemActivationPacketReceived);
            ClientController.RegisterCustomPacketHandler(OilSpillConsumedPacketGUID, OnOilSpillConsumedPacketReceived);
            ClientController.RegisterCustomPacketHandler(ProximityMineConsumedPacketGUID, OnProximityMineConsumedPacketReceived);
            ClientController.RegisterCustomPacketHandler(HazardStackRemovedPacketGUID, OnHazardStackRemovedPacketReceived);
            ClientController.RegisterCustomPacketHandler(DriverVoicePacketGUID, OnDriverVoicePacketReceived);
            ClientController.RegisterCustomPacketHandler(CollisionSfxPacketGUID, OnCollisionSfxPacketReceived);
            ClientController.RegisterCustomPacketHandler(KartSfxPacketGUID, OnKartSfxPacketReceived);
            ClientController.RegisterCustomPacketHandler(RespawnMaskPacketGUID, OnRespawnMaskPacketReceived);
            ClientController.RegisterCustomPacketHandler(ItemHitConfirmPacketGUID, OnItemHitConfirmPacketReceived);
            ClientController.RegisterCustomPacketHandler(ProjectileHitClaimPacketGUID, OnProjectileHitClaimPacketReceived);
            ClientController.RegisterCustomPacketHandler(BoomBoxAttachPacketGUID, OnBoomBoxAttachPacketReceived);
            ClientController.RegisterCustomPacketHandler(BoomBoxDetachPacketGUID, OnBoomBoxDetachPacketReceived);
            OnlineRaceManager.PlayerItemActivated += OnLobbyItemActivated;
            OnlineRaceManager.OilSpillConsumed += OnLobbyOilSpillConsumed;
            OnlineRaceManager.ProximityMineConsumed += OnLobbyProximityMineConsumed;
            OnlineRaceManager.HazardStackRemoved += OnLobbyHazardStackRemoved;
            OnlineRaceManager.BoomBoxAttached += OnLobbyBoomBoxAttached;
            OnlineRaceManager.BoomBoxDetached += OnLobbyBoomBoxDetached;
            OnlineRaceManager.ItemBoxBroken += OnLobbyItemBoxBroken;
            OnlineRaceManager.LocalRaceEnded += OnLocalRaceEnded;
            DrivableCar.OnDamageAnimationStarted += OnLocalDamageAnimationStarted;
            DrivableCar.OnDeathPlaneTriggered += OnLocalDeathPlaneTriggered;
            DrivableCar.OnItemBoxBroken += OnLocalItemBoxBroken;
            DrivableCar.OnDriverVoicePlayed += OnLocalDriverVoicePlayed;
            DrivableCar.OnCollisionSfxPlayed += OnLocalCollisionSfxPlayed;
            DrivableCar.OnKartSfxPlayed += OnLocalKartSfxPlayed;
            DrivableCar.OnDeathRespawnVisualStarted += OnLocalDeathRespawnMaskStarted;
            DrivableCar.OnDeathRespawnLanded += OnLocalDeathRespawnMaskEnded;
            CarController.OnPlayerVisualUpdated += OnPlayerVisualUpdated;
            // CarController.OnPlayerExitingCar += SendKickPassengersPacket;
        }

        private void OnDestroy()
        {
            RestoreRemoteRenderers();
            RestoreTimeTrialNameplates();
            RestoreRemoteCollisionPairs();
            RestoreIsolationCustomVisibility();
            RestoreIsolationCustomTransform();
            // ClientController.UnregisterCustomPacketHandler(KickPassengersPacketGUID);
            ClientController.UnregisterCustomPacketHandler(PlayerCarPacket.GUID);
            ClientController.UnregisterCustomPacketHandler(PlayerCarDamagePacket.GUID);
            ClientController.UnregisterCustomPacketHandler(ItemActivationPacketGUID);
            ClientController.UnregisterCustomPacketHandler(OilSpillConsumedPacketGUID);
            ClientController.UnregisterCustomPacketHandler(ProximityMineConsumedPacketGUID);
            ClientController.UnregisterCustomPacketHandler(HazardStackRemovedPacketGUID);
            ClientController.UnregisterCustomPacketHandler(DriverVoicePacketGUID);
            ClientController.UnregisterCustomPacketHandler(CollisionSfxPacketGUID);
            ClientController.UnregisterCustomPacketHandler(KartSfxPacketGUID);
            ClientController.UnregisterCustomPacketHandler(RespawnMaskPacketGUID);
            ClientController.UnregisterCustomPacketHandler(ItemHitConfirmPacketGUID);
            ClientController.UnregisterCustomPacketHandler(ProjectileHitClaimPacketGUID);
            ClientController.UnregisterCustomPacketHandler(BoomBoxAttachPacketGUID);
            ClientController.UnregisterCustomPacketHandler(BoomBoxDetachPacketGUID);
            OnlineRaceManager.PlayerItemActivated -= OnLobbyItemActivated;
            OnlineRaceManager.OilSpillConsumed -= OnLobbyOilSpillConsumed;
            OnlineRaceManager.ProximityMineConsumed -= OnLobbyProximityMineConsumed;
            OnlineRaceManager.HazardStackRemoved -= OnLobbyHazardStackRemoved;
            OnlineRaceManager.BoomBoxAttached -= OnLobbyBoomBoxAttached;
            OnlineRaceManager.BoomBoxDetached -= OnLobbyBoomBoxDetached;
            OnlineRaceManager.ItemBoxBroken -= OnLobbyItemBoxBroken;
            OnlineRaceManager.LocalRaceEnded -= OnLocalRaceEnded;
            DrivableCar.OnDamageAnimationStarted -= OnLocalDamageAnimationStarted;
            DrivableCar.OnDeathPlaneTriggered -= OnLocalDeathPlaneTriggered;
            DrivableCar.OnItemBoxBroken -= OnLocalItemBoxBroken;
            DrivableCar.OnDriverVoicePlayed -= OnLocalDriverVoicePlayed;
            DrivableCar.OnCollisionSfxPlayed -= OnLocalCollisionSfxPlayed;
            DrivableCar.OnKartSfxPlayed -= OnLocalKartSfxPlayed;
            DrivableCar.OnDeathRespawnVisualStarted -= OnLocalDeathRespawnMaskStarted;
            DrivableCar.OnDeathRespawnLanded -= OnLocalDeathRespawnMaskEnded;
            CarController.OnPlayerVisualUpdated -= OnPlayerVisualUpdated;
            // CarController.OnPlayerExitingCar -= SendKickPassengersPacket;
            if (CarController.GetOnlineMinimapMarkers == (Func<List<MinimapMarkerInfo>>)CollectMinimapMarkers)
                CarController.GetOnlineMinimapMarkers = null;
            if (CarController.GetLocalRacePosition == (Func<int>)GetLocalRacePosition)
                CarController.GetLocalRacePosition = null;
            if (CarController.GetChatCanvasSortingOrder == (Func<int?>)GetChatCanvasSortingOrder)
                CarController.GetChatCanvasSortingOrder = null;
            if (CarController.IsChatFocused == (Func<bool>)GetIsChatFocused)
                CarController.IsChatFocused = null;
            if (CarController.GetNetworkSprayCanHeld == (Func<Player, bool>)GetNetworkSprayCanHeld)
                CarController.GetNetworkSprayCanHeld = null;
        }

        private bool GetNetworkSprayCanHeld(Player player)
        {
            if (player == null || ClientController.Instance == null ||
                !ClientController.Instance.MultiplayerPlayerByPlayer.TryGetValue(player, out var mpPlayer))
                return false;
            return mpPlayer.ClientVisualState != null && mpPlayer.ClientVisualState.SprayCanHeld;
        }

        private void OnPlayerVisualUpdated(Player player)
        {
            if (!player.isAI) return;
            var mpPlayer = MPUtility.GetMuliplayerPlayer(player);
            if (mpPlayer == null) return;
            if (_playerCarsById.TryGetValue(mpPlayer.ClientId, out var playerCar))
            {
                if (playerCar.Car != null)
                {
                    var seat = playerCar.Seat ?? playerCar.Car.DriverSeat;
                    if (seat != null && player.characterVisual != null)
                    {
                        if (seat.Player == player)
                            seat.UpdateVisual();
                        else
                            seat.PutInSeat(player);
                    }
                }
                ApplyRemoteIsolation(playerCar, player, true);
            }
        }

        /*
        private void SendKickPassengersPacket()
        {
            var currentCar = CarController.Instance.CurrentCar;
            if (currentCar == null) return;
            if (!currentCar.Driving) return;
            if (OnlineRaceManager.Instance != null && OnlineRaceManager.Instance.InLobby)
                ClientController.Instance.BroadcastCustomPacketToCurrentLobby([KickPassengersPacketVersion], KickPassengersPacketGUID, BombRushMP.Common.Networking.IMessage.SendModes.Reliable);
            else
                ClientController.Instance.BroadcastCustomPacket([KickPassengersPacketVersion], KickPassengersPacketGUID);
        }

        private PlayerCarData GetPlayerForCar(DrivableCar car)
        {
            foreach(var player in _playerCarsById)
            {
                if (player.Value.Car == car) return player.Value;
            }
            return null;
        }

        private void OnKickPassengersPacketReceived(ushort playerId, byte[] data)
        {
            if (playerId == ClientController.Instance.LocalID) return;
            if (IsRaceIsolated(playerId)) return;
            using var ms = new MemoryStream(data);
            using var reader = new BinaryReader(ms);
            var version = reader.ReadByte();
            var carController = CarController.Instance;
            if (carController == null) return;
            var car = carController.CurrentCar;
            if (car == null) return;
            if (car.Driving) return;
            var playerCar = GetPlayerForCar(car);
            if (playerCar == null) return;
            if (playerCar.Seat != null) return;
            if (playerCar.PlayerID != playerId) return;
            carController.ExitCar();
        }
        */


        private void OnLobbyItemActivated(ushort playerId, byte itemType, uint instanceId, NetworkItemPlacement placement)
        {
            PlayerItemActivated?.Invoke(playerId, itemType, instanceId, placement);
        }

        private void OnLobbyOilSpillConsumed(ushort ownerPlayerId, uint instanceId)
        {
            OilSpillConsumed?.Invoke(ownerPlayerId, instanceId);
        }

        private void OnLobbyProximityMineConsumed(ushort ownerPlayerId, uint instanceId)
        {
            ProximityMineConsumed?.Invoke(ownerPlayerId, instanceId);
        }

        private void OnLobbyHazardStackRemoved(byte hazardType, ushort ownerPlayerId, uint instanceId)
        {
            if (hazardType == 2)
                _pendingBoomBoxStackRemovals.Add(GetBoomBoxAttachKey(ownerPlayerId, instanceId));
            HazardStackRemoved?.Invoke(hazardType, ownerPlayerId, instanceId);
        }

        private void OnLobbyBoomBoxAttached(ushort senderPlayerId, ushort ownerPlayerId, uint instanceId, ushort targetPlayerId)
        {
            if (ownerPlayerId == 0 || instanceId == 0 || targetPlayerId == 0 || (senderPlayerId != ownerPlayerId && senderPlayerId != targetPlayerId))
                return;
            _pendingBoomBoxAttachTargets[GetBoomBoxAttachKey(ownerPlayerId, instanceId)] = targetPlayerId;
            BoomBoxAttached?.Invoke(ownerPlayerId, instanceId, targetPlayerId);
        }

        private void OnLobbyBoomBoxDetached(ushort senderPlayerId, ushort ownerPlayerId, uint instanceId, Vector3 velocity)
        {
            if (ownerPlayerId == 0 || instanceId == 0)
                return;
            BoomBoxDetached?.Invoke(ownerPlayerId, instanceId, velocity);
        }

        private void OnLocalRaceEnded()
        {
            _lastPlayerIconColors.Clear(); // ACTUALLY CLEAR PLEASE OR ELSE IT'LL SHOW UP ON OTHER PLAYERS
        }

        private void OnLobbyItemBoxBroken(ushort playerId, Vector3 position)
        {
            DrivableCar.ApplyNetworkItemBoxBreak(position);
        }

        private void OnLocalItemBoxBroken(Vector3 position)
        {
            var onlineRaceManager = OnlineRaceManager.Instance;
            if (onlineRaceManager != null && onlineRaceManager.InLobby)
                onlineRaceManager.BroadcastItemBoxBroken(position);
        }

        private static bool IsPlayerRepresentedByCarJack(ushort playerId)
        {
            if (!_carJackReflectionResolved)
            {
                _carJackReflectionResolved = true;
                foreach (var assembly in AppDomain.CurrentDomain.GetAssemblies())
                {
                    _carJackNetworkControllerType = assembly.GetType("CarJack.AllCityNetwork.NetworkController", false);
                    if (_carJackNetworkControllerType != null)
                        break;
                }
                if (_carJackNetworkControllerType != null)
                {
                    _carJackInstanceProperty = _carJackNetworkControllerType.GetProperty("Instance", System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.Static);
                    _carJackPlayerHasCarMethod = _carJackNetworkControllerType.GetMethod("PlayerHasCar", System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.Instance, null, new[] { typeof(ushort) }, null);
                }
            }

            if (_carJackInstanceProperty == null || _carJackPlayerHasCarMethod == null)
                return false;

            try
            {
                var instance = _carJackInstanceProperty.GetValue(null, null);
                if (instance == null)
                    return false;
                return _carJackPlayerHasCarMethod.Invoke(instance, new object[] { playerId }) is bool hasCar && hasCar;
            }
            catch
            {
                return false;
            }
        }

        public bool PlayerHasCar(ushort playerId)
        {
            if (!_playerCarsById.TryGetValue(playerId, out var playerCarData))
                return false;
            if (playerCarData.Car != null)
                return true;
            return false;
        }

        public FavoriteColor GetPlayerIconColor(ushort playerId)
        {
            return TryGetPlayerIconColor(playerId, out var color) ? color : (FavoriteColor)0;
        }

        public bool TryGetPlayerIconColor(ushort playerId, out FavoriteColor color)
        {
            if (ClientController.Instance != null && playerId == ClientController.Instance.LocalID)
            {
                color = CarController.Config != null ? CarController.Config.PlayerIconColor : (FavoriteColor)0;
                return true;
            }
            if (_playerCarsById.TryGetValue(playerId, out var playerCarData) && playerCarData.LastPacket != null)
            {
                color = playerCarData.LastPacket.PlayerIconColor;
                return true;
            }
            return _lastPlayerIconColors.TryGetValue(playerId, out color);
        }

        public DrivableCar GetPlayersCar(ushort playerId)
        {
            if (playerId == ClientController.Instance.LocalID)
                return CarController.Instance.CurrentCar;
            if (!_playerCarsById.TryGetValue(playerId, out var playerCarData))
                return null;
            return playerCarData.Car;
        }

        private void FixedUpdate()
        {
            if (ClientController.Instance == null) return;
            if (!ClientController.Instance.Connected) return;
            RecordLagSnapshot();
            _currentTick -= Time.fixedDeltaTime;
            if (_currentTick <= 0f)
            {
                var tickInterval = CarController.Config.IncreasedKartTickRate ? IncreasedTickInterval : DefaultTickInterval;
                _currentTick = tickInterval;
                Tick();
            }
        }

        public ushort GetDriver(DrivableCar car)
        {
            foreach(var playerCar in PlayerCars)
            {
                if (playerCar.Car == car)
                    return playerCar.PlayerID;
            }
            return ushort.MaxValue;
        }

        private void Tick()
        {
            var packet = new PlayerCarPacket();
            packet.Sequence = _nextOutgoingSequence++;
            packet.PlayerIconColor = CarController.Config != null ? CarController.Config.PlayerIconColor : (FavoriteColor)0;
            if (CarController.Instance.CurrentCar != null)
            {
                var car = CarController.Instance.CurrentCar;

                if (CarController.Instance.CurrentSeat == null)
                {
                    packet.CarInternalName = car.InternalName;
                    packet.CarNetworkId = car.SelectedKartNetworkId ?? string.Empty;
                }

                packet.Position = car.Rigidbody.position;
                packet.Rotation = car.Rigidbody.rotation;

                packet.Velocity = car.Rigidbody.velocity;
                packet.AngularVelocity = car.Rigidbody.angularVelocity;

                packet.ThrottleAxis = car.ThrottleAxis;
                packet.SteerAxis = car.SteerAxis;
                packet.HornHeld = car.HornHeld;
                packet.PowerSliding = car.PowerSliding;
                packet.PowerSlideBoostCharge = car.PowerSlideBoostCharge;
                packet.PowerSlideBoostReady = car.PowerSlideBoostReady;
                packet.ExhaustFireLevel = car.ExhaustFireLevel;
                packet.FlameActive = car.ReserveAmount > 0f || car.Boosting;
                packet.DriftVisualYaw = car.DriftVisualYaw;
                packet.DriftVisualTilt = car.DriftVisualTilt;
                packet.JumpAnimationActive = car.JumpAnimationActive;
                packet.SpraypaintActive = car.DriverSeat != null && car.DriverSeat.SpraypaintActive;
                packet.SprayUseSerial = car.SprayUseSerial;
                packet.SprayShakeActive = car.DriverSeat != null && car.DriverSeat.SprayShakeAnimationRequested;
                packet.JumpAnimationSerial = car.DriverSeat != null ? car.DriverSeat.JumpAnimationSerial : (byte)0;
                packet.JumpAnimationSetIndex = car.DriverSeat != null ? (byte)car.DriverSeat.JumpAnimationSetIndex : (byte)0;
                packet.BrakeActive = car.AuthoritativeBrakeActive || car.GroundBrakeTurning;
                packet.TimeTrialRevCharge = car.TimeTrialRevCharge;
                packet.TimeTrialRevving = car.TimeTrialRevving;
                packet.TimeTrialRevOvercharged = car.TimeTrialRevOvercharged;

                /*
                if (CarController.Instance.CurrentSeat != null)
                {
                    packet.PassengerSeat = CarController.Instance.CurrentSeat.SeatIndex;
                    packet.DriverPlayerID = GetDriver(car);
                }
                */

                var recolorable = car.GetComponent<RecolorableCar>();

                if (recolorable != null && recolorable.CurrentRecolor != null)
                    packet.RecolorGUID = recolorable.CurrentRecolor.Properties.RecolorGUID;
                else if (string.Equals(car.InternalName, "revline_kart", StringComparison.OrdinalIgnoreCase) && CarController.Config != null)
                    packet.RecolorGUID = RecolorableCar.GetRevlineKartRecolorGUID(CarController.Config.PlayerIconColor);
            }
            var ms = new MemoryStream();
            var writer = new BinaryWriter(ms);
            packet.Serialize(writer);
            writer.Flush();
            ClientController.Instance.BroadcastCustomPacket(ms.ToArray(), PlayerCarPacket.GUID, BombRushMP.Common.Networking.IMessage.SendModes.Unreliable);
            writer.Close();

            List<PlayerCarData> newList = null;
            Dictionary<ushort, PlayerCarData> newDict = null;
            for(var i = 0; i < PlayerCars.Count; i++)
            {
                var keep = TickCar(PlayerCars[i]);
                if (!keep && newList == null)
                {
                    newList = new List<PlayerCarData>(PlayerCars.Count);
                    newDict = new Dictionary<ushort, PlayerCarData>(PlayerCars.Count);
                    for (var j = 0; j < i; j++)
                    {
                        newList.Add(PlayerCars[j]);
                        newDict[PlayerCars[j].PlayerID] = PlayerCars[j];
                    }
                }
                if (keep && newList != null)
                {
                    newList.Add(PlayerCars[i]);
                    newDict[PlayerCars[i].PlayerID] = PlayerCars[i];
                }
            }
            if (newList != null)
            {
                PlayerCars = newList;
                _playerCarsById = newDict;
            }
        }

        private void Update()
        {
            if (Core.Instance.IsCorePaused) return;
            _specCameraBlocker.Enabled = SpectatorController.Instance != null;
            foreach (var car in PlayerCars)
            {
                if (ShouldHideRemotePlayer(car.PlayerID))
                    continue;
                if (!ClientController.Instance.Players.TryGetValue(car.PlayerID, out var ply))
                    continue;
                if (car.Seat != null)
                {
                    if (ply.Player != null)
                        ply.Player.transform.position = car.Seat.transform.position;
                }
                else if (car.Car != null && ply.Player != null)
                {
                    ply.Player.transform.position = car.Car.transform.position;
                }
            }
            UpdateRemoteCarTransforms();
            UpdateRemoteIsolationState();
            UpdateChatCanvasSortingOrder();
        }

        private void UpdateChatCanvasSortingOrder()
        {
            var chatUI = ChatUI.Instance;
            if (ReferenceEquals(chatUI, _sortedChatUI) || chatUI == null)
                return;
            _sortedChatUI = chatUI;
            var canvasTransform = chatUI.transform.Find("Canvas");
            if (canvasTransform == null)
                return;
            var canvas = canvasTransform.GetComponent<Canvas>();
            if (canvas == null)
                return;
            canvas.overrideSorting = true;
            canvas.sortingOrder = ChatCanvasSortingOrder;
        }

        private void LateUpdate()
        {
            if (Core.Instance.IsCorePaused) return;

            // Keep lobby isolation in LateUpdate after BombRushMP Update calls so non-lobby players dont appear
            foreach (var car in PlayerCars)
            {
                if (car.Car == null && car.Seat == null)
                    continue;
                if (!ClientController.Instance.Players.TryGetValue(car.PlayerID, out var ply))
                    continue;
                if (ply.Player == null || ply.Player.characterVisual == null)
                    continue;
                if (ply.Player.characterVisual.gameObject.activeSelf)
                    ply.Player.characterVisual.gameObject.SetActive(false);
            }
            ApplyConnectedPlayerIsolation();
            ApplyNameplateVisibility();
        }
    }
}
