using Revline.Common;
using Revline.Common.WhipRemix;
using CommonAPI;
using CommonAPI.Phone;
using Reptile;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;
using System.Threading.Tasks;
using UnityEngine;

namespace Revline.Plugin
{
    public class RevlineSpawnCarApp : CustomApp
    {
        private static bool _carJackLookupDone;
        private static PropertyInfo _carJackInstanceProperty;
        private static FieldInfo _carJackInstanceField;
        private static PropertyInfo _carJackCurrentCarProperty;
        private static FieldInfo _carJackCurrentCarField;
        private static readonly List<KeyValuePair<SimplePhoneButton, CarEntry>> _carButtons = new List<KeyValuePair<SimplePhoneButton, CarEntry>>();

        public override bool Available => false;
        protected virtual string Title => "Choose Kart";

        internal static bool IsInCarJackCar()
        {
            if (!_carJackLookupDone)
            {
                _carJackLookupDone = true;
                Type carControllerType = null;
                foreach (var assembly in AppDomain.CurrentDomain.GetAssemblies())
                {
                    carControllerType = assembly.GetType("CarJack.Common.CarController", false);
                    if (carControllerType != null)
                        break;
                }
                if (carControllerType != null)
                {
                    const BindingFlags staticFlags = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static;
                    const BindingFlags instanceFlags = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance;
                    _carJackInstanceProperty = carControllerType.GetProperty("Instance", staticFlags);
                    _carJackInstanceField = carControllerType.GetField("Instance", staticFlags);
                    _carJackCurrentCarProperty = carControllerType.GetProperty("CurrentCar", instanceFlags);
                    _carJackCurrentCarField = carControllerType.GetField("CurrentCar", instanceFlags);
                }
            }

            var controller = _carJackInstanceProperty?.GetValue(null, null) ?? _carJackInstanceField?.GetValue(null);
            if (controller == null)
                return false;
            return (_carJackCurrentCarProperty?.GetValue(controller, null) ?? _carJackCurrentCarField?.GetValue(controller)) != null;
        }

        public void SetBundleFilter(CarBundle bundle = null)
        {
            ScrollView.RemoveAllButtons();
            // Temp workarounds for scrolling being messed up when coming back to the app. Should probably move this to CommonAPI itself but I'm lazy atm.
            ScrollView.ResetScroll();
            ScrollView.CancelAnimation();
            foreach (var car in CarDatabase.CarByInternalName)
            {
                if (object.ReferenceEquals(car.Value, CarDatabase.CanonicalRevKartEntry))
                    continue;
                if (bundle != null && car.Value.Bundle != bundle)
                    continue;
                var carButton = CreateCarButton(car.Key);
                ScrollView.AddButton(carButton);
            }
        }

        public override void OnAppEnable()
        {
            base.OnAppEnable();
            CarCamera.ForceLookBehind = true;
        }

        public override void OnAppDisable()
        {
            base.OnAppDisable();
            CarCamera.ForceLookBehind = false;
        }

        public override void OnAppInit()
        {
            base.OnAppInit();
            CreateIconlessTitleBar(Title);
            ScrollView = PhoneScrollView.Create(this);
        }

        public override void OnAppUpdate()
        {
            base.OnAppUpdate();
            var carController = CarController.Instance;
            if (carController == null) return;
            var currentCar = carController.CurrentCar;
            if (currentCar == null) return;
            if (currentCar.Driving) return;
            MyPhone.CloseCurrentApp();
        }

        internal SimplePhoneButton CreateCarButton(string carInternalName)
        {
            var entry = CarDatabase.CarByInternalName[carInternalName];
            var button = PhoneUIUtility.CreateSimpleButton(GetCarLabel(entry));
            button.OnConfirm += () =>
            {
                PlayerData.Instance.SelectedKart = entry.NetworkIdentifier;
                PlayerData.Instance.Save();
                CarDatabase.RememberSelectedKart(entry);
                RefreshCarLabels();
                var currentCar = CarController.Instance != null ? CarController.Instance.CurrentCar : null;
                if (currentCar != null && currentCar.Driving && currentCar.SelectedKartNetworkId != entry.NetworkIdentifier && !TimeTrialManager.IsTimeTrialSessionActive)
                    RevlineFreeRoamApp.SpawnSelectedKart(MyPhone, true);
            };
            _carButtons.Add(new KeyValuePair<SimplePhoneButton, CarEntry>(button, entry));
            return button;
        }

        private static string GetCarLabel(CarEntry entry)
        {
            return object.ReferenceEquals(CarDatabase.GetSelectedKart(), entry) ? entry.DisplayName + " <color=green>[ON]</color>" : entry.DisplayName;
        }

        private static void RefreshCarLabels()
        {
            _carButtons.RemoveAll(pair => pair.Key == null);
            foreach (var pair in _carButtons)
                pair.Key.Label.text = GetCarLabel(pair.Value);
        }

    }

    public class RevlineBaseKartsApp : RevlineSpawnCarApp
    {
        protected override string Title => "Base Karts";
    }
}
