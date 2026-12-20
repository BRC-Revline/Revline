using HarmonyLib;
using Reptile;
using Reptile.Phone;

namespace Revline.Plugin.Patches
{
    [HarmonyPatch]
    internal static class RevetteEmailPatch
    {
        [HarmonyPostfix]
        [HarmonyPatch(typeof(AppEmail), nameof(AppEmail.RefreshList))]
        private static void RefreshList_Postfix(AppEmail __instance)
        {
            var received = RevetteMessages.Received;
            if (received.Count == 0)
                return;
            for (var i = 0; i < received.Count; i++)
                __instance.m_Emails.Insert(0, received[i]);
            __instance.m_CardsScroll.UpdateListContent(__instance.m_Emails.Count);
            __instance.previousEmailCount = __instance.m_Emails.Count;
        }

        [HarmonyPrefix]
        [HarmonyPatch(typeof(AUser), nameof(AUser.GetUnlockableSaveDataFor))]
        private static bool GetUnlockableSaveDataFor_Prefix(AUnlockable __0, ref UnlockableSaveData __result)
        {
            var message = __0 as RevetteEmailMessage;
            if (message == null)
                return true;
            __result = message.SaveData;
            return false;
        }

        [HarmonyPostfix]
        [HarmonyPatch(typeof(PhoneScrollUnlockableButton), nameof(PhoneScrollUnlockableButton.SetUnread))]
        private static void SetUnread_Postfix(PhoneScrollUnlockableButton __instance, bool __0)
        {
            var message = __instance.AssignedContent as RevetteEmailMessage;
            if (message != null)
                RevetteMessages.SetSeen(message, !__0);
        }

        [HarmonyPostfix]
        [HarmonyPatch(typeof(EmailCard), nameof(EmailCard.SetContent))]
        private static void EmailCardSetContent_Postfix(EmailCard __instance)
        {
            var message = __instance.currentEmailMessage as RevetteEmailMessage;
            if (message == null)
                return;
            var avatar = RevetteMessages.GetAvatar(message);
            if (avatar != null)
                __instance.m_ProfilePicture.sprite = avatar;
        }

        [HarmonyPostfix]
        [HarmonyPatch(typeof(EmailCard), nameof(EmailCard.SetEmailCardTexts))]
        private static void SetEmailCardTexts_Postfix(EmailCard __instance)
        {
            var message = __instance.currentEmailMessage as RevetteEmailMessage;
            if (message != null)
                __instance.m_SenderLabel.text = RevetteMessages.GetSenderName(message);
        }

        [HarmonyPostfix]
        [HarmonyPatch(typeof(EmailMessagePanel), nameof(EmailMessagePanel.SetContent))]
        private static void EmailMessagePanelSetContent_Postfix(EmailMessagePanel __instance)
        {
            var message = __instance.currentEmail as RevetteEmailMessage;
            if (message == null)
                return;
            __instance.senderText.text = RevetteMessages.GetSenderName(message);
            var avatar = RevetteMessages.GetAvatar(message);
            if (avatar != null)
                __instance.senderAvatar.sprite = avatar;
        }
    }
}
