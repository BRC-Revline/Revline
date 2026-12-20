using Reptile;
using Revline.AllCityNetwork;
using Revline.Common;
using Revline.Plugin.Ghost;
using System.Collections.Generic;
using System.Text;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using Utility = Revline.AllCityNetwork.Utility;

namespace Revline.Plugin
{
    internal sealed partial class RacerPortraitHud : MonoBehaviour
    {
        private void CreateUi()
        {
            CreateUiShell();
            CreateBoostCounter();
            
            for (var index = 0; index < PortraitCount; index++) // all 8 slots must exist or else racers outside the top 4 get no portrait
            {
                if (_slots[index] == null)
                    _slots[index] = CreateSlot(_canvas.transform, index);
            }
        }

        private void CreateUiShell()
        {
            if (_canvas != null)
                return;

            if (!_stagingLightCreated)
            {
                CreateStagingLight();
                _stagingLightCreated = true;
            }

            var canvasObject = new GameObject("Revline Racer Portraits", typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler));
            canvasObject.transform.SetParent(transform, false);
            _canvas = canvasObject.GetComponent<Canvas>();
            _canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            _canvas.sortingOrder = 452;
            var scaler = canvasObject.GetComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920f, 1080f);
            scaler.matchWidthOrHeight = 0.5f;
        }

        // rank ui lighting to prevent differences across tracks/ambient triggers
        private void CreateStagingLight()
        {
            var lightObject = new GameObject("Revline Racer Portrait Sun");
            lightObject.transform.SetParent(transform, false);
            lightObject.transform.position = StagingOrigin + Vector3.up * 50f;
            lightObject.transform.rotation = Quaternion.LookRotation(StagingLightDirection, Vector3.up);
            var light = lightObject.AddComponent<Light>();
            light.type = LightType.Directional;
            light.color = Color.white;
            light.intensity = 1f;
            light.shadows = LightShadows.None;
            light.cullingMask = 1 << StagingLayer;
        }

        private static void SetLayerRecursively(GameObject root, int layer)
        {
            root.layer = layer;
            var children = root.GetComponentsInChildren<Transform>(true);
            for (var index = 0; index < children.Length; index++)
                children[index].gameObject.layer = layer;
        }

        // back of rank ui plate
        private static Texture2D GetPortraitPlateTexture()
        {
            if (_portraitPlateTexture != null)
                return _portraitPlateTexture;

            const int size = 256;
            var texture = new Texture2D(size, size, TextureFormat.RGBA32, false)
            {
                name = "Revline Portrait Plate",
                filterMode = FilterMode.Bilinear,
                wrapMode = TextureWrapMode.Clamp
            };
            var pixels = new Color32[size * size];
            for (var y = 0; y < size; y++)
            {
                for (var x = 0; x < size; x++)
                {
                    var edgeDistance = Mathf.Min(Mathf.Min(x, size - 1 - x), Mathf.Min(y, size - 1 - y));
                    var alpha = (byte)Mathf.RoundToInt(Mathf.Clamp01(edgeDistance / 2f) * 255f);
                    pixels[(y * size) + x] = new Color32(255, 255, 255, alpha);
                }
            }
            texture.SetPixels32(pixels);
            texture.Apply(false, true);
            _portraitPlateTexture = texture;
            return texture;
        }

        private PortraitSlot CreateSlot(Transform canvasTransform, int index)
        {
            var slot = new PortraitSlot();
            slot.StagingIndex = index;
            var font = TimeTrialManager.GetPlasticFont();
            var rankFont = TimeTrialManager.GetPlasticFont();
            var spriteAsset = Utility.GetBadgeSpriteAsset();
            var useSprayIcons = CarController.Config != null && CarController.Config.UseSprayIcons;

            if (!useSprayIcons)
            {
                var texture = new RenderTexture(PortraitTextureSize, PortraitTextureSize, 16, RenderTextureFormat.ARGB32)
                {
                    name = "Revline Portrait RT " + index
                };
                texture.Create();
                slot.Texture = texture;

                var cameraObject = new GameObject("Revline Portrait Camera " + index);
                cameraObject.transform.SetParent(transform, false);
                var camera = cameraObject.AddComponent<Camera>();
                camera.targetTexture = texture;
                camera.fieldOfView = PortraitCameraFieldOfView;
                camera.nearClipPlane = 0.05f;
                camera.farClipPlane = 3f;
                camera.clearFlags = CameraClearFlags.SolidColor;
                camera.backgroundColor = new Color(0f, 0f, 0f, 0f);
                camera.useOcclusionCulling = false;
                camera.enabled = false;
                slot.Camera = camera;
            }

            var y = PortraitTopMargin - (index * (PortraitSlotSize + PortraitNameGap + PortraitNameBoxHeight + PortraitSlotSpacing));

            var root = new GameObject("Portrait Slot " + index, typeof(RectTransform));
            root.transform.SetParent(transform, false);
            var rootRect = root.GetComponent<RectTransform>();
            rootRect.anchorMin = new Vector2(0f, 1f);
            rootRect.anchorMax = new Vector2(0f, 1f);
            rootRect.pivot = new Vector2(0f, 1f);
            rootRect.anchoredPosition = new Vector2(PortraitLeftMargin, y);
            rootRect.sizeDelta = new Vector2(PortraitSlotSize, PortraitSlotSize + PortraitNameGap + PortraitNameBoxHeight);
            slot.Root = root;
            slot.RootRect = rootRect;

            if (!useSprayIcons)
            {
                var plateShadowObject = new GameObject("Portrait Color Plate Shadow", typeof(RectTransform), typeof(RawImage));
                plateShadowObject.transform.SetParent(root.transform, false);
                var plateShadowRect = plateShadowObject.GetComponent<RectTransform>();
                plateShadowRect.anchorMin = new Vector2(0f, 1f);
                plateShadowRect.anchorMax = new Vector2(0f, 1f);
                plateShadowRect.pivot = new Vector2(0.5f, 0.5f);
                plateShadowRect.anchoredPosition = new Vector2(PortraitSlotSize * 0.5f, -PortraitSlotSize * 0.5f) + PortraitPlateShadowOffset;
                plateShadowRect.sizeDelta = new Vector2(PortraitColorPlateSize + 2f, PortraitColorPlateSize + 2f);
                plateShadowRect.localRotation = Quaternion.Euler(0f, 0f, PortraitSlotAngles[index % VisiblePortraitCount]);
                var plateShadowImage = plateShadowObject.GetComponent<RawImage>();
                plateShadowImage.texture = GetPortraitPlateTexture();
                plateShadowImage.material = CarSpeedometerHud.GetPlateShadowMaterial();
                plateShadowImage.color = Color.black;
                plateShadowImage.raycastTarget = false;

                var plateObject = new GameObject("Portrait Color Plate", typeof(RectTransform), typeof(RawImage));
                plateObject.transform.SetParent(root.transform, false);
                var plateRect = plateObject.GetComponent<RectTransform>();
                plateRect.anchorMin = new Vector2(0f, 1f);
                plateRect.anchorMax = new Vector2(0f, 1f);
                plateRect.pivot = new Vector2(0.5f, 0.5f);
                plateRect.anchoredPosition = new Vector2(PortraitSlotSize * 0.5f, -PortraitSlotSize * 0.5f);
                plateRect.sizeDelta = new Vector2(PortraitColorPlateSize, PortraitColorPlateSize);
                plateRect.localRotation = Quaternion.Euler(0f, 0f, PortraitSlotAngles[index % VisiblePortraitCount]);
                var plateImage = plateObject.GetComponent<RawImage>();
                plateImage.texture = GetPortraitPlateTexture();
                plateImage.color = PortraitPlayerColors[0];
                plateImage.raycastTarget = false;
                slot.ColorPlateImage = plateImage;
            }

            var imageShadowObject = new GameObject("Portrait Image Shadow", typeof(RectTransform), typeof(RawImage));
            imageShadowObject.transform.SetParent(root.transform, false);
            var imageShadowRect = imageShadowObject.GetComponent<RectTransform>();
            imageShadowRect.anchorMin = new Vector2(0f, 1f);
            imageShadowRect.anchorMax = new Vector2(0f, 1f);
            imageShadowRect.pivot = new Vector2(0f, 1f);
            imageShadowRect.anchoredPosition = PortraitShadowOffset;
            imageShadowRect.sizeDelta = new Vector2(PortraitSlotSize, PortraitSlotSize);
            var imageShadow = imageShadowObject.GetComponent<RawImage>();
            imageShadow.color = Color.black;
            if (!useSprayIcons)
                imageShadow.texture = slot.Texture;
            slot.ImageShadow = imageShadow;

            var imageObject = new GameObject("Portrait Image", typeof(RectTransform), typeof(RawImage));
            imageObject.transform.SetParent(root.transform, false);
            var imageRect = imageObject.GetComponent<RectTransform>();
            imageRect.anchorMin = new Vector2(0f, 1f);
            imageRect.anchorMax = new Vector2(0f, 1f);
            imageRect.pivot = new Vector2(0f, 1f);
            imageRect.anchoredPosition = Vector2.zero;
            imageRect.sizeDelta = new Vector2(PortraitSlotSize, PortraitSlotSize);
            var rawImage = imageObject.GetComponent<RawImage>();
            if (!useSprayIcons)
                rawImage.texture = slot.Texture;
            slot.Image = rawImage;

            var rankPosition = new Vector2(PortraitNameLeftOffset, -4f);
            var rankSize = new Vector2(120f, 80f);
            var rankObject = new GameObject("Portrait Rank", typeof(RectTransform));
            rankObject.transform.SetParent(root.transform, false);
            var rankRect = rankObject.GetComponent<RectTransform>();
            rankRect.anchorMin = new Vector2(0f, 1f);
            rankRect.anchorMax = new Vector2(0f, 1f);
            rankRect.pivot = new Vector2(0f, 1f);
            rankRect.anchoredPosition = rankPosition;
            rankRect.sizeDelta = rankSize;
            var rankText = rankObject.AddComponent<RevlineOutlinedText>();
            if (rankFont != null)
                rankText.font = rankFont;
            rankText.fontSize = 32.5f;
            rankText.alignment = TextAlignmentOptions.TopLeft;
            rankText.verticalAlignment = VerticalAlignmentOptions.Top;
            rankText.margin = Vector4.zero;
            rankText.enableVertexGradient = true;
            rankText.colorGradient = new VertexGradient(
                new Color32(0xff, 0xe3, 0x6a, 0xff),
                new Color32(0xff, 0xe3, 0x6a, 0xff),
                new Color32(0xd9, 0x9a, 0x00, 0xff),
                new Color32(0xd9, 0x9a, 0x00, 0xff));
            rankText.SetOutline(2.5f, PortraitRankShadowOffset);
            RevlineTextOutline.RegisterMaterial(PortraitRankSuffixMaterialName, rankText, 0.65f, 2.5f, PortraitRankShadowOffset);
            slot.RankText = rankText;

            var namePosition = new Vector2(PortraitNameLeftOffset, -(PortraitSlotSize + PortraitNameGap));
            var nameObject = new GameObject("Portrait Name", typeof(RectTransform));
            nameObject.transform.SetParent(root.transform, false);
            var nameRect = nameObject.GetComponent<RectTransform>();
            nameRect.anchorMin = new Vector2(0f, 1f);
            nameRect.anchorMax = new Vector2(0f, 1f);
            nameRect.pivot = new Vector2(0f, 1f);
            nameRect.anchoredPosition = namePosition;
            nameRect.sizeDelta = new Vector2(PortraitNameWidth, PortraitNameBoxHeight);
            slot.NameRect = nameRect;
            var nameText = nameObject.AddComponent<RevlineOutlinedText>();
            if (font != null)
                nameText.font = font;
            if (spriteAsset != null)
                nameText.spriteAsset = spriteAsset;
            nameText.richText = true;
            nameText.fontSize = 18.5f;
            nameText.alignment = TextAlignmentOptions.TopLeft;
            nameText.characterSpacing = 2f;
            nameText.verticalAlignment = VerticalAlignmentOptions.Top;
            nameText.margin = Vector4.zero;
            nameText.enableWordWrapping = false;
            nameText.overflowMode = TextOverflowModes.Overflow;
            nameText.color = Color.white;
            nameText.SetOutline(2f, PortraitTextShadowOffset);
            slot.NameText = nameText;

            root.SetActive(false);
            root.transform.SetParent(canvasTransform, false);
            return slot;
        }

        private void OnDestroy()
        {
            NetworkController.PlayerCarVisualImpact -= OnPlayerCarVisualImpact;
            DrivableCar.OnDamageAnimationStarted -= OnLocalDamageAnimationStarted;
            DrivableCar.OnDeathPlaneTriggered -= OnLocalDeathPlaneTriggered;
            RevlineRaceEvents.RaceStarted -= OnRaceStarted;
            RevlineRaceEvents.CountdownStarted -= OnCountdownStarted;
            CarController.OnPlayerEnteredCar -= OnPlayerEnteredCar;
            for (var index = 0; index < PortraitCount; index++)
            {
                var slot = _slots[index];
                if (slot == null)
                    continue;
                RestoreFlash(slot);
                if (slot.Clone != null)
                    Destroy(slot.Clone);
                if (slot.Camera != null)
                    Destroy(slot.Camera.gameObject);
                if (slot.Texture != null)
                {
                    slot.Texture.Release();
                    Destroy(slot.Texture);
                }
                if (slot.ColorPlateMaterial != null)
                    Destroy(slot.ColorPlateMaterial);
            }
            CleanupBoostHud();
        }


    }

}