using CommonAPI.Phone;
using Revline.Common;

namespace Revline.Plugin
{
    public class RevlineFavoriteColorApp : CustomApp
    {
        public override bool Available => false;

        public override void OnAppInit()
        {
            base.OnAppInit();
            CreateIconlessTitleBar("Favorite Color");
            ScrollView = PhoneScrollView.Create(this);

            var baseButton = PhoneUIUtility.CreateSimpleButton("Base Colors");
            baseButton.OnConfirm += () =>
            {
                MyPhone.OpenApp(typeof(RevlineBaseColorsApp));
            };
            ScrollView.AddButton(baseButton);

            var specialButton = PhoneUIUtility.CreateSimpleButton("Special Colors");
            specialButton.OnConfirm += () =>
            {
                MyPhone.OpenApp(typeof(RevlineSpecialColorsApp));
            };
            ScrollView.AddButton(specialButton);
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
    }

    public class RevlineBaseColorsApp : CustomApp
    {
        public override bool Available => false;

        public override void OnAppInit()
        {
            base.OnAppInit();
            CreateIconlessTitleBar("Base Colors");
            ScrollView = PhoneScrollView.Create(this);
            BuildMenu();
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

        private void BuildMenu()
        {
            ScrollView.RemoveAllButtons();
            var names = PluginCarConfig.FavoriteColorNames;
            for (var index = 0; index < names.Length; index++)
            {
                var color = (FavoriteColor)index;
                var label = names[index];
                if (CarController.Config.PlayerIconColor == color)
                    label += " <color=green>[ON]</color>";
                var button = PhoneUIUtility.CreateSimpleButton(label);
                button.OnConfirm += () =>
                {
                    var changed = CarController.Config.PlayerIconColor != color;
                    CarController.Config.PlayerIconColor = color;
                    PlayerData.Instance.Save();
                    if (changed)
                        RevlineChallenges.Complete(RevlineChallenges.ColorMeImpressed);
                    BuildMenu();
                };
                ScrollView.AddButton(button);
            }
        }
    }

    public class RevlineSpecialColorsApp : CustomApp
    {
        public override bool Available => false;

        public override void OnAppInit()
        {
            base.OnAppInit();
            CreateIconlessTitleBar("Special Colors");
            ScrollView = PhoneScrollView.Create(this);
            ScrollView.AddButton(PhoneUIUtility.CreateSimpleButton("No Colors Found"));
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
    }
}
