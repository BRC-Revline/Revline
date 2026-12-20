using CommonAPI.Phone;
using Reptile;
using System;
using UnityEngine;

namespace Revline.Plugin.Ghost
{
    public sealed class AppRevlineDeleteGhosts : CustomApp
    {
        public override bool Available => false;
        public static void Initialize()
        {
            PhoneAPI.RegisterApp<AppRevlineDeleteGhosts>("revline.delete-ghosts");
        }

        public override void OnAppInit()
        {
            base.OnAppInit();
            CreateIconlessTitleBar("Delete Ghosts");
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
            var stage = TimeTrialManager.SelectedStage;
            var ghosts = RevlineGhostManager.GetPersonalGhosts(stage, true);
            var localBest = RevlineGhostManager.GetLocalPersonalBest(stage);

            var hasOnlineGhosts = RevlineGhostOnline.HasCachedOnlineGhosts(stage);
            if (ghosts.Count == 0 && !hasOnlineGhosts)
            {
                ScrollView.AddButton(PhoneUIUtility.CreateSimpleButton("No Ghosts To Delete"));
                return;
            }

            if (ghosts.Count > 0)
            {
                var deleteAll = PhoneUIUtility.CreateSimpleButton("<size=90%><color=red><b>ERASE ALL GHOSTS</b></color></size>\n<size=60%>Erases all ghosts for this track!!</size>");
                deleteAll.LabelUnselectedColor = Color.black;
                deleteAll.LabelSelectedColor = Color.red;
                deleteAll.OnConfirm += () =>
                {
                    var deleted = RevlineGhostManager.DeleteAllDocumentGhosts(stage);
                    Core.Instance.UIManager.ShowNotification(deleted == 1 ? "Ghost deleted." : deleted + " ghosts deleted.");
                    BuildMenu();
                };
                ScrollView.AddButton(deleteAll);

                var deleteAllButBest = PhoneUIUtility.CreateSimpleButton("<size=90%><color=red><b>ERASE ALL BUT BEST</b></color></size>\n<size=60%>Erases all ghosts except your best!!</size>");
                deleteAllButBest.LabelUnselectedColor = Color.black;
                deleteAllButBest.LabelSelectedColor = Color.red;
                deleteAllButBest.OnConfirm += () =>
                {
                    var deleted = RevlineGhostManager.DeleteSlowerGhosts(stage);
                    if (deleted < 0)
                        Core.Instance.UIManager.ShowNotification("No personal best ghost found.");
                    else if (deleted == 0)
                        Core.Instance.UIManager.ShowNotification("No slower ghosts to delete.");
                    else
                        Core.Instance.UIManager.ShowNotification(deleted == 1 ? "Ghost deleted." : deleted + " ghosts deleted.");
                    BuildMenu();
                };
                ScrollView.AddButton(deleteAllButBest);
            }

            if (hasOnlineGhosts)
            {
                var deleteOnline = PhoneUIUtility.CreateSimpleButton("<size=90%><color=red><b>ERASE ONLINE GHOSTS</b></color></size>\n<size=60%>Erases NB/WR ghosts on this track!!</size>");
                deleteOnline.LabelUnselectedColor = Color.black;
                deleteOnline.LabelSelectedColor = Color.red;
                deleteOnline.OnConfirm += () =>
                {
                    var deleted = RevlineGhostOnline.DeleteCachedOnlineGhosts(stage);
                    Core.Instance.UIManager.ShowNotification(deleted == 1 ? "Online ghost deleted." : deleted + " online ghosts deleted.");
                    BuildMenu();
                };
                ScrollView.AddButton(deleteOnline);
            }

            for (var i = 0; i < ghosts.Count; i++)
            {
                var entry = ghosts[i];
                var ghost = entry.Ghost;
                var playerName = string.IsNullOrWhiteSpace(ghost.PlayerName) ? "Mystery Driver" : ghost.PlayerName;
                var isPersonalBest = localBest.Ghost != null && string.Equals(localBest.Path, entry.Path, StringComparison.OrdinalIgnoreCase);
                var label = AppRevlineGhosts.FormatTime(ghost.FinishTime) + "\n<size=70%>" + (isPersonalBest ? "PB - " : string.Empty) + playerName + "</size>";
                var button = PhoneUIUtility.CreateSimpleButton(label);
                var path = entry.Path;
                button.OnConfirm += () =>
                {
                    if (RevlineGhostManager.DeleteDocumentGhost(path))
                        Core.Instance.UIManager.ShowNotification("Ghost deleted.");
                    else
                        Core.Instance.UIManager.ShowNotification("Ghost file not found.");
                    BuildMenu();
                };
                button.LabelUnselectedColor = Color.black;
                button.LabelSelectedColor = Color.red;
                AppRevlineGhosts.ApplyCharacterTag(button, ghost.Character, ghost.CharacterGuid);
                ScrollView.AddButton(button);
            }

        }


    }
}
