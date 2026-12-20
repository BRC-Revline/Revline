using Reptile;
using Revline.AllCityNetwork;
using Revline.Common;
using Revline.Plugin.Ghost;
using System.Collections.Generic;
using System.IO;
using System.Text;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using Utility = Revline.AllCityNetwork.Utility;

namespace Revline.Plugin
{
    internal sealed partial class RacerPortraitHud : MonoBehaviour
    {
        // Portrait layout
        private const int PortraitCount = 8;
        private const int VisiblePortraitCount = 4;
        private static readonly bool PlayerIconDebug = false;
        private const bool UIRankDebug = false;
        private const ushort LoadingPlaceholderId = ushort.MaxValue - 1;
        private const int PortraitTextureSize = 220;
        private const float PortraitCameraDistance = 1.2f;
        private const float PortraitCameraFieldOfView = 26f;
        private const float PortraitLookHeadWeight = 0.55f;
        private const float PortraitFallbackChestDrop = 0.35f;
        private const float PortraitFallbackHeadHeight = 1.6f;
        private const float PortraitHeadPadding = 0.20f;
        private const float PortraitVanillaHeadPadding = 0.04f;
        private const float PortraitCustomVisibleHeightHeadSpanRatio = 0.17f;
        private const float PortraitRefreshInterval = 0.15f;
        private const float LobbyPortraitPrewarmInterval = 0.5f;
        private const float PortraitRankTransitionDuration = 0.17f;
        private const float PortraitRankTransitionArc = 64f;
        private const float PortraitRankLabelHideDuration = 0.045f;
        private const float PortraitRankLabelPopDuration = 0.075f;
        private const float PortraitDamageFlashDuration = 0.18f;
        private const float PortraitDamageShakeAmount = 3f;
        private const float PortraitSlotSize = 128f;
        private const float PortraitSlotSpacing = 12f;
        private const float PortraitLeftMargin = 44f;
        private const float PortraitTopMargin = -258f;
        private const float PortraitNameLeftOffset = -18f;
        private const float PortraitNameGap = 2f;
        private const float PortraitNameBoxHeight = 30f;
        private const float PortraitNameWidth = 292f;
        private const int PortraitNameMaxVisibleCharacters = 32;
        private const float PortraitColorPlateSize = 116f;
        private const float PortraitNamePlatePaddingX = 4f;
        private const float PortraitNamePlatePaddingY = 1f;
        private static readonly Vector2 PortraitShadowOffset = new Vector2(3f, -4f);
        private static readonly Vector2 PortraitTextShadowOffset = new Vector2(3f, -4f);
        private static readonly Vector2 PortraitRankShadowOffset = new Vector2(2f, -2.5f);
        private const string PortraitRankSuffixMaterialName = "RevlinePortraitRankSuffix";
        private static readonly Vector2 PortraitPlateShadowOffset = new Vector2(5f, -6f);
        private static readonly Color MeterBackgroundColor = new Color(0.06666667f, 0.06666667f, 0.06666667f, 1f);
        private static readonly Color32 PlaceholderPlateColor = new Color32(0xbf, 0xbf, 0xbf, 0xff);
        private const float LoadingDotsInterval = 0.35f;
        private static readonly Color32[] PortraitPlayerColors =
        {
            new Color32(0x97, 0x31, 0x31, 0xff),
            new Color32(0x9a, 0x6b, 0x2f, 0xff),
            new Color32(0xb3, 0x92, 0x1c, 0xff),
            new Color32(0x99, 0xa8, 0x3f, 0xff),
            new Color32(0x4b, 0x88, 0x49, 0xff),
            new Color32(0x45, 0x80, 0x6e, 0xff),
            new Color32(0x3b, 0x53, 0x7b, 0xff),
            new Color32(0x1b, 0x26, 0x3a, 0xff),
            new Color32(0x58, 0x3f, 0x6b, 0xff),
            new Color32(0xab, 0x7f, 0x92, 0xff),
            new Color32(0xa3, 0xae, 0xa6, 0xff)
        };
        private static readonly float[] PortraitSlotAngles = { -6f, 5f, -4f, 6f };
        private const float StagingSlotSpacing = 4f;
        private static readonly Vector3 StagingOrigin = new Vector3(0f, 6000f, 0f);
        private const int StagingLayer = 31;
        private static readonly Vector3 StagingLightDirection = new Vector3(-0.4f, 0.75f, 0.4f);
        private const float PortraitLookYawDegrees = -30f;
        private const float PortraitCameraLift = 0.06f;
        private static readonly int ColorPropertyId = Shader.PropertyToID("_Color");
        private static readonly int MainTexPropertyId = Shader.PropertyToID("_MainTex");
        private static readonly int BaseColorPropertyId = Shader.PropertyToID("_BaseColor");
        private static readonly int EmissionPropertyId = Shader.PropertyToID("_Emission");
        private static readonly int ShadeEnvLightPropertyId = Shader.PropertyToID("_ShadeEnvLight");
        private static readonly int ShadeEnvShadowPropertyId = Shader.PropertyToID("_ShadeEnvShadow");
        private static readonly int ShadeLightTintPropertyId = Shader.PropertyToID("_ShadeLightTint");
        private static readonly int ShadeShadowTintPropertyId = Shader.PropertyToID("_ShadeShadowTint");
        private static readonly int ShadeSunLightPropertyId = Shader.PropertyToID("_ShadeSunLight");
        private static readonly int WorldSpaceLightPosPropertyId = Shader.PropertyToID("_WorldSpaceLightPos0");
        private static readonly Color PortraitLightColor = new Color(1f, 0.96731913f, 0.872f, 1f);
        private static readonly Color PortraitShadowColor = new Color(0.5f, 0.5732131f, 0.6273585f, 1f);
        private static readonly MaterialPropertyBlock SourcePropertyBlock = new MaterialPropertyBlock();
        private static readonly Dictionary<int, Sprite> SprayIconCache = new Dictionary<int, Sprite>();
        private static readonly Dictionary<string, string> PlayerNameSpacingCache = new Dictionary<string, string>();
        private static readonly Dictionary<string, string> PlayerNameWithoutBadgesCache = new Dictionary<string, string>();
        private static readonly List<MonoBehaviour> DynamicBoneSearchBuffer = new List<MonoBehaviour>();
        private static readonly List<MonoBehaviour> SuspendedDynamicBones = new List<MonoBehaviour>();
        private static float _playerNameSpaceWidthEm = -1f;
        private static Texture2D _portraitPlateTexture;
        private static Texture2D _loadingSilhouetteTexture;
        private static bool _loadingSilhouetteLoaded;
        private static Texture2D _loadingSprayTexture;
        private static bool _loadingSprayLoaded;

        // Runtime portrait resources
        private sealed class RuntimeMaterialCleanup : MonoBehaviour
        {
            private readonly HashSet<Material> _materials = new HashSet<Material>();

            public void Track(Material material)
            {
                if (material != null)
                    _materials.Add(material);
            }

            private void OnDestroy()
            {
                foreach (var material in _materials)
                {
                    if (material != null)
                        Destroy(material);
                }
                _materials.Clear();
            }
        }

        // Per-player portrait state
        private sealed class PortraitSlot
        {
            public GameObject Root;
            public Camera Camera;
            public RenderTexture Texture;
            public Texture SprayTexture;
            public RawImage Image;
            public RawImage ImageShadow;
            public RawImage ColorPlateImage;
            public Material ColorPlateMaterial;
            public uint ColorPlateMaterialKey;
            public RectTransform RootRect;
            public TextMeshProUGUI RankText;
            public TextMeshProUGUI NameText;
            public string RenderedNameText;
            public RectTransform NameRect;
            public GameObject Clone;
            public int SourceVisualSignature;
            public ushort AssignedPlayerId = ushort.MaxValue;
            public int StagingIndex;
            public int CurrentRank = -1;
            public int TargetRank = -1;
            public float RankTransitionTimer;
            public Vector2 RankTransitionStart;
            public Vector2 RankTransitionEnd;
            public float RankTransitionDirection;
            public int PendingRank = -1;
            public int RankLabelPhase;
            public float RankLabelTimer;
            public readonly Dictionary<Material, Color> FlashOriginalColors = new Dictionary<Material, Color>();
            public float FlashTimer;
            public bool FlashActive;
            public bool Visible;
            public Vector3 FlashBasePosition;
            public Vector2 FlashImageBasePosition;
            public Vector2 FlashImageShadowBasePosition;
        }

        private static RacerPortraitHud _instance;
        private Canvas _canvas;
        private readonly PortraitSlot[] _slots = new PortraitSlot[PortraitCount];
        private bool _stagingLightCreated;
        private float _refreshTimer;
        private readonly List<ushort> _appliedStandings = new List<ushort>();
        private readonly List<ushort> _pendingStandings = new List<ushort>();
        private float _standingsPendingSince = -1f;
        private int _lastLocalRacePosition;
        private float _lobbyPrewarmTimer;
        private bool _uiRankDebugSwapped;
        private bool _raceWasActive;
        private bool _portraitUiPaused;
        private static bool _portraitsHiddenForPhone;
        private Coroutine _racePortraitPrewarmCoroutine;

        // HUD lifecycle
        public static void Initialize()
        {
            if (_instance != null)
                return;
            var gameObject = new GameObject("Revline Racer Portrait HUD");
            DontDestroyOnLoad(gameObject);
            _instance = gameObject.AddComponent<RacerPortraitHud>();
            _instance._maxChargeSfxClip = RevlineSfx.Get("maxcharge");
            NetworkController.PlayerCarVisualImpact += _instance.OnPlayerCarVisualImpact;
            DrivableCar.OnDamageAnimationStarted += _instance.OnLocalDamageAnimationStarted;
            DrivableCar.OnDeathPlaneTriggered += _instance.OnLocalDeathPlaneTriggered;
            RevlineRaceEvents.RaceStarted += _instance.OnRaceStarted;
            RevlineRaceEvents.CountdownStarted += _instance.OnCountdownStarted;
            CarController.OnPlayerEnteredCar += _instance.OnPlayerEnteredCar;
        }

        private void Start()
        {
            StartCoroutine(PrewarmPortraitUi());
        }

        private System.Collections.IEnumerator PrewarmPortraitUi()
        {
            yield return null;
            yield return null;
            CreateUiShell();
            for (var index = 0; index < PortraitCount; index++)
            {
                if (_slots[index] == null)
                    _slots[index] = CreateSlot(_canvas.transform, index);
                SetSlotVisible(_slots[index], false);
                yield return null;
            }
            for (var index = 0; index < PortraitPlayerColors.Length; index++)
            {
                CarSpeedometerHud.GetColorSwirlMaterial(PortraitPlayerColors[index]);
                if ((index & 1) != 0)
                    yield return null;
            }
        }

        private void Update()
        {
            var manager = OnlineRaceManager.Instance;
            var raceActive = manager != null && manager.RaceActive;
            var timeTrialActive = TimeTrialManager.IsTimeTrialSessionActive;
            var paused = !ShouldDisplayPortraitUi();
            if (!raceActive)
            {
                SetPortraitsHiddenForPhone(false);
                if (_raceWasActive)
                {
                    _raceWasActive = false;
                    if (_racePortraitPrewarmCoroutine != null)
                    {
                        StopCoroutine(_racePortraitPrewarmCoroutine);
                        _racePortraitPrewarmCoroutine = null;
                    }
                    ResetAllSlots(manager != null && manager.InLobby);
                    _appliedStandings.Clear();
                    _standingsPendingSince = -1f;
                }
                else if (!timeTrialActive)
                {
                    HideAllSlots();
                }

                if (manager != null && manager.InLobby)
                    UpdateLobbyPortraitPrewarm(manager);

                if (!timeTrialActive)
                {
                    SetBoostCounterVisible(false);
                    return;
                }

                CreateUi();
                var shouldHideTimeTrialUi = paused || CarSpeedometerHud.DebugHudHidden;
                if (_canvas != null && _canvas.gameObject.activeSelf == shouldHideTimeTrialUi)
                    _canvas.gameObject.SetActive(!shouldHideTimeTrialUi);
                if (shouldHideTimeTrialUi)
                    return;
                UpdateBoostCounter();
                UpdateBoostCounterSpin();
                return;
            }

            if (!_raceWasActive)
            {
                _raceWasActive = true;
                _refreshTimer = 0f;
                if (_racePortraitPrewarmCoroutine != null)
                    StopCoroutine(_racePortraitPrewarmCoroutine);
                _racePortraitPrewarmCoroutine = StartCoroutine(PrewarmRacePortraits());
            }

            CreateUi();
            var shouldHideUi = paused || CarSpeedometerHud.DebugHudHidden;
            if (_canvas != null && _canvas.gameObject.activeSelf == shouldHideUi)
                _canvas.gameObject.SetActive(!shouldHideUi);
            var preparingDuringIntro = shouldHideUi && !paused && CarSpeedometerHud.RaceIntroHudHidden;
            if (shouldHideUi && !preparingDuringIntro)
            {
                _portraitUiPaused = true;
                return;
            }
            SetPortraitsHiddenForPhone(CarController.IsPhoneOut());
            if (_portraitUiPaused)
            {
                _portraitUiPaused = false;
                _refreshTimer = 0f;
            }
            if (!preparingDuringIntro)
            {
                UpdateBoostCounter();
                UpdateBoostCounterSpin();
                UpdateDamageFlashes();
                UpdateRankTransitions();
                UpdateRankLabelAnimations();
            }

            if (UIRankDebug && Input.GetKeyDown(KeyCode.Alpha5))
            {
                _uiRankDebugSwapped = !_uiRankDebugSwapped;
                TimeTrialManager.TriggerRacePositionDebugPulse(_uiRankDebugSwapped ? 2 : 1);
                _refreshTimer = 0f;
            }

            var localRacePosition = manager.CurrentRacePosition;
            if (localRacePosition != _lastLocalRacePosition)
            {
                _lastLocalRacePosition = localRacePosition;
                _refreshTimer = 0f;
            }

            _refreshTimer -= Time.unscaledDeltaTime;
            if (_refreshTimer > 0f)
                return;
            _refreshTimer = PortraitRefreshInterval;
            RestoreLostPortraitTextures();

            if (PlayerIconDebug)
            {
                var localPlayerId = manager.LocalPlayerId;
                for (var index = 0; index < VisiblePortraitCount; index++)
                {
                    var slot = _slots[index];
                    AssignSlot(slot, index, localPlayerId);
                    SetSlotVisible(slot, IsSlotPortraitReady(slot));
                    var targetRank = index;
                    if (UIRankDebug && _uiRankDebugSwapped)
                    {
                        if (index == 0)
                            targetRank = 1;
                        else if (index == 1)
                            targetRank = 0;
                    }
                    MoveSlotToRank(slot, targetRank);
                }
                return;
            }

            var standings = manager.GetRaceStandings();
            if (manager.QuickRaceGridActive && manager.RacerCount == 0)
                AddLobbyRacers(manager, standings);
            if (UIRankDebug && _uiRankDebugSwapped && standings.Count >= 2)
            {
                standings = new List<ushort>(standings);
                var first = standings[0];
                standings[0] = standings[1];
                standings[1] = first;
            }
            ApplyStandings(ResolveStandings(standings));
        }


        private static void AddLobbyRacers(OnlineRaceManager manager, List<ushort> standings)
        {
            var members = manager.GetLobbyMembers();
            for (var index = standings.Count - 1; index >= 0; index--)
            {
                if (!members.Contains(standings[index]))
                    standings.RemoveAt(index);
            }
            for (var index = 0; index < members.Count; index++)
            {
                var playerId = members[index];
                if (!standings.Contains(playerId))
                    standings.Add(playerId);
            }
            var quickRace = QuickRaceManager.Instance;
            var loadingCount = quickRace != null ? quickRace.GetExpectedRacerCount(members) - standings.Count : 0;
            for (var index = 0; index < loadingCount && standings.Count < OnlineRaceManager.MaximumPlayers; index++)
                standings.Add((ushort)(LoadingPlaceholderId - index));
        }

        internal static bool ShouldDisplayPortraitUi()
        {
            try
            {
                var core = Core.Instance;
                if (core == null)
                    return false;
                if (core.BaseModule != null && core.BaseModule.IsInGamePaused)
                    return false;
                if (core.IsCorePaused)
                    return false;
                var uiManager = core.UIManager;
                if (uiManager == null)
                    return false;
                var pauseMenu = uiManager.pauseMenu;
                var navigation = uiManager.menuNavigationController;
                if (pauseMenu != null)
                {
                    if (pauseMenu.gameObject.activeInHierarchy)
                        return false;
                    if (navigation != null && navigation.IsMenuPartOfMenuStack(pauseMenu))
                        return false;
                }
                return uiManager.gameplay != null && uiManager.gameplay.gameplayScreen != null && uiManager.gameplay.gameplayScreen.gameObject.activeInHierarchy;
            }
            catch
            {
                return false;
            }
        }

        private void HideAllSlots()
        {
            for (var index = 0; index < PortraitCount; index++)
            {
                if (_slots[index] != null)
                    SetSlotVisible(_slots[index], false);
            }
        }

        // Standings layout and rank animation
        private List<ushort> ResolveStandings(List<ushort> standings)
        {
            if (!HasSameMembers(standings, _appliedStandings))
            {
                CommitStandings(standings);
                return standings;
            }
            if (HasSameOrder(standings, _appliedStandings))
            {
                _standingsPendingSince = -1f;
                return standings;
            }
            var now = Time.unscaledTime;
            if (_standingsPendingSince < 0f || !HasSameOrder(standings, _pendingStandings))
            {
                _pendingStandings.Clear();
                _pendingStandings.AddRange(standings);
                _standingsPendingSince = now;
            }
            var remaining = TimeTrialManager.RacePositionChangeDelay - (now - _standingsPendingSince);
            if (remaining > 0f)
            {
                _refreshTimer = remaining;
                return _appliedStandings;
            }
            CommitStandings(standings);
            return standings;
        }

        private void CommitStandings(List<ushort> standings)
        {
            _appliedStandings.Clear();
            _appliedStandings.AddRange(standings);
            _standingsPendingSince = -1f;
        }

        private static bool HasSameOrder(List<ushort> a, List<ushort> b)
        {
            if (a.Count != b.Count)
                return false;
            for (var i = 0; i < a.Count; i++)
            {
                if (a[i] != b[i])
                    return false;
            }
            return true;
        }

        private static bool HasSameMembers(List<ushort> a, List<ushort> b)
        {
            if (a.Count != b.Count)
                return false;
            for (var i = 0; i < a.Count; i++)
            {
                if (!b.Contains(a[i]))
                    return false;
            }
            return true;
        }

        private void ApplyStandings(List<ushort> standings)
        {
            var desiredCount = Mathf.Min(PortraitCount, standings.Count);
            var used = new bool[PortraitCount];
            var assigned = new PortraitSlot[desiredCount];

            for (var rank = 0; rank < desiredCount; rank++)
            {
                var playerId = standings[rank];
                for (var slotIndex = 0; slotIndex < PortraitCount; slotIndex++)
                {
                    var slot = _slots[slotIndex];
                    if (slot == null || used[slotIndex] || slot.AssignedPlayerId != playerId)
                        continue;
                    used[slotIndex] = true;
                    assigned[rank] = slot;
                    break;
                }
            }

            for (var rank = 0; rank < desiredCount; rank++)
            {
                var slot = assigned[rank];
                if (slot == null)
                {
                    for (var slotIndex = 0; slotIndex < PortraitCount; slotIndex++)
                    {
                        if (used[slotIndex])
                            continue;
                        slot = _slots[slotIndex];
                        used[slotIndex] = true;
                        assigned[rank] = slot;
                        break;
                    }
                }

                if (slot == null)
                    continue;
                AssignSlot(slot, rank, standings[rank]);
                SetPortraitImageVisible(slot, IsSlotPortraitReady(slot));
                SetSlotVisible(slot, rank < VisiblePortraitCount);
                MoveSlotToRank(slot, rank);
            }

            for (var slotIndex = 0; slotIndex < PortraitCount; slotIndex++)
            {
                if (!used[slotIndex] && _slots[slotIndex] != null)
                    ResetSlot(_slots[slotIndex]);
            }
        }

        private static Vector2 GetRankPosition(int rank)
        {
            var y = PortraitTopMargin - (rank * (PortraitSlotSize + PortraitNameGap + PortraitNameBoxHeight + PortraitSlotSpacing));
            return new Vector2(PortraitLeftMargin, y);
        }

        private static void SnapSlotToRank(PortraitSlot slot, int rank)
        {
            if (slot == null || slot.RootRect == null)
                return;
            slot.RootRect.anchoredPosition = GetRankPosition(rank);
            slot.CurrentRank = rank;
            slot.TargetRank = rank;
            slot.PendingRank = -1;
            slot.RankTransitionTimer = 0f;
            slot.RankLabelPhase = 0;
            slot.RankLabelTimer = 0f;
            SetRankText(slot, rank);
            SetRankVisual(slot, 1f, 1f);
        }

        private static void MoveSlotToRank(PortraitSlot slot, int rank)
        {
            if (slot == null || slot.RootRect == null)
                return;
            if (slot.CurrentRank < 0 || slot.TargetRank < 0)
            {
                SnapSlotToRank(slot, rank);
                return;
            }
            if (slot.TargetRank == rank && slot.RankTransitionTimer > 0f)
                return;
            if (slot.CurrentRank == rank && slot.RankTransitionTimer <= 0f)
            {
                slot.TargetRank = rank;
                return;
            }

            var previousRank = slot.TargetRank;
            slot.RankTransitionStart = slot.RootRect.anchoredPosition;
            slot.RankTransitionEnd = GetRankPosition(rank);
            slot.RankTransitionDirection = rank < previousRank ? 1f : -1f;
            slot.TargetRank = rank;
            slot.PendingRank = rank;
            slot.RankLabelPhase = 1;
            slot.RankLabelTimer = 0f;
            slot.RankTransitionTimer = PortraitRankTransitionDuration;
        }

        private void UpdateRankTransitions()
        {
            for (var index = 0; index < PortraitCount; index++)
            {
                var slot = _slots[index];
                if (slot == null || slot.RootRect == null || slot.RankTransitionTimer <= 0f)
                    continue;

                slot.RankTransitionTimer -= Time.unscaledDeltaTime;
                var t = 1f - Mathf.Clamp01(slot.RankTransitionTimer / PortraitRankTransitionDuration);
                var position = Vector2.Lerp(slot.RankTransitionStart, slot.RankTransitionEnd, t);
                position.x += Mathf.Sin(t * Mathf.PI) * PortraitRankTransitionArc * slot.RankTransitionDirection;
                slot.RootRect.anchoredPosition = position;

                if (slot.RankTransitionTimer <= 0f)
                {
                    slot.RootRect.anchoredPosition = slot.RankTransitionEnd;
                    slot.CurrentRank = slot.TargetRank;
                    slot.RankTransitionTimer = 0f;
                    if (slot.PendingRank >= 0)
                    {
                        SetRankText(slot, slot.PendingRank);
                        slot.PendingRank = -1;
                    }
                    slot.RankLabelPhase = 3;
                    slot.RankLabelTimer = 0f;
                }
            }
        }

        private void UpdateRankLabelAnimations()
        {
            for (var index = 0; index < PortraitCount; index++)
            {
                var slot = _slots[index];
                if (slot == null || slot.RankLabelPhase == 0)
                    continue;

                slot.RankLabelTimer += Time.unscaledDeltaTime;
                if (slot.RankLabelPhase == 1)
                {
                    var t = Mathf.Clamp01(slot.RankLabelTimer / PortraitRankLabelHideDuration);
                    float scale;
                    float alpha;
                    if (t < 0.30f)
                    {
                        scale = Mathf.Lerp(1f, 1.10f, t / 0.30f);
                        alpha = 1f;
                    }
                    else
                    {
                        var shrinkT = (t - 0.30f) / 0.70f;
                        scale = Mathf.Lerp(1.10f, 0f, shrinkT);
                        alpha = 1f - shrinkT;
                    }
                    SetRankVisual(slot, scale, alpha);
                    if (t >= 1f)
                    {
                        slot.RankLabelPhase = 2;
                        slot.RankLabelTimer = 0f;
                        SetRankVisual(slot, 0f, 0f);
                    }
                }
                else if (slot.RankLabelPhase == 2)
                {
                    SetRankVisual(slot, 0f, 0f);
                }
                else if (slot.RankLabelPhase == 3)
                {
                    var t = Mathf.Clamp01(slot.RankLabelTimer / PortraitRankLabelPopDuration);
                    float scale;
                    if (t < 0.75f)
                        scale = Mathf.Lerp(0f, 1.08f, t / 0.75f);
                    else
                        scale = Mathf.Lerp(1.08f, 1f, (t - 0.75f) / 0.25f);
                    var alpha = Mathf.Clamp01(t / 0.35f);
                    SetRankVisual(slot, scale, alpha);
                    if (t >= 1f)
                    {
                        slot.RankLabelPhase = 0;
                        slot.RankLabelTimer = 0f;
                        SetRankVisual(slot, 1f, 1f);
                    }
                }
            }
        }

        private static void SetRankText(PortraitSlot slot, int rank)
        {
            if (slot == null)
                return;
            var place = rank + 1;
            string suffix;
            switch (place)
            {
                case 1: suffix = "st"; break;
                case 2: suffix = "nd"; break;
                case 3: suffix = "rd"; break;
                default: suffix = "th"; break;
            }
            var rankText = place + "<size=65%><material=\"" + PortraitRankSuffixMaterialName + "\">" + suffix + "</material></size>";
            ApplyRankGradient(slot, place);
            if (slot.RankText != null)
                slot.RankText.text = rankText;
        }

        private static void ApplyRankGradient(PortraitSlot slot, int place)
        {
            if (slot == null || slot.RankText == null)
                return;
            Color32 top;
            Color32 bottom;
            switch (place)
            {
                case 1: top = new Color32(0xff, 0xe3, 0x6a, 0xff); bottom = new Color32(0xd9, 0x9a, 0x00, 0xff); break;
                case 2: top = new Color32(0xf8, 0xf8, 0xf8, 0xff); bottom = new Color32(0xa8, 0xa8, 0xa8, 0xff); break;
                case 3: top = new Color32(0xe0, 0xa0, 0x6a, 0xff); bottom = new Color32(0x8f, 0x4f, 0x2a, 0xff); break;
                case 4: top = new Color32(0xdf, 0xff, 0x73, 0xff); bottom = new Color32(0x7b, 0xcb, 0x3b, 0xff); break;
                case 5: top = new Color32(0xff, 0xd1, 0x8a, 0xff); bottom = new Color32(0xe8, 0x7a, 0x38, 0xff); break;
                case 6: top = new Color32(0xa9, 0xea, 0xff, 0xff); bottom = new Color32(0x4c, 0x9f, 0xdf, 0xff); break;
                case 7: top = new Color32(0x70, 0xe9, 0x7a, 0xff); bottom = new Color32(0x1f, 0x9e, 0x4e, 0xff); break;
                case 8: top = new Color32(0xd6, 0xa0, 0xff, 0xff); bottom = new Color32(0x7b, 0x42, 0xc4, 0xff); break;
                default: top = new Color32(0xff, 0xe3, 0x6a, 0xff); bottom = new Color32(0xd9, 0x9a, 0x00, 0xff); break;
            }
            slot.RankText.enableVertexGradient = true;
            slot.RankText.colorGradient = new VertexGradient(top, top, bottom, bottom);
        }

        private static void SetRankVisual(PortraitSlot slot, float scale, float alpha)
        {
            if (slot == null)
                return;
            var localScale = Vector3.one * scale;
            SetRankVisualLayer(slot.RankText, localScale, alpha);
        }

        private static void SetRankVisualLayer(TextMeshProUGUI text, Vector3 scale, float alpha)
        {
            if (text == null)
                return;
            text.rectTransform.localScale = scale;
            text.alpha = alpha;
        }

        private static void ApplyPlayerPlateColor(PortraitSlot slot, ushort playerId)
        {
            if (slot == null || slot.ColorPlateImage == null)
                return;
            var networkController = NetworkController.Instance;
            var color = PlaceholderPlateColor;
            if (networkController != null && networkController.TryGetPlayerIconColor(playerId, out var playerColor))
                color = PortraitPlayerColors[Mathf.Clamp((int)playerColor, 0, PortraitPlayerColors.Length - 1)];
            var materialKey = (((uint)color.r << 24) | ((uint)color.g << 16) | ((uint)color.b << 8) | color.a) ^ ((uint)(slot.StagingIndex + 1) * 0x9e3779b9u);
            if (slot.ColorPlateMaterial == null || slot.ColorPlateMaterialKey != materialKey)
            {
                if (slot.ColorPlateMaterial != null)
                    Destroy(slot.ColorPlateMaterial);
                var baseMaterial = CarSpeedometerHud.GetColorSwirlMaterial(color);
                slot.ColorPlateMaterial = baseMaterial != null ? new Material(baseMaterial) : null;
                slot.ColorPlateMaterialKey = materialKey;
                if (slot.ColorPlateMaterial != null)
                {
                    var variant = slot.StagingIndex & 3;
                    var tiling = variant == 0 ? new Vector2(0.095f, 0.165f)
                        : variant == 1 ? new Vector2(0.205f, 0.082f)
                        : variant == 2 ? new Vector2(0.074f, 0.225f)
                        : new Vector2(0.181f, 0.131f);
                    var speed = variant == 0 ? 0.72f : variant == 1 ? -1.07f : variant == 2 ? 1.39f : -0.58f;
                    var strength = variant == 0 ? 1.10f : variant == 1 ? 1.46f : variant == 2 ? 0.92f : 1.31f;
                    var phaseX = variant == 0 ? 0.07f : variant == 1 ? 0.41f : variant == 2 ? 0.73f : 0.22f;
                    var phaseY = variant == 0 ? 0.63f : variant == 1 ? 0.18f : variant == 2 ? 0.37f : 0.84f;
                    slot.ColorPlateMaterial.SetVector("_SwirlTiling", new Vector4(tiling.x, tiling.y, phaseX, phaseY));
                    slot.ColorPlateMaterial.SetFloat("_SwirlSpeed", speed);
                    slot.ColorPlateMaterial.SetFloat("_SwirlStrength", strength);
                }
            }
            slot.ColorPlateImage.material = slot.ColorPlateMaterial;
            slot.ColorPlateImage.color = slot.ColorPlateMaterial != null ? Color.white : color;
        }

        // Portrait slot assignment
        private System.Collections.IEnumerator PrewarmRacePortraits()
        {
            yield return null;
            var manager = OnlineRaceManager.Instance;
            if (manager == null || !manager.RaceActive)
            {
                _racePortraitPrewarmCoroutine = null;
                yield break;
            }

            CreateUiShell();
            var standings = manager.GetRaceStandings();
            var desiredCount = Mathf.Min(PortraitCount, standings.Count);
            for (var rank = VisiblePortraitCount; rank < desiredCount; rank++)
            {
                if (manager == null || !manager.RaceActive)
                    break;

                var playerId = standings[rank];
                var existingSlot = FindSlotForPlayer(playerId);
                if (existingSlot == null)
                {
                    var slotIndex = FindAvailableHiddenSlot();
                    if (slotIndex >= 0)
                    {
                        if (_slots[slotIndex] == null)
                            _slots[slotIndex] = CreateSlot(_canvas.transform, slotIndex);
                        var slot = _slots[slotIndex];
                        SetSlotVisible(slot, false);
                        AssignSlot(slot, rank, playerId);
                        SnapSlotToRank(slot, rank);
                    }
                }
                yield return null;
            }
            _racePortraitPrewarmCoroutine = null;
        }

        private void UpdateLobbyPortraitPrewarm(OnlineRaceManager manager)
        {
            _lobbyPrewarmTimer -= Time.unscaledDeltaTime;
            if (_lobbyPrewarmTimer > 0f)
                return;
            _lobbyPrewarmTimer = LobbyPortraitPrewarmInterval;
            if (_canvas == null)
                return;

            var members = manager.GetLobbyMembers();
            for (var index = 0; index < PortraitCount; index++)
            {
                var slot = _slots[index];
                if (slot != null && slot.AssignedPlayerId != ushort.MaxValue && !members.Contains(slot.AssignedPlayerId))
                    ResetSlot(slot);
            }

            var count = Mathf.Min(PortraitCount, members.Count);
            for (var index = 0; index < count; index++)
            {
                var playerId = members[index];
                var slot = FindSlotForPlayer(playerId);
                if (slot != null && IsSlotPortraitReady(slot))
                    continue;
                if (GetPortraitSourcePlayer(playerId) == null)
                    continue;
                if (slot == null)
                {
                    var slotIndex = FindUnassignedSlot();
                    if (slotIndex < 0)
                        return;
                    if (_slots[slotIndex] == null)
                        _slots[slotIndex] = CreateSlot(_canvas.transform, slotIndex);
                    slot = _slots[slotIndex];
                }
                SetSlotVisible(slot, false);
                AssignSlot(slot, index, playerId);
                return;
            }
        }

        private int FindUnassignedSlot()
        {
            for (var index = 0; index < PortraitCount; index++)
            {
                var slot = _slots[index];
                if (slot == null || slot.AssignedPlayerId == ushort.MaxValue)
                    return index;
            }
            return -1;
        }

        private static Player GetPortraitSourcePlayer(ushort playerId)
        {
            var networkController = NetworkController.Instance;
            var car = networkController != null ? networkController.GetPlayersCar(playerId) : null;
            var driverSeat = car != null ? car.DriverSeat : null;
            var player = driverSeat != null ? driverSeat.Player : null;
            if (player != null)
                return player;
            try
            {
                var manager = OnlineRaceManager.Instance;
                if (manager != null && playerId == manager.LocalPlayerId && WorldHandler.instance != null)
                    return WorldHandler.instance.GetCurrentPlayer();
                return Utility.GetPlayer(playerId);
            }
            catch
            {
                return null;
            }
        }

        private PortraitSlot FindSlotForPlayer(ushort playerId)
        {
            for (var index = 0; index < PortraitCount; index++)
            {
                var slot = _slots[index];
                if (slot != null && slot.AssignedPlayerId == playerId)
                    return slot;
            }
            return null;
        }

        private int FindAvailableHiddenSlot()
        {
            for (var index = VisiblePortraitCount; index < PortraitCount; index++)
            {
                var slot = _slots[index];
                if (slot == null || slot.AssignedPlayerId == ushort.MaxValue)
                    return index;
            }
            return -1;
        }

        private static bool IsSlotPortraitReady(PortraitSlot slot)
        {
            if (slot == null || slot.AssignedPlayerId == ushort.MaxValue)
                return false;
            var useSprayIcons = CarController.Config != null && CarController.Config.UseSprayIcons;
            return useSprayIcons ? slot.SprayTexture != null : slot.Clone != null;
        }

        private static void SetPortraitImageVisible(PortraitSlot slot, bool visible)
        {
            var portraitTexture = slot.Texture != null ? (Texture)slot.Texture : slot.SprayTexture;
            var useSprayIcons = CarController.Config != null && CarController.Config.UseSprayIcons;
            var silhouette = !visible ? (useSprayIcons ? GetLoadingSprayTexture() : GetLoadingSilhouetteTexture()) : null;
            if (slot.Image != null && (portraitTexture != null || silhouette != null))
            {
                var texture = silhouette != null ? (Texture)silhouette : portraitTexture;
                if (slot.Image.texture != texture)
                    slot.Image.texture = texture;
            }
            var imageVisible = visible || silhouette != null;
            if (slot.Image != null && slot.Image.enabled != imageVisible)
                slot.Image.enabled = imageVisible;
            if (slot.ImageShadow != null && slot.ImageShadow.enabled != visible)
                slot.ImageShadow.enabled = visible;
        }

        private static Texture2D GetLoadingSilhouetteTexture()
        {
            if (!_loadingSilhouetteLoaded)
            {
                _loadingSilhouetteLoaded = true;
                _loadingSilhouetteTexture = RevlineCommonAssets.GetTexture("silhouette.png");
            }
            return _loadingSilhouetteTexture;
        }

        private static Texture2D GetLoadingSprayTexture()
        {
            if (!_loadingSprayLoaded)
            {
                _loadingSprayLoaded = true;
                _loadingSprayTexture = RevlineCommonAssets.GetTexture("silhouettegraff.png");
            }
            return _loadingSprayTexture;
        }

        private static void SetSlotVisible(PortraitSlot slot, bool visible)
        {
            if (slot == null || slot.Root == null)
                return;
            slot.Visible = visible;
            var shown = visible && !_portraitsHiddenForPhone;
            if (slot.Root.activeSelf != shown)
            {
                slot.Root.SetActive(shown);
                if (shown)
                    RefreshPortraitTexture(slot);
            }
            if (slot.Camera != null)
                slot.Camera.enabled = false;
        }

        private static void RefreshPortraitTexture(PortraitSlot slot)
        {
            if (slot.Texture == null)
                return;
            if (!slot.Texture.IsCreated())
                slot.Texture.Create();
            RenderPortraitFrame(slot);
        }

        private void RestoreLostPortraitTextures()
        {
            for (var index = 0; index < PortraitCount; index++)
            {
                var slot = _slots[index];
                if (slot != null && slot.Texture != null && slot.Root != null && slot.Root.activeSelf && !slot.Texture.IsCreated())
                    RefreshPortraitTexture(slot);
            }
        }

        private void SetPortraitsHiddenForPhone(bool hidden)
        {
            if (_portraitsHiddenForPhone == hidden)
                return;
            _portraitsHiddenForPhone = hidden;
            for (var index = 0; index < PortraitCount; index++)
            {
                var slot = _slots[index];
                if (slot != null)
                    SetSlotVisible(slot, slot.Visible);
            }
        }

        private static void ResetSlot(PortraitSlot slot, bool keepPortrait = false)
        {
            if (slot == null)
                return;
            SetSlotVisible(slot, false);
            slot.CurrentRank = -1;
            slot.TargetRank = -1;
            slot.RankTransitionTimer = 0f;
            slot.PendingRank = -1;
            slot.RankLabelPhase = 0;
            slot.RankLabelTimer = 0f;
            SetRankVisual(slot, 1f, 1f);
            RestoreFlash(slot);
            if (keepPortrait)
                return;
            slot.AssignedPlayerId = ushort.MaxValue;
            slot.SourceVisualSignature = 0;
            if (slot.Clone != null)
            {
                slot.Clone.SetActive(false);
                Destroy(slot.Clone);
                slot.Clone = null;
            }
        }

        private void ResetAllSlots(bool keepPortraits = false)
        {
            for (var index = 0; index < PortraitCount; index++)
            {
                if (_slots[index] != null)
                    ResetSlot(_slots[index], keepPortraits);
            }
        }

        private void AssignSlot(PortraitSlot slot, int rank, ushort playerId)
        {
            if (slot.CurrentRank < 0 || (slot.CurrentRank == rank && slot.RankTransitionTimer <= 0f && slot.RankLabelPhase == 0))
                SetRankText(slot, rank);

            var manager = OnlineRaceManager.Instance;
            var displayName = manager != null ? manager.GetRaceDisplayNameRich(playerId) : null;
            if (string.IsNullOrEmpty(displayName))
                displayName = Utility.GetPlayerDisplayNameRich(playerId);
            if (string.IsNullOrEmpty(displayName))
                displayName = GetLoadingName();
            var hidePlayerBadges = CarController.Config != null && CarController.Config.HidePlayerBadges;
            var nameText = FormatRankPlayerName(displayName, slot.NameText != null ? slot.NameText.font : null, hidePlayerBadges);
            if (slot.RenderedNameText != nameText)
            {
                slot.RenderedNameText = nameText;
                if (slot.NameText != null)
                {
                    var truncatedText = TruncateName(slot.NameText, nameText);
                    slot.NameText.text = truncatedText;
                    ResizeNamePlate(slot, truncatedText);
                }
            }
            SetNameHorizontalOffset(slot, PortraitNameLeftOffset);
            ApplyPlayerPlateColor(slot, playerId);

            var useSprayIcons = CarController.Config != null && CarController.Config.UseSprayIcons;
            var departed = !useSprayIcons && manager != null && manager.RaceActive && playerId != manager.LocalPlayerId && !manager.IsMember(playerId);
            var sourceVisualSignature = useSprayIcons || departed ? 0 : GetSourceVisualSignature(playerId);
            if (slot.AssignedPlayerId == playerId)
            {
                if (useSprayIcons && slot.SprayTexture != null)
                    return;
                if (!useSprayIcons && (slot.Clone != null || departed) &&
                    (sourceVisualSignature == 0 || slot.SourceVisualSignature == sourceVisualSignature))
                    return;
            }

            var samePlayer = slot.AssignedPlayerId == playerId;
            slot.AssignedPlayerId = playerId;
            slot.SourceVisualSignature = sourceVisualSignature;
            RestoreFlash(slot);
            if (useSprayIcons)
            {
                slot.SprayTexture = null;
                if (slot.ImageShadow != null)
                    slot.ImageShadow.texture = null;
            }
            var previousClone = slot.Clone;
            slot.Clone = null;
            if (previousClone != null)
                previousClone.SetActive(false);

            if (useSprayIcons)
                ApplySprayIcon(slot, playerId);
            else if (!departed)
                RebuildClone(slot, rank, playerId);

            if (previousClone == null)
                return;
            if (samePlayer && !useSprayIcons && slot.Clone == null)
            {
                previousClone.SetActive(true);
                slot.Clone = previousClone;
                return;
            }
            Destroy(previousClone);
        }

        private static string GetLoadingName()
        {
            switch ((int)(Time.unscaledTime / LoadingDotsInterval) % 4)
            {
                case 1: return "Loading.";
                case 2: return "Loading..";
                case 3: return "Loading...";
                default: return "Loading";
            }
        }

        private static string TruncateName(TextMeshProUGUI text, string nameText)
        {
            if (text.GetPreferredValues(nameText).x <= PortraitNameWidth)
                return nameText;
            var cuts = new List<int>();
            var inTag = false;
            for (var index = 0; index < nameText.Length; index++)
            {
                if (!inTag)
                    cuts.Add(index);
                if (nameText[index] == '<')
                    inTag = true;
                else if (nameText[index] == '>')
                    inTag = false;
            }
            var low = 0;
            var high = cuts.Count - 1;
            var best = 0;
            while (low <= high)
            {
                var middle = (low + high) / 2;
                if (text.GetPreferredValues(nameText.Substring(0, cuts[middle]).TrimEnd() + "...").x <= PortraitNameWidth)
                {
                    best = middle;
                    low = middle + 1;
                }
                else
                    high = middle - 1;
            }
            return nameText.Substring(0, cuts[best]).TrimEnd() + "...";
        }

        private static void ResizeNamePlate(PortraitSlot slot, string nameText)
        {
            if (slot == null || slot.NameText == null || slot.NameRect == null)
                return;
            var preferredWidth = slot.NameText.GetPreferredValues(nameText).x;
            var textWidth = Mathf.Clamp(preferredWidth, 1f, PortraitNameWidth);
            slot.NameRect.sizeDelta = new Vector2(textWidth, PortraitNameBoxHeight);
        }

        // Damage flash
        private void OnPlayerCarVisualImpact(ushort playerId)
        {
            for (var index = 0; index < PortraitCount; index++)
            {
                var slot = _slots[index];
                if (slot == null || slot.AssignedPlayerId != playerId || slot.Clone == null)
                    continue;
                StartFlash(slot);
            }
        }

        private static void StartFlash(PortraitSlot slot)
        {
            slot.FlashTimer = PortraitDamageFlashDuration;
            if (slot.FlashActive || slot.Clone == null)
                return;
            slot.FlashActive = true;
            slot.FlashBasePosition = slot.Clone.transform.position;
            if (slot.Image != null)
                slot.FlashImageBasePosition = slot.Image.rectTransform.anchoredPosition;
            if (slot.ImageShadow != null)
                slot.FlashImageShadowBasePosition = slot.ImageShadow.rectTransform.anchoredPosition;
            slot.FlashOriginalColors.Clear();
            var renderers = slot.Clone.GetComponentsInChildren<Renderer>(true);
            for (var rendererIndex = 0; rendererIndex < renderers.Length; rendererIndex++)
            {
                var renderer = renderers[rendererIndex];
                if (renderer is TrailRenderer || renderer is ParticleSystemRenderer)
                    continue;
                var materials = renderer.materials;
                for (var materialIndex = 0; materialIndex < materials.Length; materialIndex++)
                {
                    var material = materials[materialIndex];
                    if (material == null || !material.HasProperty(ColorPropertyId))
                        continue;
                    if (!slot.FlashOriginalColors.ContainsKey(material))
                        slot.FlashOriginalColors.Add(material, material.GetColor(ColorPropertyId));
                }
            }
            foreach (var pair in slot.FlashOriginalColors)
            {
                if (pair.Key == null || !pair.Key.HasProperty(ColorPropertyId))
                    continue;
                pair.Key.SetColor(ColorPropertyId, new Color(1f, 0f, 0f, pair.Value.a));
            }
            RenderPortraitFrame(slot);
        }

        private void UpdateDamageFlashes()
        {
            for (var index = 0; index < PortraitCount; index++)
            {
                var slot = _slots[index];
                if (slot == null || !slot.FlashActive)
                    continue;
                slot.FlashTimer -= Time.unscaledDeltaTime;
                if (slot.FlashTimer <= 0f)
                {
                    RestoreFlash(slot);
                    continue;
                }
                var elapsed = PortraitDamageFlashDuration - slot.FlashTimer;
                var shake = new Vector2(Mathf.Sin(elapsed * 73f), Mathf.Sin(elapsed * 97f + 1.3f)) * PortraitDamageShakeAmount;
                if (slot.Image != null)
                    slot.Image.rectTransform.anchoredPosition = slot.FlashImageBasePosition + shake;
                if (slot.ImageShadow != null)
                    slot.ImageShadow.rectTransform.anchoredPosition = slot.FlashImageShadowBasePosition + shake;
            }
        }

        private static void RestoreFlash(PortraitSlot slot)
        {
            if (slot == null)
                return;
            if (slot.FlashActive)
            {
                foreach (var pair in slot.FlashOriginalColors)
                {
                    if (pair.Key != null && pair.Key.HasProperty(ColorPropertyId))
                        pair.Key.SetColor(ColorPropertyId, pair.Value);
                }
                if (slot.Image != null)
                    slot.Image.rectTransform.anchoredPosition = slot.FlashImageBasePosition;
                if (slot.ImageShadow != null)
                    slot.ImageShadow.rectTransform.anchoredPosition = slot.FlashImageShadowBasePosition;
                if (slot.Clone != null)
                    slot.Clone.transform.position = slot.FlashBasePosition;
            }
            RenderPortraitFrame(slot);
            slot.FlashOriginalColors.Clear();
            slot.FlashTimer = 0f;
            slot.FlashActive = false;
        }

        private static void RenderPortraitFrame(PortraitSlot slot)
        {
            if (slot == null || slot.Camera == null || slot.Texture == null || slot.Clone == null)
                return;
            slot.Camera.enabled = false;
            slot.Camera.Render();
        }

        private static void ApplySprayIcon(PortraitSlot slot, ushort playerId)
        {
            if (slot.Image == null)
                return;

            var player = GetPortraitSourcePlayer(playerId);
            if (player == null)
                return;

            var sprite = GetSprayIconSprite(player.character);
            if (sprite == null)
                sprite = GetSprayIconSprite(Utility.GetPlayerFallbackCharacter(playerId));
            if (sprite != null)
            {
                slot.SprayTexture = sprite.texture;
                slot.Image.texture = sprite.texture;
                if (slot.ImageShadow != null)
                    slot.ImageShadow.texture = sprite.texture;
            }
        }

        internal static string FormatRankPlayerName(string displayName, TMP_FontAsset font, bool removeBadgeSprites)
        {
            if (removeBadgeSprites)
                displayName = RemoveBadgeSprites(displayName);
            var nameText = string.IsNullOrEmpty(displayName) ? "???" : TruncateRichText(displayName, PortraitNameMaxVisibleCharacters);
            return ExpandPlayerNameSpaces(nameText, font);
        }

        internal static string FormatLobbyHostName(string displayName)
        {
            if (string.IsNullOrEmpty(displayName))
                return displayName;
            var nameText = TruncateRichText(displayName, PortraitNameMaxVisibleCharacters);
            if (_instance == null)
                return nameText;
            for (var index = 0; index < _instance._slots.Length; index++)
            {
                var slot = _instance._slots[index];
                if (slot != null && slot.NameText != null)
                    return FitRankNameToWidth(nameText, slot.NameText);
            }
            return nameText;
        }

        internal static bool TryGetDisplayedRankPlayerName(ushort playerId, out string displayedName)
        {
            displayedName = null;
            if (_instance == null)
                return false;

            PortraitSlot slot = null;
            for (var index = 0; index < _instance._slots.Length; index++)
            {
                var candidate = _instance._slots[index];
                if (candidate == null || candidate.AssignedPlayerId != playerId || candidate.NameText == null)
                    continue;

                slot = candidate;
                break;
            }

            if (slot == null)
                return false;

            var manager = OnlineRaceManager.Instance;
            var displayName = manager != null ? manager.GetRaceDisplayNameRich(playerId) : null;
            if (string.IsNullOrEmpty(displayName))
                displayName = Utility.GetPlayerDisplayNameRich(playerId);

            var hidePlayerBadges = CarController.Config != null && CarController.Config.HidePlayerBadges;
            if (hidePlayerBadges)
                displayName = RemoveBadgeSprites(displayName);

            var nameText = string.IsNullOrEmpty(displayName) ? "???" : TruncateRichText(displayName, PortraitNameMaxVisibleCharacters);
            nameText = FitRankNameToWidth(nameText, slot.NameText);
            displayedName = ExpandPlayerNameSpaces(nameText, slot.NameText.font);
            return true;
        }

        // Player name formatting
        private static string FitRankNameToWidth(string value, TextMeshProUGUI referenceText)
        {
            if (string.IsNullOrEmpty(value) || referenceText == null)
                return value;

            var expanded = ExpandPlayerNameSpaces(value, referenceText.font);
            if (referenceText.GetPreferredValues(expanded).x <= PortraitNameWidth)
                return value;

            var visibleCharacters = CountVisibleCharacters(value);
            for (var contentLength = Mathf.Max(0, visibleCharacters - 1); contentLength >= 0; contentLength--)
            {
                var candidate = TruncateRichTextToVisibleContent(value, contentLength);
                expanded = ExpandPlayerNameSpaces(candidate, referenceText.font);
                if (referenceText.GetPreferredValues(expanded).x <= PortraitNameWidth)
                    return candidate;
            }

            return "...";
        }

        private static string TruncateRichTextToVisibleContent(string value, int contentLength)
        {
            var builder = new StringBuilder(value.Length);
            var visibleCharacters = 0;
            for (var index = 0; index < value.Length && visibleCharacters < contentLength; index++)
            {
                if (value[index] == '<')
                {
                    var tagEnd = value.IndexOf('>', index + 1);
                    if (tagEnd >= 0)
                    {
                        builder.Append(value, index, tagEnd - index + 1);
                        index = tagEnd;
                        continue;
                    }
                }

                builder.Append(value[index]);
                visibleCharacters++;
            }

            builder.Append("...");
            return builder.ToString();
        }

        private static string RemoveBadgeSprites(string value)
        {
            if (string.IsNullOrEmpty(value) || value.IndexOf("<sprite", System.StringComparison.OrdinalIgnoreCase) < 0)
                return value;
            if (PlayerNameWithoutBadgesCache.TryGetValue(value, out var cached))
                return cached;
            var builder = new StringBuilder(value.Length);
            for (var index = 0; index < value.Length; index++)
            {
                if (value[index] == '<' && index + 7 < value.Length && string.Compare(value, index, "<sprite", 0, 7, System.StringComparison.OrdinalIgnoreCase) == 0)
                {
                    var tagEnd = value.IndexOf('>', index + 7);
                    if (tagEnd >= 0)
                    {
                        index = tagEnd;
                        continue;
                    }
                }
                builder.Append(value[index]);
            }
            var result = builder.ToString().TrimStart();
            PlayerNameWithoutBadgesCache[value] = result;
            return result;
        }

        private static void SetNameHorizontalOffset(PortraitSlot slot, float offsetX)
        {
            if (slot == null)
                return;
            if (slot.NameRect != null)
                slot.NameRect.anchoredPosition = new Vector2(offsetX, -(PortraitSlotSize + PortraitNameGap));
        }

        private static string ExpandPlayerNameSpaces(string value, TMP_FontAsset font)
        {
            if (string.IsNullOrEmpty(value) || value.IndexOf(' ') < 0 || font == null)
                return value;
            if (PlayerNameSpacingCache.TryGetValue(value, out var cached))
                return cached;
            if (_playerNameSpaceWidthEm < 0f)
            {
                _playerNameSpaceWidthEm = 0.5f;
                if (font.characterLookupTable != null && font.characterLookupTable.TryGetValue((uint)' ', out var spaceCharacter) && font.faceInfo.pointSize > 0f)
                    _playerNameSpaceWidthEm = (spaceCharacter.glyph.metrics.horizontalAdvance / font.faceInfo.pointSize) * 1.45f;
            }
            var replacement = "<space=" + _playerNameSpaceWidthEm.ToString("0.###", System.Globalization.CultureInfo.InvariantCulture) + "em>";
            var builder = new StringBuilder(value.Length + 16);
            for (var index = 0; index < value.Length; index++)
            {
                if (value[index] == '<')
                {
                    var tagEnd = value.IndexOf('>', index + 1);
                    if (tagEnd >= 0)
                    {
                        builder.Append(value, index, tagEnd - index + 1);
                        index = tagEnd;
                        continue;
                    }
                }
                if (value[index] == ' ')
                    builder.Append(replacement);
                else
                    builder.Append(value[index]);
            }
            var expanded = builder.ToString();
            PlayerNameSpacingCache[value] = expanded;
            return expanded;
        }

        private static string TruncateRichText(string value, int maxVisibleCharacters)
        {
            if (string.IsNullOrEmpty(value) || maxVisibleCharacters <= 0)
                return string.Empty;

            var totalVisibleCharacters = CountVisibleCharacters(value);
            if (totalVisibleCharacters <= maxVisibleCharacters)
                return value;

            var contentLimit = Mathf.Max(0, maxVisibleCharacters - 3);
            var builder = new StringBuilder(value.Length);
            var visibleCharacters = 0;
            for (var index = 0; index < value.Length && visibleCharacters < contentLimit; index++)
            {
                if (value[index] == '<')
                {
                    var tagEnd = value.IndexOf('>', index + 1);
                    if (tagEnd >= 0)
                    {
                        builder.Append(value, index, tagEnd - index + 1);
                        index = tagEnd;
                        continue;
                    }
                }

                builder.Append(value[index]);
                visibleCharacters++;
            }
            builder.Append("...");
            return builder.ToString();
        }

        private static int CountVisibleCharacters(string value)
        {
            var visibleCharacters = 0;
            for (var index = 0; index < value.Length; index++)
            {
                if (value[index] == '<')
                {
                    var tagEnd = value.IndexOf('>', index + 1);
                    if (tagEnd >= 0)
                    {
                        index = tagEnd;
                        continue;
                    }
                }
                visibleCharacters++;
            }
            return visibleCharacters;
        }

        private static Sprite GetSprayIconSprite(Characters character)
        {
            var key = (int)character;
            if (SprayIconCache.TryGetValue(key, out var cached) && cached != null && cached.texture != null)
                return cached;

            try
            {
                var worldHandler = WorldHandler.instance;
                if (worldHandler == null)
                    return null;
                var graffiti = worldHandler.graffitiArtInfo.FindByCharacter(character);
                var texture = graffiti != null && graffiti.graffitiMaterial != null ? graffiti.graffitiMaterial.mainTexture as Texture2D : null;
                if (texture == null)
                    return null;
                var sprite = Sprite.Create(texture, new Rect(0f, 0f, texture.width, texture.height), new Vector2(0.5f, 0.5f));
                SprayIconCache[key] = sprite;
                return sprite;
            }
            catch
            {
                return null;
            }
        }

        private static int GetSourceVisualSignature(ushort playerId)
        {
            var player = GetPortraitSourcePlayer(playerId);
            var visual = player != null ? player.characterVisual : null;
            if (visual == null)
                return 0;

            unchecked
            {
                var signature = visual.GetInstanceID();
                if (visual.characterObject != null)
                    signature = (signature * 397) ^ visual.characterObject.GetInstanceID();
                if (visual.mainRenderer != null)
                    signature = (signature * 397) ^ visual.mainRenderer.GetInstanceID();
                var renderers = visual.GetComponentsInChildren<Renderer>(true);
                for (var rendererIndex = 0; rendererIndex < renderers.Length; rendererIndex++)
                {
                    var renderer = renderers[rendererIndex];
                    if (renderer == null || renderer is TrailRenderer || renderer is ParticleSystemRenderer)
                        continue;
                    signature = (signature * 397) ^ renderer.GetInstanceID();
                    var materials = renderer.sharedMaterials;
                    for (var materialIndex = 0; materialIndex < materials.Length; materialIndex++)
                    {
                        var material = materials[materialIndex];
                        if (material == null)
                            continue;
                        signature = (signature * 397) ^ material.GetInstanceID();
                        if (material.HasProperty(MainTexPropertyId))
                        {
                            var texture = material.GetTexture(MainTexPropertyId);
                            signature = (signature * 397) ^ (texture != null ? texture.GetInstanceID() : 0);
                        }
                    }
                }
                return signature;
            }
        }

        // Render clone setup for rank ui portraits
        private void RebuildClone(PortraitSlot slot, int rank, ushort playerId)
        {
            var networkController = NetworkController.Instance;
            var car = networkController != null ? networkController.GetPlayersCar(playerId) : null;
            var driverSeat = car != null ? car.DriverSeat : null;
            var player = GetPortraitSourcePlayer(playerId);
            if (player == null || player.characterVisual == null || slot.Camera == null)
                return;

            var stagingPosition = StagingOrigin + (Vector3.right * (slot.StagingIndex * StagingSlotSpacing));
            var cloneRotation = Quaternion.Euler(0f, PortraitLookYawDegrees, 0f);
            var sourceAnimator = player.characterVisual.GetComponentInChildren<Animator>(true);
            var idleController = sourceAnimator != null && sourceAnimator.runtimeAnimatorController != null
                ? sourceAnimator.runtimeAnimatorController
                : driverSeat != null ? driverSeat.controller : null;
            if (idleController == null && driverSeat == null)
                return;

            var sourceRenderers = player.characterVisual.GetComponentsInChildren<Renderer>(true);
            if (!HasRenderableSource(sourceRenderers))
                return;

            // quick fix for jay and revette's hair
            SuspendDynamicBones(player.characterVisual.gameObject);
            var visualObject = Instantiate(player.characterVisual.gameObject, stagingPosition, cloneRotation);
            ResumeDynamicBones();
            
            var cloneRenderers = visualObject.GetComponentsInChildren<Renderer>(true);
            if (sourceRenderers.Length != cloneRenderers.Length)
                sourceRenderers = null;
            visualObject.SetActive(true);
            SetLayerRecursively(visualObject, StagingLayer);
            EnableCloneRenderers(cloneRenderers, sourceRenderers);
            slot.Clone = visualObject;

            var visual = visualObject.GetComponent<CharacterVisual>();
            if (visual != null)
            {
                visual.mainRenderer.enabled = true;
                visual.SetMoveStyleVisualAnim(null, MoveStyle.ON_FOOT, null);
                visual.SetMoveStyleVisualProps(null, MoveStyle.ON_FOOT, false);
                visual.SetSpraycan(false);
                visual.SetPhone(false);
                visual.SetBoostpackEffect(BoostpackEffectMode.OFF);
                if (visual.VFX != null && visual.VFX.boostpackTrail != null)
                    visual.VFX.boostpackTrail.SetActive(false);
                visual.Init(Characters.NONE, idleController, false, 0f);
                if (visual.canBlink && visual.mainRenderer != null && visual.mainRenderer.sharedMesh != null && visual.mainRenderer.sharedMesh.blendShapeCount > 0)
                    visual.mainRenderer.SetBlendShapeWeight(0, 0f);
                visual.canBlink = false;
                visual.characterObject.transform.SetLocalPositionAndRotation(Vector3.zero, Quaternion.identity);
            }

            ApplyPortraitLightingShader(visualObject, cloneRenderers, sourceRenderers);

            var animator = visualObject.GetComponentInChildren<Animator>();
            Vector3 headPosition;
            Vector3 chestPosition;
            if (animator != null)
            {
                animator.applyRootMotion = false;
                animator.enabled = true;
                animator.Rebind();
                animator.Update(0f);
                var idleState = animator.GetCurrentAnimatorStateInfo(0);
                if (idleState.fullPathHash != 0)
                {
                    animator.Play(idleState.fullPathHash, 0, 0f);
                    animator.Update(0f);
                }
                animator.enabled = false;
            }

            var headBone = GetHumanoidBone(animator, HumanBodyBones.Head);
            var isVanillaCharacter = (int)player.character <= (int)Characters.MAX;
            if (headBone == null)
                headBone = FindBoneByName(visualObject.transform, "head");
            headPosition = headBone != null ? headBone.position : stagingPosition + (Vector3.up * PortraitFallbackHeadHeight);

            var chestBone = GetHumanoidBone(animator, HumanBodyBones.UpperChest);
            if (chestBone == null)
                chestBone = GetHumanoidBone(animator, HumanBodyBones.Chest);
            if (chestBone == null)
                chestBone = GetHumanoidBone(animator, HumanBodyBones.Neck);
            if (chestBone == null)
                chestBone = FindBoneByName(visualObject.transform, "chest");
            if (chestBone == null)
                chestBone = FindBoneByName(visualObject.transform, "spine");
            if (chestBone == null)
                chestBone = FindBoneByName(visualObject.transform, "neck");
            chestPosition = chestBone != null ? chestBone.position : headPosition - (Vector3.up * PortraitFallbackChestDrop);

            var lookTarget = Vector3.Lerp(chestPosition, headPosition, PortraitLookHeadWeight);
            if (isVanillaCharacter)
                lookTarget += Vector3.up * PortraitVanillaHeadPadding;
            else
                lookTarget.y = GetCustomLookTargetY(visualObject, headPosition, chestPosition, lookTarget.y);
            var cameraPosition = lookTarget + (Vector3.forward * PortraitCameraDistance) + (Vector3.up * PortraitCameraLift);
            slot.Camera.transform.position = cameraPosition;
            slot.Camera.transform.rotation = Quaternion.LookRotation(lookTarget - cameraPosition, Vector3.up);
            RenderPortraitFrame(slot);
        }

        private static float GetCustomLookTargetY(GameObject visualObject, Vector3 headPosition, Vector3 chestPosition, float fallbackY)
        {
            var visualTop = float.MinValue;
            var visualBottom = float.MaxValue;
            var foundRenderer = false;
            var renderers = visualObject.GetComponentsInChildren<Renderer>(true);
            for (var index = 0; index < renderers.Length; index++)
            {
                var renderer = renderers[index];
                if (renderer == null || !renderer.enabled || !renderer.gameObject.activeInHierarchy || renderer is TrailRenderer || renderer is ParticleSystemRenderer)
                    continue;
                var bounds = renderer.bounds;
                var rendererTop = bounds.max.y;
                var rendererBottom = bounds.min.y;
                var skinnedRenderer = renderer as SkinnedMeshRenderer;
                var mesh = skinnedRenderer != null ? skinnedRenderer.sharedMesh : null;
                if (mesh != null)
                {
                    var meshBounds = mesh.bounds;
                    var matrix = renderer.transform.localToWorldMatrix;
                    var meshCenterY = matrix.MultiplyPoint3x4(meshBounds.center).y;
                    var meshExtents = meshBounds.extents;
                    var meshExtentY = (Mathf.Abs(matrix.m10) * meshExtents.x) + (Mathf.Abs(matrix.m11) * meshExtents.y) + (Mathf.Abs(matrix.m12) * meshExtents.z);
                    var meshTop = meshCenterY + meshExtentY;
                    var meshBottom = meshCenterY - meshExtentY;
                    if (meshTop < rendererTop && meshBottom > rendererBottom && meshTop > headPosition.y)
                    {
                        rendererTop = meshTop;
                        rendererBottom = meshBottom;
                    }
                }
                visualTop = Mathf.Max(visualTop, rendererTop);
                visualBottom = Mathf.Min(visualBottom, rendererBottom);
                foundRenderer = true;
            }
            if (!foundRenderer || visualTop <= visualBottom)
                return fallbackY;
            var headChestHeight = Mathf.Max(0.01f, headPosition.y - chestPosition.y);
            var visibleHeight = visualTop - visualBottom;
            var topToTarget = Mathf.Max(headChestHeight, visibleHeight * PortraitCustomVisibleHeightHeadSpanRatio);
            return visualTop - topToTarget;
        }

        private static void SuspendDynamicBones(GameObject root)
        {
            SuspendedDynamicBones.Clear();
            root.GetComponentsInChildren(true, DynamicBoneSearchBuffer);
            for (var index = 0; index < DynamicBoneSearchBuffer.Count; index++)
            {
                var behaviour = DynamicBoneSearchBuffer[index];
                if (behaviour == null || !behaviour.enabled || behaviour.GetType().Name != "DynamicBone")
                    continue;
                behaviour.enabled = false;
                SuspendedDynamicBones.Add(behaviour);
            }
            DynamicBoneSearchBuffer.Clear();
        }

        private static void ResumeDynamicBones()
        {
            for (var index = 0; index < SuspendedDynamicBones.Count; index++)
            {
                var behaviour = SuspendedDynamicBones[index];
                if (behaviour != null)
                    behaviour.enabled = true;
            }
            SuspendedDynamicBones.Clear();
        }

        private static bool HasRenderableSource(Renderer[] sourceRenderers)
        {
            for (var index = 0; index < sourceRenderers.Length; index++)
            {
                var renderer = sourceRenderers[index];
                if (renderer != null && !(renderer is TrailRenderer) && !(renderer is ParticleSystemRenderer) && !renderer.forceRenderingOff)
                    return true;
            }
            return false;
        }

        private static void EnableCloneRenderers(Renderer[] cloneRenderers, Renderer[] sourceRenderers)
        {
            for (var index = 0; index < cloneRenderers.Length; index++)
            {
                var renderer = cloneRenderers[index];
                if (renderer is TrailRenderer || renderer is ParticleSystemRenderer)
                    continue;
                var lodHidden = sourceRenderers != null && sourceRenderers[index] != null && sourceRenderers[index].forceRenderingOff;
                renderer.forceRenderingOff = false;
                renderer.enabled = !lodHidden;
            }
        }

        private static void ApplyPortraitLightingShader(GameObject clone)
        {
            ApplyPortraitLightingShader(clone, clone.GetComponentsInChildren<Renderer>(true), null);
        }

        private static void ApplyPortraitLightingShader(GameObject clone, Renderer[] renderers, Renderer[] sourceRenderers)
        {
            var shader = RevlineGhostShaders.CharacterShader;
            if (shader == null)
                return;
            var materialCleanup = clone.GetComponent<RuntimeMaterialCleanup>();
            if (materialCleanup == null)
                materialCleanup = clone.AddComponent<RuntimeMaterialCleanup>();
            for (var index = 0; index < renderers.Length; index++)
            {
                var renderer = renderers[index];
                if (renderer is TrailRenderer || renderer is ParticleSystemRenderer)
                    continue;
                var sourceRenderer = sourceRenderers != null ? sourceRenderers[index] : null;
                var hasSourceBlock = sourceRenderer != null && sourceRenderer.HasPropertyBlock();
                var sourceMaterials = renderer.sharedMaterials;
                var newMaterials = new Material[sourceMaterials.Length];
                for (var i = 0; i < sourceMaterials.Length; i++)
                {
                    var sourceMaterial = sourceMaterials[i];
                    MaterialPropertyBlock sourceBlock = null;
                    if (hasSourceBlock)
                    {
                        SourcePropertyBlock.Clear();
                        sourceRenderer.GetPropertyBlock(SourcePropertyBlock, i);
                        if (!SourcePropertyBlock.isEmpty)
                            sourceBlock = SourcePropertyBlock;
                    }
                    newMaterials[i] = ShouldPreservePortraitMaterial(sourceMaterial) && sourceBlock == null
                        ? new Material(sourceMaterial)
                        : CreatePortraitMaterial(sourceMaterial, shader, sourceBlock);
                    materialCleanup.Track(newMaterials[i]);
                }
                renderer.materials = newMaterials;
                var propertyBlock = new MaterialPropertyBlock();
                renderer.GetPropertyBlock(propertyBlock);
                var fixedDirection = StagingLightDirection.normalized;
                propertyBlock.SetVector(WorldSpaceLightPosPropertyId, new Vector4(fixedDirection.x, fixedDirection.y, fixedDirection.z, 0f));
                renderer.SetPropertyBlock(propertyBlock);
            }
        }

        private static Material CreatePortraitMaterial(Material source, Shader shader, MaterialPropertyBlock sourceBlock = null)
        {
            var material = new Material(shader);
            var blockTextureApplied = false;
            if (sourceBlock != null && material.HasProperty(MainTexPropertyId))
            {
                var blockTexture = sourceBlock.GetTexture(MainTexPropertyId);
                if (blockTexture != null)
                {
                    material.SetTexture(MainTexPropertyId, blockTexture);
                    blockTextureApplied = true;
                }
            }
            if (source != null)
            {
                if (!blockTextureApplied && material.HasProperty(MainTexPropertyId) && source.HasProperty(MainTexPropertyId))
                {
                    var mainTexture = source.GetTexture(MainTexPropertyId);
                    if (mainTexture != null)
                    {
                        material.SetTexture(MainTexPropertyId, mainTexture);
                        material.SetTextureScale(MainTexPropertyId, source.GetTextureScale(MainTexPropertyId));
                        material.SetTextureOffset(MainTexPropertyId, source.GetTextureOffset(MainTexPropertyId));
                    }
                }
                if (source.HasProperty(EmissionPropertyId) && material.HasProperty(EmissionPropertyId))
                {
                    var emissionTexture = source.GetTexture(EmissionPropertyId);
                    if (emissionTexture != null)
                        material.SetTexture(EmissionPropertyId, emissionTexture);
                }
            }
            var color = Color.white;
            if (sourceBlock != null && sourceBlock.HasColor(ColorPropertyId))
                color = sourceBlock.GetColor(ColorPropertyId);
            else if (source != null && source.HasProperty(ColorPropertyId))
                color = source.GetColor(ColorPropertyId);
            else if (source != null && source.HasProperty(BaseColorPropertyId))
                color = source.GetColor(BaseColorPropertyId);
            color.a = 1f;
            if (material.HasProperty(ColorPropertyId))
                material.SetColor(ColorPropertyId, color);
            if (material.HasProperty(ShadeEnvLightPropertyId))
                material.SetFloat(ShadeEnvLightPropertyId, 0f);
            if (material.HasProperty(ShadeEnvShadowPropertyId))
                material.SetFloat(ShadeEnvShadowPropertyId, 0f);
            if (material.HasProperty(ShadeLightTintPropertyId))
                material.SetColor(ShadeLightTintPropertyId, PortraitLightColor);
            if (material.HasProperty(ShadeShadowTintPropertyId))
                material.SetColor(ShadeShadowTintPropertyId, PortraitShadowColor);
            if (material.HasProperty(ShadeSunLightPropertyId))
                material.SetFloat(ShadeSunLightPropertyId, 0f);
            return material;
        }

        private static bool ShouldPreservePortraitMaterial(Material source)
        {
            if (source == null || source.shader == null)
                return false;
            var shaderName = source.shader.name;
            return shaderName.IndexOf("Alpha Shader", System.StringComparison.OrdinalIgnoreCase) >= 0 ||
                   shaderName.StartsWith("NewShader ", System.StringComparison.OrdinalIgnoreCase);
        }

        private static Transform GetHumanoidBone(Animator animator, HumanBodyBones bone)
        {
            if (animator == null || animator.avatar == null || !animator.avatar.isHuman)
                return null;
            return animator.GetBoneTransform(bone);
        }

        private static Transform FindBoneByName(Transform root, string keyword)
        {
            var transforms = root.GetComponentsInChildren<Transform>(true);
            Transform bestMatch = null;
            for (var index = 0; index < transforms.Length; index++)
            {
                var transform = transforms[index];
                if (transform.name.IndexOf(keyword, System.StringComparison.OrdinalIgnoreCase) < 0)
                    continue;
                if (bestMatch == null || transform.position.y > bestMatch.position.y)
                    bestMatch = transform;
            }
            return bestMatch;
        }

    }
}
