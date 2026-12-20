using CommonAPI.Phone;
using Revline.Plugin.Ghost;
using Revline.Plugin.TrackSelect;
using Reptile;
using System.Collections.Generic;
using System.Threading.Tasks;

namespace Revline.Plugin
{
    public sealed class RevlineTimeTrialApp : CustomApp
    {
        private static List<TrackSelectEntry> _tracks;
        private static int _defaultTrackStage = int.MinValue;
        private Task<List<TrackSelectEntry>> _scanTask;

        public override bool Available => false;

        public static void Initialize()
        {
            PhoneAPI.RegisterApp<RevlineTimeTrialApp>("revline.time-trial");
        }

        public override void OnAppInit()
        {
            base.OnAppInit();
            CreateIconlessTitleBar("Time Trial");
            ScrollView = PhoneScrollView.Create(this);
        }

        public override void OnAppEnable()
        {
            base.OnAppEnable();
            if (_tracks == null && _scanTask == null)
                _scanTask = TrackSelectCatalog.GetEntriesAsync();
            BuildButtons();
        }

        public override void OnAppUpdate()
        {
            base.OnAppUpdate();
            if (_scanTask == null || !_scanTask.IsCompleted)
                return;
            var tracks = new List<TrackSelectEntry>();
            if (_scanTask.Status == TaskStatus.RanToCompletion && _scanTask.Result != null)
                tracks.AddRange(_scanTask.Result);
            _scanTask = null;
            TrackSelectMapStation.ResolveStages(tracks);
            tracks.Sort((a, b) => System.StringComparer.OrdinalIgnoreCase.Compare(a.DisplayName, b.DisplayName));
            _tracks = tracks;
            BuildButtons();
        }

        private static void SelectDefaultTrack()
        {
            if (_tracks == null)
                return;
            var currentStage = (int)Core.Instance.BaseModule.CurrentStage;
            if (_defaultTrackStage == currentStage && TimeTrialManager.HasUserSelectedTrack)
                return;
            _defaultTrackStage = currentStage;
            TrackSelectEntry fallback = null;
            for (var i = 0; i < _tracks.Count; i++)
            {
                var entry = _tracks[i];
                if (entry.StageId == int.MinValue)
                    continue;
                if (entry.StageId == currentStage)
                {
                    fallback = entry;
                    break;
                }
                if (fallback == null)
                    fallback = entry;
            }
            if (fallback != null)
                TimeTrialManager.SelectTrack(fallback.StageId, fallback.DisplayName, false);
        }

        private void BuildButtons()
        {
            ScrollView.RemoveAllButtons();
            SelectDefaultTrack();

            var start = PhoneUIUtility.CreateSimpleButton("<color=green>Start Time Trial</color>");
            start.OnConfirm += () =>
            {
                MyPhone.ReturnToHome();
                TimeTrialManager.StartTimeTrial();
            };
            ScrollView.AddButton(start);

            if (_tracks == null)
            {
                ScrollView.AddButton(PhoneUIUtility.CreateSimpleButton("Loading Tracks..."));
                return;
            }

            var track = PhoneUIUtility.CreateSimpleButton(TimeTrialManager.HasSelectedTrack ? "Track: " + TimeTrialManager.SelectedTrackName : "Track: <color=red>Missing!!</color>");
            track.OnConfirm += () =>
            {
                RevlineRaceTrackSelectApp.ReturnToLobby = false;
                RevlineRaceTrackSelectApp.TimeTrialMode = true;
                MyPhone.OpenApp(typeof(RevlineRaceTrackSelectApp));
            };
            ScrollView.AddButton(track);

            if (!TimeTrialManager.HasSelectedTrack)
                return;

            var ghosts = PhoneUIUtility.CreateSimpleButton("Ghosts");
            ghosts.OnConfirm += () => MyPhone.OpenApp(typeof(AppRevlineGhosts));
            ScrollView.AddButton(ghosts);

            var customGhosts = PhoneUIUtility.CreateSimpleButton("Local Ghosts");
            customGhosts.OnConfirm += () => MyPhone.OpenApp(typeof(AppRevlineCustomGhosts));
            ScrollView.AddButton(customGhosts);

            var downloadGhosts = PhoneUIUtility.CreateSimpleButton("Download Ghosts");
            downloadGhosts.OnConfirm += () => MyPhone.OpenApp(typeof(AppRevlineDownloadGhosts));
            ScrollView.AddButton(downloadGhosts);

            var deleteGhosts = PhoneUIUtility.CreateSimpleButton("Delete Ghosts");
            deleteGhosts.OnConfirm += () => MyPhone.OpenApp(typeof(AppRevlineDeleteGhosts));
            ScrollView.AddButton(deleteGhosts);
        }
    }
}
