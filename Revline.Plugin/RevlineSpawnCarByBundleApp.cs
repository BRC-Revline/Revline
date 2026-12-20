using Revline.Common;
using CommonAPI.Phone;
using Reptile;
using System;
using System.Linq;

namespace Revline.Plugin
{
    public class RevlineSpawnCarByBundleApp : CustomApp
    {
        public override bool Available => false;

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
            CreateIconlessTitleBar("Choose Kart");
            ScrollView = PhoneScrollView.Create(this);
            BuildMenu();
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

        private void BuildMenu()
        {
            ScrollView.RemoveAllButtons();
            ScrollView.ResetScroll();
            ScrollView.CancelAnimation();

            var baseBundle = CarDatabase.PreferredRevKartEntry?.Bundle;
            if (baseBundle != null && HasSelectableCars(baseBundle))
            {
                var baseButton = PhoneUIUtility.CreateSimpleButton("Base Karts");
                baseButton.OnConfirm += () =>
                {
                    MyPhone.GetAppInstance<RevlineBaseKartsApp>().SetBundleFilter(baseBundle);
                    MyPhone.OpenApp(typeof(RevlineBaseKartsApp));
                };
                ScrollView.AddButton(baseButton);
            }

            var specialButton = PhoneUIUtility.CreateSimpleButton("Special Karts");
            specialButton.OnConfirm += () =>
            {
                MyPhone.OpenApp(typeof(RevlineSpecialKartsApp));
            };
            ScrollView.AddButton(specialButton);

            var gemButton = PhoneUIUtility.CreateSimpleButton("Gem Karts");
            gemButton.OnConfirm += () =>
            {
                MyPhone.OpenApp(typeof(RevlineGemKartsApp));
            };
            ScrollView.AddButton(gemButton);

            var addOnButton = PhoneUIUtility.CreateSimpleButton("Custom Karts");
            addOnButton.OnConfirm += () =>
            {
                MyPhone.OpenApp(typeof(RevlineAddonKartsApp));
            };
            ScrollView.AddButton(addOnButton);
        }

        private static bool HasSelectableCars(CarBundle bundle)
        {
            return CarDatabase.CarByInternalName.Values.Any(car =>
                car.Bundle == bundle &&
                !object.ReferenceEquals(car, CarDatabase.CanonicalRevKartEntry));
        }
    }
}
