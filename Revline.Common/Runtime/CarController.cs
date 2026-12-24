using Revline.Common;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using UnityEngine;
using UnityEngine.Video;



#if PLUGIN
using Rewired;
using Reptile;
using Reptile.Phone;
#endif
using System.Runtime.ConstrainedExecution;
using System.IO;

namespace Revline.Common
{
    public class CarController : MonoBehaviour
    {
        // car enter exit / player state / driving camera
        public static CarController Instance { get; private set; }
        public static ICarConfig Config;

        public static bool TimeTrialActive { get; set; }
        public static bool OnlineRaceActive { get; set; }
        public static bool OnlineRaceItemsEnabled { get; set; } = true;
        public static Func<bool> IsRaceFinished;
        public static int OnlineRaceBoostChargeCount { get; set; }
        public static bool AllowPhoneInCar { get; set; }
        public static bool CanInteract { get; set; }
        public static bool KartGraffitiActive { get; set; }

        public static bool RaceMenuInputLocked { get; set; }
        public static float LocalItemPressTime { get; set; } = float.NegativeInfinity;
        public static bool MirrorModeForced { get; set; }

        // don't spoil this pls
        public static bool MirrorModeActive => MirrorModeForced || MirrorModeCodeEntered;
        private static string _mirrorModeCodeSource;
        private static bool _mirrorModeCodeEntered;

        private static bool MirrorModeCodeEntered
        {
            get
            {
                var code = Config != null ? Config.SecretCode : null;
                if (!ReferenceEquals(code, _mirrorModeCodeSource))
                {
                    _mirrorModeCodeSource = code;
                    _mirrorModeCodeEntered = code != null && string.Equals(code.Trim(), SecretCodes.MirrorMode, StringComparison.OrdinalIgnoreCase);
                }
                return _mirrorModeCodeEntered;
            }
        }

        private static string _freecamCodeSource;
        private static bool _freecamCodeEntered;

        public static bool FreecamActive
        {
            get
            {
                var code = Config != null ? Config.SecretCode : null;
                if (!ReferenceEquals(code, _freecamCodeSource))
                {
                    _freecamCodeSource = code;
                    _freecamCodeEntered = code != null && string.Equals(code.Trim(), SecretCodes.Freecam, StringComparison.OrdinalIgnoreCase);
                }
                return _freecamCodeEntered;
            }
        }

        private static string _notContributorCodeSource;
        private static bool _notContributorCodeEntered;

        public static bool NotContributorCodeEntered
        {
            get
            {
                var code = Config != null ? Config.SecretCode : null;
                if (!ReferenceEquals(code, _notContributorCodeSource))
                {
                    _notContributorCodeSource = code;
                    _notContributorCodeEntered = code != null && string.Equals(code.Trim(), SecretCodes.NotContributor, StringComparison.OrdinalIgnoreCase);
                }
                return _notContributorCodeEntered;
            }
        }

        private static string _bananaCodeSource;
        private static bool _bananaCodeEntered;

        public static bool BananaCodeEntered
        {
            get
            {
                var code = Config != null ? Config.SecretCode : null;
                if (!ReferenceEquals(code, _bananaCodeSource))
                {
                    _bananaCodeSource = code;
                    _bananaCodeEntered = code != null && string.Equals(code.Trim(), SecretCodes.Banana, StringComparison.OrdinalIgnoreCase);
                }
                return _bananaCodeEntered;
            }
        }

        private static string _testIntroCodeSource;
        private static bool _testIntroCodeEntered;

        public static bool TestIntroCodeEntered
        {
            get
            {
                var code = Config != null ? Config.SecretCode : null;
                if (!ReferenceEquals(code, _testIntroCodeSource))
                {
                    _testIntroCodeSource = code;
                    _testIntroCodeEntered = code != null && string.Equals(code.Trim(), SecretCodes.TestIntro, StringComparison.OrdinalIgnoreCase);
                }
                return _testIntroCodeEntered;
            }
        }
        public static Action OnPlayerExitingCar;
        public static Action OnPlayerEnteredCar;
        public static Action<DrivableCar, DrivableCar> OnPlayerSwappedCar;
        public DrivableCar CurrentCar;
        public CarPassengerSeat CurrentSeat;

#if PLUGIN
        public static Func<List<MinimapMarkerInfo>> GetOnlineMinimapMarkers;
        public static Func<List<MinimapMarkerInfo>> GetGhostMinimapMarkers;
        public static Func<List<MinimapNpcMarkerInfo>> GetNpcMinimapMarkers;
        public static Func<int> GetLocalRacePosition;
        public static Func<int?> GetChatCanvasSortingOrder;
        public static Func<bool> IsChatFocused;
        public static Func<Reptile.Player, bool> GetNetworkSprayCanHeld;
        private static CanvasGroup _gameplayCanvasGroup;
        private static bool _gameplayUiStateSaved;
        private static float _savedGameplayUiAlpha;
        private static bool _savedGameplayUiInteractable;
        private static bool _savedGameplayUiBlocksRaycasts;
        private static IGamepadTemplate _selectGamepad;
        private static float _nextSelectGamepadSearchTime;
        private static bool _selectHeld;
        private static int _dPadFrame = -1;
        private static Vector2 _dPad;
        private CarSpeedometerHud _speedometerHud;
        private MinimapHud _minimapHud;

        private sealed class SegmentedDeathPlaneState
        {
            public Teleport Teleport;
            public bool TeleportEnabled;
            public Collider[] Colliders;
            public bool[] ColliderEnabled;
        }

        private readonly Dictionary<int, SegmentedDeathPlaneState> _segmentedDeathPlanes = new Dictionary<int, SegmentedDeathPlaneState>();
        private bool _segmentedDeathPlanesDisabled;
        private bool _segmentedDeathPlanesDirty = true;
#endif


#if PLUGIN
        public static Action<Reptile.Player> OnPlayerVisualUpdated;
#endif

        public static void Initialize(ICarConfig config)
        {
            Config = config;
#if PLUGIN
            StageManager.OnStageInitialized += StageManager_OnStageInitialized;
#endif
        }

        #if PLUGIN
        private static void StageManager_OnStageInitialized()
        {
            Create();
            // CreateResources();
        }

        public static bool GetSelectButtonDown()
        {
            var gamepad = GetSelectGamepad();
            bool held;
            if (gamepad != null)
            {
                var select = gamepad.center1;
                held = select != null && select.value;
            }
            else
            {
                held = Input.GetKey(KeyCode.JoystickButton6);
            }
            var pressed = held && !_selectHeld;
            _selectHeld = held;
            return pressed || Input.GetKeyDown(KeyCode.Backspace);
        }

        private static IGamepadTemplate GetSelectGamepad()
        {
            if (_selectGamepad != null && _selectGamepad.controller != null && _selectGamepad.controller.isConnected)
                return _selectGamepad;
            if (Time.unscaledTime < _nextSelectGamepadSearchTime || !ReInput.isReady)
                return null;
            _nextSelectGamepadSearchTime = Time.unscaledTime + 1f;
            var controller = ReInput.players.GetPlayer(0).controllers.GetFirstControllerWithTemplate<IGamepadTemplate>();
            _selectGamepad = controller?.GetTemplate<IGamepadTemplate>();
            return _selectGamepad;
        }

        public static Vector2 GetGamepadDPad()
        {
            if (_dPadFrame == Time.frameCount)
                return _dPad;
            _dPadFrame = Time.frameCount;
            _dPad = Vector2.zero;
            if (!ReInput.isReady || ReInput.controllers.joystickCount == 0)
                return _dPad;
            _dPad = new Vector2(
                (GetJoystickActionHeld(TRInputId.PhoneMoveRight) ? 1f : 0f) - (GetJoystickActionHeld(TRInputId.PhoneMoveLeft) ? 1f : 0f),
                (GetJoystickActionHeld(TRInputId.PhoneMoveUp) ? 1f : 0f) - (GetJoystickActionHeld(TRInputId.PhoneMoveDown) ? 1f : 0f));
            return _dPad;
        }

        private static bool GetJoystickActionHeld(int actionId)
        {
            foreach (var map in ReInput.players.GetPlayer(0).controllers.maps.ButtonMapsWithAction(actionId, false))
            {
                var controller = map.controllerMap != null ? map.controllerMap.controller : null;
                if (controller != null && controller.type == ControllerType.Joystick && controller.GetButtonById(map.elementIdentifierId))
                    return true;
            }
            return false;
        }

        public static bool GetSprayButtonHeld()
        {
            if (!ReInput.isReady)
                return false;
            foreach (var map in ReInput.players.GetPlayer(0).controllers.maps.ButtonMapsWithAction(TRInputId.spray, false))
            {
                var controller = map.controllerMap != null ? map.controllerMap.controller : null;
                if (controller != null && controller.GetButtonById(map.elementIdentifierId))
                    return true;
            }
            return false;
        }

        public static bool GetBrakeButtonDown()
        {
            if (!ReInput.isReady)
                return false;
            foreach (var map in ReInput.players.GetPlayer(0).controllers.maps.ButtonMapsWithAction(PlayerData.GetControlInput(RevlineControl.Brake), false))
            {
                var controller = map.controllerMap != null ? map.controllerMap.controller : null;
                if (controller != null && controller.GetButtonDownById(map.elementIdentifierId))
                    return true;
            }
            return false;
        }


        /*
        private static void CreateResources()
        {
            var assets = CarAssets.Instance;
            var resources = assets.MainBundle.Bundle.LoadAsset<GameObject>("assets/prefabs/car resources.prefab");
            if (resources == null)
                throw new InvalidDataException("The Revline bundle does not contain assets/prefabs/car resources.prefab.");
            Instantiate(resources);
        }
        */

        public static CarController Create()
        {
            var gameObject = new GameObject("Car Controller");
            return gameObject.AddComponent<CarController>();
        }

        private void Awake()
        {
            Instance = this;
#if PLUGIN
            _speedometerHud = gameObject.AddComponent<CarSpeedometerHud>();
            _minimapHud = gameObject.AddComponent<MinimapHud>();
            UnityEngine.SceneManagement.SceneManager.sceneLoaded += OnSceneLoaded;
#endif
        }

        private static CanvasGroup ResolveGameplayCanvasGroup()
        {
            if (_gameplayCanvasGroup != null)
                return _gameplayCanvasGroup;

            _gameplayUiStateSaved = false;
            var uiManager = Core.Instance?.UIManager;
            if (uiManager == null)
                return null;

            try
            {
                if (uiManager.gameplay == null || uiManager.gameplay.gameplayScreen == null)
                    return null;

                var gameplayObject = uiManager.gameplay.gameplayScreen.gameObject;
                _gameplayCanvasGroup = gameplayObject.GetComponent<CanvasGroup>();
                if (_gameplayCanvasGroup == null)
                    _gameplayCanvasGroup = gameplayObject.AddComponent<CanvasGroup>();
            }
            catch
            {
                _gameplayCanvasGroup = null;
            }

            return _gameplayCanvasGroup;
        }

        private static void SetGameplayUiHidden(bool hidden)
        {
            var canvasGroup = ResolveGameplayCanvasGroup();
            if (canvasGroup == null)
                return;

            if (hidden)
            {
                if (!_gameplayUiStateSaved)
                {
                    _savedGameplayUiAlpha = canvasGroup.alpha;
                    _savedGameplayUiInteractable = canvasGroup.interactable;
                    _savedGameplayUiBlocksRaycasts = canvasGroup.blocksRaycasts;
                    _gameplayUiStateSaved = true;
                }

                canvasGroup.alpha = 0f;
                canvasGroup.interactable = false;
                canvasGroup.blocksRaycasts = false;
                return;
            }

            if (_gameplayUiStateSaved)
            {
                canvasGroup.alpha = _savedGameplayUiAlpha;
                canvasGroup.interactable = _savedGameplayUiInteractable;
                canvasGroup.blocksRaycasts = _savedGameplayUiBlocksRaycasts;
            }

            _gameplayUiStateSaved = false;
        }

        private void OnSceneLoaded(UnityEngine.SceneManagement.Scene scene, UnityEngine.SceneManagement.LoadSceneMode mode)
        {
            _segmentedDeathPlanesDirty = true;
        }

        private void OnDestroy()
        {
            UnityEngine.SceneManagement.SceneManager.sceneLoaded -= OnSceneLoaded;
            _speedometerHud?.Hide();
            _minimapHud?.Hide();
            AllowPhoneInCar = false;
            RaceMenuInputLocked = false;
            SetSegmentedDeathPlanesDisabled(false);
            SetGameplayUiHidden(false);

            if (Instance == this)
            {
                TimeTrialActive = false;
                Instance = null;
            }
        }

        private void Update()
        {
            UpdateSegmentedDeathPlanes();
            if (Core.Instance.IsCorePaused) return;
            if (RevlineYesNoNotification.TestYesNoNotification && Input.GetKeyDown(KeyCode.Slash))
                RevlineYesNoNotification.Show("This is a test.", "Yesh", "Nope");
            if (RevlineAchievementNotification.TestAchievement && Config != null && Config.DeveloperMode && Input.GetKeyDown(KeyCode.Slash))
                RevlineAchievementNotification.Show("+10 REP - The Spin Cycle");
            if (CurrentCar != null)
            {
                var player = WorldHandler.instance.GetCurrentPlayer();
                if (CurrentSeat != null)
                    player.transform.position = CurrentSeat.transform.position;
                else
                    player.transform.position = CurrentCar.transform.position;
                var flatForward = (CurrentCar.transform.forward - Vector3.Project(CurrentCar.transform.forward, Vector3.up)).normalized;
                player.SetRotHard(Quaternion.LookRotation(flatForward, Vector3.up));
                UpdatePhoneInCar();
            }

        }

        private void UpdateSegmentedDeathPlanes()
        {
            var shouldDisable = Config != null && Config.DisableDeathPlanesInFreeRoam && !TimeTrialActive && !OnlineRaceActive && CurrentCar == null;
            if (!shouldDisable) // disable segmented DeathPlanes while kart is not in segment
            {
                if (_segmentedDeathPlanesDisabled)
                    SetSegmentedDeathPlanesDisabled(false);
                return;
            }

            if (_segmentedDeathPlanesDisabled && !_segmentedDeathPlanesDirty)
                return;
            _segmentedDeathPlanesDirty = false;
            if (_segmentedDeathPlanesDisabled)
                RefreshSegmentedDeathPlanes();
            SetSegmentedDeathPlanesDisabled(true);

        }

        private void RefreshSegmentedDeathPlanes()
        {
            var teleports = UnityEngine.Object.FindObjectsOfType<Teleport>(true);
            for (var index = 0; index < teleports.Length; index++)
            {
                var teleport = teleports[index];
                if (teleport == null || !IsSegmentedDeathPlane(teleport.transform))
                    continue;
                var instanceId = teleport.GetInstanceID();
                if (_segmentedDeathPlanes.ContainsKey(instanceId))
                    continue;
                var colliders = teleport.GetComponentsInChildren<Collider>(true);
                var colliderStates = new bool[colliders.Length];
                for (var colliderIndex = 0; colliderIndex < colliders.Length; colliderIndex++)
                    colliderStates[colliderIndex] = colliders[colliderIndex] != null && colliders[colliderIndex].enabled;
                _segmentedDeathPlanes.Add(instanceId, new SegmentedDeathPlaneState
                {
                    Teleport = teleport,
                    TeleportEnabled = teleport.enabled,
                    Colliders = colliders,
                    ColliderEnabled = colliderStates
                });
            }
        }

        private void SetSegmentedDeathPlanesDisabled(bool disabled)
        {
            if (disabled && !_segmentedDeathPlanesDisabled)
                RefreshSegmentedDeathPlanes();
            foreach (var pair in _segmentedDeathPlanes)
            {
                var state = pair.Value;
                if (state == null || state.Teleport == null)
                    continue;
                state.Teleport.enabled = disabled ? false : state.TeleportEnabled;

                for (var index = 0; index < state.Colliders.Length; index++)
                {
                    var collider = state.Colliders[index];
                    if (collider != null)
                        collider.enabled = disabled ? false : state.ColliderEnabled[index];

                }
            }
            _segmentedDeathPlanesDisabled = disabled;

        }

        private static bool IsSegmentedDeathPlane(Transform transform)
        {
            var hasDeathName = TrackToolboxLookup.FindDeathPlane(transform) != null;
            var hasSegmentName = TrackToolboxLookup.Get(transform).Segment != null;

            for (var current = transform; current != null; current = current.parent)
            {
                var name = current.name;
                if (!hasDeathName && name.IndexOf("Death", StringComparison.OrdinalIgnoreCase) >= 0)
                    hasDeathName = true;
                if (!hasSegmentName && ContainsSegmentToken(name))
                    hasSegmentName = true;
                if (hasDeathName && hasSegmentName)
                    return true;
            }

            return false;
        }

        private static bool ContainsSegmentToken(string value)
        {
            if (string.IsNullOrEmpty(value))
                return false;
            for (var index = 0; index + 1 < value.Length; index++)
            {
                if (value[index] != 'S' && value[index] != 's')
                    continue;
                if (!char.IsDigit(value[index + 1]))
                    continue;
                if (index > 0 && char.IsLetterOrDigit(value[index - 1]))
                    continue;
                return true;
            }
            return false;
        }


        private void UpdatePhoneInCar()
        {
            var player = WorldHandler.instance.GetCurrentPlayer();
            if (AllowPhoneInCar) // keep phone state sync while player in a car?
            {
                player.characterVisual.SetPhone(false);
                return;
            }
            var state = player.phone.state;
            if (state == Phone.PhoneState.OFF || state == Phone.PhoneState.SHUTTINGDOWN || (state >= Phone.PhoneState.NOTIFICATION_OUTER && state <= Phone.PhoneState.NOTIFICATION_END))
                return;
            player.phone.TurnOff(false);
            player.characterVisual.SetPhone(false);
        }

        public static bool IsPhoneOut()
        {
            var worldHandler = WorldHandler.instance;
            var player = worldHandler != null ? worldHandler.GetCurrentPlayer() : null;
            var phone = player != null ? player.phone : null;
            return phone != null && phone.state != Phone.PhoneState.OFF && phone.state != Phone.PhoneState.SHUTTINGDOWN;
        }

        private CarCamera MakeCamera(GameObject go)
        {
            var cam = go.AddComponent<CarCamera>();
            cam.ObstructionMask = Layers.Junk | Layers.VertSurface | Layers.Default | Layers.NonStableSurface | Layers.Wallrun;
            return cam;
        }


        /*
        public void EnterCarAsPassenger(DrivableCar car, int seatIndex) // not needed for rev, remove this later
        {
            if (CurrentCar != null)
            {
                CurrentCar.Driving = false;
                CurrentCar.InCar = false;
            }
            var seat = car.GetPassengerSeat(seatIndex);
            CurrentCar = car;
            CurrentSeat = seat;
            car.Driving = false;
            car.InCar = true;
            var player = WorldHandler.instance.GetCurrentPlayer();
            player.phone.TurnOff(false);
            player.StopHoldSpraycan();
            player.characterVisual.SetPhone(false);
            car.GroundMask = player.motor.groundDetection.groundMask;
            player.DisablePlayer();
            player.CompletelyStop();
            player.gameObject.SetActive(false);
            player.interactionCollider.transform.parent = seat.transform;
            player.interactionCollider.transform.SetLocalPositionAndRotation(Vector3.zero, Quaternion.identity);
            var gameplayCamera = GameplayCamera.instance;
            gameplayCamera.enabled = false;
            var cameraComponent = gameplayCamera.GetComponent<CarCamera>();
            if (cameraComponent == null)
                cameraComponent = MakeCamera(gameplayCamera.gameObject);
            cameraComponent.SetTarget(car);
            player.FlushInput();
            seat.PutInSeat(player);
            SetGameplayUiHidden(true);
            _speedometerHud?.Show(car);
            _minimapHud?.Show(car);
            OnPlayerEnteredCar?.Invoke();
        }
        */

        public void EnterCar(DrivableCar car, bool keepPhone = false)
        {
            var player = WorldHandler.instance.GetCurrentPlayer();
            var enterVelocity = player.GetVelocity();
            if (CurrentCar != null)
            {
                CurrentCar.Driving = false;
                CurrentCar.InCar = false;
                enterVelocity = CurrentCar.Rigidbody.velocity;
            }
            CurrentCar = car;
            CurrentSeat = null;
            car.Driving = true;
            car.InCar = true;
            if (!keepPhone)
                player.phone.TurnOff(false);
            player.StopHoldSpraycan();
            player.characterVisual.SetPhone(false);
            car.GroundMask = player.motor.groundDetection.groundMask & ~((1 << Layers.Junk) | (1 << Layers.NonCollidingJunk));
            player.DisablePlayer();
            player.CompletelyStop();
            player.gameObject.SetActive(false);
            player.interactionCollider.transform.parent = car.transform;
            player.interactionCollider.transform.SetLocalPositionAndRotation(Vector3.zero, Quaternion.identity);
            var gameplayCamera = GameplayCamera.instance;
            gameplayCamera.enabled = false;
            var cameraComponent = gameplayCamera.GetComponent<CarCamera>();
            if (cameraComponent != null)
                DestroyImmediate(cameraComponent);
            cameraComponent = MakeCamera(gameplayCamera.gameObject);
            cameraComponent.SetTarget(car);
            player.FlushInput();
            car.EnterCar(player);
            car.Rigidbody.velocity = enterVelocity;
            SetGameplayUiHidden(true);
            _speedometerHud?.Show(car);
            _minimapHud?.Show(car);
            OnPlayerEnteredCar?.Invoke();
        }

        public void ExitCar(bool keepPhone = false)
        {
            if (!keepPhone)
            {
                AllowPhoneInCar = false;
                RaceMenuInputLocked = false;
            }
            var car = CurrentCar;
            if (CurrentCar == null)
            {
                _speedometerHud?.Hide();
                _minimapHud?.Hide();
                SetGameplayUiHidden(false);
                return;
            }

            OnPlayerExitingCar?.Invoke();
            var exitVelocity = CurrentCar.Rigidbody.velocity;
            var wasPassenger = false;
            if (CurrentCar.Driving)
                CurrentCar.ExitCar();
            else
            {
                wasPassenger = true;
                CurrentSeat.ExitSeat();
            }
            CurrentCar.Driving = false;
            CurrentCar.InCar = false;
            CurrentSeat = null;
            CurrentCar = null;

            var gameplayCamera = GameplayCamera.instance;
            gameplayCamera.enabled = true;
            var cameraComponent = gameplayCamera.GetComponent<CarCamera>();     
            if (cameraComponent != null)
                Destroy(cameraComponent);
            var player = WorldHandler.instance.GetCurrentPlayer();
            player.gameObject.SetActive(true);
            var rootObject = player.transform.Find("RootObject");
            player.interactionCollider.transform.parent = rootObject;
            player.interactionCollider.transform.SetLocalPositionAndRotation(Vector3.zero, Quaternion.identity);
            player.characterVisual.transform.SetAsLastSibling();
            player.EnablePlayer();
            gameplayCamera.ResetCameraPositionRotation();
            player.SetVelocity(exitVelocity);
            _speedometerHud?.Hide();
            _minimapHud?.Hide();
            
            SetGameplayUiHidden(false);
            if (!wasPassenger)
                Destroy(car.gameObject);
        }

        public void SwapCar(DrivableCar car, bool keepPhone = false)
        {
            var oldCar = CurrentCar;
            if (oldCar == null || !oldCar.Driving)
            {
                EnterCar(car, keepPhone);
                return;
            }
            car.transform.SetPositionAndRotation(oldCar.transform.position, oldCar.transform.rotation);
            car.TimeTrialControlLocked = oldCar.TimeTrialControlLocked;
            car.TimeTrialRevInputEnabled = oldCar.TimeTrialRevInputEnabled;
            var angularVelocity = oldCar.Rigidbody.angularVelocity;
            oldCar.ExitCar();
            EnterCar(car, keepPhone);
            car.Rigidbody.angularVelocity = angularVelocity;
            OnPlayerSwappedCar?.Invoke(oldCar, car);
            Destroy(oldCar.gameObject);
        }
#endif
    }
}
