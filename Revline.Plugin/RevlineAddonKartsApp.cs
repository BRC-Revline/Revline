using Revline.Common;
using CommonAPI.Phone;
using Reptile;
using System;
using System.IO;
using System.Linq;

namespace Revline.Plugin
{
    public class RevlineAddonKartsApp : CustomApp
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
            CreateIconlessTitleBar("Custom Karts");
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
            foreach (var bundle in CarAssets.Instance.Bundles)
            {
                if (bundle == null || bundle == CarAssets.Instance.MainBundle || bundle == baseBundle || RevlineSpecialKartsApp.IsSpecialBundle(bundle))
                    continue;
                if (!CarDatabase.CarByInternalName.Values.Any(car => car.Bundle == bundle && !object.ReferenceEquals(car, CarDatabase.CanonicalRevKartEntry)))
                    continue;

                var bundleButton = PhoneUIUtility.CreateSimpleButton(GetBundleLabel(bundle));
                bundleButton.OnConfirm += () =>
                {
                    MyPhone.GetAppInstance<RevlineSpawnCarApp>().SetBundleFilter(bundle);
                    MyPhone.OpenApp(typeof(RevlineSpawnCarApp));
                };
                ScrollView.AddButton(bundleButton);
            }

            if (ScrollView.Buttons.Count == 0)
                ScrollView.AddButton(PhoneUIUtility.CreateSimpleButton("No Karts Found"));
        }

        private static string GetBundleLabel(CarBundle bundle)
        {
            var fileName = Path.GetFileNameWithoutExtension(bundle.Path);
            return string.IsNullOrWhiteSpace(fileName) ? bundle.Name : fileName;
        }
    }

    public class RevlineSpecialKartsApp : CustomApp
    {
        private static readonly string[] SpecialKartOrder = { RevlineKartUnlocks.BronzeKart, RevlineKartUnlocks.SilverKart, RevlineKartUnlocks.GoldKart, "revette's kart", "celine's kart", RevlineKartUnlocks.ContributorKart };

        public override bool Available => false;
        protected virtual string Title => "Special Karts";
        protected virtual bool GemKarts => false;

        internal static bool IsSpecialBundle(CarBundle bundle) => RevlineKartUnlocks.IsSpecialBundle(bundle);

        private static int GetSpecialKartOrder(CarEntry entry)
        {
            var name = entry.Prefab != null ? entry.Prefab.name : entry.DisplayName;
            var index = Array.FindIndex(SpecialKartOrder, value => string.Equals(value, name, StringComparison.OrdinalIgnoreCase));
            return index >= 0 ? index : SpecialKartOrder.Length;
        }

        public override void OnAppInit()
        {
            base.OnAppInit();
            CreateIconlessTitleBar(Title);
            ScrollView = PhoneScrollView.Create(this);
        }

        public override void OnAppEnable()
        {
            base.OnAppEnable();
            CarCamera.ForceLookBehind = true;
            BuildMenu();
        }

        public override void OnAppDisable()
        {
            base.OnAppDisable();
            CarCamera.ForceLookBehind = false;
        }

        private void BuildMenu()
        {
            ScrollView.RemoveAllButtons();
            ScrollView.ResetScroll();
            ScrollView.CancelAnimation();

            var spawnApp = MyPhone.GetAppInstance<RevlineSpawnCarApp>();
            foreach (var car in CarDatabase.CarByInternalName.OrderBy(car => GetSpecialKartOrder(car.Value)).ThenBy(car => car.Value.DisplayName, StringComparer.OrdinalIgnoreCase))
            {
                if (!IsSpecialBundle(car.Value.Bundle) || object.ReferenceEquals(car.Value, CarDatabase.CanonicalRevKartEntry) || !RevlineKartUnlocks.IsUnlocked(car.Value) || (GetSpecialKartOrder(car.Value) == SpecialKartOrder.Length) != GemKarts)
                    continue;
                ScrollView.AddButton(spawnApp.CreateCarButton(car.Key));
            }

            if (ScrollView.Buttons.Count == 0)
                ScrollView.AddButton(PhoneUIUtility.CreateSimpleButton("No Karts Unlocked"));
        }
    }

    public class RevlineGemKartsApp : RevlineSpecialKartsApp
    {
        protected override string Title => "Gem Karts";
        protected override bool GemKarts => true;
    }
}
