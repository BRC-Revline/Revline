using CommonAPI.Phone;
using Revline.Common;
using Revline.Common.WhipRemix;
using Revline.Plugin.TrackSelect;
using Revline.Revette;
using Reptile;
using System;

namespace Revline.Plugin
{
    public class RevlineFreeRoamApp : CustomApp
    {
        private SimplePhoneButton _vellaCityButton;
        public override bool Available => false;

        internal static void Initialize()
        {
            CarController.OnPlayerExitingCar += OnPlayerExitingCar;
        }

        private static void OnPlayerExitingCar()
        {
            var car = CarController.Instance != null ? CarController.Instance.CurrentCar : null;
            if (car != null && car.GetOutOfCarButtonNew)
                ShowVellaCityExitHint();
        }

        internal static void ShowVellaCityExitHint()
        {
            var data = PlayerData.Instance;
            if (data == null || data.VellaCityExitHintShown || !RevlineRaceMenuApp.IsFreeRoam())
                return;
            var pitStopStage = RevetteManager.PitStopStage;
            if (pitStopStage == Stage.hideout || Core.Instance.BaseModule.CurrentStage != pitStopStage)
                return;
            data.VellaCityExitHintShown = true;
            Core.Instance.UIManager.ShowNotification("Exited <color=\"yellow\">Free Roam</color>. Feel free to explore, but some <color=\"yellow\">collectables</color> can only be obtained in a kart!");
        }

        public override void OnAppInit()
        {
            base.OnAppInit();
            CreateIconlessTitleBar("Free Roam");
            ScrollView = PhoneScrollView.Create(this);

            var driveHereButton = PhoneUIUtility.CreateSimpleButton("Drive Here!");
            driveHereButton.OnConfirm += () =>
            {
                if (RevlineSpawnCarApp.IsInCarJackCar())
                {
                    Core.Instance.UIManager.ShowNotification("You're already in a car, dude. Stop it.");
                    return;
                }
                var carController = CarController.Instance;
                if (carController != null)
                {
                    var car = carController.CurrentCar;
                    if (car != null && !car.Driving)
                    {
                        return;
                    }
                }
                /*
                if (CarAssets.Instance.Bundles.Count == 1)
                {
                    MyPhone.GetAppInstance<RevlineSpawnCarApp>().SetBundleFilter(null);
                    MyPhone.OpenApp(typeof(RevlineSpawnCarApp));
                }
                else
                {
                    MyPhone.OpenApp(typeof(RevlineSpawnCarByBundleApp));
                }
                */
                SpawnSelectedKart(MyPhone);
            };
            ScrollView.AddButton(driveHereButton);

            UpdateVellaCityButton();

            var trackSelectButton = PhoneUIUtility.CreateSimpleButton("Go to Track...");
            trackSelectButton.OnConfirm += () => MyPhone.OpenApp(typeof(RevlineTrackSelectApp));
            ScrollView.AddButton(trackSelectButton);
        }

        public override void OnAppEnable()
        {
            base.OnAppEnable();
            UpdateVellaCityButton();
        }

        private void UpdateVellaCityButton()
        {
            var pitStopStage = RevetteManager.PitStopStage;
            var inVellaCity = pitStopStage != Stage.hideout && Core.Instance.BaseModule.CurrentStage == pitStopStage;
            if (inVellaCity)
            {
                if (_vellaCityButton != null)
                {
                    ScrollView.RemoveButton(_vellaCityButton);
                    _vellaCityButton = null;
                }
                return;
            }
            if (_vellaCityButton != null)
            {
                _vellaCityButton.Label.SetText(GetVellaCityLabel());
                return;
            }
            _vellaCityButton = PhoneUIUtility.CreateSimpleButton(GetVellaCityLabel());
            _vellaCityButton.OnConfirm += () =>
            {
                if (!RevetteManager.PitStopUnlocked)
                {
                    Core.Instance.UIManager.ShowNotification("Go back and speak to Revette.");
                    return;
                }
                if (RevlineRaceMenuApp.IsOpen)
                    RevlineRaceMenuApp.ForceClose();
                TimeTrialManager.GoToTrackInKart((int)RevetteManager.PitStopStage);
            };
            ScrollView.InsertButton(1, _vellaCityButton);
        }

        private static string GetVellaCityLabel()
        {
            return RevetteManager.PitStopUnlocked ? "Go to Vella City!" : "???";
        }

        internal static void SpawnSelectedKart(Reptile.Phone.Phone phone, bool keepPhone = false)
        {
            var entry = CarDatabase.GetSelectedKart();
            var player = WorldHandler.instance != null ? WorldHandler.instance.GetCurrentPlayer() : null;
            if (entry == null || player == null)
                return;
            var currentCar = CarController.Instance.CurrentCar;
            var swap = keepPhone && currentCar != null && currentCar.Driving;
            if (!swap)
            {
                CarController.Instance.ExitCar(keepPhone);
                if (!keepPhone)
                    phone.ReturnToHome();
            }
            CarController.Config.RefreshFavoriteColor();
            CarDatabase.RememberSelectedKart(entry);
            var carGO = RevlineCarFactory.Instantiate(entry);
            carGO.transform.position = player.transform.position;
            carGO.transform.rotation = player.transform.rotation;
            var car = carGO.GetComponent<DrivableCar>();
            if (car == null)
                throw new InvalidOperationException($"{entry.Prefab.name} could not be converted to a Revline drivable car.");
            car.Initialize();
            var recolorableCar = car.GetComponent<RecolorableCar>();
            if (recolorableCar != null)
                recolorableCar.ApplySavedRecolor();
            if (swap)
                CarController.Instance.SwapCar(car, keepPhone);
            else
                CarController.Instance.EnterCar(car, keepPhone);
        }
    }
}
