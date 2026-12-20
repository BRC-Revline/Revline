using CommonAPI.Phone;
using Revline.AllCityNetwork;
using Reptile;

namespace Revline.Plugin
{
    public sealed class RevlineOnlineRaceApp : CustomApp
    {
        private bool _lastQuickRaceActive;
        private bool _lastCustomRaceActive;

        public override bool Available => false;

        public override void OnAppInit()
        {
            base.OnAppInit();
            CreateIconlessTitleBar("Online Race");
            ScrollView = PhoneScrollView.Create(this);
        }

        public override void OnAppEnable()
        {
            base.OnAppEnable();
            _lastQuickRaceActive = IsQuickRaceActive();
            _lastCustomRaceActive = IsCustomRaceActive();
            BuildButtons();
        }

        public override void OnAppUpdate()
        {
            base.OnAppUpdate();
            var quickRaceActive = IsQuickRaceActive();
            var customRaceActive = IsCustomRaceActive();
            if (_lastQuickRaceActive != quickRaceActive || _lastCustomRaceActive != customRaceActive)
            {
                _lastQuickRaceActive = quickRaceActive;
                _lastCustomRaceActive = customRaceActive;
                BuildButtons();
            }
        }

        private void BuildButtons()
        {
            ScrollView.RemoveAllButtons();
            var manager = OnlineRaceManager.Instance;
            if (manager == null)
            {
                ScrollView.AddButton(PhoneUIUtility.CreateSimpleButton("BombRushMP Required"));
                return;
            }
            if (IsQuickRaceActive())
            {
                var status = PhoneUIUtility.CreateSimpleButton("Quick Race");
                status.OnConfirm += () => MyPhone.OpenApp(typeof(RevlineQuickRaceApp));
                ScrollView.AddButton(status);
                return;
            }
            if (IsCustomRaceActive())
            {
                var customLobby = PhoneUIUtility.CreateSimpleButton("Current Lobby");
                customLobby.OnConfirm += () => MyPhone.OpenApp(typeof(RevlineCustomRaceLobbyApp));
                ScrollView.AddButton(customLobby);
                return;
            }
            var quickRace = PhoneUIUtility.CreateSimpleButton("Quick Race");
            quickRace.OnConfirm += () =>
            {
                RevlineQuickRaceApp.StartRequested = true;
                MyPhone.OpenApp(typeof(RevlineQuickRaceApp));
            };
            ScrollView.AddButton(quickRace);

            var create = PhoneUIUtility.CreateSimpleButton("Create Lobby");
            create.OnConfirm += () =>
            {
                RevlineCustomRaceLobbyApp.CreateRequested = true;
                MyPhone.OpenApp(typeof(RevlineCustomRaceLobbyApp));
            };
            ScrollView.AddButton(create);

            var join = PhoneUIUtility.CreateSimpleButton("Join Lobby");
            join.OnConfirm += () => MyPhone.OpenApp(typeof(RevlineCustomRaceJoinApp));
            ScrollView.AddButton(join);
        }

        private static bool IsQuickRaceActive()
        {
            var quickRace = QuickRaceManager.Instance;
            return quickRace != null && quickRace.IsQuickRaceActive;
        }

        private static bool IsCustomRaceActive()
        {
            var quickRace = QuickRaceManager.Instance;
            return quickRace != null && quickRace.IsCustomRaceActive;
        }
    }
}
