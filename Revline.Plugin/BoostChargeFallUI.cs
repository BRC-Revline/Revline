using Reptile;
using Revline.Common;
using UnityEngine;
using UnityEngine.UI;

namespace Revline.Plugin
{
    internal sealed partial class RacerPortraitHud : MonoBehaviour
    {
        private const float BoostLossFlyBaseDuration = 0.65f;
        private const float BoostLossFlyMinSpeedMultiplier = 0.92f;
        private const float BoostLossFlyMaxSpeedMultiplier = 1.08f;
        private const float BoostLossFlyMinSpinSpeed = 1000f;
        private const float BoostLossFlyMaxSpinSpeed = 1160f;
        private const float BoostLossFlyStartSize = 121.8f;
        private const float BoostLossFlyEndSize = 105f;

        private void OnLocalDamageAnimationStarted(DrivableCar car, byte damageState, float spinDirection)
        {
            LoseBoostChargesFromDamage();
        }

        private void OnLocalDeathPlaneTriggered(DrivableCar car)
        {
            LoseBoostChargesFromDamage();
        }

        private void LoseBoostChargesFromDamage()
        {
            if (!CarController.OnlineRaceActive)
                return;
            PlayBoostChargeLossAnimation(Mathf.Min(3, _boostCounterValue));
            AddBoostCharges(-3);
        }

        private void PlayBoostChargeLossAnimation(int amount)
        {
            if (amount <= 0)
                return;
            CreateUiShell();
            CreateBoostCounter();
            CreatePickupAnimationCanvas();
            StartCoroutine(BoostChargeLossAnimation(amount));
        }

        private System.Collections.IEnumerator BoostChargeLossAnimation(int amount)
        {
            if (_pickupAnimationCanvas == null || _boostCounterImage == null || IsBoostAnimationPaused())
                yield break;

            var canvasRect = _pickupAnimationCanvas.transform as RectTransform;
            if (canvasRect == null)
                yield break;

            var startScreen = RectTransformUtility.WorldToScreenPoint(null, _boostCounterImage.rectTransform.TransformPoint(_boostCounterImage.rectTransform.rect.center));
            Vector2 start;
            if (!RectTransformUtility.ScreenPointToLocalPointInRectangle(canvasRect, startScreen, null, out start))
                yield break;

            CreateBoostCounterModels();
            if (_boostCounterRegularModel == null)
                yield break;

            var flyTexture = new RenderTexture(BoostCounterTextureSize, BoostCounterTextureSize, 16, RenderTextureFormat.ARGB32)
            {
                name = "Revline Boost Loss Fly RT"
            };
            flyTexture.Create();

            var stagingPosition = GetBoostCounterStagingPosition(Pickup.PickUpType.BOOST_CHARGE);
            var cameraObject = new GameObject("Revline Boost Loss Fly Camera");
            cameraObject.transform.SetParent(transform, false);
            var flyCamera = cameraObject.AddComponent<Camera>();
            flyCamera.targetTexture = flyTexture;
            flyCamera.fieldOfView = 28f;
            flyCamera.clearFlags = CameraClearFlags.SolidColor;
            flyCamera.backgroundColor = new Color(0f, 0f, 0f, 0f);
            flyCamera.cullingMask = 1 << StagingLayer;
            flyCamera.enabled = false;
            FrameBoostPickupModel(flyCamera, _boostCounterRegularModel, stagingPosition);
            flyCamera.Render();

            var count = Mathf.Clamp(amount, 1, 3);
            var rects = new RectTransform[count];
            var images = new RawImage[count];
            var pickupObjects = new GameObject[count];
            var endPositions = new Vector2[count];
            var durations = new float[count];
            var spinSpeeds = new float[count];
            var baseHorizontalOffsets = new[] { -175f, 0f, 175f };
            var sourceStart = (3 - count) / 2;
            var halfSize = BoostLossFlyEndSize * 0.5f;
            var offscreenY = canvasRect.rect.yMin - halfSize - 18f;
            var maxDuration = 0f;

            for (var index = 0; index < count; index++)
            {
                var pickupObject = new GameObject("Revline Boost Loss Fly " + index, typeof(RectTransform), typeof(CanvasRenderer), typeof(RawImage));
                pickupObjects[index] = pickupObject;
                pickupObject.transform.SetParent(_pickupAnimationCanvas.transform, false);
                pickupObject.transform.SetAsFirstSibling();
                var image = pickupObject.GetComponent<RawImage>();
                image.texture = flyTexture;
                image.raycastTarget = false;
                images[index] = image;

                var rect = pickupObject.GetComponent<RectTransform>();
                rect.anchorMin = new Vector2(0.5f, 0.5f);
                rect.anchorMax = new Vector2(0.5f, 0.5f);
                rect.pivot = new Vector2(0.5f, 0.5f);
                rect.anchoredPosition = start;
                rect.sizeDelta = new Vector2(BoostLossFlyStartSize, BoostLossFlyStartSize);
                rects[index] = rect;

                var trajectoryIndex = sourceStart + index;
                var horizontalOffset = baseHorizontalOffsets[trajectoryIndex] + Random.Range(-45f, 45f);
                var endX = Mathf.Clamp(start.x + horizontalOffset, canvasRect.rect.xMin - halfSize, canvasRect.rect.xMax + halfSize);
                endPositions[index] = new Vector2(endX, offscreenY - Random.Range(0f, 28f));
                var fallSpeedMultiplier = Random.Range(BoostLossFlyMinSpeedMultiplier, BoostLossFlyMaxSpeedMultiplier);
                durations[index] = BoostLossFlyBaseDuration / fallSpeedMultiplier;
                maxDuration = Mathf.Max(maxDuration, durations[index]);
                var spinDirection = Random.value < 0.5f ? -1f : 1f;
                spinSpeeds[index] = spinDirection * Random.Range(BoostLossFlyMinSpinSpeed, BoostLossFlyMaxSpinSpeed);
            }

            var elapsed = 0f;
            while (elapsed < maxDuration)
            {
                if (IsBoostAnimationPaused())
                {
                    DestroyBoostAnimationResources(cameraObject, flyTexture, pickupObjects);
                    yield break;
                }
                elapsed += Time.unscaledDeltaTime;
                flyCamera.Render();

                for (var index = 0; index < count; index++)
                {
                    var t = Mathf.Clamp01(elapsed / durations[index]);
                    var horizontalT = 1f - Mathf.Pow(1f - t, 1.2f);
                    var fallT = t * t;
                    rects[index].anchoredPosition = new Vector2(
                        Mathf.Lerp(start.x, endPositions[index].x, horizontalT),
                        Mathf.Lerp(start.y, endPositions[index].y, fallT));
                    var size = Mathf.Lerp(BoostLossFlyStartSize, BoostLossFlyEndSize, t);
                    rects[index].sizeDelta = new Vector2(size, size);
                    rects[index].localRotation = Quaternion.Euler(0f, 0f, spinSpeeds[index] * elapsed);
                    images[index].color = Color.white;
                }
                yield return null;
            }

            for (var index = 0; index < count; index++)
            {
                rects[index].anchoredPosition = endPositions[index];
                rects[index].sizeDelta = new Vector2(BoostLossFlyEndSize, BoostLossFlyEndSize);
                rects[index].localRotation = Quaternion.Euler(0f, 0f, spinSpeeds[index] * durations[index]);
                images[index].color = Color.white;
            }

            var fadeElapsed = 0f;
            const float fadeDuration = 0.08f;
            while (fadeElapsed < fadeDuration)
            {
                if (IsBoostAnimationPaused())
                {
                    DestroyBoostAnimationResources(cameraObject, flyTexture, pickupObjects);
                    yield break;
                }
                fadeElapsed += Time.unscaledDeltaTime;
                var alpha = 1f - Mathf.Clamp01(fadeElapsed / fadeDuration);
                for (var index = 0; index < count; index++)
                    images[index].color = new Color(1f, 1f, 1f, alpha);
                yield return null;
            }

            DestroyBoostAnimationResources(cameraObject, flyTexture, pickupObjects);
        }
    }
}
