using CommonAPI.Phone;
using Revline.AllCityNetwork;
using Revline.Common;
using Revline.Plugin.Ghost;
using Revline.Plugin.TrackSelect;
using Revline.Revette;
using Reptile;
using System;
using UnityEngine;

namespace Revline.Plugin
{
    public sealed class RevlineRaceMenuApp : CustomApp
    {
        private static RevlineRaceMenuApp _activeInstance;
        private static GameObject _controllerObject;
        private static RevlineRaceMenuController _controller;
        private bool _controlReleased;
        private bool _actionPending;
        private RaceMenuPage _page;
        private SimplePhoneButton _playersButton;
        private int _playersCount;
        private static bool _subAppOpen;
        private static bool _resumeChallenges;
        private static bool _closeOnLeft;

        private enum RaceMenuPage
        {
            Main,
            Kick,
            Players
        }

        public override bool Available => false;
        public static bool IsOpen => _activeInstance != null;

        public static void Initialize()
        {
            PhoneAPI.RegisterApp<RevlineRaceMenuApp>("revline.race-menu");
            if (_controllerObject != null)
                return;
            _controllerObject = new GameObject("Revline Race Menu Controller");
            UnityEngine.Object.DontDestroyOnLoad(_controllerObject);
            _controller = _controllerObject.AddComponent<RevlineRaceMenuController>();
        }

        public static bool CanOpen()
        {
            var controller = CarController.Instance;
            if (controller == null || controller.CurrentCar == null || controller.CurrentSeat != null || !controller.CurrentCar.Driving)
                return false;
            var online = OnlineRaceManager.Instance;
            if (online != null && online.InLobby && online.RaceActive)
                return true;
            if (TimeTrialManager.IsTimeTrialSessionActive)
                return true;
            return !string.IsNullOrEmpty(controller.CurrentCar.SelectedKartNetworkId);
        }

        public static void CloseFromSelect()
        {
            if (_activeInstance == null)
                return;
            _resumeChallenges = _subAppOpen && _activeInstance.MyPhone != null && _activeInstance.MyPhone.m_CurrentApp is RevlineChallengesApp;
            _activeInstance.CloseMenu();
        }

        public static void ForceClose()
        {
            _resumeChallenges = false;
            if (_activeInstance != null)
                _activeInstance.CloseMenu();
        }

        internal static void Open(Player player)
        {
            player.phone.ReturnToHome();
            CarController.AllowPhoneInCar = true;
            CarController.RaceMenuInputLocked = true;
            if (player.phone.TurnOn())
                player.phone.audioManager.PlaySfxGameplay(SfxCollectionID.MenuSfx, AudioClipID.ui_phoneFlipOpen);
            player.characterVisual.SetPhone(false);
            player.phone.OpenApp(typeof(RevlineRaceMenuApp));
        }

        internal static bool OpenFromNotification(Type appType)
        {
            if (_activeInstance != null || !CanOpen() || TimeTrialManager.IsRaceStartInputBlocked || QuickRaceManager.IsWaitingForArrival)
                return false;
            var player = WorldHandler.instance != null ? WorldHandler.instance.GetCurrentPlayer() : null;
            if (player == null || player.phone == null)
                return false;
            Open(player);
            if (_activeInstance == null)
                return false;
            _activeInstance.OpenSubApp(appType);
            _closeOnLeft = true;
            return true;
        }

        public static void ResumeSubApp()
        {
            var resume = _resumeChallenges;
            _resumeChallenges = false;
            if (resume && _activeInstance != null)
                _activeInstance.OpenSubApp(typeof(RevlineChallengesApp));
        }

        public static void EnforceInputLock()
        {
            if (_activeInstance == null)
                return;
            CarController.RaceMenuInputLocked = true;
        }

        public override void OnAppInit()
        {
            base.OnAppInit();
            CreateIconlessTitleBar(GetModeTitle());
            ScrollView = PhoneScrollView.Create(this);
        }

        public override void OnAppEnable()
        {
            base.OnAppEnable();
            _activeInstance = this;
            _subAppOpen = false;
            _closeOnLeft = false;
            _controlReleased = false;
            _actionPending = false;
            _page = RaceMenuPage.Main;
            _controller?.ResetForTransition();
            CarController.AllowPhoneInCar = true;
            CarController.RaceMenuInputLocked = true;
            UpdateTitle();
            BuildButtons();
        }

        public override void OnAppDisable()
        {
            _controller?.ResetForTransition();
            if (_subAppOpen)
            {
                base.OnAppDisable();
                return;
            }
            ReleaseControlLock();
            if (_activeInstance == this)
                _activeInstance = null;
            base.OnAppDisable();
        }

        public override void OnPressLeft()
        {
            if (_page != RaceMenuPage.Main)
                ReturnToMainPage();
            else
                CloseMenu();
        }


        public static void PressLeft()
        {
            if (_activeInstance == null)
                return;
            if (_subAppOpen)
            {
                if (_closeOnLeft)
                {
                    _activeInstance.CloseMenu();
                    return;
                }
                _controller?.ResetForTransition();
                _activeInstance.MyPhone.CloseCurrentApp();
                return;
            }
            _activeInstance.OnPressLeft();
        }

        private void OpenTrackSelect()
        {
            OpenTrackSelect(false);
        }

        private void OpenTrackSelect(bool timeTrial)
        {
            if (_subAppOpen)
                return;
            RevlineRaceTrackSelectApp.ReturnToLobby = false;
            RevlineRaceTrackSelectApp.TimeTrialMode = timeTrial;
            OpenSubApp(typeof(RevlineRaceTrackSelectApp));
        }

        private void OpenSubApp(Type appType)
        {
            if (_subAppOpen)
                return;
            _subAppOpen = true;
            MyPhone.OpenApp(appType);
        }

        private SimplePhoneButton AddSubAppButton(string label, Type appType)
        {
            var button = PhoneUIUtility.CreateSimpleButton(label);
            button.OnConfirm += () => OpenSubApp(appType);
            ScrollView.AddButton(button);
            return button;
        }

        public static void CheckSubAppClosed()
        {
            if (!_subAppOpen)
                return;
            var phone = _activeInstance != null ? _activeInstance.MyPhone : null;
            if (phone != null && phone.state != Reptile.Phone.Phone.PhoneState.OFF && phone.m_CurrentApp != null && !(phone.m_CurrentApp is Reptile.Phone.AppHomeScreen))
                return;
            _subAppOpen = false;
            if (_activeInstance == null)
                return;
            _activeInstance.ReleaseControlLock();
            _activeInstance = null;
            if (phone != null && phone.state != Reptile.Phone.Phone.PhoneState.OFF && phone.state != Reptile.Phone.Phone.PhoneState.SHUTTINGDOWN)
                phone.TurnOff(true);
        }

        private static Reptile.Phone.App SubApp => _activeInstance != null && _subAppOpen && _activeInstance.MyPhone != null ? _activeInstance.MyPhone.m_CurrentApp : null;

        public static void UpdateSubApp()
        {
            var app = SubApp;
            if (app == null)
                return;
            app.OnAppUpdate();
            app.OnAppLateUpdate();
        }

        public static void PressUp()
        {
            if (_subAppOpen)
            {
                SubApp?.OnPressUp();
                return;
            }
            if (_activeInstance == null || _activeInstance.ScrollView == null)
                return;
            _activeInstance.ScrollView.OnPressUp();
        }

        public static void HoldUp()
        {
            if (_subAppOpen)
            {
                SubApp?.OnHoldUp();
                return;
            }
            if (_activeInstance == null || _activeInstance.ScrollView == null)
                return;
            _activeInstance.ScrollView.OnHoldUp();
        }

        public static void ReleaseUp()
        {
            if (_subAppOpen)
            {
                SubApp?.OnReleaseUp();
                return;
            }
            if (_activeInstance == null || _activeInstance.ScrollView == null)
                return;
            _activeInstance.ScrollView.OnReleaseUp();
        }

        public static void PressDown()
        {
            if (_subAppOpen)
            {
                SubApp?.OnPressDown();
                return;
            }
            if (_activeInstance == null || _activeInstance.ScrollView == null)
                return;
            _activeInstance.ScrollView.OnPressDown();
        }

        public static void HoldDown()
        {
            if (_subAppOpen)
            {
                SubApp?.OnHoldDown();
                return;
            }
            if (_activeInstance == null || _activeInstance.ScrollView == null)
                return;
            _activeInstance.ScrollView.OnHoldDown();
        }

        public static void ReleaseDown()
        {
            if (_subAppOpen)
            {
                SubApp?.OnReleaseDown();
                return;
            }
            if (_activeInstance == null || _activeInstance.ScrollView == null)
                return;
            _activeInstance.ScrollView.OnReleaseDown();
        }

        public static void PressRight()
        {
            if (_subAppOpen)
            {
                SubApp?.OnPressRight();
                return;
            }
            if (_activeInstance == null || _activeInstance.ScrollView == null)
                return;
            _activeInstance.ScrollView.OnPressRight();
        }

        public static void ReleaseRight()
        {
            if (_subAppOpen)
            {
                SubApp?.OnReleaseRight();
                return;
            }
            if (_activeInstance == null || _activeInstance.ScrollView == null)
                return;
            _activeInstance.ScrollView.OnReleaseRight();
        }

        private string GetModeTitle()
        {
            if (_page == RaceMenuPage.Kick)
                return "Kick Players";
            if (_page == RaceMenuPage.Players)
                return "Players";
            var online = OnlineRaceManager.Instance;
            if (online != null && online.InLobby && online.RaceActive)
                return online.IsQuickRace && !online.IsCustomRace ? "Quick Race" : "Online Race";
            if (IsHostingLobby(QuickRaceManager.Instance))
                return "Online Race";
            if (TimeTrialManager.IsTimeTrialSessionActive)
                return "Time Trial";
            return "Free Roam";
        }

        private void UpdateTitle()
        {
            var labels = GetComponentsInChildren<TMPro.TextMeshProUGUI>(true);
            for (var index = 0; index < labels.Length; index++)
            {
                var label = labels[index];
                if (label != null && label.name == "HeaderLabel")
                {
                    label.text = GetModeTitle();
                    return;
                }
            }
        }

        private void BuildButtons()
        {
            ScrollView.RemoveAllButtons();
            _playersButton = null;
            var online = OnlineRaceManager.Instance;
            if (online != null && online.InLobby && online.RaceActive)
            {
                if (_page == RaceMenuPage.Kick)
                {
                    BuildKickButtons(online);
                    return;
                }
                if (_page == RaceMenuPage.Players)
                {
                    BuildPlayerButtons(online);
                    return;
                }

                var customRace = QuickRaceManager.Instance;
                var customHost = customRace != null && customRace.IsCustomRaceActive && customRace.IsHosting;
                if (customHost)
                {
                    var restart = PhoneUIUtility.CreateSimpleButton(customRace.TrackChanged ? "<color=green>Start New Race</color>" : "<color=green>Restart Race</color>");
                    restart.OnConfirm += () => CloseForAction(() => customRace.RestartCustomRace());
                    ScrollView.AddButton(restart);
                }

                _playersCount = GetPlayersCount();
                var players = PhoneUIUtility.CreateSimpleButton(GetPlayersLabel(_playersCount));
                _playersButton = players;
                players.OnConfirm += () =>
                {
                    _page = RaceMenuPage.Players;
                    UpdateTitle();
                    BuildButtons();
                };
                ScrollView.AddButton(players);
                AddSubAppButton("Customization...", typeof(RevlineCustomizationApp));

                if (customHost)
                {
                    if (customRace.CanChangeTrack)
                    {
                        var track = PhoneUIUtility.CreateSimpleButton("Track: " + customRace.TrackName);
                        track.OnConfirm += OpenTrackSelect;
                        ScrollView.AddButton(track);

                        var customLaps = PhoneUIUtility.CreateSimpleButton(RevlineCustomRaceTracks.GetLapsLabel(customRace.LapCount));
                        customLaps.OnConfirm += () =>
                        {
                            customRace.CycleLaps();
                            customLaps.Label.SetText(RevlineCustomRaceTracks.GetLapsLabel(customRace.LapCount));
                        };
                        ScrollView.AddButton(customLaps);

                        var customItems = PhoneUIUtility.CreateSimpleButton(RevlineCustomRaceTracks.GetItemsLabel(customRace.ItemsEnabled));
                        customItems.OnConfirm += () =>
                        {
                            customRace.ToggleItems();
                            customItems.Label.SetText(RevlineCustomRaceTracks.GetItemsLabel(customRace.ItemsEnabled));
                        };
                        ScrollView.AddButton(customItems);

                        var customOpen = PhoneUIUtility.CreateSimpleButton(RevlineCustomRaceTracks.GetOpenLabel(customRace));
                        customOpen.OnConfirm += () =>
                        {
                            customRace.ToggleLobbyOpen();
                            customOpen.Label.SetText(RevlineCustomRaceTracks.GetOpenLabel(customRace));
                        };
                        ScrollView.AddButton(customOpen);
                    }

                    var customKick = PhoneUIUtility.CreateSimpleButton("Kick Players");
                    customKick.OnConfirm += () =>
                    {
                        _page = RaceMenuPage.Kick;
                        UpdateTitle();
                        BuildButtons();
                    };
                    ScrollView.AddButton(customKick);
                }

                /*
                if (customRace != null && customRace.IsCustomRaceActive && customRace.CanToggleRaceEnd)
                {
                    var raceEnd = PhoneUIUtility.CreateSimpleButton(RevlineCustomRaceTracks.GetRaceEndLabel(customRace));
                    raceEnd.OnConfirm += () =>
                    {
                        customRace.ToggleRaceEnd();
                        raceEnd.Label.SetText(RevlineCustomRaceTracks.GetRaceEndLabel(customRace));
                    };
                    ScrollView.AddButton(raceEnd);
                }
                */

                /*
                var lobbyUi = PhoneUIUtility.CreateSimpleButton(GetLobbyUiLabel());
                lobbyUi.OnConfirm += () =>
                {
                    online.ToggleNativeLobbyUi();
                    lobbyUi.Label.text = GetLobbyUiLabel();
                };
                ScrollView.AddButton(lobbyUi);
                */

                Action quitAction = online.QuitRace;
                if (customHost)
                    quitAction = customRace.EndCustomRace;
                else if (customRace != null && customRace.IsCustomRaceActive)
                    quitAction = customRace.QuitCustomRace;
                else if (customRace != null && customRace.IsQuickRaceActive)
                    quitAction = customRace.QuitQuickRace;
                var quit = PhoneUIUtility.CreateSimpleButton(customHost ? "End Race" : "Quit Race");
                quit.OnConfirm += () => CloseForAction(quitAction);
                ScrollView.AddButton(quit);

                if (customHost)
                {
                    var closeLobby = PhoneUIUtility.CreateSimpleButton("<color=red>Close Lobby</color>");
                    closeLobby.OnConfirm += () => CloseForAction(customRace.CloseCustomLobby);
                    ScrollView.AddButton(closeLobby);
                }
                return;
            }

            var lobbyRace = QuickRaceManager.Instance;
            if (IsHostingLobby(lobbyRace))
            {
                var start = PhoneUIUtility.CreateSimpleButton("<color=green>Start Race</color>");
                start.OnConfirm += () => CloseForAction(() => lobbyRace.StartCustomRace());
                ScrollView.AddButton(start);

                _playersCount = GetPlayersCount();
                _playersButton = AddSubAppButton(GetPlayersLabel(_playersCount), typeof(RevlineCustomRacePlayersApp));
                AddSubAppButton("Customization...", typeof(RevlineCustomizationApp));

                var track = PhoneUIUtility.CreateSimpleButton(RevlineCustomRaceTracks.GetTrackLabel(lobbyRace));
                track.OnConfirm += OpenTrackSelect;
                ScrollView.AddButton(track);

                var laps = PhoneUIUtility.CreateSimpleButton(RevlineCustomRaceTracks.GetLapsLabel(lobbyRace.LapCount));
                laps.OnConfirm += () =>
                {
                    lobbyRace.CycleLaps();
                    laps.Label.SetText(RevlineCustomRaceTracks.GetLapsLabel(lobbyRace.LapCount));
                };
                ScrollView.AddButton(laps);

                var items = PhoneUIUtility.CreateSimpleButton(RevlineCustomRaceTracks.GetItemsLabel(lobbyRace.ItemsEnabled));
                items.OnConfirm += () =>
                {
                    lobbyRace.ToggleItems();
                    items.Label.SetText(RevlineCustomRaceTracks.GetItemsLabel(lobbyRace.ItemsEnabled));
                };
                ScrollView.AddButton(items);

                var open = PhoneUIUtility.CreateSimpleButton(RevlineCustomRaceTracks.GetOpenLabel(lobbyRace));
                open.OnConfirm += () =>
                {
                    lobbyRace.ToggleLobbyOpen();
                    open.Label.SetText(RevlineCustomRaceTracks.GetOpenLabel(lobbyRace));
                };
                ScrollView.AddButton(open);

                AddSubAppButton("Kick Players", typeof(RevlineCustomRaceKickApp));

                var closeLobby = PhoneUIUtility.CreateSimpleButton("<color=red>Close Lobby</color>");
                closeLobby.OnConfirm += () => CloseForAction(lobbyRace.CloseCustomLobby);
                ScrollView.AddButton(closeLobby);
                return;
            }

            if (TimeTrialManager.IsTimeTrialSessionActive)
            {
                var restart = PhoneUIUtility.CreateSimpleButton(TimeTrialManager.SelectedTrackChanged ? "<color=green>Start Time Trial</color>" : "<color=green>Restart Time Trial</color>");
                restart.OnConfirm += () => CloseForAction(TimeTrialManager.SelectedTrackChanged ? (Action)TimeTrialManager.StartTimeTrial : TimeTrialManager.RestartTimeTrial);
                ScrollView.AddButton(restart);

                var timeTrialTrack = PhoneUIUtility.CreateSimpleButton("Track: " + (TimeTrialManager.HasSelectedTrack ? TimeTrialManager.SelectedTrackName : RevlineGhostOnline.GetTrackInfo(TimeTrialManager.SelectedStage).Name));
                timeTrialTrack.OnConfirm += () => OpenTrackSelect(true);
                ScrollView.AddButton(timeTrialTrack);

                AddSubAppButton("Ghosts", typeof(AppRevlineGhosts));
                AddSubAppButton("Local Ghosts", typeof(AppRevlineCustomGhosts));
                AddSubAppButton("Download Ghosts", typeof(AppRevlineDownloadGhosts));
                AddSubAppButton("Delete Ghosts", typeof(AppRevlineDeleteGhosts));

                var quit = PhoneUIUtility.CreateSimpleButton("<color=red>Quit</color>");
                quit.OnConfirm += () => CloseForAction(TimeTrialManager.QuitTimeTrial);
                ScrollView.AddButton(quit);
                return;
            }

            var freeRoamQuit = PhoneUIUtility.CreateSimpleButton("<color=red>Quit Free Roam</color>");
            freeRoamQuit.OnConfirm += () => CloseForAction(() =>
            {
                var controller = CarController.Instance;
                if (controller != null && controller.CurrentCar != null)
                {
                    controller.ExitCar();
                    RevlineFreeRoamApp.ShowVellaCityExitHint();
                }
            });
            ScrollView.AddButton(freeRoamQuit);

            var pitStopStage = RevetteManager.PitStopStage;
            if (RevetteManager.PitStopUnlocked && (pitStopStage == Stage.hideout || Core.Instance.BaseModule.CurrentStage != pitStopStage))
            {
                var returnToVella = PhoneUIUtility.CreateSimpleButton("<color=orange>Return to Vella City</color>");
                returnToVella.OnConfirm += () => CloseForAction(() => TimeTrialManager.GoToTrackInKart((int)RevetteManager.PitStopStage));
                ScrollView.AddButton(returnToVella);
            }

            AddSubAppButton("Online Race", typeof(RevlineOnlineRaceApp));
            AddSubAppButton("Time Trial", typeof(RevlineTimeTrialApp));
            AddSubAppButton("Challenges", typeof(RevlineChallengesApp));
            AddSubAppButton("Customization...", typeof(RevlineCustomizationApp));
            AddSubAppButton("Go to Track...", typeof(RevlineTrackSelectApp));
            AddSubAppButton("Settings...", typeof(RevlineSettingsApp));
        }


        private const float RepLingerTime = 0.5f;

        internal static void UpdateRepDisplay()
        {
            if (!IsOpen || !IsFreeRoam())
                return;
            var world = WorldHandler.instance;
            var player = world != null ? world.GetCurrentPlayer() : null;
            if (player != null)
                player.showRepLingerTimer = RepLingerTime;
        }

        internal static void UpdatePlayersLabel()
        {
            var app = _activeInstance;
            if (app == null || app._playersButton == null)
                return;
            var count = GetPlayersCount();
            if (count == app._playersCount)
                return;
            app._playersCount = count;
            app._playersButton.Label.SetText(GetPlayersLabel(count));
        }

        private static int GetPlayersCount()
        {
            var customRace = QuickRaceManager.Instance;
            if (customRace != null && customRace.IsCustomRaceActive)
                return customRace.PlayerCount;
            var online = OnlineRaceManager.Instance;
            return online != null ? online.MemberCount : 0;
        }

        private static string GetPlayersLabel(int count)
        {
            return "Players: " + count + "/" + OnlineRaceManager.MaximumPlayers;
        }

        internal static bool IsFreeRoam()
        {
            var online = OnlineRaceManager.Instance;
            if (online != null && online.InLobby && online.RaceActive)
                return false;
            return !IsHostingLobby(QuickRaceManager.Instance) && !TimeTrialManager.IsTimeTrialSessionActive;
        }

        private static bool IsHostingLobby(QuickRaceManager manager)
        {
            return manager != null && manager.IsCustomRaceActive && manager.IsHosting && manager.State == QuickRaceState.Gathering;
        }

        private void BuildKickButtons(OnlineRaceManager manager)
        {
            var customRace = QuickRaceManager.Instance;
            if (customRace != null && customRace.IsCustomRaceActive && customRace.IsHosting)
            {
                var members = customRace.GetLobbyMembers();
                for (var i = 0; i < members.Count; i++)
                {
                    var token = members[i].Token;
                    var button = PhoneUIUtility.CreateSimpleButton(members[i].Name);
                    button.OnConfirm += () =>
                    {
                        customRace.KickMember(token);
                        BuildButtons();
                    };
                    ScrollView.AddButton(button);
                }
                if (members.Count == 0)
                    ScrollView.AddButton(PhoneUIUtility.CreateSimpleButton("No Players to Kick"));
                return;
            }

            if (!manager.IsHost)
            {
                _page = RaceMenuPage.Main;
                UpdateTitle();
                BuildButtons();
                return;
            }

            var playerIds = manager.GetKickablePlayerIds();
            var added = false;
            foreach (var playerId in playerIds)
            {
                var id = playerId;
                var button = PhoneUIUtility.CreateSimpleButton(manager.GetPlayerDisplayName(id));
                button.OnConfirm += () =>
                {
                    manager.KickPlayer(id);
                    BuildButtons();
                };
                ScrollView.AddButton(button);
                added = true;
            }

            if (!added)
                ScrollView.AddButton(PhoneUIUtility.CreateSimpleButton("No Players to Kick"));
        }

        private void BuildPlayerButtons(OnlineRaceManager manager)
        {
            var customRace = QuickRaceManager.Instance;
            if (customRace != null && customRace.IsCustomRaceActive)
            {
                var names = customRace.GetLobbyPlayerNames();
                for (var i = 0; i < names.Count; i++)
                    ScrollView.AddButton(PhoneUIUtility.CreateSimpleButton(i == 0 ? names[i] + " (Host)" : names[i]));
                if (names.Count == 0)
                    ScrollView.AddButton(PhoneUIUtility.CreateSimpleButton("No Players Found"));
                return;
            }
            var members = manager.GetLobbyMembers();
            for (var i = 0; i < members.Count; i++)
            {
                var name = manager.GetPlayerDisplayName(members[i]);
                ScrollView.AddButton(PhoneUIUtility.CreateSimpleButton(members[i] == manager.HostId ? name + " (Host)" : name));
            }
            if (members.Count == 0)
                ScrollView.AddButton(PhoneUIUtility.CreateSimpleButton("No Players Found"));
        }

        private void ReturnToMainPage()
        {
            _page = RaceMenuPage.Main;
            UpdateTitle();
            BuildButtons();
        }

        private static string GetLobbyUiLabel()
        {
            var manager = OnlineRaceManager.Instance;
            return manager != null && manager.HideNativeLobbyUi
                ? "Lobby UI: <color=green>Hidden</color>"
                : "Lobby UI: <color=red>Visible</color>";
        }

        private void CloseForAction(Action action)
        {
            if (_actionPending)
                return;
            _actionPending = true;
            _controller?.QueueAction(this, action);
        }

        internal void CompleteQueuedActionClose()
        {
            _subAppOpen = false;
            _controller?.ResetForTransition();
            ReleaseControlLock();
            if (_activeInstance == this)
                _activeInstance = null;
            MyPhone.ReturnToHome();
            MyPhone.TurnOff(true);
        }

        private void CloseMenu()
        {
            _subAppOpen = false;
            ReleaseNavigationInputs();
            _controller?.ResetForTransition();
            ReleaseControlLock();
            if (_activeInstance == this)
                _activeInstance = null;
            var graffiti = MyPhone.m_CurrentApp as Reptile.Phone.AppGraffiti;
            if (graffiti != null && graffiti.m_InfoOpen)
                graffiti.CloseInfo();
            MyPhone.ReturnToHome();
            MyPhone.TurnOff(true);
        }

        private void ReleaseNavigationInputs()
        {
            if (ScrollView == null)
                return;
            ScrollView.OnReleaseUp();
            ScrollView.OnReleaseDown();
            ScrollView.OnReleaseRight();
        }

        private void ReleaseControlLock()
        {
            if (_controlReleased)
                return;
            _controlReleased = true;
            CarController.AllowPhoneInCar = false;
            CarController.RaceMenuInputLocked = false;
        }
    }

    internal sealed class RevlineRaceMenuController : MonoBehaviour
    {
        private bool _upHeld;
        private bool _downHeld;
        private bool _leftHeld;
        private bool _rightHeld;
        private bool _requireNeutral = true;
        private RevlineRaceMenuApp _queuedApp;
        private Action _queuedAction;
        private int _queuedFrame = -1;
        private bool _queuedSawRelease;

        private void Update()
        {
            RevlineRaceMenuApp.CheckSubAppClosed();
            RevlineRaceMenuApp.UpdateSubApp();
            RevlineRaceMenuApp.EnforceInputLock();
            RevlineRaceMenuApp.UpdateRepDisplay();
            RevlineRaceMenuApp.UpdatePlayersLabel();
            ProcessQueuedAction();
            var core = Core.Instance;
            if (core == null || core.GameInput == null)
                return;

            if (RevlineRaceMenuApp.IsOpen)
                UpdateMenuNavigation(core.GameInput);
            else
                ResetMenuNavigationState();

            var selectPressed = CarController.GetSelectButtonDown();

            if (TimeTrialManager.IsRaceStartInputBlocked || QuickRaceManager.IsWaitingForArrival)
            {
                if (RevlineRaceMenuApp.IsOpen)
                    RevlineRaceMenuApp.ForceClose();
                return;
            }

            if (!selectPressed)
                return;

            if (RevlineRaceMenuApp.IsOpen)
            {
                RevlineRaceMenuApp.CloseFromSelect();
                return;
            }
            if (!RevlineRaceMenuApp.CanOpen())
            {
                TryOpenRevlineApp(core);
                return;
            }

            var player = WorldHandler.instance != null ? WorldHandler.instance.GetCurrentPlayer() : null;
            if (player == null || player.phone == null)
                return;
            RevlineRaceMenuApp.Open(player);
            RevlineRaceMenuApp.ResumeSubApp();
        }

        private static void TryOpenRevlineApp(Core core)
        {
            if (core.IsCorePaused || !RevlineApp.Unlocked)
                return;
            var controller = CarController.Instance;
            if (controller != null && (controller.CurrentCar != null || controller.CurrentSeat != null))
                return;
            if (TimeTrialManager.IsTimeTrialSessionActive)
                return;
            var online = OnlineRaceManager.Instance;
            if (online != null && online.InLobby && online.RaceActive)
                return;
            if (CarController.IsChatFocused != null && CarController.IsChatFocused())
                return;

            var world = WorldHandler.instance;
            var player = world != null ? world.GetCurrentPlayer() : null;
            if (player == null || player.phone == null)
                return;
            var phone = player.phone;
            if (phone.state == Reptile.Phone.Phone.PhoneState.ON)
            {
                var appNamespace = phone.m_CurrentApp != null ? phone.m_CurrentApp.GetType().Namespace : null;
                if (appNamespace != null && appNamespace.StartsWith("Revline.Plugin", StringComparison.Ordinal))
                    phone.TurnOff(true);
                return;
            }
            if (phone.state != Reptile.Phone.Phone.PhoneState.OFF || !phone.m_PhoneAllowed)
                return;
            if (!player.userInputEnabled || player.phoneLocked || player.IsBusyWithSequence())
                return;
            if (world.currentEncounter != null && !world.currentEncounter.allowPhone)
                return;
            if (!phone.TurnOn())
                return;
            phone.audioManager.PlaySfxGameplay(SfxCollectionID.MenuSfx, AudioClipID.ui_phoneFlipOpen);
            phone.ReturnToHome();
            var customRace = QuickRaceManager.Instance;
            if (customRace != null && customRace.IsCustomRaceActive && customRace.IsHosting && customRace.State == QuickRaceState.Gathering)
                phone.OpenApp(typeof(RevlineCustomRaceLobbyApp));
            else
                phone.OpenApp(typeof(RevlineApp));
        }

        private void UpdateMenuNavigation(GameInput gameInput)
        {
            if (_queuedAction != null)
                return;
            var up = gameInput.GetButtonHeld(TRInputId.PhoneMoveUp, 0) || Input.GetKey(KeyCode.UpArrow);
            var down = gameInput.GetButtonHeld(TRInputId.PhoneMoveDown, 0) || Input.GetKey(KeyCode.DownArrow);
            var left = gameInput.GetButtonHeld(TRInputId.PhoneMoveLeft, 0) || Input.GetKey(KeyCode.LeftArrow);
            var right = gameInput.GetButtonHeld(TRInputId.PhoneMoveRight, 0) || Input.GetKey(KeyCode.RightArrow);

            if (_requireNeutral)
            {
                _upHeld = false;
                _downHeld = false;
                _leftHeld = false;
                _rightHeld = false;
                if (!up && !down && !left && !right)
                    _requireNeutral = false;
                return;
            }

            if (up)
            {
                if (!_upHeld)
                    RevlineRaceMenuApp.PressUp();
                else
                    RevlineRaceMenuApp.HoldUp();
            }
            else if (_upHeld)
            {
                RevlineRaceMenuApp.ReleaseUp();
            }

            if (down)
            {
                if (!_downHeld)
                    RevlineRaceMenuApp.PressDown();
                else
                    RevlineRaceMenuApp.HoldDown();
            }
            else if (_downHeld)
            {
                RevlineRaceMenuApp.ReleaseDown();
            }

            if (left && !_leftHeld)
                RevlineRaceMenuApp.PressLeft();

            if (right && !_rightHeld)
                RevlineRaceMenuApp.PressRight();
            else if (!right && _rightHeld)
                RevlineRaceMenuApp.ReleaseRight();

            _upHeld = up;
            _downHeld = down;
            _leftHeld = left;
            _rightHeld = right;
        }

        public void QueueAction(RevlineRaceMenuApp app, Action action)
        {
            if (app == null || action == null || _queuedAction != null)
                return;
            _queuedApp = app;
            _queuedAction = action;
            _queuedFrame = Time.frameCount;
            _queuedSawRelease = false;
        }

        private void ProcessQueuedAction()
        {
            if (_queuedAction == null)
                return;
            if (Time.frameCount <= _queuedFrame)
                return;

            var core = Core.Instance;
            var rightHeld = false;
            if (core != null && core.GameInput != null)
                rightHeld = core.GameInput.GetButtonHeld(TRInputId.PhoneMoveRight, 0) || Input.GetKey(KeyCode.RightArrow);
            if (rightHeld)
                return;
            if (!_queuedSawRelease)
            {
                _queuedSawRelease = true;
                return;
            }

            var app = _queuedApp;
            var action = _queuedAction;
            _queuedApp = null;
            _queuedAction = null;
            _queuedFrame = -1;
            _queuedSawRelease = false;
            app?.CompleteQueuedActionClose();
            action?.Invoke();
        }

        public void ResetForTransition()
        {
            _upHeld = false;
            _downHeld = false;
            _leftHeld = false;
            _rightHeld = false;
            _requireNeutral = true;
        }

        private void ResetMenuNavigationState()
        {
            ResetForTransition();
        }
    }
}
