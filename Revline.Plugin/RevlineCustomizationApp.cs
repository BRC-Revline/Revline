using CommonAPI.Phone;
using Revline.Common;
using Reptile;

namespace Revline.Plugin
{
    public class RevlineCustomizationApp : CustomApp
    {
        private SimplePhoneButton _engineTypeButton;
        private SimplePhoneButton _kartButton;

        public override bool Available => false;

        public override void OnAppInit()
        {
            base.OnAppInit();
            CreateIconlessTitleBar("Customize Kart");
            ScrollView = PhoneScrollView.Create(this);

            _engineTypeButton = PhoneUIUtility.CreateSimpleButton("");
            _engineTypeButton.OnConfirm += () => MyPhone.OpenApp(typeof(RevlineEngineTypeApp));
            ScrollView.AddButton(_engineTypeButton);

            _kartButton = PhoneUIUtility.CreateSimpleButton("");
            _kartButton.OnConfirm += () =>
            {
                if (CarAssets.Instance.Bundles.Count == 1)
                {
                    MyPhone.GetAppInstance<RevlineSpawnCarApp>().SetBundleFilter(null);
                    MyPhone.OpenApp(typeof(RevlineSpawnCarApp));
                }
                else
                {
                    MyPhone.OpenApp(typeof(RevlineSpawnCarByBundleApp));
                }
            };
            ScrollView.AddButton(_kartButton);

            var favoriteColorButton = PhoneUIUtility.CreateSimpleButton("Favorite Color...");
            favoriteColorButton.OnConfirm += () => MyPhone.OpenApp(typeof(RevlineFavoriteColorApp));
            ScrollView.AddButton(favoriteColorButton);
        }

        public override void OnAppEnable()
        {
            base.OnAppEnable();
            _engineTypeButton.Label.text = "Engine: " + RevlineEngineTypeApp.GetColoredEngineName(PlayerData.Instance.EngineType);
            var kart = CarDatabase.GetSelectedKart();
            _kartButton.Label.text = "Kart: " + (kart != null ? GetColoredKartName(kart) : "None");
            CarCamera.ForceLookBehind = true;
        }

        public override void OnAppDisable()
        {
            base.OnAppDisable();
            CarCamera.ForceLookBehind = false;
        }

        private static string GetColoredKartName(CarEntry kart)
        {
            var bundle = kart.Bundle;
            var custom = bundle != null
                && bundle != CarAssets.Instance.MainBundle
                && bundle != CarDatabase.PreferredRevKartEntry?.Bundle
                && !RevlineSpecialKartsApp.IsSpecialBundle(bundle);
            return (custom ? "<color=red>" : "<color=green>") + kart.DisplayName + "</color>";
        }
    }
}
