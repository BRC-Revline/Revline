using CommonAPI.Phone;
using Revline.Common;
using Reptile.Phone;

namespace Revline.Plugin
{
    public class RevlineSettingsApp : CustomApp
    {
        private SimplePhoneButton _muteButton;
        private SimplePhoneButton _autoRecoverButton;
        private SimplePhoneButton _statsButton;
        private SimplePhoneButton _creditsButton;
        private SimplePhoneButton _controlsButton;

        public override bool Available => false;

        public override void OnAppInit()
        {
            base.OnAppInit();
            CreateIconlessTitleBar("Settings");
            ScrollView = PhoneScrollView.Create(this);

            _statsButton = PhoneUIUtility.CreateSimpleButton("Stats & Data");
            _statsButton.OnConfirm += () => MyPhone.OpenApp(typeof(RevlineStatsApp));
            ScrollView.AddButton(_statsButton);

            _controlsButton = PhoneUIUtility.CreateSimpleButton("Change Controls...");
            _controlsButton.OnConfirm += () => MyPhone.OpenApp(typeof(RevlineControlsApp));
            ScrollView.AddButton(_controlsButton);

            _muteButton = PhoneUIUtility.CreateSimpleButton("");
            _muteButton.OnConfirm += () =>
            {
                PlayerData.Instance.MutePlayers = !PlayerData.Instance.MutePlayers;
                PlayerData.Instance.Save();
                RefreshLabels();
            };
            ScrollView.AddButton(_muteButton);

            _autoRecoverButton = PhoneUIUtility.CreateSimpleButton("");
            _autoRecoverButton.OnConfirm += () =>
            {
                PlayerData.Instance.AutoRecover = !PlayerData.Instance.AutoRecover;
                PlayerData.Instance.Save();
                RefreshLabels();
            };
            ScrollView.AddButton(_autoRecoverButton);

            _creditsButton = PhoneUIUtility.CreateSimpleButton("View Credits");
            _creditsButton.OnConfirm += () =>
            {
                MyPhone.TurnOff(true);
                RevlineCredits.Play();
            };
            ScrollView.AddButton(_creditsButton);

            RefreshLabels();
        }

        private void RefreshLabels()
        {
            if (_muteButton != null)
            {
                var muted = PlayerData.Instance.MutePlayers;
                var label = "Mute Players: " + (muted ? "<color=red>ON</color>" : "<color=green>OFF</color>");
                if (_muteButton.Label.text != label)
                    _muteButton.Label.text = label;
            }
            if (_autoRecoverButton != null)
            {
                var recover = PlayerData.Instance.AutoRecover;
                var label = "Auto-Recovery: " + (recover ? "<color=green>ON</color>" : "<color=red>OFF</color>");
                if (_autoRecoverButton.Label.text != label)
                    _autoRecoverButton.Label.text = label;
            }
        }
    }
}
