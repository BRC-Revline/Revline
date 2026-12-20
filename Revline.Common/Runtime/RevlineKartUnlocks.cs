using System;
using System.IO;

namespace Revline.Common
{
    public static class RevlineKartUnlocks
    {
        public const string ContributorKart = "contributor kart";
        public const string BronzeKart = "bronze kart";
        public const string SilverKart = "silver kart";
        public const string GoldKart = "gold kart";
        public const string RevetteKart = "revette's kart";
        public const string CelineKart = "celine's kart";
        private static readonly string[] SpecialBundleFileNames = { "revette.revbundle", "gemkarts.revbundle" };

        public static bool IsContributor => !CarController.NotContributorCodeEntered && PlayerData.Instance != null && PlayerData.Instance.IsKartUnlocked(ContributorKart);

        public static bool IsSpecialBundle(CarBundle bundle)
        {
            var kartsPath = CarAssets.Instance != null ? CarAssets.Instance.KartsBundlePath : null;
            return bundle != null &&
                   !string.IsNullOrEmpty(kartsPath) &&
                   Array.Exists(SpecialBundleFileNames, name => string.Equals(Path.GetFileName(bundle.Path), name, StringComparison.OrdinalIgnoreCase)) &&
                   string.Equals(Path.GetDirectoryName(bundle.Path), Path.GetFullPath(kartsPath).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar), StringComparison.OrdinalIgnoreCase);
        }

        public static string GetUnlockId(CarEntry entry)
        {
            if (entry == null || string.IsNullOrEmpty(entry.NetworkIdentifier))
                return null;
            var parts = entry.NetworkIdentifier.Split('|');
            return parts.Length > 1 ? Path.GetFileNameWithoutExtension(parts[1]) : null;
        }

        public static bool IsUnlocked(CarEntry entry)
        {
            if (entry == null || !IsSpecialBundle(entry.Bundle))
                return true;
            var id = GetUnlockId(entry);
            if (DrivableCar.RevlineDebugOptions && IsContributor && !string.Equals(id, ContributorKart, StringComparison.OrdinalIgnoreCase))
                return true;
            if (string.Equals(id, ContributorKart, StringComparison.OrdinalIgnoreCase))
                return IsContributor;
            var data = PlayerData.Instance;
            return data != null && data.IsKartUnlocked(id);
        }

        public static void Unlock(string id)
        {
            var data = PlayerData.Instance;
            if (data == null || string.IsNullOrEmpty(id) || data.IsKartUnlocked(id))
                return;
            data.UnlockKart(id);
#if PLUGIN
            data.Save();
#endif
        }

        public static void UnlockContributorKart()
        {
            Unlock(ContributorKart);
        }
    }
}
