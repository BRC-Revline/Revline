using CommonAPI.Phone;
using Revline.AllCityNetwork;
using Revline.Plugin.Ghost;
using Revline.Plugin.TrackSelect;
using Reptile;
using System;
using System.Collections.Generic;
using System.Threading.Tasks;

namespace Revline.Plugin
{
    public sealed class RevlineQuickRaceApp : CustomApp
    {
        internal static bool StartRequested;
        private Task<List<TrackSelectEntry>> _scanTask;
        private SimplePhoneButton _trackButton;
        private SimplePhoneButton _playersButton;
        private SimplePhoneButton _timeButton;
        private QuickRaceState _lastState = QuickRaceState.Idle;
        private int _lastVersion = -1;
        private int _lastSeconds = -1;
        private bool _lastSearching;
        private bool _closing;

        public override bool Available => false;

        public override void OnAppInit()
        {
            base.OnAppInit();
            CreateIconlessTitleBar("Quick Race");
            ScrollView = PhoneScrollView.Create(this);
        }

        public override void OnAppEnable()
        {
            base.OnAppEnable();
            _closing = false;
            _scanTask = null;
            var quickRace = QuickRaceManager.Instance;
            if (StartRequested && quickRace != null && !quickRace.IsActive)
                _scanTask = TrackSelectCatalog.GetEntriesAsync();
            StartRequested = false;
            BuildButtons();
        }

        public override void OnAppUpdate()
        {
            base.OnAppUpdate();
            var quickRace = QuickRaceManager.Instance;
            if (_scanTask != null)
            {
                if (!_scanTask.IsCompleted)
                    return;
                BeginQuickRace(quickRace);
                _scanTask = null;
                BuildButtons();
                return;
            }
            if (quickRace == null || !quickRace.IsQuickRaceActive)
            {
                if (!_closing)
                {
                    _closing = true;
                    MyPhone.CloseCurrentApp();
                }
                return;
            }
            if (quickRace.State == QuickRaceState.Launched)
            {
                if (!_closing)
                {
                    _closing = true;
                    MyPhone.ReturnToHome();
                }
                return;
            }
            if (_lastState != quickRace.State)
            {
                BuildButtons();
                return;
            }
            if (_lastVersion != quickRace.StatusVersion)
            {
                _lastVersion = quickRace.StatusVersion;
                if (_trackButton != null)
                    _trackButton.Label.SetText("Track: " + quickRace.TrackName);
                if (_playersButton != null)
                    _playersButton.Label.SetText(GetPlayersLabel(quickRace));
            }
            if (_timeButton == null)
                return;
            var seconds = quickRace.SecondsRemaining;
            var searching = IsSearchingForRacers(quickRace);
            if (seconds != _lastSeconds || searching != _lastSearching)
            {
                _lastSeconds = seconds;
                _lastSearching = searching;
                _timeButton.Label.SetText(GetTimeLabel(seconds, searching));
            }
        }

        private void BeginQuickRace(QuickRaceManager quickRace)
        {
            if (quickRace == null)
                return;
            var stages = new List<int>();
            var guids = new List<Guid>();
            var names = new Dictionary<int, string>();
            if (_scanTask.Status == TaskStatus.RanToCompletion && _scanTask.Result != null)
            {
                var entries = new List<TrackSelectEntry>(_scanTask.Result);
                TrackSelectMapStation.ResolveStages(entries);
                for (var i = 0; i < entries.Count; i++)
                {
                    var entry = entries[i];
                    if (entry.StageId == int.MinValue || names.ContainsKey(entry.StageId) || !TrackSets.InQuickRace(entry))
                        continue;
                    stages.Add(entry.StageId);
                    guids.Add(RevlineGhostOnline.GetTrackInfo((Stage)entry.StageId).Guid);
                    names[entry.StageId] = entry.DisplayName;
                }
                ReportMissingTracks(TrackSets.GetMissingQuickRaceTracks(entries));
            }
            QuickRaceManager.QuickRaceRevision = TrackSets.QuickRaceRevision;
            quickRace.Begin(stages, guids, names);
        }

        private static void ReportMissingTracks(List<string> missing)
        {
            if (missing == null || missing.Count == 0)
                return;
            Plugin.LogWarning("You are missing track dependencies!!" + Environment.NewLine + "You are missing the following tracks:" + Environment.NewLine + string.Join(Environment.NewLine, missing));
            Core.Instance?.UIManager?.ShowNotification("You are missing track dependencies. Please check the log.");
        }

        private static string GetPlayersLabel(QuickRaceManager quickRace)
        {
            return "Players: " + quickRace.PlayerCount + "/" + OnlineRaceManager.MaximumPlayers;
        }

        private static string GetAfterRaceLabel()
        {
            return QuickRaceManager.KeepRacing ? "Post-Race: <color=green>New Race</color>" : "Post-Race: <color=red>Return</color>";
        }

        private static string GetSearchLabel()
        {
            return QuickRaceManager.ContinuousSearch ? "Search: <color=green>Continuous</color>" : "Search: <color=red>Just Once</color>";
        }

        private static bool IsSearchingForRacers(QuickRaceManager quickRace)
        {
            return QuickRaceManager.ContinuousSearch && quickRace.PopupMessage == QuickRacePopupMessage.WaitingForPlayers;
        }

        private static string GetTimeLabel(int seconds, bool searching)
        {
            if (searching)
                return "Starts In: Searching";
            return seconds < 0 ? "Starting Soon" : "Starts In: " + (seconds / 60) + ":" + (seconds % 60).ToString("00");
        }

        private void BuildButtons()
        {
            ScrollView.RemoveAllButtons();
            _trackButton = null;
            _playersButton = null;
            _timeButton = null;
            var quickRace = QuickRaceManager.Instance;
            if (quickRace == null)
            {
                ScrollView.AddButton(PhoneUIUtility.CreateSimpleButton("BombRushMP Required"));
                return;
            }
            if (_scanTask != null)
            {
                ScrollView.AddButton(PhoneUIUtility.CreateSimpleButton("Loading Tracks..."));
                return;
            }
            _lastState = quickRace.State;
            _lastVersion = quickRace.StatusVersion;
            _lastSeconds = quickRace.SecondsRemaining;
            _lastSearching = IsSearchingForRacers(quickRace);
            if (!quickRace.IsQuickRaceActive)
                return;

            switch (quickRace.State)
            {
                case QuickRaceState.Searching:
                case QuickRaceState.Joining:
                    ScrollView.AddButton(PhoneUIUtility.CreateSimpleButton("Searching for Races..."));
                    break;
                case QuickRaceState.Preparing:
                    ScrollView.AddButton(PhoneUIUtility.CreateSimpleButton("Preparing " + quickRace.TrackName + "..."));
                    break;
                case QuickRaceState.Traveling:
                    ScrollView.AddButton(PhoneUIUtility.CreateSimpleButton("Loading " + quickRace.TrackName + "..."));
                    break;
                default:
                    _playersButton = PhoneUIUtility.CreateSimpleButton(GetPlayersLabel(quickRace));
                    _playersButton.OnConfirm += () => MyPhone.OpenApp(typeof(RevlineCustomRacePlayersApp));
                    ScrollView.AddButton(_playersButton);
                    _trackButton = PhoneUIUtility.CreateSimpleButton("Track: " + quickRace.TrackName);
                    ScrollView.AddButton(_trackButton);
                    _timeButton = PhoneUIUtility.CreateSimpleButton(GetTimeLabel(_lastSeconds, _lastSearching));
                    ScrollView.AddButton(_timeButton);
                    break;
            }

            var afterRace = PhoneUIUtility.CreateSimpleButton(GetAfterRaceLabel());
            afterRace.OnConfirm += () =>
            {
                QuickRaceManager.KeepRacing = !QuickRaceManager.KeepRacing;
                afterRace.Label.SetText(GetAfterRaceLabel());
            };
            ScrollView.AddButton(afterRace);

            var search = PhoneUIUtility.CreateSimpleButton(GetSearchLabel());
            search.OnConfirm += () =>
            {
                QuickRaceManager.ContinuousSearch = !QuickRaceManager.ContinuousSearch;
                search.Label.SetText(GetSearchLabel());
            };
            ScrollView.AddButton(search);

            var leave = PhoneUIUtility.CreateSimpleButton("<color=red>Leave Quick Race</color>");
            leave.OnConfirm += () =>
            {
                _closing = true;
                QuickRaceManager.Instance?.Cancel(true);
                MyPhone.CloseCurrentApp();
            };
            ScrollView.AddButton(leave);
        }
    }
}
