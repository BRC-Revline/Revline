using CommonAPI.Phone;
using Reptile;

namespace Revline.Plugin.Ghost
{
    public sealed class AppRevlineDownloadGhosts : CustomApp
    {
        private bool _requestActive;
        public override bool Available => false;

        public static void Initialize()
        {
            PhoneAPI.RegisterApp<AppRevlineDownloadGhosts>("revline.download-ghosts");
        }

        public override void OnAppInit()
        {
            base.OnAppInit();
            CreateIconlessTitleBar("Download Ghosts");
            ScrollView = PhoneScrollView.Create(this);
        }

        public override void OnAppEnable()
        {
            base.OnAppEnable();
            _requestActive = false;
            BuildMenu();
        }

        private void BuildMenu()
        {
            ScrollView.RemoveAllButtons();

            var downloadWr = PhoneUIUtility.CreateSimpleButton("<size=80%>Download World Record</size>");
            downloadWr.OnConfirm += DownloadWorldRecord;
            ScrollView.AddButton(downloadWr);

            var downloadNextBest = PhoneUIUtility.CreateSimpleButton("<size=80%>Download Next Best</size>");
            downloadNextBest.OnConfirm += DownloadNextBest;
            ScrollView.AddButton(downloadNextBest);
        }

        private void DownloadWorldRecord()
        {
            if (_requestActive)
                return;

            var stage = TimeTrialManager.SelectedStage;
            _requestActive = true;
            StartCoroutine(RevlineGhostOnline.RefreshWorldRecord(stage, (success, message) =>
            {
                _requestActive = false;
                if (!success)
                {
                    ShowMessage(message);
                    return;
                }

                var ghost = RevlineGhostOnline.LoadCachedGhost(stage, RevlineGhostKind.WorldRecord);
                if (ghost == null)
                {
                    ShowMessage("World Record ghost unavailable.");
                    return;
                }

                var playerName = string.IsNullOrWhiteSpace(ghost.PlayerName) ? "Mystery Driver" : ghost.PlayerName;
                Core.Instance.UIManager.ShowNotification("Downloaded track record, " + AppRevlineGhosts.FormatTime(ghost.FinishTime) + " by " + playerName + " successfully.");
            }));

        }

        private void DownloadNextBest()
        {
            if (_requestActive)
                return;

            var stage = TimeTrialManager.SelectedStage;
            var personalBest = RevlineGhostManager.GetLocalPersonalBest(stage).Ghost;
            _requestActive = true;

            if (personalBest == null)
            {
                StartCoroutine(RevlineGhostOnline.RefreshWorst(stage, (success, message) =>
                {
                    _requestActive = false;
                    if (!success)
                    {
                        ShowMessage(message);
                        return;
                    }

                    var ghost = RevlineGhostOnline.LoadCachedGhost(stage, RevlineGhostKind.NextBest);
                    if (ghost == null)
                    {
                        ShowMessage("Next Best ghost unavailable.");
                        return;
                    }

                    var playerName = string.IsNullOrWhiteSpace(ghost.PlayerName) ? "Mystery Driver" : ghost.PlayerName;
                    Core.Instance.UIManager.ShowNotification("No PB recorded. Downloaded " + AppRevlineGhosts.FormatTime(ghost.FinishTime) + " by " + playerName + ".");
                }));
                return;
            }

            StartCoroutine(RevlineGhostOnline.RefreshNextBest(stage, personalBest.FinishTime, (success, message) =>
            {
                _requestActive = false;
                if (!success)
                {
                    ShowMessage(message);
                    return;
                }

                var ghost = RevlineGhostOnline.LoadCachedGhost(stage, RevlineGhostKind.NextBest);
                if (ghost == null)
                {
                    ShowMessage("Next Best ghost unavailable.");
                    return;
                }

                var playerName = string.IsNullOrWhiteSpace(ghost.PlayerName) ? "Mystery Driver" : ghost.PlayerName;
                Core.Instance.UIManager.ShowNotification("Downloaded " + AppRevlineGhosts.FormatTime(ghost.FinishTime) + " by " + playerName + ".");
            }));
        }

        private static void ShowMessage(string message)
        {
            if (!string.IsNullOrWhiteSpace(message))
                Core.Instance.UIManager.ShowNotification(message);
        }

    }
}
