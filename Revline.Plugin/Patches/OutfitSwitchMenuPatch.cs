using HarmonyLib;
using Reptile;

namespace Revline.Plugin.Patches
{
    [HarmonyPatch(typeof(OutfitSwitchMenu), nameof(OutfitSwitchMenu.Activate))]
    internal static class OutfitSwitchMenuPatch
    {
        [HarmonyPrefix]
        [HarmonyPriority(Priority.First)]
        private static void Activate_Prefix()
        {
            RevlineOutfitLibrary.RefreshPolicies();
        }

        [HarmonyPostfix]
        private static void Activate_Postfix(OutfitSwitchMenu __instance)
        {
            var player = __instance.player;
            var buttons = __instance.buttons;
            var texts = __instance.texts;
            if (player == null || buttons == null || texts == null)
                return;
            for (var i = 0; i < buttons.Length && i < texts.Length; i++)
            {
                if (!RevlineOutfitLibrary.IsLocked(player.character, i))
                    continue;
                var button = buttons[i];
                var localization = button.GetComponentInChildren<TMProLocalizationAddOn>();
                if (localization != null)
                    localization.OnTextLocalizationChanged -= button.MenuTimelineButton_OnTextLocalizationChanged;
                texts[i].AssignAndUpdateText("???", GroupOptions.Text);
                var up = i > 0 ? buttons[i - 1] : null;
                var down = i < buttons.Length - 1 ? buttons[i + 1] : null;
                button.SetButtonVariables(null, false, up, down, __instance.normalGameFontType, __instance.selectedGameFontType, __instance.nonSelectableAlphaValue);
                button.interactable = true;
            }
        }
    }
}
