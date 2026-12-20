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
    internal sealed class RevlineCustomRaceTracks
    {
        public readonly List<int> Stages = new List<int>();
        public readonly List<Guid> Guids = new List<Guid>();
        public readonly Dictionary<int, string> Names = new Dictionary<int, string>();
        private const int MaxTitleNameLength = 12;

        public static Task<List<TrackSelectEntry>> Load()
        {
            return TrackSelectCatalog.GetEntriesAsync();
        }

        public static RevlineCustomRaceTracks FromTask(Task<List<TrackSelectEntry>> task)
        {
            var tracks = new RevlineCustomRaceTracks();
            if (task == null || task.Status != TaskStatus.RanToCompletion || task.Result == null)
                return tracks;
            var entries = new List<TrackSelectEntry>(task.Result);
            TrackSelectMapStation.ResolveStages(entries);
            entries.Sort((a, b) => string.Compare(a.DisplayName, b.DisplayName, StringComparison.OrdinalIgnoreCase));
            for (var i = 0; i < entries.Count; i++)
            {
                var entry = entries[i];
                if (entry.StageId == int.MinValue || tracks.Names.ContainsKey(entry.StageId))
                    continue;
                tracks.Stages.Add(entry.StageId);
                tracks.Guids.Add(RevlineGhostOnline.GetTrackInfo((Stage)entry.StageId).Guid);
                tracks.Names[entry.StageId] = entry.DisplayName;
            }
            return tracks;
        }

        public static string GetLapsLabel(int laps)
        {
            return laps > 0 ? "Total Laps: <color=red>" + laps + "</color>" : "Total Laps: <color=green>Default</color>";
        }

        public static string GetItemsLabel(bool enabled)
        {
            return enabled ? "Items: <color=green>On</color>" : "Items: <color=red>Off</color>";
        }

        public static string GetTrackLabel(QuickRaceManager manager)
        {
            return manager.HasTrack ? "Track: " + manager.TrackName : "Track: <color=red>Missing!!</color>";
        }

        public static string GetPlayersLabel(QuickRaceManager manager)
        {
            return "Players: " + manager.PlayerCount + "/" + OnlineRaceManager.MaximumPlayers;
        }

        public static string GetRaceEndLabel(QuickRaceManager manager)
        {
            return manager.StayAfterRace ? "Race End: <color=red>Stay</color>" : "Race End: <color=green>Return</color>";
        }

        public const string DefaultLobbyTitle = "Race Lobby";

        public static string GetLobbyTitle(QuickRaceManager manager)
        {
            if (manager == null || !manager.IsCustomRaceActive)
                return DefaultLobbyTitle;
            var name = System.Text.RegularExpressions.Regex.Replace(manager.HostName ?? string.Empty, "<.*?>", string.Empty).Trim();
            if (name.Length == 0)
                return DefaultLobbyTitle;
            if (name.Length > MaxTitleNameLength)
                name = name.Substring(0, MaxTitleNameLength).TrimEnd() + "...";
            return name + "'s\nRace Lobby";
        }

        public static string GetLobbyUiLabel()
        {
            var online = OnlineRaceManager.Instance;
            return online != null && online.HideNativeLobbyUi ? "Lobby UI: <color=green>Hidden</color>" : "Lobby UI: <color=red>Visible</color>";
        }

        public static string GetOpenLabel(QuickRaceManager manager)
        {
            return manager.LobbyOpen ? "Lobby: <color=green>Open</color>" : "Lobby: <color=red>Closed</color>";
        }
    }

    public sealed class RevlineCustomRaceLobbyApp : CustomApp
    {
        internal static bool CreateRequested;
        private const float NamedTitleScale = 0.65f;
        private const float DefaultTitleScale = 0.75f;
        private TMPro.TextMeshProUGUI _headerLabel;
        private float _headerFontSize;
        private float _headerFontSizeMax;
        private Task<List<TrackSelectEntry>> _scanTask;
        private SimplePhoneButton _playersButton;
        private SimplePhoneButton _trackButton;
        private SimplePhoneButton _lapsButton;
        private SimplePhoneButton _openButton;
        private SimplePhoneButton _raceEndButton;
        private QuickRaceState _lastState = QuickRaceState.Idle;
        private bool _lastHosting;
        private int _lastVersion = -1;
        private bool _closing;

        public override bool Available => false;

        public override void OnAppInit()
        {
            base.OnAppInit();
            CreateIconlessTitleBar("Race Lobby");
            ScrollView = PhoneScrollView.Create(this);
        }

        public override void OnAppEnable()
        {
            base.OnAppEnable();
            _closing = false;
            _scanTask = null;
            var manager = QuickRaceManager.Instance;
            if (CreateRequested && manager != null && !manager.IsActive)
                _scanTask = RevlineCustomRaceTracks.Load();
            CreateRequested = false;
            BuildButtons();
        }

        public override void OnAppUpdate()
        {
            base.OnAppUpdate();
            var manager = QuickRaceManager.Instance;
            if (_scanTask != null)
            {
                if (!_scanTask.IsCompleted)
                    return;
                var tracks = RevlineCustomRaceTracks.FromTask(_scanTask);
                _scanTask = null;
                if (manager != null)
                    manager.HostCustomLobby(tracks.Stages, tracks.Guids, tracks.Names);
                BuildButtons();
                return;
            }
            if (manager == null || !manager.IsCustomRaceActive)
            {
                Close(false);
                return;
            }
            if (manager.State == QuickRaceState.Launched)
            {
                Close(true);
                return;
            }
            if (_lastState != manager.State || _lastHosting != manager.IsHosting)
            {
                BuildButtons();
                return;
            }
            if (_lastVersion == manager.StatusVersion)
                return;
            _lastVersion = manager.StatusVersion;
            if (_playersButton != null)
                _playersButton.Label.SetText(RevlineCustomRaceTracks.GetPlayersLabel(manager));
            if (_trackButton != null)
                _trackButton.Label.SetText(RevlineCustomRaceTracks.GetTrackLabel(manager));
            if (_lapsButton != null)
                _lapsButton.Label.SetText(RevlineCustomRaceTracks.GetLapsLabel(manager.LapCount));
            if (_openButton != null)
                _openButton.Label.SetText(RevlineCustomRaceTracks.GetOpenLabel(manager));
            if (_raceEndButton != null)
                _raceEndButton.Label.SetText(RevlineCustomRaceTracks.GetRaceEndLabel(manager));
        }

        private void Close(bool home)
        {
            if (_closing)
                return;
            _closing = true;
            if (home)
                MyPhone.ReturnToHome();
            else
                MyPhone.CloseCurrentApp();
        }

        private void BuildButtons()
        {
            ScrollView.RemoveAllButtons();
            _playersButton = null;
            _trackButton = null;
            _lapsButton = null;
            _openButton = null;
            _raceEndButton = null;
            var manager = QuickRaceManager.Instance;
            var title = RevlineCustomRaceTracks.GetLobbyTitle(manager);
            SetTitle(title, title == RevlineCustomRaceTracks.DefaultLobbyTitle ? DefaultTitleScale : NamedTitleScale);
            if (manager == null || OnlineRaceManager.Instance == null)
            {
                ScrollView.AddButton(PhoneUIUtility.CreateSimpleButton("BombRushMP Required"));
                return;
            }
            if (_scanTask != null)
            {
                ScrollView.AddButton(PhoneUIUtility.CreateSimpleButton("Loading Tracks..."));
                return;
            }
            _lastState = manager.State;
            _lastHosting = manager.IsHosting;
            _lastVersion = manager.StatusVersion;
            if (!manager.IsCustomRaceActive)
                return;

            switch (manager.State)
            {
                case QuickRaceState.Joining:
                    ScrollView.AddButton(PhoneUIUtility.CreateSimpleButton("Joining " + RacerPortraitHud.FormatLobbyHostName(manager.HostName) + "'s Race..."));
                    AddLeaveButton(manager, "Leave Lobby");
                    return;
                case QuickRaceState.Preparing:
                case QuickRaceState.Traveling:
                    ScrollView.AddButton(PhoneUIUtility.CreateSimpleButton("Loading " + manager.TrackName + "..."));
                    AddLeaveButton(manager, manager.IsHosting ? "Close Lobby" : "Leave Lobby");
                    return;
                case QuickRaceState.Launched:
                    return;
            }

            /*
            if (!manager.IsHosting)
                ScrollView.AddButton(PhoneUIUtility.CreateSimpleButton("Host: " + manager.HostName));
            */

            if (manager.IsHosting)
            {
                var start = PhoneUIUtility.CreateSimpleButton("<color=green>Start Race</color>");
                start.OnConfirm += () =>
                {
                    if (manager.StartCustomRace())
                        MyPhone.ReturnToHome();
                };
                ScrollView.AddButton(start);
            }

            _playersButton = PhoneUIUtility.CreateSimpleButton(RevlineCustomRaceTracks.GetPlayersLabel(manager));
            _playersButton.OnConfirm += () => MyPhone.OpenApp(typeof(RevlineCustomRacePlayersApp));
            ScrollView.AddButton(_playersButton);

            var customization = PhoneUIUtility.CreateSimpleButton("Customization...");
            customization.OnConfirm += () => MyPhone.OpenApp(typeof(RevlineCustomizationApp));
            ScrollView.AddButton(customization);

            /*
            if (!manager.IsHosting)
            {
                var lobbyUi = PhoneUIUtility.CreateSimpleButton(RevlineCustomRaceTracks.GetLobbyUiLabel());
                lobbyUi.OnConfirm += () =>
                {
                    OnlineRaceManager.Instance?.ToggleNativeLobbyUi();
                    lobbyUi.Label.SetText(RevlineCustomRaceTracks.GetLobbyUiLabel());
                };
                ScrollView.AddButton(lobbyUi);
            }
            */

            _trackButton = PhoneUIUtility.CreateSimpleButton(RevlineCustomRaceTracks.GetTrackLabel(manager));
            _lapsButton = PhoneUIUtility.CreateSimpleButton(RevlineCustomRaceTracks.GetLapsLabel(manager.LapCount));
            if (!manager.IsHosting)
            {
                ScrollView.AddButton(_trackButton);
                ScrollView.AddButton(_lapsButton);
                AddLeaveButton(manager, "Leave Lobby");
                return;
            }

            _trackButton.OnConfirm += () =>
            {
                RevlineRaceTrackSelectApp.ReturnToLobby = false;
                RevlineRaceTrackSelectApp.TimeTrialMode = false;
                MyPhone.OpenApp(typeof(RevlineRaceTrackSelectApp));
            };
            ScrollView.AddButton(_trackButton);

            _lapsButton.OnConfirm += () =>
            {
                manager.CycleLaps();
                _lapsButton.Label.SetText(RevlineCustomRaceTracks.GetLapsLabel(manager.LapCount));
            };
            ScrollView.AddButton(_lapsButton);

            var items = PhoneUIUtility.CreateSimpleButton(RevlineCustomRaceTracks.GetItemsLabel(manager.ItemsEnabled));
            items.OnConfirm += () =>
            {
                manager.ToggleItems();
                items.Label.SetText(RevlineCustomRaceTracks.GetItemsLabel(manager.ItemsEnabled));
            };
            ScrollView.AddButton(items);

            /*
            _raceEndButton = PhoneUIUtility.CreateSimpleButton(RevlineCustomRaceTracks.GetRaceEndLabel(manager));
            _raceEndButton.OnConfirm += () =>
            {
                manager.ToggleRaceEnd();
                _raceEndButton.Label.SetText(RevlineCustomRaceTracks.GetRaceEndLabel(manager));
            };
            ScrollView.AddButton(_raceEndButton);
            */

            _openButton = PhoneUIUtility.CreateSimpleButton(RevlineCustomRaceTracks.GetOpenLabel(manager));
            _openButton.OnConfirm += () =>
            {
                manager.ToggleLobbyOpen();
                _openButton.Label.SetText(RevlineCustomRaceTracks.GetOpenLabel(manager));
            };
            ScrollView.AddButton(_openButton);

            var kick = PhoneUIUtility.CreateSimpleButton("Kick Players");
            kick.OnConfirm += () => MyPhone.OpenApp(typeof(RevlineCustomRaceKickApp));
            ScrollView.AddButton(kick);

            AddLeaveButton(manager, "Close Lobby");
        }

        private void SetTitle(string title, float scale)
        {
            if (_headerLabel == null)
            {
                var labels = GetComponentsInChildren<TMPro.TextMeshProUGUI>(true);
                for (var i = 0; i < labels.Length && _headerLabel == null; i++)
                {
                    if (labels[i] != null && labels[i].name == "HeaderLabel")
                        _headerLabel = labels[i];
                }
                if (_headerLabel == null)
                    return;
                _headerFontSize = _headerLabel.fontSize;
                _headerFontSizeMax = _headerLabel.fontSizeMax;
            }
            if (_headerLabel.text != title)
                _headerLabel.text = title;
            _headerLabel.fontSize = _headerFontSize * scale;
            _headerLabel.fontSizeMax = _headerFontSizeMax * scale;
        }

        private void AddLeaveButton(QuickRaceManager manager, string label)
        {
            var leave = PhoneUIUtility.CreateSimpleButton("<color=red>" + label + "</color>");
            leave.OnConfirm += () =>
            {
                _closing = true;
                MyPhone.ReturnToHome();
                MyPhone.TurnOff(false);
                if (manager.IsHosting)
                    manager.CloseCustomLobby();
                else
                    manager.LeaveCustomLobby();
            };
            ScrollView.AddButton(leave);
        }
    }

    public sealed class RevlineCustomRacePlayersApp : CustomApp
    {
        private int _lastVersion = -1;

        public override bool Available => false;

        public override void OnAppInit()
        {
            base.OnAppInit();
            CreateIconlessTitleBar("Players");
            ScrollView = PhoneScrollView.Create(this);
        }

        public override void OnAppEnable()
        {
            base.OnAppEnable();
            BuildButtons();
        }

        public override void OnAppUpdate()
        {
            base.OnAppUpdate();
            var manager = QuickRaceManager.Instance;
            if (manager == null || !manager.IsActive)
            {
                MyPhone.CloseCurrentApp();
                return;
            }
            if (_lastVersion != manager.StatusVersion)
                BuildButtons();
        }

        private void BuildButtons()
        {
            ScrollView.RemoveAllButtons();
            var manager = QuickRaceManager.Instance;
            if (manager == null)
                return;
            _lastVersion = manager.StatusVersion;
            var names = manager.GetLobbyPlayerNames();
            for (var i = 0; i < names.Count; i++)
                ScrollView.AddButton(PhoneUIUtility.CreateSimpleButton(i == 0 ? names[i] + " (Host)" : names[i]));
            if (names.Count == 0)
                ScrollView.AddButton(PhoneUIUtility.CreateSimpleButton("Waiting for Lobby Info..."));
        }
    }

    public sealed class RevlineCustomRaceKickApp : CustomApp
    {
        private int _lastVersion = -1;

        public override bool Available => false;

        public override void OnAppInit()
        {
            base.OnAppInit();
            CreateIconlessTitleBar("Kick Players");
            ScrollView = PhoneScrollView.Create(this);
        }

        public override void OnAppEnable()
        {
            base.OnAppEnable();
            BuildButtons();
        }

        public override void OnAppUpdate()
        {
            base.OnAppUpdate();
            var manager = QuickRaceManager.Instance;
            if (manager == null || !manager.IsCustomRaceActive || !manager.IsHosting || manager.State != QuickRaceState.Gathering)
            {
                MyPhone.CloseCurrentApp();
                return;
            }
            if (_lastVersion != manager.StatusVersion)
                BuildButtons();
        }

        private void BuildButtons()
        {
            ScrollView.RemoveAllButtons();
            var manager = QuickRaceManager.Instance;
            if (manager == null)
                return;
            _lastVersion = manager.StatusVersion;
            var members = manager.GetLobbyMembers();
            for (var i = 0; i < members.Count; i++)
            {
                var token = members[i].Token;
                var button = PhoneUIUtility.CreateSimpleButton(members[i].Name);
                button.OnConfirm += () => manager.KickMember(token);
                ScrollView.AddButton(button);
            }
            if (members.Count == 0)
                ScrollView.AddButton(PhoneUIUtility.CreateSimpleButton("No Players to Kick"));
        }
    }

    public sealed class RevlineCustomRaceJoinApp : CustomApp
    {
        private Task<List<TrackSelectEntry>> _scanTask;
        private RevlineCustomRaceTracks _tracks;
        private int _lastBrowseVersion = -1;
        private bool _joining;

        public override bool Available => false;

        public override void OnAppInit()
        {
            base.OnAppInit();
            CreateIconlessTitleBar("Join Race");
            ScrollView = PhoneScrollView.Create(this);
        }

        public override void OnAppEnable()
        {
            base.OnAppEnable();
            _joining = false;
            _tracks = null;
            _scanTask = RevlineCustomRaceTracks.Load();
            BuildButtons();
        }

        public override void OnAppUpdate()
        {
            base.OnAppUpdate();
            var manager = QuickRaceManager.Instance;
            if (_scanTask != null)
            {
                if (!_scanTask.IsCompleted)
                    return;
                _tracks = RevlineCustomRaceTracks.FromTask(_scanTask);
                _scanTask = null;
                Browse();
                return;
            }
            if (_joining)
            {
                _joining = false;
                if (manager != null && manager.IsCustomRaceActive)
                    MyPhone.OpenApp(typeof(RevlineCustomRaceLobbyApp));
                return;
            }
            if (manager != null && _lastBrowseVersion != manager.BrowseVersion)
                BuildButtons();
        }

        private void Browse()
        {
            var manager = QuickRaceManager.Instance;
            if (manager != null && _tracks != null)
                manager.BrowseCustomLobbies(_tracks.Stages, _tracks.Guids, _tracks.Names);
            BuildButtons();
        }

        private void BuildButtons()
        {
            ScrollView.RemoveAllButtons();
            var manager = QuickRaceManager.Instance;
            if (manager == null || OnlineRaceManager.Instance == null)
            {
                ScrollView.AddButton(PhoneUIUtility.CreateSimpleButton("BombRushMP Required"));
                return;
            }
            _lastBrowseVersion = manager.BrowseVersion;
            if (_scanTask != null)
            {
                ScrollView.AddButton(PhoneUIUtility.CreateSimpleButton("Loading Tracks..."));
                return;
            }

            var refresh = PhoneUIUtility.CreateSimpleButton("Refresh");
            refresh.OnConfirm += Browse;
            ScrollView.AddButton(refresh);

            var lobbies = manager.CustomLobbies;
            for (var i = 0; i < lobbies.Count; i++)
            {
                var lobby = lobbies[i];
                var button = PhoneUIUtility.CreateSimpleButton(RacerPortraitHud.FormatLobbyHostName(lobby.HostName) + "'s Race (" + lobby.Count + "/" + OnlineRaceManager.MaximumPlayers + ") - " + lobby.TrackName);
                button.OnConfirm += () =>
                {
                    manager.JoinCustomLobby(lobby);
                    _joining = true;
                };
                ScrollView.AddButton(button);
            }

            if (lobbies.Count == 0)
                ScrollView.AddButton(PhoneUIUtility.CreateSimpleButton(manager.IsBrowsing ? "Searching for Races..." : "No Online Race Lobbies Found"));
        }
    }
}
