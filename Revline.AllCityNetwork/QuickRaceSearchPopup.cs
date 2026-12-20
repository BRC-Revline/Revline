using BombRushMP.Plugin;
using Revline.Common;
using Reptile;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace Revline.AllCityNetwork
{
    public static class QuickRaceSearchPopup
    {
        private const int PopupSortingOrder = 510;
        private const float ShadowReferenceFontSize = 36.75f;
        private static GameObject _root;
        private static RevlineOutlinedText _label;

        public static void SetVisible(bool visible)
        {
            if (!visible)
            {
                if (_root != null && _root.activeSelf)
                    _root.SetActive(false);
                return;
            }
            if (!CreatePopup())
                return;
            ApplyRepFont();
            if (!_root.activeSelf)
                _root.SetActive(true);
        }

        private static bool CreatePopup()
        {
            if (_root != null && _label != null)
                return true;
            if (_root != null)
                Object.Destroy(_root);

            _root = new GameObject("Revline Quick Race Search Popup");
            Object.DontDestroyOnLoad(_root);
            var canvas = _root.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 100;
            var scaler = _root.AddComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920f, 1080f);
            scaler.matchWidthOrHeight = 0.5f;

            var labelObject = new GameObject("Searching Label", typeof(RectTransform));
            labelObject.transform.SetParent(_root.transform, false);
            _label = labelObject.AddComponent<RevlineOutlinedText>();
            _label.text = string.Empty;
            _label.fontSize = 36f;
            _label.color = Color.white;
            _label.alignment = TextAlignmentOptions.TopLeft;
            _label.enableWordWrapping = false;
            _label.overflowMode = TextOverflowModes.Overflow;
            _label.raycastTarget = false;
            var rect = _label.rectTransform;
            rect.anchorMin = new Vector2(0f, 1f);
            rect.anchorMax = new Vector2(0f, 1f);
            rect.pivot = new Vector2(0f, 1f);
            rect.anchoredPosition = new Vector2(40f, -40f);
            rect.sizeDelta = new Vector2(1000f, 80f);

            CopyLobbyPopupStyle(canvas, scaler);
            var scale = _label.fontSize / ShadowReferenceFontSize;
            _label.SetOutline(3f * scale, new Vector2(3f, -4f) * scale, false);
            canvas.sortingOrder = PopupSortingOrder;
            var popupText = _root.AddComponent<QuickRaceSearchPopupText>();
            popupText.Label = _label;
            _root.SetActive(false);
            return true;
        }

        private static void CopyLobbyPopupStyle(Canvas canvas, CanvasScaler scaler)
        {
            var lobbyUi = LobbyUI.Instance;
            var lobbyCanvas = lobbyUi != null ? lobbyUi.transform.Find("Canvas") : null;
            if (lobbyCanvas == null)
                return;
            var sourceCanvas = lobbyCanvas.GetComponent<Canvas>();
            if (sourceCanvas == null)
                sourceCanvas = lobbyUi.GetComponent<Canvas>();
            if (sourceCanvas != null)
                canvas.sortingOrder = sourceCanvas.sortingOrder;
            var sourceScaler = lobbyCanvas.GetComponent<CanvasScaler>();
            if (sourceScaler == null)
                sourceScaler = lobbyUi.GetComponent<CanvasScaler>();
            if (sourceScaler != null)
            {
                scaler.uiScaleMode = sourceScaler.uiScaleMode;
                scaler.referenceResolution = sourceScaler.referenceResolution;
                scaler.matchWidthOrHeight = sourceScaler.matchWidthOrHeight;
                scaler.screenMatchMode = sourceScaler.screenMatchMode;
                scaler.scaleFactor = sourceScaler.scaleFactor;
            }
            var lobbyName = lobbyCanvas.Find("Lobby Name");
            var lobbyNameText = lobbyName != null ? lobbyName.GetComponent<TextMeshProUGUI>() : null;
            if (lobbyNameText != null)
                _label.fontSize = lobbyNameText.fontSize;
        }

        private static void ApplyRepFont()
        {
            var uiManager = Core.Instance != null ? Core.Instance.UIManager : null;
            var gameplay = uiManager != null ? uiManager.gameplay : null;
            var reference = gameplay != null ? gameplay.graffitiNewLabel : null;
            if (reference == null || reference.font == null || _label.font == reference.font)
                return;
            _label.font = reference.font;
            _label.fontSharedMaterial = reference.fontSharedMaterial;
            _label.RefreshOutline();
        }
    }

    internal sealed class QuickRaceSearchPopupText : MonoBehaviour
    {
        private const float DotStepSeconds = 0.35f;
        private const string ReadySfxName = "quickraceready";
        private static readonly string[] Dots = { "<alpha=#00>...", ".<alpha=#00>..", "..<alpha=#00>.", "..." };
        internal TextMeshProUGUI Label;
        private float _dotTimer;
        private int _dotStep;
        private QuickRacePopupMessage _lastMessage = QuickRacePopupMessage.None;
        private int _lastSeconds = int.MinValue;
        private int _lastDotStep = -1;
        private int _lastCentered = -1;
        private float _lastOffset = -1f;
        private int _lastVersion = -1;
        private int _readySfxSequence = int.MinValue;
        private AudioSource _sfxSource;

        private void OnEnable()
        {
            _dotTimer = 0f;
            _dotStep = 0;
            _lastMessage = QuickRacePopupMessage.None;
            _lastSeconds = int.MinValue;
            _lastDotStep = -1;
            _lastCentered = -1;
            _lastOffset = -1f;
            _lastVersion = -1;
            Refresh();
        }

        private void Update()
        {
            _dotTimer += Time.unscaledDeltaTime;
            if (_dotTimer >= DotStepSeconds)
            {
                _dotTimer = 0f;
                _dotStep = (_dotStep + 1) % Dots.Length;
            }
            var paused = Core.Instance != null && Core.Instance.IsCorePaused;
            var hidden = paused || (CarController.OnlineRaceActive && CarSpeedometerHud.DebugHudToggleHidden);
            if (Label != null && Label.enabled == hidden)
                Label.enabled = !hidden;
            if (paused)
                return;
            Refresh();
        }

        private void Refresh()
        {
            var quickRace = QuickRaceManager.Instance;
            if (Label == null || quickRace == null)
                return;
            UpdatePlacement();
            var message = quickRace.PopupMessage;
            var lobby = message == QuickRacePopupMessage.CustomHostLobby || message == QuickRacePopupMessage.CustomMemberLobby;
            var animated = lobby || message == QuickRacePopupMessage.Searching || message == QuickRacePopupMessage.WaitingForPlayers || message == QuickRacePopupMessage.WaitingForArrival || message == QuickRacePopupMessage.GridCountdown;
            var seconds = message == QuickRacePopupMessage.Countdown ? quickRace.SecondsRemaining : message == QuickRacePopupMessage.RaceEnding ? quickRace.RaceEndSeconds : message == QuickRacePopupMessage.GridCountdown ? quickRace.GridForceStartSeconds : 0;
            var dotStep = animated ? _dotStep : 0;
            var version = lobby || message == QuickRacePopupMessage.RaceEnding ? quickRace.StatusVersion : 0;
            if (message == _lastMessage && seconds == _lastSeconds && dotStep == _lastDotStep && version == _lastVersion)
                return;
            if ((message == QuickRacePopupMessage.GetReady || message == QuickRacePopupMessage.HostStartingNewRace || message == QuickRacePopupMessage.HostRestartingRace) && _lastMessage != message && _readySfxSequence != quickRace.LaunchSequence)
            {
                _readySfxSequence = quickRace.LaunchSequence;
                PlayReadySfx();
            }
            _lastMessage = message;
            _lastSeconds = seconds;
            _lastDotStep = dotStep;
            _lastVersion = version;
            switch (message)
            {
                case QuickRacePopupMessage.Searching:
                    Label.text = "Searching for race" + Dots[dotStep];
                    break;
                case QuickRacePopupMessage.WaitingForPlayers:
                    Label.text = "Searching for racers" + Dots[dotStep];
                    break;
                case QuickRacePopupMessage.Countdown:
                    Label.text = "Race starts in: " + (seconds / 60).ToString("00") + ":" + (seconds % 60).ToString("00");
                    break;
                case QuickRacePopupMessage.GetReady:
                    Label.text = "Get ready to race!";
                    break;
                case QuickRacePopupMessage.HostRestartingRace:
                    Label.text = "Host is restarting the race!";
                    break;
                case QuickRacePopupMessage.HostStartingNewRace:
                    Label.text = "Host is starting a new race!";
                    break;
                case QuickRacePopupMessage.NoPlayers:
                    Label.text = "Couldn't find players!";
                    break;
                case QuickRacePopupMessage.RaceEnding:
                    if (quickRace.RaceEndAlone)
                    {
                        Label.text = (quickRace.RaceEndKeepRacing ? "Other players left. Ending race if no players join in " : "Other players left. Ending race in ") + (seconds / 60).ToString("00") + ":" + (seconds % 60).ToString("00");
                        break;
                    }
                    Label.text = "Race ends in " + (seconds / 60).ToString("00") + ":" + (seconds % 60).ToString("00") + (quickRace.RaceEndKeepRacing ? ". Going to " + quickRace.NextTrackName + "." : ". Returning to " + quickRace.ReturnMapName + ".");
                    break;
                case QuickRacePopupMessage.GridCountdown:
                    Label.text = "Race will automatically start in " + seconds + " seconds" + Dots[dotStep];
                    break;
                case QuickRacePopupMessage.WaitingForArrival:
                    Label.text = "Waiting for all players to arrive so race can start" + Dots[dotStep];
                    break;
                case QuickRacePopupMessage.CustomHostLobby:
                    Label.text = "Hosting a race lobby for " + quickRace.PlayerCount + "/" + OnlineRaceManager.MaximumPlayers + " players" + Dots[dotStep];
                    break;
                case QuickRacePopupMessage.CustomMemberLobby:
                    Label.text = "In " + quickRace.HostName + "'s race lobby with " + quickRace.PlayerCount + "/" + OnlineRaceManager.MaximumPlayers + " players" + Dots[dotStep];
                    break;
                default:
                    Label.text = string.Empty;
                    break;
            }
        }

        private void PlayReadySfx()
        {
            var clip = RevlineSfx.Get(ReadySfxName);
            if (clip == null)
                return;
            if (_sfxSource == null)
            {
                _sfxSource = gameObject.AddComponent<AudioSource>();
                _sfxSource.playOnAwake = false;
                _sfxSource.loop = false;
                _sfxSource.spatialBlend = 0f;
                _sfxSource.volume = 1f;
                var audioManager = Core.Instance != null ? Core.Instance.AudioManager : null;
                if (audioManager != null)
                    _sfxSource.outputAudioMixerGroup = audioManager.mixerGroups[(int)CarAudioSource.AudioTypes.SFX];
            }
            _sfxSource.PlayOneShot(clip);
        }

        private void UpdatePlacement()
        {
            var controller = CarController.Instance;
            var centered = controller != null && controller.CurrentCar != null ? 1 : 0;
            var offset = centered == 1 && OnlineRaceManager.CenterMessageOffset != null ? OnlineRaceManager.CenterMessageOffset() : 0f;
            if (centered == 1)
                offset += RevlineAchievementNotification.TopOffset;
            if (centered == _lastCentered && offset == _lastOffset)
                return;
            _lastCentered = centered;
            _lastOffset = offset;
            var rect = Label.rectTransform;
            var anchor = centered == 1 ? new Vector2(0.5f, 1f) : new Vector2(0f, 1f);
            rect.anchorMin = anchor;
            rect.anchorMax = anchor;
            rect.pivot = anchor;
            rect.anchoredPosition = centered == 1 ? new Vector2(0f, -40f - offset) : new Vector2(40f, -40f);
            Label.alignment = centered == 1 ? TextAlignmentOptions.Top : TextAlignmentOptions.TopLeft;
        }
    }
}
