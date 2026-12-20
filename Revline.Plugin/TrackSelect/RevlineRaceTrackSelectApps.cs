using CommonAPI.Phone;
using Revline.AllCityNetwork;
using Reptile;

namespace Revline.Plugin.TrackSelect
{
    public class RevlineRaceTrackSelectApp : CustomApp
    {
        internal static bool ReturnToLobby;
        internal static bool TimeTrialMode;
        private bool _closing;

        public override bool Available => false;

        public override void OnAppInit()
        {
            base.OnAppInit();
            CreateIconlessTitleBar("Select Track");
            ScrollView = PhoneScrollView.Create(this);

            var tracks = PhoneUIUtility.CreateSimpleButton("Tracks");
            tracks.OnConfirm += () => MyPhone.OpenApp(typeof(RevlineRaceTracksApp));
            ScrollView.AddButton(tracks);

            var encoreTracks = PhoneUIUtility.CreateSimpleButton("Encore Tracks");
            encoreTracks.OnConfirm += () => MyPhone.OpenApp(typeof(RevlineRaceEncoreTracksApp));
            ScrollView.AddButton(encoreTracks);

            var communityTracks = PhoneUIUtility.CreateSimpleButton("Community Tracks");
            communityTracks.OnConfirm += () => MyPhone.OpenApp(typeof(RevlineRaceCommunityTracksApp));
            ScrollView.AddButton(communityTracks);

            var trackPacks = PhoneUIUtility.CreateSimpleButton("Track Packs");
            trackPacks.OnConfirm += () => MyPhone.OpenApp(typeof(RevlineRaceTrackPacksApp));
            ScrollView.AddButton(trackPacks);

            var customTracks = PhoneUIUtility.CreateSimpleButton("Custom Tracks");
            customTracks.OnConfirm += () => MyPhone.OpenApp(typeof(RevlineRaceCustomTracksApp));
            ScrollView.AddButton(customTracks);
        }

        public override void OnAppEnable()
        {
            base.OnAppEnable();
            _closing = false;
        }

        public override void OnAppUpdate()
        {
            base.OnAppUpdate();
            if (_closing)
                return;
            var manager = QuickRaceManager.Instance;
            if (!ReturnToLobby && (TimeTrialMode || (manager != null && manager.CanChangeTrack)))
                return;
            ReturnToLobby = false;
            _closing = true;
            MyPhone.CloseCurrentApp();
        }
    }

    public class RevlineRaceTrackPacksApp : CustomApp
    {
        private bool _closing;

        public override bool Available => false;

        public override void OnAppInit()
        {
            base.OnAppInit();
            CreateIconlessTitleBar("Track Packs");
            ScrollView = PhoneScrollView.Create(this);

            var ctrPorts = PhoneUIUtility.CreateSimpleButton("CTR Ports");
            ctrPorts.OnConfirm += () => MyPhone.OpenApp(typeof(RevlineRaceCTRPortsApp));
            ScrollView.AddButton(ctrPorts);

            var marioKartPorts = PhoneUIUtility.CreateSimpleButton("Mario Kart Ports");
            marioKartPorts.OnConfirm += () => MyPhone.OpenApp(typeof(RevlineRaceMarioKartPortsApp));
            ScrollView.AddButton(marioKartPorts);
        }

        public override void OnAppEnable()
        {
            base.OnAppEnable();
            _closing = false;
        }

        public override void OnAppUpdate()
        {
            base.OnAppUpdate();
            if (_closing)
                return;
            var manager = QuickRaceManager.Instance;
            if (!RevlineRaceTrackSelectApp.ReturnToLobby && (RevlineRaceTrackSelectApp.TimeTrialMode || (manager != null && manager.CanChangeTrack)))
                return;
            _closing = true;
            MyPhone.CloseCurrentApp();
        }
    }

    public abstract class RevlineRaceTrackListApp : RevlineTrackListApp
    {
        private bool _closing;

        public override void OnAppEnable()
        {
            _closing = false;
            base.OnAppEnable();
        }

        public override void OnAppUpdate()
        {
            base.OnAppUpdate();
            var manager = QuickRaceManager.Instance;
            if (_closing || RevlineRaceTrackSelectApp.TimeTrialMode || (manager != null && manager.CanChangeTrack))
                return;
            Close();
        }

        internal override void SelectTrack(TrackSelectEntry entry)
        {
            if (_closing)
                return;
            if (entry.StageId == int.MinValue)
            {
                Core.Instance.UIManager.ShowNotification("This track is not currently loaded. Are you missing MapStation?");
                return;
            }
            if (RevlineRaceTrackSelectApp.TimeTrialMode)
            {
                TimeTrialManager.SelectTrack(entry.StageId, entry.DisplayName);
            }
            else
            {
                var manager = QuickRaceManager.Instance;
                if (manager == null || !manager.SetTrack(entry.StageId))
                {
                    Core.Instance.UIManager.ShowNotification("This track can't be used for online races.");
                    return;
                }
            }
            RevlineRaceTrackSelectApp.ReturnToLobby = true;
            Close();
            if (RevlineRaceMenuApp.IsOpen)
                MyPhone.CloseCurrentApp();
        }

        private void Close()
        {
            _closing = true;
            MyPhone.CloseCurrentApp();
        }
    }

    // This is messy as shit and I need to clean this up, sorry

    public class RevlineRaceTracksApp : RevlineRaceTrackListApp
    {
        protected override TrackSet Set => TrackSet.Tracks;
        protected override string Title => "Tracks";
    }

    public class RevlineRaceEncoreTracksApp : RevlineRaceTrackListApp
    {
        protected override TrackSet Set => TrackSet.EncoreTracks;
        protected override string Title => "Encore Tracks";
    }
  
    public class RevlineRaceCommunityTracksApp : RevlineRaceTrackListApp
    {
        protected override TrackSet Set => TrackSet.CommunityTracks;
        protected override string Title => "Community Tracks";
    }
    public class RevlineRaceCTRPortsApp : RevlineRaceTrackListApp
    {
        protected override TrackSet Set => TrackSet.CTRPack;
        protected override string Title => "CTR Ports";
    }

    public class RevlineRaceMarioKartPortsApp : RevlineRaceTrackListApp
    {
        protected override TrackSet Set => TrackSet.MarioKartPack;
        protected override string Title => "Mario Kart Ports";
    }

    public class RevlineRaceCustomTracksApp : RevlineRaceTrackListApp
    {
        protected override TrackSet Set => TrackSet.Custom;
        protected override string Title => "Custom Tracks";
    }
}
