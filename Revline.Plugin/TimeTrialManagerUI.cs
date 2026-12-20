using Revline.Common;
using Revline.AllCityNetwork;
using Revline.Common.WhipRemix;
using Revline.Plugin.Ghost;
using Reptile;
using System;
using System.Collections.Generic;
using System.Linq;
using System.IO;
using UnityEngine;
using UnityEngine.UI;
using TMPro;
using HarmonyLib;

namespace Revline.Plugin
{
    internal sealed partial class TimeTrialManager : MonoBehaviour
    {
        private static bool ShouldDisplayTimeTrialUi()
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

        private void CreateTimeTrialUi()
        {
            if (_timeTrialCanvas != null)
                return;
            var canvasObject = new GameObject("Revline Time Trial UI", typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster));
            canvasObject.transform.SetParent(transform, false);
            _timeTrialCanvas = canvasObject.GetComponent<Canvas>();
            _timeTrialCanvas.renderMode = RenderMode.ScreenSpaceOverlay;
            _timeTrialCanvas.sortingOrder = 500;
            var scaler = canvasObject.GetComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920f, 1080f);
            scaler.matchWidthOrHeight = 0.5f;

            var font = GetPlasticFont();
            _titleText = CreateText("Time Trial Label", canvasObject.transform, font, 36.75f, TextAlignmentOptions.TopLeft, new Vector2(26f, -24f), new Vector2(980f, 100f), new Vector2(0f, 1f));
            _timerText = CreateText("Time Trial Timer", canvasObject.transform, font, 49.75f, TextAlignmentOptions.TopRight, new Vector2(-44f, -101f), new Vector2(1060f, 100f), new Vector2(1f, 1f));
            _lapLabelText = CreateText("Lap Label", canvasObject.transform, font, 30.25f, TextAlignmentOptions.TopRight, new Vector2(-252f, -24f), new Vector2(200f, 84f), new Vector2(1f, 1f));
            _lapValueText = CreateText("Lap Value", canvasObject.transform, font, 49.75f, TextAlignmentOptions.TopRight, new Vector2(-44f, -24f), new Vector2(420f, 100f), new Vector2(1f, 1f));
            for (var index = 0; index < MaximumTotalLaps; index++)
            {
                var y = -178f - index * 50f;
                _splitLabelTexts[index] = CreateText("Lap Split Label " + (index + 1), canvasObject.transform, font, 31.25f, TextAlignmentOptions.TopRight, new Vector2(-32f, y), new Vector2(10f, 72f), new Vector2(1f, 1f));
                _splitTimeTexts[index] = CreateText("Lap Split Time " + (index + 1), canvasObject.transform, font, 31.25f, TextAlignmentOptions.TopRight, new Vector2(-44f, y), new Vector2(420f, 72f), new Vector2(1f, 1f));
            }
            _centerText = CreateText("Time Trial Center", canvasObject.transform, font, 64.75f, TextAlignmentOptions.Center, Vector2.zero, Vector2.zero, new Vector2(0.5f, 0.5f));
            var centerRect = _centerText.rectTransform;
            centerRect.anchorMin = Vector2.zero;
            centerRect.anchorMax = Vector2.one;
            centerRect.offsetMin = Vector2.zero;
            centerRect.offsetMax = Vector2.zero;

            _wrongWayText = CreateText("Wrong Way", canvasObject.transform, font, 62.75f, TextAlignmentOptions.Center, Vector2.zero, new Vector2(1100f, 170f), new Vector2(0.5f, 0.5f));
            ApplyGradient(_wrongWayText, "#ffe35a", "#ef6a24");
            SetText(_wrongWayText, "WRONG WAY!");
            SetTextVisible(_wrongWayText, false);

            _ghostBlockedText = CreateText("Ghost Blocked Message", canvasObject.transform, font, 30.25f, TextAlignmentOptions.Top, new Vector2(0f, GhostBlockedMessageY), new Vector2(1400f, 100f), new Vector2(0.5f, 1f));
            ApplyGradient(_ghostBlockedText, "#ff4444", "#aa0000");
            SetTextVisible(_ghostBlockedText, false);

            _raceFinishText = CreateText("Race Finish Message", canvasObject.transform, font, 30.25f, TextAlignmentOptions.Top, new Vector2(0f, RaceFinishMessageY), new Vector2(1400f, 80f), new Vector2(0.5f, 1f));
            ApplyBadgeSpriteAsset(_raceFinishText);
            ApplyGradient(_raceFinishText, "#ffffff", "#ffd166");
            SetTextVisible(_raceFinishText, false);

            _lapDifferenceText = CreateText("Ghost Lap Difference", canvasObject.transform, font, 26f, TextAlignmentOptions.Center, new Vector2(0f, LapDifferenceBannerYOffset), new Vector2(900f, 80f), new Vector2(0.5f, 0.5f));
            SetTextVisible(_lapDifferenceText, false);

            _racePositionText = CreateText("Online Race Position", canvasObject.transform, font, 84.25f, TextAlignmentOptions.BottomLeft, new Vector2(26f, 24f), new Vector2(420f, 150f), new Vector2(0f, 0f), 1.7f);
            RevlineTextOutline.RegisterMaterial(RacePositionSuffixMaterialName, _racePositionText, 0.7f, 3f * 1.7f * 1.3f, new Vector2(3f, -4f) * 1.3f);
            RevlineTextOutline.RegisterMaterial(LapLabelMaterialName, _lapValueText, 0.63f, 3f, new Vector2(3f, -4f));
            ApplyGradient(_racePositionText, "#ffe36a", "#d99a00");
            SetTextVisible(_racePositionText, false);

            _lapBannerLeftText = CreateText("Lap Banner Left", canvasObject.transform, font, 62.75f, TextAlignmentOptions.MidlineRight, new Vector2(-LapBannerStartOffset, 0f), new Vector2(900f, 180f), new Vector2(0.5f, 0.5f));
            _lapBannerRightText = CreateText("Lap Banner Right", canvasObject.transform, font, 62.75f, TextAlignmentOptions.MidlineLeft, new Vector2(LapBannerStartOffset, 0f), new Vector2(900f, 180f), new Vector2(0.5f, 0.5f));
            SetTextCharacterSpacing(_titleText, 3f);
            SetTextCharacterSpacing(_centerText, 3f);
            SetTextCharacterSpacing(_wrongWayText, 3f);
            SetTextCharacterSpacing(_racePositionText, 3f);
            SetTextCharacterSpacing(_lapBannerLeftText, 3f);
            SetTextCharacterSpacing(_lapBannerRightText, 3f);
            ConfigureLapBannerText(_lapBannerLeftText, new Vector2(1f, 0.5f));
            ConfigureLapBannerText(_lapBannerRightText, new Vector2(0f, 0.5f));
            ApplyGradient(_lapBannerLeftText, "#ffba00", "#ff1000");
            ApplyGradient(_lapBannerRightText, "#ffba00", "#ff1000");
            SetTextVisible(_lapBannerLeftText, false);
            SetTextVisible(_lapBannerRightText, false);

            ApplyGradient(_titleText, "#ffba00", "#ff1000");
            ApplyGradient(_timerText, "#ffba00", "#ff1000");
            ApplyGradient(_lapLabelText, "#c7c7ff", "#9292d6");
            ApplyGradient(_lapValueText, "#c7c7ff", "#9292d6");
            CreateRaceIntroUi();
            canvasObject.SetActive(false);
        }


        private void ConfigureLapBannerText(TextMeshProUGUI text, Vector2 pivot)
        {
            if (text == null)
                return;
            ConfigureLapBannerLayer(text, pivot);
        }

        private static void ConfigureLapBannerLayer(TextMeshProUGUI text, Vector2 pivot)
        {
            if (text == null)
                return;
            var rect = text.rectTransform;
            rect.anchorMin = new Vector2(0.5f, 0.5f);
            rect.anchorMax = new Vector2(0.5f, 0.5f);
            rect.pivot = pivot;
        }

        private void ShowLapBanner(bool finalLap, int lapNumber)
        {
            CreateTimeTrialUi();
            if (_lapBannerCoroutine != null)
                StopCoroutine(_lapBannerCoroutine);
            _lapBannerCoroutine = StartCoroutine(AnimateLapBanner(finalLap, lapNumber));
        }

        private void OnPlayerFinishedRace(string playerName, int place)
        {
            if (!_onlineRaceSessionActive)
                return;
            _raceFinishQueue.Enqueue(new RaceBannerItem
            {
                Message = $"{playerName} finished {OnlineRaceManager.GetRacePlaceSuffix(place)} place!",
                Place = place
            });
            if (_raceFinishCoroutine == null)
                _raceFinishCoroutine = StartCoroutine(AnimateRaceFinishQueue());
        }

        private string GetHitNotificationPlayerName(ushort playerId)
        {
            if (RacerPortraitHud.TryGetDisplayedRankPlayerName(playerId, out var formattedPlayerName))
                return formattedPlayerName;

            var manager = OnlineRaceManager.Instance;
            var displayName = manager != null ? manager.GetRaceDisplayNameRich(playerId) : null;
            if (string.IsNullOrEmpty(displayName))
                displayName = Revline.AllCityNetwork.Utility.GetPlayerDisplayNameRich(playerId);

            var hidePlayerBadges = CarController.Config != null && CarController.Config.HidePlayerBadges;
            return RacerPortraitHud.FormatRankPlayerName(
                displayName,
                _raceFinishText != null ? _raceFinishText.font : null,
                hidePlayerBadges);
        }

        private void QueueItemHitNotification(string message)
        {
            _raceFinishQueue.Enqueue(new RaceBannerItem
            {
                Message = message,
                Place = 0,
                PlainWhite = true
            });
            if (_raceFinishCoroutine == null)
                _raceFinishCoroutine = StartCoroutine(AnimateRaceFinishQueue());
        }

        private void QueueLightningHitNotification()
        {
            _raceFinishQueue.Enqueue(new RaceBannerItem
            {
                Message = "You hit everyone ahead of you!",
                Place = 0,
                PlainWhite = true,
                LightningHitEveryone = true
            });
            if (_raceFinishCoroutine == null)
                _raceFinishCoroutine = StartCoroutine(AnimateRaceFinishQueue());
        }

        internal static void NotifyLocalLightningHitEveryone()
        {
            if (_instance == null || !_instance._onlineRaceSessionActive)
                return;
            _instance.QueueLightningHitNotification();
        }

        internal static void NotifyLocalSprayPaintHits(ushort firstPlayerId, ushort secondPlayerId)
        {
            if (_instance == null || !_instance._onlineRaceSessionActive)
                return;

            if (firstPlayerId == 0)
            {
                firstPlayerId = secondPlayerId;
                secondPlayerId = 0;
            }
            if (firstPlayerId == 0)
                return;

            RevlineChallenges.RecordRacerHit();
            if (secondPlayerId != 0)
                RevlineChallenges.RecordRacerHit();
            var firstName = _instance.GetHitNotificationPlayerName(firstPlayerId);
            if (secondPlayerId == 0)
            {
                _instance.QueueItemHitNotification("<color=#FFFFFF>You hit </color>" + firstName + "<color=#FFFFFF>!</color>");
                return;
            }

            var secondName = _instance.GetHitNotificationPlayerName(secondPlayerId);
            _instance.QueueItemHitNotification("<color=#FFFFFF>You hit </color>" + firstName + "<color=#FFFFFF> & </color>" + secondName + "<color=#FFFFFF>!</color>");
        }

        private void OnLocalItemHitPlayer(ushort playerId, byte item)
        {
            if (!_onlineRaceSessionActive || playerId == 0)
                return;

            RevlineChallenges.RecordRacerHit();
            if (item == (byte)Revline.TrackToolbox.RevlineItemType.DJMask)
                RevlineChallenges.Complete(RevlineChallenges.Bumboclaat);
            else if (item == (byte)Revline.TrackToolbox.RevlineItemType.Missile)
                RevlineChallenges.Complete(RevlineChallenges.MissileMischief);

            var formattedPlayerName = GetHitNotificationPlayerName(playerId);
            QueueItemHitNotification("<color=#FFFFFF>You hit </color>" + formattedPlayerName + "<color=#FFFFFF>!</color>");
        }

        private void OnLocalItemHitByPlayer(ushort playerId)
        {
            if (!_onlineRaceSessionActive || playerId == 0)
                return;

            var network = NetworkController.Instance;
            if (network != null && playerId == network.LocalPlayerId)
            {
                RevlineChallenges.Complete(RevlineChallenges.SelfSabotage);
                QueueItemHitNotification("<color=#FFFFFF>You hit yourself, dummy!</color>");
                return;
            }

            var formattedPlayerName = GetHitNotificationPlayerName(playerId);
            QueueItemHitNotification("<color=#FFFFFF>Hit by </color>" + formattedPlayerName + "<color=#FFFFFF>!</color>");
        }

        private void OnMusicTrackAnnounced(string artist, string trackName)
        {
            if (string.IsNullOrWhiteSpace(trackName))
                return;
            if (!_onlineRaceSessionActive && QuickRaceManager.IsWaiting)
                return;
            var message = string.IsNullOrWhiteSpace(artist) ? trackName : $"{artist} - {trackName}";
            _raceFinishQueue.Enqueue(new RaceBannerItem
            {
                Message = message,
                Place = 0
            });
            if (_raceFinishCoroutine == null)
                _raceFinishCoroutine = StartCoroutine(AnimateRaceFinishQueue());
        }

        private System.Collections.IEnumerator AnimateRaceFinishQueue()
        {
            while (_raceFinishQueue.Count > 0)
            {
                var item = _raceFinishQueue.Dequeue();
                yield return AnimateRaceFinishBanner(item.Message, item.Place, item.PlainWhite, item.LightningHitEveryone);
            }
            _raceFinishCoroutine = null;
        }

        private float GetCenterMessageOffset()
        {
            var offset = 0f;
            if (_raceFinishText != null && _raceFinishText.gameObject.activeInHierarchy)
                offset += CenterMessageStep;
            if (_ghostBlockedText != null && _ghostBlockedText.gameObject.activeInHierarchy)
                offset += CenterMessageStep;
            return offset;
        }

        private void QueueGhostUploadedNotification(string message)
        {
            _raceFinishQueue.Enqueue(new RaceBannerItem
            {
                Message = message,
                Place = 1
            });
            if (_raceFinishCoroutine == null)
                _raceFinishCoroutine = StartCoroutine(AnimateRaceFinishQueue());
        }

        private float GetFinishAnnouncementSeconds()
        {
            if (_raceFinishCoroutine == null)
                return 0f;
            var bannerDuration = LapBannerSlideDuration * 2f + RaceFinishBannerHoldDuration;
            return Mathf.Max(0f, (_raceFinishQueue.Count + 1) * bannerDuration - (Time.unscaledTime - _raceFinishBannerStartTime));
        }

        private System.Collections.IEnumerator AnimateRaceFinishBanner(string message, int place, bool plainWhite, bool lightningHitEveryone)
        {
            _raceFinishBannerStartTime = Time.unscaledTime;
            if (plainWhite)
                ApplyPlainWhiteRaceFinishText();
            else
                ApplyRaceFinishGradient(place);
            SetText(_raceFinishText, message);
            SetTextScaleAndAlpha(_raceFinishText, LapDifferenceStartScale, 0f);
            if (lightningHitEveryone)
                ApplyLightningHitEveryoneGradient();
            SetTextVisible(_raceFinishText, true);

            var elapsed = 0f;
            while (elapsed < LapBannerSlideDuration)
            {
                elapsed += Time.unscaledDeltaTime;
                var t = Mathf.Clamp01(elapsed / LapBannerSlideDuration);
                var eased = 1f - Mathf.Pow(1f - t, 3f);
                var scale = Mathf.Lerp(LapDifferenceStartScale, LapDifferenceTargetScale, eased);
                SetTextScaleAndAlpha(_raceFinishText, scale, eased);
                if (lightningHitEveryone)
                    ApplyLightningHitEveryoneGradient();
                yield return null;
            }
            SetTextScaleAndAlpha(_raceFinishText, LapDifferenceTargetScale, 1f);
            if (lightningHitEveryone)
                ApplyLightningHitEveryoneGradient();

            yield return new WaitForSecondsRealtime(RaceFinishBannerHoldDuration);

            elapsed = 0f;
            while (elapsed < LapBannerSlideDuration)
            {
                elapsed += Time.unscaledDeltaTime;
                var t = Mathf.Clamp01(elapsed / LapBannerSlideDuration);
                var eased = t * t * t;
                var scale = Mathf.Lerp(LapDifferenceTargetScale, LapDifferenceStartScale, eased);
                SetTextScaleAndAlpha(_raceFinishText, scale, 1f - eased);
                if (lightningHitEveryone)
                    ApplyLightningHitEveryoneGradient();
                yield return null;
            }

            SetTextVisible(_raceFinishText, false);
        }

        private void ApplyLightningHitEveryoneGradient()
        {
            if (_raceFinishText == null)
                return;

            _raceFinishText.ForceMeshUpdate();
            var textInfo = _raceFinishText.textInfo;
            if (textInfo == null || textInfo.characterInfo == null)
                return;

            const int phraseStart = 8;
            const int phraseEnd = 16;
            var top = new Color32(0xff, 0xe3, 0x6a, 0xff);
            var bottom = new Color32(0xd9, 0x9a, 0x00, 0xff);
            var alpha = (byte)Mathf.RoundToInt(Mathf.Clamp01(_raceFinishText.alpha) * 255f);
            top.a = alpha;
            bottom.a = alpha;

            var count = Mathf.Min(textInfo.characterCount, phraseEnd);
            for (var i = 0; i < count; i++)
            {
                var character = textInfo.characterInfo[i];
                if (!character.isVisible)
                    continue;
                var colors = textInfo.meshInfo[character.materialReferenceIndex].colors32;
                var vertexIndex = character.vertexIndex;
                var useGold = i >= phraseStart && i < phraseEnd;
                var lower = useGold ? bottom : new Color32(0xff, 0xff, 0xff, alpha);
                var upper = useGold ? top : new Color32(0xff, 0xff, 0xff, alpha);
                colors[vertexIndex] = lower;
                colors[vertexIndex + 1] = upper;
                colors[vertexIndex + 2] = upper;
                colors[vertexIndex + 3] = lower;
            }

            for (var i = 0; i < textInfo.meshInfo.Length; i++)
            {
                var meshInfo = textInfo.meshInfo[i];
                meshInfo.mesh.colors32 = meshInfo.colors32;
                _raceFinishText.UpdateGeometry(meshInfo.mesh, i);
            }
        }

        private void ApplyPlainWhiteRaceFinishText()
        {
            if (_raceFinishText == null)
                return;

            _raceFinishText.enableVertexGradient = false;
            _raceFinishText.color = Color.white;
            _raceFinishText.overrideColorTags = false;
        }

        private System.Collections.IEnumerator AnimateLapBanner(bool finalLap, int lapNumber)
        {
            SetText(_lapBannerLeftText, finalLap ? "FINAL" : "LAP");
            SetText(_lapBannerRightText, finalLap ? "LAP" : lapNumber.ToString());
            _lapBannerLeftText.ForceMeshUpdate();
            _lapBannerRightText.ForceMeshUpdate();
            var targetCenter = (_lapBannerLeftText.preferredWidth - _lapBannerRightText.preferredWidth) * 0.5f;
            var leftTarget = targetCenter - LapBannerTargetOffset;
            var rightTarget = targetCenter + LapBannerTargetOffset;
            SetTextPosition(_lapBannerLeftText, new Vector2(-LapBannerStartOffset, 0f));
            SetTextPosition(_lapBannerRightText, new Vector2(LapBannerStartOffset, 0f));
            SetTextVisible(_lapBannerLeftText, true);
            SetTextVisible(_lapBannerRightText, true);

            var showLapDifference = _lapDifferencePending && CarController.Config != null && CarController.Config.TimeTrialLapDifference;
            _lapDifferencePending = false;
            if (showLapDifference)
            {
                SetTextPosition(_lapDifferenceText, new Vector2(0f, LapDifferenceBannerYOffset));
                SetTextScaleAndAlpha(_lapDifferenceText, LapDifferenceStartScale, 0f);
                SetTextVisible(_lapDifferenceText, true);
            }
            else
            {
                SetTextVisible(_lapDifferenceText, false);
            }

            var elapsed = 0f;
            while (elapsed < LapBannerSlideDuration)
            {
                elapsed += Time.unscaledDeltaTime;
                var t = Mathf.Clamp01(elapsed / LapBannerSlideDuration);
                var eased = 1f - Mathf.Pow(1f - t, 3f);
                SetTextPosition(_lapBannerLeftText, new Vector2(Mathf.Lerp(-LapBannerStartOffset, leftTarget, eased), 0f));
                SetTextPosition(_lapBannerRightText, new Vector2(Mathf.Lerp(LapBannerStartOffset, rightTarget, eased), 0f));
                if (showLapDifference)
                    SetTextScaleAndAlpha(_lapDifferenceText, Mathf.Lerp(LapDifferenceStartScale, LapDifferenceTargetScale, eased), eased);
                yield return null;
            }

            if (showLapDifference)
                SetTextScaleAndAlpha(_lapDifferenceText, LapDifferenceTargetScale, 1f);

            yield return new WaitForSecondsRealtime(LapBannerHoldDuration);

            elapsed = 0f;
            while (elapsed < LapBannerSlideDuration)
            {
                elapsed += Time.unscaledDeltaTime;
                var t = Mathf.Clamp01(elapsed / LapBannerSlideDuration);
                var eased = t * t * t;
                SetTextPosition(_lapBannerLeftText, new Vector2(Mathf.Lerp(leftTarget, -LapBannerStartOffset, eased), 0f));
                SetTextPosition(_lapBannerRightText, new Vector2(Mathf.Lerp(rightTarget, LapBannerStartOffset, eased), 0f));
                if (showLapDifference)
                    SetTextScaleAndAlpha(_lapDifferenceText, Mathf.Lerp(LapDifferenceTargetScale, LapDifferenceStartScale, eased), 1f - eased);
                yield return null;
            }

            SetTextVisible(_lapBannerLeftText, false);
            SetTextVisible(_lapBannerRightText, false);
            if (showLapDifference)
                SetTextVisible(_lapDifferenceText, false);
            _lapBannerCoroutine = null;
        }

        private void ApplyCountdownPresentation(bool go)
        {
            if (_centerText == null)
                return;
            ((RevlineOutlinedText)_centerText).SetOutline(3f * (go ? GoOutlineScale : CountdownOutlineScale), new Vector2(3f, -4f) * (go ? GoShadowScale : CountdownOutlineScale));
            ApplyGradient(_centerText, "#ffba00", "#ff1000");
            float progress;
            float scale;
            if (go)
            {
                progress = Mathf.Clamp01((GoDisplayDuration - _goTimer) / CountdownPopDuration);
                var eased = 1f - Mathf.Pow(1f - progress, 3f);
                scale = Mathf.Lerp(GoPopScale, GoBaseScale, eased) / GoBaseScale;
            }
            else
            {
                progress = 1f - Mathf.Clamp01(_countdownPopTimer / CountdownPopDuration);
                var eased = 1f - Mathf.Pow(1f - progress, 3f);
                scale = Mathf.Lerp(CountdownPopScale, CountdownBaseScale, eased) / CountdownBaseScale;
            }
            SetTextScaleAndAlpha(_centerText, scale, 1f);
            if (!go && _countdownPopTimer > 0f)
                _countdownPopTimer = Mathf.Max(0f, _countdownPopTimer - Time.deltaTime);
        }

        private void ResetCenterTextPresentation()
        {
            if (_centerText == null)
                return;
            ((RevlineOutlinedText)_centerText).SetOutline(3f, new Vector2(3f, -4f));
            _centerText.enableVertexGradient = false;
            _centerText.color = Color.white;
            SetTextScaleAndAlpha(_centerText, 1f, 1f);
        }

        private void SetTextPosition(TextMeshProUGUI text, Vector2 position)
        {
            if (text == null)
                return;
            text.rectTransform.anchoredPosition = position;
        }

        private void SetTextScaleAndAlpha(TextMeshProUGUI text, float scale, float alpha)
        {
            if (text == null)
                return;
            text.rectTransform.localScale = Vector3.one * scale;
            text.alpha = alpha;
        }

        private void SetTextFont(TextMeshProUGUI text, TMP_FontAsset font)
        {
            if (text == null || font == null || text.font == font)
                return;
            text.font = font;
        }

        private void SetTextFontSize(TextMeshProUGUI text, float size)
        {
            if (text == null || text.fontSize == size)
                return;
            text.fontSize = size;
        }

        private void SetTextCharacterSpacing(TextMeshProUGUI text, float spacing)
        {
            if (text == null)
                return;
            text.characterSpacing = spacing;
        }

        private void MoveTextY(TextMeshProUGUI text, float y)
        {
            if (text == null)
                return;
            var delta = y - text.rectTransform.anchoredPosition.y;
            if (Mathf.Approximately(delta, 0f))
                return;
            text.rectTransform.anchoredPosition += new Vector2(0f, delta);
        }

        private void SetTextVisible(TextMeshProUGUI text, bool visible)
        {
            if (text == null)
                return;
            text.gameObject.SetActive(visible);
        }

        private TextMeshProUGUI CreateText(string name, Transform parent, TMP_FontAsset font, float size, TextAlignmentOptions alignment, Vector2 position, Vector2 dimensions, Vector2 pivot, float outlineScale = 1f)
        {
            var textObject = new GameObject(name, typeof(RectTransform), typeof(CanvasRenderer), typeof(RevlineOutlinedText));
            textObject.transform.SetParent(parent, false);
            var text = textObject.GetComponent<RevlineOutlinedText>();
            if (font != null)
                text.font = font;
            text.fontSize = size;
            text.alignment = alignment;
            text.enableWordWrapping = false;
            text.raycastTarget = false;
            var rect = text.rectTransform;
            rect.anchorMin = pivot;
            rect.anchorMax = pivot;
            rect.pivot = pivot;
            rect.anchoredPosition = position;
            rect.sizeDelta = dimensions;
            text.SetOutline(3f * outlineScale, new Vector2(3f, -4f));
            return text;
        }

        private void ApplyBadgeSpriteAsset(TextMeshProUGUI text)
        {
            if (text == null)
                return;

            var spriteAsset = Revline.AllCityNetwork.Utility.GetBadgeSpriteAsset();
            if (spriteAsset == null)
                return;

            text.spriteAsset = spriteAsset;
            text.tintAllSprites = false;
        }

        private static void ApplyGradient(TextMeshProUGUI text, string topHex, string bottomHex)
        {
            if (text == null)
                return;
            if (!ColorUtility.TryParseHtmlString(topHex, out var topColor))
                topColor = Color.white;
            if (!ColorUtility.TryParseHtmlString(bottomHex, out var bottomColor))
                bottomColor = topColor;
            text.enableVertexGradient = true;
            text.colorGradient = new VertexGradient(topColor, topColor, bottomColor, bottomColor);
        }

        private void UpdateOnlineRaceStartUi()
        {
            if (_timeTrialCanvas == null)
                return;
            SetText(_titleText, GetOnlineRaceTitle());
            SetText(_timerText, FormatMonospacedTime(_raceTimer));
            SetText(_lapLabelText, string.Empty);
            SetText(_lapValueText, LapValuePrefix + FormatMonospacedLapCounter(1, _totalLaps));
            for (var index = 0; index < MaximumTotalLaps; index++)
            {
                SetText(_splitLabelTexts[index], string.Empty);
                if (index == 0)
                    SetLapSplitText(_splitTimeTexts[index], 1, 0f);
                else
                    SetText(_splitTimeTexts[index], string.Empty);
            }
            if (_onlineRaceWaiting)
            {
                SetTextFont(_centerText, GetPlasticAlp50Font());
                SetTextFontSize(_centerText, 40f);
                SetText(_centerText, _raceIntroActive ? string.Empty : GetOnlineRaceWaitingText());
                ResetCenterTextPresentation();
            }
            else if (_countdownTimer > 0f)
            {
                SetTextFont(_centerText, GetPlasticFont());
                SetTextFontSize(_centerText, 64.75f * CountdownBaseScale);
                SetText(_centerText, Mathf.CeilToInt(_countdownTimer).ToString());
                ApplyCountdownPresentation(false);
            }
            else if (_goTimer > 0f)
            {
                SetTextFont(_centerText, GetPlasticFont());
                SetTextFontSize(_centerText, 64.75f * GoBaseScale);
                SetText(_centerText, "GO!!");
                ApplyCountdownPresentation(true);
            }
            else
            {
                SetText(_centerText, string.Empty);
                ResetCenterTextPresentation();
            }
            SetTextVisible(_ghostBlockedText, false);
            SetTextVisible(_lapDifferenceText, false);
            SetTextVisible(_lapBannerLeftText, false);
            SetTextVisible(_lapBannerRightText, false);
            UpdateRacePositionUi();
        }

        private static string GetOnlineRaceTitle()
        {
            var online = OnlineRaceManager.Instance;
            return online != null && online.IsQuickRace && !online.IsCustomRace ? "Quick Race" : "Online Race";
        }

        private void LateUpdate()
        {
            MoveTextY(_raceFinishText, RaceFinishMessageY - RevlineAchievementNotification.TopOffset);
        }

        private void UpdateTimeTrialUi()
        {
            if (_timeTrialCanvas == null)
                return;
            SetText(_titleText, _onlineRaceSessionActive ? GetOnlineRaceTitle() : "Time Trial");
            SetText(_timerText, FormatMonospacedTime(_raceTimer));
            SetText(_lapLabelText, string.Empty);
            SetText(_lapValueText, LapValuePrefix + FormatMonospacedLapCounter(Mathf.Min(_completedLaps + 1, _totalLaps), _totalLaps));
            var visibleLapCount = _lapTimes.Count + (!_finished && _lapTimes.Count < _totalLaps ? 1 : 0);
            var firstVisibleLapIndex = Mathf.Max(0, visibleLapCount - 3);
            for (var index = 0; index < MaximumTotalLaps; index++)
            {
                var lapIndex = firstVisibleLapIndex + index;
                var hasLap = index < 3 && lapIndex < _totalLaps && lapIndex < visibleLapCount;
                SetText(_splitLabelTexts[index], string.Empty);
                if (hasLap)
                    SetLapSplitText(_splitTimeTexts[index], lapIndex + 1, lapIndex < _lapTimes.Count ? _lapTimes[lapIndex] : _raceTimer - _lapStartTime);
                else
                    SetText(_splitTimeTexts[index], string.Empty);
            }

            SetTextFont(_centerText, GetPlasticFont());
            if (_countdownTimer > 0f)
            {
                SetTextFontSize(_centerText, 64.75f * CountdownBaseScale);
                SetText(_centerText, Mathf.CeilToInt(_countdownTimer).ToString());
                ApplyCountdownPresentation(false);
            }
            else if (_goTimer > 0f)
            {
                SetTextFontSize(_centerText, 64.75f * GoBaseScale);
                SetText(_centerText, "GO!!");
                ApplyCountdownPresentation(true);
            }
            else if (_finished)
            {
                SetTextFontSize(_centerText, 64.75f);
                SetText(_centerText, "FINISH!");
                ResetCenterTextPresentation();
            }
            else
            {
                SetText(_centerText, string.Empty);
                ResetCenterTextPresentation();
            }

            var debugTrackProgressVisible = CarSpeedometerHud.Instance != null && CarSpeedometerHud.Instance.DebugTrackProgress;
            var showGhostBlockedMessage = !_onlineRaceSessionActive && _ghostSaveBlocked && !debugTrackProgressVisible;
            if (showGhostBlockedMessage)
            {
                SetText(_ghostBlockedText, "Ghost Data Cannot Be Saved");
                MoveTextY(_ghostBlockedText, GhostBlockedMessageY - RevlineAchievementNotification.TopOffset - (_raceFinishText != null && _raceFinishText.gameObject.activeInHierarchy ? CenterMessageStep : 0f));
            }
            SetTextVisible(_ghostBlockedText, showGhostBlockedMessage);

            if (_onlineRaceSessionActive || CarController.Config == null || !CarController.Config.TimeTrialLapDifference)
            {
                _lapDifferencePending = false;
                SetTextVisible(_lapDifferenceText, false);
            }
            UpdateRacePositionUi();
        }

        private void ShowLapDifference(int lapIndex)
        {
            if (lapIndex < 0 || lapIndex >= _ghostCumulativeLapSplits.Count || CarController.Config == null || !CarController.Config.TimeTrialLapDifference)
                return;

            var difference = _raceTimer - _ghostCumulativeLapSplits[lapIndex];
            SetText(_lapDifferenceText, FormatSignedDifference(difference));
            if (difference <= 0f)
                ApplyGradient(_lapDifferenceText, "#70ff70", "#10b030");
            else
                ApplyGradient(_lapDifferenceText, "#ff7070", "#c01010");
            _lapDifferencePending = true;
        }

        private void PrepareGhostLapSplits(RevlineGhost ghost)
        {
            _ghostCumulativeLapSplits.Clear();
            if (ghost == null)
                return;

            if (ghost.LapTimes.Count > 0)
            {
                var cumulative = 0f;
                for (var index = 0; index < ghost.LapTimes.Count && index < _totalLaps; index++)
                {
                    cumulative += Mathf.Max(0f, ghost.LapTimes[index]);
                    _ghostCumulativeLapSplits.Add(cumulative);
                }
                if (_ghostCumulativeLapSplits.Count >= _totalLaps)
                    return;
                _ghostCumulativeLapSplits.Clear();
            }

            InferLegacyGhostLapSplits(ghost);
        }

        private void InferLegacyGhostLapSplits(RevlineGhost ghost)
        {
            if (ghost == null || ghost.Frames.Count == 0 || _checkpointCount < 2 || _checkpointColliders.Count < _checkpointCount)
                return;

            var fixedDelta = Mathf.Max(0.001f, Time.fixedDeltaTime);
            var raceStartFrame = Mathf.RoundToInt(CountdownDuration / fixedDelta);
            var expectedCheckpoint = 1;
            for (var frameIndex = Mathf.Clamp(raceStartFrame, 0, ghost.Frames.Count - 1); frameIndex < ghost.Frames.Count && _ghostCumulativeLapSplits.Count < _totalLaps; frameIndex++)
            {
                var collider = _checkpointColliders[expectedCheckpoint];
                var bounds = collider.bounds;
                if (bounds.SqrDistance(ghost.Frames[frameIndex].Position) > 2.25f)
                    continue;

                if (expectedCheckpoint == 0)
                {
                    var split = Mathf.Max(0f, frameIndex * fixedDelta - CountdownDuration);
                    _ghostCumulativeLapSplits.Add(split);
                }
                expectedCheckpoint = (expectedCheckpoint + 1) % _checkpointCount;
            }
        }

        private static string FormatSignedDifference(float difference)
        {
            var sign = difference > 0.0005f ? "+" : difference < -0.0005f ? "-" : "+";
            var time = Mathf.Clamp(Mathf.Abs(difference), 0f, MaximumTime);
            var minutes = Mathf.FloorToInt(time / 60f);
            var seconds = Mathf.FloorToInt(time) % 60;
            var hundredths = Mathf.FloorToInt((time - Mathf.Floor(time)) * 100f);
            return "<mspace=0.72em>" + sign + "</mspace><space=0.06em><mspace=1.07em>" + minutes.ToString("00") + "</mspace><space=0.06em><mspace=0.40em>:</mspace><space=0.06em><mspace=1.07em>" + seconds.ToString("00") + "</mspace><space=0.06em><mspace=0.40em>:</mspace><space=0.06em><mspace=1.07em>" + hundredths.ToString("00") + "</mspace>";
        }

        private void SetText(TextMeshProUGUI text, string value)
        {
            if (text == null)
                return;
            text.text = value;
        }

        private void SetLapSplitText(TextMeshProUGUI text, int lapNumber, float lapTime)
        {
            if (text == null)
                return;
            var value = "<cspace=3>Lap</cspace><space=0.64em>" + FormatMonospacedLapNumber(lapNumber) + "<space=0.12em>:<space=0.46em>" + FormatMonospacedTime(lapTime);
            if (text.text != value)
                SetText(text, value);
            ApplyLapSplitGradient(text);
        }

        private static void ApplyLapSplitGradient(TextMeshProUGUI text)
        {
            if (text == null)
                return;
            if (!ColorUtility.TryParseHtmlString("#dd0000", out var lapTop))
                lapTop = Color.red;
            if (!ColorUtility.TryParseHtmlString("#9f0000", out var lapBottom))
                lapBottom = lapTop;
            if (!ColorUtility.TryParseHtmlString("#c7c7ff", out var timeTop))
                timeTop = Color.white;
            if (!ColorUtility.TryParseHtmlString("#9292d6", out var timeBottom))
                timeBottom = timeTop;

            text.enableVertexGradient = false;
            text.color = Color.white;
            text.ForceMeshUpdate();
            var textInfo = text.textInfo;
            var visibleIndex = 0;
            for (var index = 0; index < textInfo.characterCount; index++)
            {
                var character = textInfo.characterInfo[index];
                if (!character.isVisible)
                    continue;
                var lapColor = visibleIndex < 5;
                var top = (Color32)(lapColor ? lapTop : timeTop);
                var bottom = (Color32)(lapColor ? lapBottom : timeBottom);
                var colors = textInfo.meshInfo[character.materialReferenceIndex].colors32;
                var vertexIndex = character.vertexIndex;
                colors[vertexIndex] = bottom;
                colors[vertexIndex + 1] = top;
                colors[vertexIndex + 2] = top;
                colors[vertexIndex + 3] = bottom;
                visibleIndex++;
            }
            text.UpdateVertexData(TMP_VertexDataUpdateFlags.Colors32);
        }

        private static string FormatMonospacedTime(float time)
        {
            var parts = FormatTime(time).Split(':');
            if (parts.Length != 3)
                return FormatTime(time);
            return "<mspace=1.07em>" + parts[0] + "</mspace><space=0.06em><mspace=0.40em>:</mspace><space=0.06em><mspace=1.07em>" + parts[1] + "</mspace><space=0.06em><mspace=0.40em>:</mspace><space=0.06em><mspace=1.07em>" + parts[2] + "</mspace>";
        }

        private static string FormatMonospacedLapNumber(int lapNumber)
        {
            return "<mspace=0.76em>" + lapNumber + "</mspace>";
        }

        private static string FormatMonospacedLapCounter(int currentLap, int totalLaps)
        {
            return FormatMonospacedLapNumber(currentLap) + "<space=0.22em>/<space=0.22em>" + FormatMonospacedLapNumber(totalLaps);
        }

        private static string FormatTime(float time)
        {
            time = Mathf.Clamp(time, 0f, MaximumTime);
            var minutes = Mathf.FloorToInt(time / 60f);
            var seconds = Mathf.FloorToInt(time) % 60;
            var hundredths = Mathf.FloorToInt((time - Mathf.Floor(time)) * 100f);
            return minutes + ":" + seconds.ToString("00") + ":" + hundredths.ToString("00");
        }

        // Race Position UI
        private void UpdateRacePositionUi()
        {
            if (_racePositionText == null)
                return;
            var manager = OnlineRaceManager.Instance;
            var visible = _onlineRaceSessionActive && manager != null && manager.RaceActive;
            if (!visible)
            {
                _racePositionDisplayed = -1;
                _racePositionPending = -1;
                _racePositionPulseTimer = 0f;
                _racePositionChangeDelayTimer = 0f;
                SetTextScaleAndAlpha(_racePositionText, 1f, 1f);
                SetTextVisible(_racePositionText, false);
                return;
            }

            var currentPosition = DebugUIPlacement ? _debugUiPlacementValue : manager.CurrentRacePosition;
            if (_racePositionDisplayed < 0)
            {
                _racePositionDisplayed = currentPosition;
                SetText(_racePositionText, FormatRacePosition(currentPosition));
                ApplyRacePositionGradient(currentPosition);
                SetTextScaleAndAlpha(_racePositionText, 1f, 1f);
            }
            else if (_racePositionPulseTimer <= 0f)
            {
                if (currentPosition == _racePositionDisplayed)
                {
                    _racePositionPending = -1;
                    _racePositionChangeDelayTimer = 0f;
                }
                else if (currentPosition != _racePositionPending)
                {
                    _racePositionPending = currentPosition;
                    _racePositionChangeDelayTimer = RacePositionChangeDelay;
                }
                else
                {
                    _racePositionChangeDelayTimer = Mathf.Max(0f, _racePositionChangeDelayTimer - Time.unscaledDeltaTime);
                    if (_racePositionChangeDelayTimer <= 0f)
                        _racePositionPulseTimer = RacePositionPulseDuration;
                }
            }

            if (_racePositionPulseTimer > 0f)
            {
                _racePositionPulseTimer = Mathf.Max(0f, _racePositionPulseTimer - Time.unscaledDeltaTime);
                var t = 1f - (_racePositionPulseTimer / RacePositionPulseDuration);
                float scale;
                if (t < 0.30f)
                {
                    scale = Mathf.Lerp(1f, 1.10f, t / 0.30f);
                }
                else if (t < 0.55f)
                {
                    scale = Mathf.Lerp(1.10f, 0.88f, (t - 0.30f) / 0.25f);
                }
                else
                {
                    if (_racePositionPending >= 0 && _racePositionDisplayed != _racePositionPending)
                    {
                        _racePositionDisplayed = _racePositionPending;
                        SetText(_racePositionText, FormatRacePosition(_racePositionDisplayed));
                        ApplyRacePositionGradient(_racePositionDisplayed);
                    }
                    if (t < 0.80f)
                        scale = Mathf.Lerp(0.88f, 1.08f, (t - 0.55f) / 0.25f);
                    else
                        scale = Mathf.Lerp(1.08f, 1f, (t - 0.80f) / 0.20f);
                }
                SetTextScaleAndAlpha(_racePositionText, scale, 1f);

                if (_racePositionPulseTimer <= 0f)
                {
                    if (_racePositionPending >= 0)
                    {
                        _racePositionDisplayed = _racePositionPending;
                        SetText(_racePositionText, FormatRacePosition(_racePositionDisplayed));
                        ApplyRacePositionGradient(_racePositionDisplayed);
                    }
                    _racePositionPending = -1;
                    _racePositionChangeDelayTimer = 0f;
                    SetTextScaleAndAlpha(_racePositionText, 1f, 1f);
                }
            }

            SetTextVisible(_racePositionText, !CarController.IsPhoneOut());
        }
    }
}
