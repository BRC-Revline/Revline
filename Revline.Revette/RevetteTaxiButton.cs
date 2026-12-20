using HarmonyLib;
using Reptile;
using Revline.Travel.Patches;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace Revline.Revette
{
    [HarmonyPatch(typeof(TaxiUI), "Activate")]
    internal static class RevetteTaxiButton
    {
        private const string EntryName = "Revline Pit Stop Taxi Button";
        private const float CancelOffset = 59f;
        private static TaxiUI currentMenu;
        private static MenuTimelineButton currentEntry;
        private static TMP_Text currentLabel;

        private static void Postfix(TaxiUI __instance)
        {
            var cancel = __instance.cancelButton;
            var buttons = __instance.buttons;
            if (cancel == null || cancel.transform.parent == null || buttons == null || buttons.Length == 0)
                return;
            if (currentMenu != __instance || currentEntry == null)
            {
                currentMenu = __instance;
                currentEntry = CreateEntry(__instance, cancel);
                if (currentEntry == null)
                    return;
                currentLabel = currentEntry.GetComponentInChildren<TMP_Text>(true);
            }
            var unlocked = RevetteManager.PitStopUnlocked;
            if (currentLabel != null)
                currentLabel.text = unlocked ? "Vella City" : "???";
            var selectable = unlocked && Core.Instance.BaseModule.CurrentStage != RevlineTaxiPatch.GetPitStopStage();
            var previous = buttons[buttons.Length - 1];
            currentEntry.SetButtonVariables(null, selectable, previous, cancel, __instance.normalGameFontType, __instance.selectedGameFontType, __instance.nonSelectableAlphaValue);
            if (previous != null)
            {
                var previousNavigation = previous.navigation;
                previousNavigation.mode = Navigation.Mode.Explicit;
                previousNavigation.selectOnDown = currentEntry;
                previous.navigation = previousNavigation;
            }
            var cancelNavigation = cancel.navigation;
            cancelNavigation.mode = Navigation.Mode.Explicit;
            cancelNavigation.selectOnUp = currentEntry;
            cancel.navigation = cancelNavigation;
        }

        private static MenuTimelineButton CreateEntry(TaxiUI menu, MenuTimelineButton cancel)
        {
            var parent = cancel.transform.parent;
            var existing = parent.Find(EntryName);
            if (existing != null)
                return existing.GetComponent<MenuTimelineButton>();
            var added = Object.Instantiate(cancel.gameObject, parent);
            added.name = EntryName;
            added.transform.SetSiblingIndex(cancel.transform.GetSiblingIndex());
            var rect = added.transform as RectTransform;
            var cancelRect = cancel.transform as RectTransform;
            if (rect != null && cancelRect != null)
            {
                var original = cancelRect.anchoredPosition;
                rect.anchoredPosition = original;
                cancelRect.anchoredPosition = original - new Vector2(0f, CancelOffset);
            }
            var localisation = added.GetComponentInChildren<TMProLocalizationAddOn>(true);
            if (localisation != null)
                localisation.enabled = false;
            var entry = added.GetComponent<MenuTimelineButton>();
            if (entry == null)
            {
                Object.Destroy(added);
                return null;
            }
            entry.onClick = new Button.ButtonClickedEvent();
            entry.onClick.AddListener(() => SelectPitStop(menu, entry));
            return entry;
        }

        private static void SelectPitStop(TaxiUI menu, MenuTimelineButton entry)
        {
            var stage = RevlineTaxiPatch.GetPitStopStage();
            menu.StageButtonClicked(entry, stage);
            if (menu.buttonClicked == entry && stage != Stage.hideout)
                RevlineTaxiPatch.QueueArrival(stage);
        }
    }
}
