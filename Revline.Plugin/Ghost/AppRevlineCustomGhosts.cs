using CommonAPI.Phone;
using Reptile;
using System;

namespace Revline.Plugin.Ghost
{
    public sealed class AppRevlineCustomGhosts : CustomApp
    {
        public override bool Available => false;
        public static void Initialize()
        {
            PhoneAPI.RegisterApp<AppRevlineCustomGhosts>("revline.custom-ghosts");
        }

        public override void OnAppInit()
        {
            base.OnAppInit();
            CreateIconlessTitleBar("Local Ghosts");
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

            if (ghosts.Count == 0)
            {
                ScrollView.AddButton(PhoneUIUtility.CreateSimpleButton("No Local Ghosts"));
                return;
            }

            for (var i = 0; i < ghosts.Count; i++)
            {
                var entry = ghosts[i];
                var ghost = entry.Ghost;
                var playerName = string.IsNullOrWhiteSpace(ghost.PlayerName) ? "Mystery Driver" : ghost.PlayerName;
                var isPersonalBest = localBest.Ghost != null && string.Equals(localBest.Path, entry.Path, StringComparison.OrdinalIgnoreCase);
                var label = AppRevlineGhosts.FormatTime(ghost.FinishTime) + "\n<size=70%>" + (isPersonalBest ? "PB - " : string.Empty) + playerName + "</size>";
                var path = entry.Path;
                Func<string> getLabel = () => RevlineGhostManager.IsPersonalGhostPathSelected(stage, path) ? "<color=green>" + label + "</color>" : label;

                var button = PhoneUIUtility.CreateSimpleButton(getLabel());
                button.OnConfirm += () =>
                {
                    RevlineGhostManager.TogglePersonalGhostPath(stage, path);
                    button.Label.SetText(getLabel());
                };

                AppRevlineGhosts.ApplyCharacterTag(button, ghost.Character, ghost.CharacterGuid);
                ScrollView.AddButton(button);
            }

        }


    }
}
