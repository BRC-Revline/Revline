using CommonAPI;
using CommonAPI.Phone;
using CommonAPI.UI;
using Revline.Common;
using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using UnityEngine;
using UnityEngine.UI;

namespace Revline.Plugin
{
    public class RevlineEngineTypeApp : CustomApp
    {
        private const float EngineIconSize = 100f;
        private const float EngineIconDistance = EngineIconSize + 5f;
        private static readonly Dictionary<EngineType, Sprite> EngineIconSprites = new Dictionary<EngineType, Sprite>();
        private static bool _engineIconsLoaded;

        public override bool Available => false;

        public override void OnAppEnable()
        {
            base.OnAppEnable();
            CarCamera.ForceLookBehind = true;
        }

        public override void OnAppDisable()
        {
            base.OnAppDisable();
            CarCamera.ForceLookBehind = false;
        }

        public override void OnAppInit()
        {
            base.OnAppInit();
            CreateIconlessTitleBar("Engine Type");
            ScrollView = PhoneScrollView.Create(this);
            LoadEngineIcons();
            AddEngineType(EngineType.Speed);
            AddEngineType(EngineType.Acceleration);
            AddEngineType(EngineType.Balanced);
            AddEngineType(EngineType.Turning);
            AddEngineType(EngineType.Drift);
            // AddEngineType(EngineType.Fusion);
        }

        private void AddEngineType(EngineType engineType)
        {
            var button = PhoneUIUtility.CreateSimpleButton(GetLabel(engineType));
            button.OnConfirm += () =>
            {
                var changed = PlayerData.Instance.EngineType != engineType;
                PlayerData.Instance.EngineType = engineType;
                PlayerData.Instance.Save();
                if (changed)
                    RevlineChallenges.Complete(RevlineChallenges.EngineSwap);
                var controller = CarController.Instance;
                if (controller != null && controller.CurrentCar != null)
                    controller.CurrentCar.RefreshEngineTuning();
                RefreshLabels();
            };
            ApplyEngineIcon(button, engineType);
            ScrollView.AddButton(button);
        }

        internal static string GetColoredEngineName(EngineType engineType)
        {
            string color;
            switch (engineType)
            {
                case EngineType.Speed: color = "#ff6a5a"; break;
                case EngineType.Acceleration: color = "#ffb347"; break;
                case EngineType.Drift: color = "#fff36a"; break;
                case EngineType.Balanced: color = "#70ff70"; break;
                case EngineType.Turning: color = "#7fd8ff"; break;
                default: color = "#ffffff"; break;
            }
            return "<color=" + color + ">" + engineType + "</color>";
        }

        private string GetLabel(EngineType engineType)
        {
            var label = GetColoredEngineName(engineType);
            return PlayerData.Instance.EngineType == engineType ? label + " <color=green>[ON]</color>" : label;
        }

        private void RefreshLabels()
        {
            ScrollView.RemoveAllButtons();
            AddEngineType(EngineType.Speed);
            AddEngineType(EngineType.Acceleration);
            AddEngineType(EngineType.Balanced);
            AddEngineType(EngineType.Turning);
            AddEngineType(EngineType.Drift);
            // AddEngineType(EngineType.Fusion);
        }

        private static void LoadEngineIcons()
        {
            if (_engineIconsLoaded)
                return;

            _engineIconsLoaded = true;
            LoadEngineIcon(EngineType.Speed, "speed.png");
            LoadEngineIcon(EngineType.Acceleration, "acceleration.png");
            LoadEngineIcon(EngineType.Balanced, "balanced.png");
            LoadEngineIcon(EngineType.Turning, "turning.png");
            LoadEngineIcon(EngineType.Drift, "drift.png");
        }

        private static void LoadEngineIcon(EngineType engineType, string fileName)
        {
            var texture = RevlineItemAssets.GetEngineTexture(fileName);
            if (texture == null)
                return;

            var sprite = TextureUtility.CreateSpriteFromTexture(texture);
            if (sprite != null)
                EngineIconSprites[engineType] = sprite;
        }

        private static void ApplyEngineIcon(SimplePhoneButton button, EngineType engineType)
        {
            if (button == null || !EngineIconSprites.TryGetValue(engineType, out var sprite) || sprite == null)
                return;

            var icon = new GameObject("Engine Icon");
            var image = icon.AddComponent<Image>();
            icon.RectTransform().sizeDelta = new Vector2(EngineIconSize, EngineIconSize);
            image.sprite = sprite;
            image.preserveAspect = true;
            image.raycastTarget = false;

            button.Label.transform.localPosition += new Vector3(EngineIconDistance, 0f, 0f);
            button.Label.gameObject.RectTransform().sizeDelta -= new Vector2(EngineIconDistance, 0f);
            icon.transform.SetParent(button.Label.gameObject.transform, false);
            icon.RectTransform().localPosition -= new Vector3(EngineIconDistance + 350f, 0f, 0f);
        }
    }
}
