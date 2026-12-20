using CommonAPI.Phone;
using Revline.Common;
using Reptile.Phone;

namespace Revline.Plugin
{
    public class RevlineStatsApp : CustomApp
    {
        private SimplePhoneButton _racesButton;
        private SimplePhoneButton _racesWonButton;
        private SimplePhoneButton _quickRacesButton;
        private SimplePhoneButton _onlineRacesButton;
        private SimplePhoneButton _timeTrialsButton;
        private SimplePhoneButton _boostsButton;
        private SimplePhoneButton _crashesButton;
        private SimplePhoneButton _fallsButton;
        public override bool Available => false;

        public override void OnAppInit()
        {
            base.OnAppInit();
            CreateIconlessTitleBar("Stats & Data");

            ScrollView = PhoneScrollView.Create(this);
            //_racesButton = PhoneUIUtility.CreateSimpleButton("");
            //ScrollView.AddButton(_racesButton);
            _racesWonButton = PhoneUIUtility.CreateSimpleButton("");
            ScrollView.AddButton(_racesWonButton);
            _quickRacesButton = PhoneUIUtility.CreateSimpleButton("");
            ScrollView.AddButton(_quickRacesButton);
            _onlineRacesButton = PhoneUIUtility.CreateSimpleButton("");
            ScrollView.AddButton(_onlineRacesButton);
            _timeTrialsButton = PhoneUIUtility.CreateSimpleButton("");
            ScrollView.AddButton(_timeTrialsButton);
            _boostsButton = PhoneUIUtility.CreateSimpleButton("");
            ScrollView.AddButton(_boostsButton);
            _crashesButton = PhoneUIUtility.CreateSimpleButton("");
            ScrollView.AddButton(_crashesButton);
            _fallsButton = PhoneUIUtility.CreateSimpleButton("");
            ScrollView.AddButton(_fallsButton);

            RefreshLabels();

        }

        public override void OnAppEnable()
        {
            base.OnAppEnable();
            RefreshLabels();
        }

        private void RefreshLabels()
        {
            if (_racesWonButton == null || PlayerData.Instance == null)
                return;
            var data = PlayerData.Instance;
            data.SaveIfDirty();
            //SetLabel(_racesButton, "Races: " + data.TotalRaces);
            SetLabel(_racesWonButton, "Won: " + data.RacesWon + "/" + data.TotalRaces);
            SetLabel(_quickRacesButton, "Quick Race: " + data.QuickRaces);
            SetLabel(_onlineRacesButton, "Online Race: " + data.OnlineRaces);
            SetLabel(_timeTrialsButton, "Time Trial: " + data.TimeTrials);
            SetLabel(_boostsButton, "Boosts: " + data.Boosts);
            SetLabel(_crashesButton, "Crashes: " + data.Crashes);
            SetLabel(_fallsButton, "Falls: " + data.Falls);
            // add data clear
        }

        private void SetLabel(SimplePhoneButton button, string label)
        {
            if (button.Label.text != label)
                button.Label.text = label;
        }
    }
}
