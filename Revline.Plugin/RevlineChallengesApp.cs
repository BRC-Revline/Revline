using CommonAPI;
using CommonAPI.Phone;
using CommonAPI.UI;
using Revline.Common;
using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace Revline.Plugin
{
    public class RevlineChallengesApp : CustomApp
    {
        private const float ChallengeIconSize = 100f;
        private const float ChallengeIconDistance = ChallengeIconSize + 5f;
        private const float ChallengeFontSize = 50f;
        private const float RewardFontSize = 26f;
        private const float RewardOffsetY = -36f;
        private const float TitleFontSize = 76f;
        private const float HeaderFontSize = 50f;
        private readonly List<TextMeshProUGUI> _labels = new List<TextMeshProUGUI>();
        private readonly List<TextMeshProUGUI> _rewards = new List<TextMeshProUGUI>();
        private static Sprite _openSprite;
        private static Sprite _completeSprite;
        private static bool _iconsLoaded;

        public override bool Available => false;

        public override void OnAppInit()
        {
            base.OnAppInit();
            CreateIconlessTitleBar("Challenges", TitleFontSize);
            ScrollView = PhoneScrollView.Create(this);
            LoadIcons();
        }

        public override void OnAppEnable()
        {
            base.OnAppEnable();
            BuildButtons();
        }

        public override void OnAppUpdate()
        {
            base.OnAppUpdate();
            for (var i = 0; i < _rewards.Count; i++)
                _rewards[i].color = _labels[i].faceColor;
        }

        public override void OnPressRight()
        {
            var index = ScrollView.SelectedIndex - 1;
            if (index < 0 || index >= RevlineChallenges.All.Length || Reptile.Core.Instance == null || Reptile.Core.Instance.UIManager == null)
                return;
            var challenge = RevlineChallenges.All[index];
            var completed = PlayerData.Instance != null && PlayerData.Instance.IsChallengeCompleted(challenge.Id);
            var title = challenge.Name + " - " + challenge.Rep + " REP";
            var message = (completed ? "<color=#ffd700>" + title + " - Completed</color>" : title) + "\n" + RevlineChallenges.GetDetails(challenge);
            Reptile.Core.Instance.UIManager.ShowNotification(message);
        }

        public override void OnPressUp()
        {
            if (ScrollView.SelectedIndex <= 1)
                return;
            base.OnPressUp();
            ShowHeader();
        }

        public override void OnHoldUp()
        {
            if (ScrollView.SelectedIndex <= 1)
                return;
            base.OnHoldUp();
            ShowHeader();
        }

        private void ShowHeader()
        {
            if (ScrollView.SelectedIndex != 1 || ScrollView.CurrentScroll == 0f)
                return;
            ScrollView.CancelAnimation();
            ScrollView.CurrentScroll = 0f;
            ScrollView.StartScrollAnimation();
        }

        private void BuildButtons()
        {
            ScrollView.RemoveAllButtons();
            _labels.Clear();
            _rewards.Clear();
            ScrollView.AddButton(CreateHeader());
            for (var i = 0; i < RevlineChallenges.All.Length; i++)
                ScrollView.AddButton(CreateChallengeButton(RevlineChallenges.All[i]));
            ScrollView.SelectedIndex = 1;
            ScrollView.CurrentScroll = 0f;
            ScrollView.UpdateButtons();
        }

        private SimplePhoneButton CreateHeader()
        {
            RevlineVellaRep.Refresh();
            var rep = RevlineVellaRep.DisplayRep(RevlineVellaRep.InVella ? RevlineVellaRep.GraffitiRep : (PlayerData.Instance != null ? PlayerData.Instance.VellaGraffitiRep : 0));
            var button = PhoneUIUtility.CreateSimpleButton("REP:<space=1em>" + rep + "<space=2.5em>Total:<space=1em>" + RevlineChallenges.CompletedPercent + "%");
            button.ButtonImage.enabled = false;
            button.Label.enableWordWrapping = false;
            button.Label.enableAutoSizing = false;
            button.Label.fontSize = HeaderFontSize;
            button.Label.alignment = TextAlignmentOptions.Center;
            button.Label.transform.localPosition += new Vector3(20f, 0f, 0f);
            return button;
        }

        private SimplePhoneButton CreateChallengeButton(RevlineChallenge challenge)
        {
            var completed = PlayerData.Instance != null && PlayerData.Instance.IsChallengeCompleted(challenge.Id);
            var name = completed ? "<color=#ffd700>" + challenge.Name + "</color>" : challenge.Name;
            var button = PhoneUIUtility.CreateSimpleButton(name + "\n<size=60%>" + challenge.Description + "</size>");
            button.Label.enableAutoSizing = false;
            button.Label.fontSize = ChallengeFontSize;
            var icon = ApplyIcon(button, completed ? _completeSprite : _openSprite);
            if (icon != null)
                AddReward(button, icon, challenge.Rep);
            return button;
        }

        private void AddReward(SimplePhoneButton button, GameObject icon, int rep)
        {
            var reward = new GameObject("Challenge Reward");
            var text = reward.AddComponent<TextMeshProUGUI>();
            text.font = button.Label.font;
            text.fontSize = RewardFontSize;
            text.alignment = TextAlignmentOptions.Center;
            text.enableWordWrapping = false;
            text.raycastTarget = false;
            text.text = rep + " REP";
            reward.transform.SetParent(icon.transform, false);
            reward.RectTransform().sizeDelta = new Vector2(ChallengeIconSize * 2f, RewardFontSize * 1.5f);
            reward.RectTransform().localPosition = new Vector3(0f, RewardOffsetY, 0f);
            _labels.Add(button.Label);
            _rewards.Add(text);
        }

        private static void LoadIcons()
        {
            if (_iconsLoaded)
                return;

            _iconsLoaded = true;
            _openSprite = LoadIcon("challenge-open.png");
            _completeSprite = LoadIcon("challenge-complete.png");
        }

        private static Sprite LoadIcon(string fileName)
        {
            var texture = RevlineCommonAssets.GetTexture(fileName);
            if (texture == null)
                return null;

            return TextureUtility.CreateSpriteFromTexture(texture);
        }

        private static GameObject ApplyIcon(SimplePhoneButton button, Sprite sprite)
        {
            if (button == null || sprite == null)
                return null;

            var icon = new GameObject("Challenge Icon");
            var image = icon.AddComponent<Image>();
            icon.RectTransform().sizeDelta = new Vector2(ChallengeIconSize, ChallengeIconSize);
            image.sprite = sprite;
            image.preserveAspect = true;
            image.raycastTarget = false;

            button.Label.transform.localPosition += new Vector3(ChallengeIconDistance, 0f, 0f);
            button.Label.gameObject.RectTransform().sizeDelta -= new Vector2(ChallengeIconDistance, 0f);
            icon.transform.SetParent(button.Label.gameObject.transform, false);
            icon.RectTransform().localPosition -= new Vector3(ChallengeIconDistance + 350f, 0f, 0f);
            return icon;
        }
    }
}
