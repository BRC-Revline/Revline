using Revline.AllCityNetwork;
using Revline.Common;
using Revline.Common.WhipRemix;
using Reptile;
using UnityEngine;

namespace Revline.Plugin
{
    internal sealed partial class TimeTrialManager : MonoBehaviour
    {
        private const float TravelPlacementDelay = 0.5f;
        private const float TimeTrialSafetyWait = 0.5f; // remove
        private const string TimeTrialEndedPrompt = "Time Trial mode has ended. Would you like to stay on this track or return to where you were?";
        private const string TimeTrialEndedMessage = "Time Trial mode has ended.";
        private static int _selectedTrackStage = int.MinValue;
        private static string _selectedTrackName;
        private static bool _selectedTrackByUser;

        private struct TravelPoint
        {
            public bool Valid;
            public Stage Stage;
            public Vector3 Position;
            public Quaternion Rotation;
            public float Boost;
        }

        private TravelPoint _travelOrigin;
        private TravelPoint _pendingReturn;
        private bool _traveled;
        private int _travelStage = int.MinValue;
        private int _kartTravelStage = int.MinValue;
        private bool _travelBeginPending;

        internal static bool HasSelectedTrack => _selectedTrackStage != int.MinValue;
        internal static bool HasUserSelectedTrack => HasSelectedTrack && _selectedTrackByUser;
        internal static string SelectedTrackName => _selectedTrackName;
        internal static Stage SelectedStage => HasSelectedTrack ? (Stage)_selectedTrackStage : Core.Instance.BaseModule.CurrentStage;
        internal static bool SelectedTrackChanged => HasSelectedTrack && _selectedTrackStage != (int)Core.Instance.BaseModule.CurrentStage;

        internal static void SelectTrack(int stage, string name, bool byUser = true)
        {
            _selectedTrackStage = stage;
            _selectedTrackName = name;
            _selectedTrackByUser = byUser;
        }

        private void StartOnSelectedTrack()
        {
            _pendingReturn = default;
            if (!_active)
            {
                _traveled = false;
                _travelOrigin = CaptureTravelPoint();
            }
            if (!SelectedTrackChanged)
            {
                Begin();
                return;
            }
            var online = OnlineRaceManager.Instance;
            var quickRace = QuickRaceManager.Instance;
            if (_onlineRaceSessionActive || (online != null && online.InLobby) || (quickRace != null && quickRace.IsActive))
            {
                Core.Instance.UIManager.ShowNotification("Dude, you're in an Online Race. You can't start a time trial now!");
                return;
            }
            if (_active)
                QuitLocalTimeTrial();
            _traveled = true;
            _travelStage = _selectedTrackStage;
            SetTravelBeginPending(true);
            Core.Instance.BaseModule.StageManager.ExitCurrentStage((Stage)_selectedTrackStage);
        }

        internal static void GoToTrackInKart(int stage)
        {
            if (_instance == null)
                Initialize();
            var controller = CarController.Instance;
            if (controller != null && controller.CurrentCar != null)
                CarDatabase.RememberSelectedKart(controller.CurrentCar);
            _instance._kartTravelStage = stage;
            Core.Instance.BaseModule.StageManager.ExitCurrentStage((Stage)stage);
        }

        private bool HandleStageTransition(DrivableCar car, StageTransition transition)
        {
            var controller = CarController.Instance;
            if (controller == null || controller.CurrentCar != car || !car.Driving)
                return false;
            if (_kartTravelStage != int.MinValue)
                return true;
            if (WorldHandler.instance == null || WorldHandler.instance.currentEncounter != null)
                return false;
            if (!transition.allowEntry && !transition.ChapterReached(transition.entryFromChapter))
                return false;
            Revline.Travel.RevlineStageTransitions.Remember(transition);
            GoToTrackInKart((int)transition.GetStageToLoad());
            return true;
        }

        private bool CanPromptReturnFromTravel => _traveled && _travelOrigin.Valid;

        private void PromptReturnFromTravel()
        {
            if (!CanPromptReturnFromTravel)
            {
                Core.Instance.UIManager.ShowNotification(TimeTrialEndedMessage);
                return;
            }
            if (CanPromptReturnFromTravel && RevlineYesNoNotification.Show(TimeTrialEndedPrompt, "Stay", "Return", StayAfterTravel, ReturnFromTravel))
                return;
            ReturnFromTravel();
        }

        private void StayAfterTravel()
        {
            _travelOrigin = default;
            _traveled = false;
        }

        private void ReturnFromTravel()
        {
            var origin = _travelOrigin;
            var traveled = _traveled;
            _travelOrigin = default;
            _traveled = false;
            if (!traveled || !origin.Valid)
                return;
            _pendingReturn = origin;
            if (Core.Instance.BaseModule.CurrentStage == origin.Stage)
                StartCoroutine(PlaceAtPendingReturn());
            else
                Core.Instance.BaseModule.StageManager.ExitCurrentStage(origin.Stage);
        }

        private void OnStagePostInitialization()
        {
            var stage = (int)Core.Instance.BaseModule.CurrentStage;
            var kartTravelStage = _kartTravelStage;
            _kartTravelStage = int.MinValue;
            if (kartTravelStage == stage)
                StartCoroutine(SpawnKartAfterTravel(stage));
            var travelStage = _travelStage;
            _travelStage = int.MinValue;
            if (travelStage == stage)
            {
                StartCoroutine(BeginAfterTravel(stage));
                return;
            }
            SetTravelBeginPending(false);
            _traveled = false;
            _travelOrigin = default;
            if (_pendingReturn.Valid && (int)_pendingReturn.Stage == stage)
                StartCoroutine(PlaceAtPendingReturn());
            else
                _pendingReturn = default;
        }

        private System.Collections.IEnumerator SpawnKartAfterTravel(int stage)
        {
            yield return new WaitForSecondsRealtime(TravelPlacementDelay);
            var controller = CarController.Instance;
            if (_active || controller == null || controller.CurrentCar != null || (int)Core.Instance.BaseModule.CurrentStage != stage)
                yield break;
            var entry = CarDatabase.GetLastSelectedKartOrPreferred();
            var player = WorldHandler.instance != null ? WorldHandler.instance.GetCurrentPlayer() : null;
            if (entry == null || player == null)
                yield break;
            CarController.Config.RefreshFavoriteColor();
            var carObject = RevlineCarFactory.Instantiate(entry);
            var spawner = WorldHandler.instance.stageEntrySpawner;
            carObject.transform.SetPositionAndRotation(player.transform.position, spawner != null ? spawner.transform.rotation : player.transform.rotation);
            var car = carObject.GetComponent<DrivableCar>();
            if (car == null)
            {
                Destroy(carObject);
                yield break;
            }
            car.Initialize();
            var recolorable = car.GetComponent<RecolorableCar>();
            if (recolorable != null)
                recolorable.ApplySavedRecolor();
            controller.EnterCar(car);
        }

        private System.Collections.IEnumerator BeginAfterTravel(int stage)
        {
            yield return new WaitForSecondsRealtime(TravelPlacementDelay + TimeTrialSafetyWait);
            if (_active || (int)Core.Instance.BaseModule.CurrentStage != stage)
            {
                SetTravelBeginPending(false);
                yield break;
            }
            Begin();
            SetTravelBeginPending(false);
            if (_active)
                yield break;
            _traveled = false;
            _travelOrigin = default;
        }

        private void SetTravelBeginPending(bool pending)
        {
            if (_travelBeginPending == pending)
                return;
            _travelBeginPending = pending;
            RevlineRaceEvents.RaiseRaceArrivalChanged(pending);
        }

        private System.Collections.IEnumerator PlaceAtPendingReturn()
        {
            yield return new WaitForSecondsRealtime(TravelPlacementDelay);
            var point = _pendingReturn;
            _pendingReturn = default;
            if (!point.Valid || Core.Instance.BaseModule.CurrentStage != point.Stage)
                yield break;
            var world = WorldHandler.instance;
            var player = world != null ? world.GetCurrentPlayer() : null;
            if (player == null)
                yield break;
            world.PlaceCurrentPlayerAt(point.Position, point.Rotation, true);
            player.boostCharge = point.Boost;
        }

        private static TravelPoint CaptureTravelPoint()
        {
            var world = WorldHandler.instance;
            var player = world != null ? world.GetCurrentPlayer() : null;
            if (player == null)
                return default;
            return new TravelPoint
            {
                Valid = true,
                Stage = Core.Instance.BaseModule.CurrentStage,
                Position = player.transform.position,
                Rotation = player.transform.rotation,
                Boost = player.boostCharge
            };
        }
    }
}
