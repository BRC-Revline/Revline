using Reptile;
using Revline.Common;
using Revline.UnlockedToolbox;

namespace Revline.Plugin
{
    internal static class RevlineKartLibrary
    {
        private const int KartUnlockSfxCollection = 23;
        private const int KartUnlockSfxClip = 371;

        internal static void Initialize()
        {
            StageManager.OnStagePostInitialization += OnStagePostInitialization;
        }

        internal static string GetUnlockId(RevlineKartId id)
        {
            return id.ToString().ToLowerInvariant() + " kart";
        }

        internal static bool IsCollected(RevlineKartId id)
        {
            var data = PlayerData.Instance;
            return data == null || data.IsKartUnlocked(GetUnlockId(id));
        }

        internal static CarEntry GetEntry(RevlineKartId id)
        {
            var cars = CarDatabase.CarByInternalName;
            if (cars == null)
                return null;
            var unlockId = GetUnlockId(id);
            foreach (var entry in cars.Values)
            {
                if (entry.Prefab != null && RevlineKartUnlocks.IsSpecialBundle(entry.Bundle) && RevlineKartUnlocks.GetUnlockId(entry) == unlockId)
                    return entry;
            }
            return null;
        }

        internal static void Collect(RevlineKartId id)
        {
            var core = Core.Instance;
            if (core == null)
                return;

            RevlineKartUnlocks.Unlock(GetUnlockId(id));
            core.UIManager.ShowNotification("You've found the <color=yellow>" + id + "</color> Gem Kart!\nSwap your kart in the Revline Customization app.");
            core.AudioManager.PlaySfxGameplay((SfxCollectionID)KartUnlockSfxCollection, (AudioClipID)KartUnlockSfxClip, 0f);
        }

        private static void OnStagePostInitialization()
        {
            var collectables = UnityEngine.Object.FindObjectsOfType<RevlineKartCollectable>(true);
            for (var i = 0; i < collectables.Length; i++)
            {
                var collectable = collectables[i];
                if (collectable.GetComponent<RevlineKartCollectableRuntime>() == null)
                    collectable.gameObject.AddComponent<RevlineKartCollectableRuntime>().Initialize(collectable);
            }
        }
    }
}
