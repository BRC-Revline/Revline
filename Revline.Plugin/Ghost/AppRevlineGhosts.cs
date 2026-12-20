using BepInEx;
using CommonAPI;
using CommonAPI.Phone;
using CommonAPI.UI;
using Reptile;
using Revline.Common;
using Revline.Revette;
using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using UnityEngine;
using UnityEngine.UI;

namespace Revline.Plugin.Ghost
{
    public class AppRevlineGhosts : CustomApp
    {
        private const float TagSize = 100f;
        private const float TagDistance = TagSize + 5f;
        private static readonly Dictionary<int, Sprite> TagSprites = new Dictionary<int, Sprite>();
        private static Sprite WorldRecordTagSprite;
        private static Sprite NextBestTagSprite;
        private static bool WorldRecordTagSpriteLoaded;
        private static bool NextBestTagSpriteLoaded;
        internal static bool PreferWRNBSpray = true;
        private readonly List<Action> _labelRefreshers = new List<Action>();

        public override bool Available => false;
        public static void Initialize()
        {
            PhoneAPI.RegisterApp<AppRevlineGhosts>("revline.ghosts");
        }

        public override void OnAppInit()
        {
            base.OnAppInit();
            CreateIconlessTitleBar("Ghosts");
            ScrollView = PhoneScrollView.Create(this);
        }

        public override void OnAppEnable()
        {
            base.OnAppEnable();
            BuildMenu();
        }

        private void BuildMenu()
        {
            ScrollView.RemoveAllButtons();
            _labelRefreshers.Clear();
            var stage = TimeTrialManager.SelectedStage;

            AddGhostButton(stage, RevlineGhostKind.None, "No Ghost", null);

            var localPb = RevlineGhostManager.GetLocalPersonalBest(stage);
            if (localPb.Ghost != null)
            {
                var playerName = string.IsNullOrWhiteSpace(localPb.Ghost.PlayerName) ? "Mystery Driver" : localPb.Ghost.PlayerName;
                AddGhostButton(stage, RevlineGhostKind.PersonalBest, "PB - " + playerName, localPb.Ghost);
            }

            var nextBest = RevlineGhostOnline.LoadCachedGhost(stage, RevlineGhostKind.NextBest);
            if (nextBest != null)
                AddOnlineGhostButton(stage, RevlineGhostKind.NextBest, "NB", nextBest);

            var worldRecord = RevlineGhostOnline.LoadCachedGhost(stage, RevlineGhostKind.WorldRecord);
            if (worldRecord != null)
                AddOnlineGhostButton(stage, RevlineGhostKind.WorldRecord, "WR", worldRecord);

            var revette = RevlineGhostManager.LoadPackagedGhost(stage, "revette");
            if (revette != null)
                AddGhostButton(stage, RevlineGhostKind.Revette, "Revette's Ghost", revette, localPb.Ghost != null && localPb.Ghost.FinishTime < revette.FinishTime);

            var celine = RevlineGhostManager.LoadPackagedGhost(stage, "celine");
            if (celine != null)
                AddGhostButton(stage, RevlineGhostKind.Celine, "Celine's Ghost", celine, localPb.Ghost != null && localPb.Ghost.FinishTime < celine.FinishTime);

            var developer = RevlineGhostManager.LoadPackagedGhost(stage, "developer");
            if (developer != null)
                AddGhostButton(stage, RevlineGhostKind.Developer, "Developer Time", developer);
        }

        private void RefreshLabels()
        {
            for (var i = 0; i < _labelRefreshers.Count; i++)
                _labelRefreshers[i]();
        }

        private void AddOnlineGhostButton(Stage stage, RevlineGhostKind kind, string label, RevlineGhost ghost)
        {
            var playerName = ghost != null && !string.IsNullOrWhiteSpace(ghost.PlayerName) ? ghost.PlayerName : null;
            var detail = playerName != null ? label + " - " + playerName : label;
            var timeLabel = ghost != null ? FormatTime(ghost.FinishTime) : null;
            var buttonLabel = timeLabel != null ? $"{timeLabel}\n<size=70%>{detail}</size>" : detail;
            Func<string> getLabel = () => RevlineGhostManager.IsGhostKindSelected(stage, kind) ? $"<color=green>{buttonLabel}</color>" : buttonLabel;

            var button = PhoneUIUtility.CreateSimpleButton(getLabel());
            _labelRefreshers.Add(() => button.Label.SetText(getLabel()));
            button.OnConfirm += () =>
            {
                if (ghost == null)
                {
                    Core.Instance.UIManager.ShowNotification("Download this ghost first.");
                    return;
                }
                RevlineGhostManager.ToggleGhostKind(stage, kind);
                RefreshLabels();
            };
            if (ghost != null)
                ApplyOnlineGhostTag(button, kind, ghost);
            ScrollView.AddButton(button);
        }

        private void AddGhostButton(Stage stage, RevlineGhostKind kind, string label, RevlineGhost ghost, bool beaten = false)
        {
            var timeLabel = ghost != null ? FormatTime(ghost.FinishTime) : null;
            if (beaten)
            {
                label = "BEATEN - " + label;
                if (timeLabel != null)
                    timeLabel = "<color=#ffd700>" + timeLabel + "</color>";
            }
            var buttonLabel = timeLabel != null ? $"{timeLabel}\n<size=70%>{label}</size>" : label;
            Func<string> getLabel = () =>
            {
                var isSelected = kind == RevlineGhostKind.None ? !RevlineGhostManager.HasSelectedGhosts(stage) : RevlineGhostManager.IsGhostKindSelected(stage, kind);
                return isSelected ? $"<color=green>{buttonLabel}</color>" : buttonLabel;
            };

            var button = PhoneUIUtility.CreateSimpleButton(getLabel());
            _labelRefreshers.Add(() => button.Label.SetText(getLabel()));
            button.OnConfirm += () =>
            {
                if (kind == RevlineGhostKind.None)
                    RevlineGhostManager.ClearSelectedGhosts(stage);
                else
                    RevlineGhostManager.ToggleGhostKind(stage, kind);
                RefreshLabels();
            };
            if (ghost != null)
                ApplyCharacterTag(button, ghost.Character, ghost.CharacterGuid);
            ScrollView.AddButton(button);
        }

        private static void ApplyOnlineGhostTag(SimplePhoneButton button, RevlineGhostKind kind, RevlineGhost ghost)
        {
            var onlineSprite = GetOnlineTagSprite(kind);
            if (PreferWRNBSpray && onlineSprite != null)
            {
                ApplyTagSprite(button, onlineSprite);
                return;
            }

            if (TryApplyCharacterTag(button, ghost.Character, ghost.CharacterGuid, false))
                return;

            if (onlineSprite != null)
            {
                ApplyTagSprite(button, onlineSprite);
                return;
            }

            TryApplyCharacterTag(button, ghost.Character, ghost.CharacterGuid, true);
        }

        private static Sprite GetOnlineTagSprite(RevlineGhostKind kind)
        {
            if (kind == RevlineGhostKind.WorldRecord)
            {
                if (!WorldRecordTagSpriteLoaded)
                {
                    WorldRecordTagSpriteLoaded = true;
                    WorldRecordTagSprite = LoadOnlineTagSprite("wr-spray.png");
                }
                return WorldRecordTagSprite;
            }

            if (kind == RevlineGhostKind.NextBest)
            {
                if (!NextBestTagSpriteLoaded)
                {
                    NextBestTagSpriteLoaded = true;
                    NextBestTagSprite = LoadOnlineTagSprite("nb-spray.png");
                }
                return NextBestTagSprite;
            }

            return null;
        }

        private static Sprite LoadOnlineTagSprite(string fileName)
        {
            var texture = RevlineCommonAssets.GetTexture(fileName);
            if (texture == null)
                return null;

            return TextureUtility.CreateSpriteFromTexture(texture);
        }

        private static void ApplyTagSprite(SimplePhoneButton button, Sprite sprite)
        {
            var tag = new GameObject("Ghost Tag");
            var tagImage = tag.AddComponent<Image>();
            tag.RectTransform().sizeDelta = new Vector2(TagSize, TagSize);
            tagImage.sprite = sprite;
            tagImage.raycastTarget = false;

            button.Label.transform.localPosition += new Vector3(TagDistance, 0f, 0f);
            button.Label.RectTransform().sizeDelta -= new Vector2(TagDistance, 0f);
            tag.transform.SetParent(button.Label.gameObject.transform, false);
            tag.RectTransform().localPosition -= new Vector3(TagDistance + 350f, 0f, 0f);
        }

        internal static void ApplyCharacterTag(SimplePhoneButton button, int character, Guid characterGuid)
        {
            TryApplyCharacterTag(button, character, characterGuid, true);
        }

        private static bool TryApplyCharacterTag(SimplePhoneButton button, int character, Guid characterGuid, bool fallbackToDj)
        {
            if (character < 0)
                return false;

            try
            {
                if (character > (int)Characters.MAX)
                {
                    if (characterGuid == Guid.Empty)
                    {
                        if (!fallbackToDj)
                            return false;
                        character = (int)RevetteCharacter.Get();
                    }
                    else
                    {
                        try
                        {
                            character = RevlineCrewBoomSupport.GetCharacter(characterGuid);
                        }
                        catch (Exception)
                        {
                            if (!fallbackToDj)
                                return false;
                            character = (int)RevetteCharacter.Get();
                        }
                    }
                }

                var worldHandler = WorldHandler.instance;
                if (worldHandler == null)
                    return false;

                if (!TagSprites.TryGetValue(character, out var sprite))
                {
                    var graffiti = worldHandler.graffitiArtInfo.FindByCharacter((Characters)character);
                    var texture = graffiti?.graffitiMaterial?.mainTexture as Texture2D;
                    if (texture == null)
                        return false;
                    sprite = TextureUtility.CreateSpriteFromTexture(texture);
                    TagSprites[character] = sprite;
                }

                ApplyTagSprite(button, sprite);
                return true;
            }
            catch
            {
                return false;
            }
        }

        internal static string FormatTime(float time)
        {
            var minutes = Mathf.FloorToInt(time / 60f);
            var seconds = Mathf.FloorToInt(time) % 60;
            var hundredths = Mathf.FloorToInt((time - Mathf.Floor(time)) * 100f);
            return minutes + ":" + seconds.ToString("00") + ":" + hundredths.ToString("00");
        }

    }
}
