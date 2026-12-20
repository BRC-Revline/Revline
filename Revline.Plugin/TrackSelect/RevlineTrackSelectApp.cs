using CommonAPI;
using CommonAPI.Phone;
using Reptile;
using System;
using System.Collections.Generic;
using System.IO;
using System.Threading.Tasks;
using UnityEngine;
using UnityEngine.UI;

namespace Revline.Plugin.TrackSelect
{
    public class RevlineTrackSelectApp : CustomApp
    {
        public override bool Available => false;

        public static void Initialize()
        {
            PhoneAPI.RegisterApp<RevlineTrackSelectApp>("revline.track-select");
            PhoneAPI.RegisterApp<RevlineTracksApp>("revline.track-select.tracks");
            PhoneAPI.RegisterApp<RevlineTrackPacksApp>("revline.track-select.track-packs");
            PhoneAPI.RegisterApp<RevlineCTRPortsApp>("revline.track-select.ctr-ports");
            PhoneAPI.RegisterApp<RevlineMarioKartPortsApp>("revline.track-select.mario-kart-ports");
            PhoneAPI.RegisterApp<RevlineEncoreTracksApp>("revline.track-select.encore-tracks");
            PhoneAPI.RegisterApp<RevlineCommunityTracksApp>("revline.track-select.community-tracks");
            PhoneAPI.RegisterApp<RevlineCustomTracksApp>("revline.track-select.custom-tracks");
        }

        public override void OnAppInit()
        {
            base.OnAppInit();
            CreateIconlessTitleBar("Track Select");
            ScrollView = PhoneScrollView.Create(this);
            PopulateButtons();
        }

        private void PopulateButtons()
        {
            ScrollView.RemoveAllButtons();

            var tracks = PhoneUIUtility.CreateSimpleButton("Tracks");
            tracks.OnConfirm += () => MyPhone.OpenApp(typeof(RevlineTracksApp));
            ScrollView.AddButton(tracks);

            var encoreTracks = PhoneUIUtility.CreateSimpleButton("Encore Tracks");
            encoreTracks.OnConfirm += () => MyPhone.OpenApp(typeof(RevlineEncoreTracksApp));
            ScrollView.AddButton(encoreTracks);

            var communityTracks = PhoneUIUtility.CreateSimpleButton("Community Tracks");
            communityTracks.OnConfirm += () => MyPhone.OpenApp(typeof(RevlineCommunityTracksApp));
            ScrollView.AddButton(communityTracks);

            var trackPacks = PhoneUIUtility.CreateSimpleButton("Track Packs");
            trackPacks.OnConfirm += () => MyPhone.OpenApp(typeof(RevlineTrackPacksApp));
            ScrollView.AddButton(trackPacks);

            var customTracks = PhoneUIUtility.CreateSimpleButton("Custom Tracks");
            customTracks.OnConfirm += () => MyPhone.OpenApp(typeof(RevlineCustomTracksApp));
            ScrollView.AddButton(customTracks);
        }

    }

    public class RevlineTrackPacksApp : CustomApp
    {
        public override bool Available => false;

        public override void OnAppInit()
        {
            base.OnAppInit();
            CreateIconlessTitleBar("Track Packs");
            ScrollView = PhoneScrollView.Create(this);

            var ctrPorts = PhoneUIUtility.CreateSimpleButton("CTR Ports");
            ctrPorts.OnConfirm += () => MyPhone.OpenApp(typeof(RevlineCTRPortsApp));
            ScrollView.AddButton(ctrPorts);

            var marioKartPorts = PhoneUIUtility.CreateSimpleButton("Mario Kart Ports");
            marioKartPorts.OnConfirm += () => MyPhone.OpenApp(typeof(RevlineMarioKartPortsApp));
            ScrollView.AddButton(marioKartPorts);
        }
    }
}