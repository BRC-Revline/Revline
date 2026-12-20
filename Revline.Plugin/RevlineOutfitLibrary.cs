using System;
using System.Linq;
using System.Reflection;
using Reptile;
using Revline.Plugin.Ghost;
using Revline.UnlockedToolbox;
using UnityEngine;

namespace Revline.Plugin
{
    internal sealed class RevlineOutfitEntry
    {
        public RevlineOutfitId Id;
        public Guid CharacterGuid;
        public int OutfitIndex;
        public string CharacterName;
        public string OutfitName;

        public RevlineOutfitEntry(RevlineOutfitId id, Guid characterGuid, int outfitIndex, string characterName, string outfitName)
        {
            Id = id;
            CharacterGuid = characterGuid;
            OutfitIndex = outfitIndex;
            CharacterName = characterName;
            OutfitName = outfitName;
        }
    }

    internal static class RevlineOutfitLibrary
    {
        private const int OutfitUnlockSfxCollection = 23;
        private const int OutfitUnlockSfxClip = 371;
        private const int UnlockedOutfitType = 0;
        private const int UnlockableOutfitType = 2;
        private static readonly Guid RevetteGuid = new Guid("3865fdf1-c4d3-4f9b-81b6-ae865ddd6e11");
        private static readonly Guid CelineGuid = new Guid("c14f3ca2-29ec-4ca8-b880-03c9412559e4");

        private static readonly RevlineOutfitEntry[] Entries =
        {
            new RevlineOutfitEntry(RevlineOutfitId.RevetteSummer, RevetteGuid, 1, "Revette", "Summer"),
            new RevlineOutfitEntry(RevlineOutfitId.RevetteAutumn, RevetteGuid, 2, "Revette", "Autumn"),
            new RevlineOutfitEntry(RevlineOutfitId.RevetteWinter, RevetteGuid, 3, "Revette", "Winter"),
            new RevlineOutfitEntry(RevlineOutfitId.CelineSummer, CelineGuid, 1, "Celine", "Summer"),
            new RevlineOutfitEntry(RevlineOutfitId.CelineAutumn, CelineGuid, 2, "Celine", "Autumn"),
            new RevlineOutfitEntry(RevlineOutfitId.CelineWinter, CelineGuid, 3, "Celine", "Winter")
        };

        private const string CrewBoomWarning = "LD-Crewboom does not appear to be installed correctly. Some Revline features may not work appropriately.";
        private const float CrewBoomWarningDelay = 1f;
        private static MethodInfo _configureOutfit;
        private static MethodInfo _isOutfitUnlocked;
        private static MethodInfo _unlockOutfit;
        private static object _unlockedPolicy;
        private static object _unlockablePolicy;
        private static bool _crewBoomWarningPending;
        private static float _crewBoomWarningTime;

        internal static bool Available => _unlockOutfit != null;

        private static bool ForceUnlocked => Revline.Common.CarController.Config != null && Revline.Common.CarController.Config.DeveloperMode && Revline.Common.RevlineKartUnlocks.IsContributor;

        internal static void Initialize()
        {
            StageManager.OnStagePostInitialization += OnStagePostInitialization;
            if (!Plugin.ShowOutfitUnlocks)
                return;
            var outfitUnlocks = GetTypeByName("CrewBoom.OutfitUnlocks");
            var unlockType = GetTypeByName("CrewBoom.OutfitUnlockType");
            if (outfitUnlocks == null || unlockType == null)
            {
                Debug.LogWarning("Revline outfit collectables are disabled because this CrewBoom version doesn't support outfit unlocks.");
                Debug.LogWarning(CrewBoomWarning);
                _crewBoomWarningPending = true;
                return;
            }

            var configureOutfit = outfitUnlocks.GetMethod("ConfigureOutfit", BindingFlags.Public | BindingFlags.Static);
            _isOutfitUnlocked = outfitUnlocks.GetMethod("IsOutfitUnlocked", BindingFlags.Public | BindingFlags.Static);
            _unlockOutfit = outfitUnlocks.GetMethod("UnlockOutfit", BindingFlags.Public | BindingFlags.Static);
            if (configureOutfit == null || _isOutfitUnlocked == null || _unlockOutfit == null)
            {
                _isOutfitUnlocked = null;
                _unlockOutfit = null;
                Debug.LogWarning(CrewBoomWarning);
                _crewBoomWarningPending = true;
                return;
            }

            _configureOutfit = configureOutfit;
            _unlockedPolicy = Enum.ToObject(unlockType, UnlockedOutfitType);
            _unlockablePolicy = Enum.ToObject(unlockType, UnlockableOutfitType);
            RefreshPolicies();
        }

        internal static void RefreshPolicies()
        {
            if (_configureOutfit == null)
                return;
            var policy = ForceUnlocked ? _unlockedPolicy : _unlockablePolicy;
            for (var i = 0; i < Entries.Length; i++)
                _configureOutfit.Invoke(null, new object[] { Entries[i].CharacterGuid, Entries[i].OutfitIndex, policy });
        }

        internal static void Update()
        {
            if (!_crewBoomWarningPending)
                return;
            if (!RevetteMessages.CanDeliver() || (Revline.Common.CarController.Config != null && Revline.Common.CarController.Config.DeveloperModeEnabled))
            {
                _crewBoomWarningTime = 0f;
                return;
            }
            _crewBoomWarningTime += Time.deltaTime;
            var core = Core.Instance;
            if (_crewBoomWarningTime < CrewBoomWarningDelay || core == null || core.UIManager == null)
                return;
            _crewBoomWarningPending = false;
            core.UIManager.ShowNotification(CrewBoomWarning);
        }

        internal static RevlineOutfitEntry GetEntry(RevlineOutfitId id)
        {
            for (var i = 0; i < Entries.Length; i++)
            {
                if (Entries[i].Id == id)
                    return Entries[i];
            }
            return null;
        }

        internal static bool IsCollected(RevlineOutfitEntry entry)
        {
            return _isOutfitUnlocked == null || (bool)_isOutfitUnlocked.Invoke(null, new object[] { entry.CharacterGuid, entry.OutfitIndex });
        }

        internal static bool IsLocked(Characters character, int outfitIndex)
        {
            if (_isOutfitUnlocked == null)
                return false;
            for (var i = 0; i < Entries.Length; i++)
            {
                var entry = Entries[i];
                if (entry.OutfitIndex == outfitIndex && RevlineCrewBoomSupport.TryGetCharacter(entry.CharacterGuid, out var entryCharacter) && entryCharacter == (int)character)
                    return !IsCollected(entry);
            }
            return false;
        }

        internal static void Collect(RevlineOutfitEntry entry)
        {
            var core = Core.Instance;
            if (core == null || _unlockOutfit == null)
                return;

            var forceUnlocked = ForceUnlocked;
            if (forceUnlocked)
                _configureOutfit.Invoke(null, new object[] { entry.CharacterGuid, entry.OutfitIndex, _unlockablePolicy });
            _unlockOutfit.Invoke(null, new object[] { entry.CharacterGuid, entry.OutfitIndex });
            if (forceUnlocked)
                RefreshPolicies();
            core.UIManager.ShowNotification("You've found the outfit '<color=yellow>" + entry.OutfitName + "</color>' for <color=yellow>" + entry.CharacterName + "</color>!\nFind a toilet to switch outfits.");
            core.AudioManager.PlaySfxGameplay((SfxCollectionID)OutfitUnlockSfxCollection, (AudioClipID)OutfitUnlockSfxClip, 0f);
        }

        private static void OnStagePostInitialization()
        {
            RefreshPolicies();
            var collectables = UnityEngine.Object.FindObjectsOfType<RevlineOutfitCollectable>(true);
            for (var i = 0; i < collectables.Length; i++)
            {
                var collectable = collectables[i];
                if (collectable.GetComponent<RevlineOutfitCollectableRuntime>() == null)
                    collectable.gameObject.AddComponent<RevlineOutfitCollectableRuntime>().Initialize(collectable);
            }
        }

        private static Type GetTypeByName(string name)
        {
            foreach (var assembly in AppDomain.CurrentDomain.GetAssemblies().Reverse())
            {
                var type = assembly.GetType(name, false);
                if (type != null)
                    return type;
            }
            return null;
        }
    }
}
