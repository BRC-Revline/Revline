using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using UnityEngine;

namespace Revline.Common
{
    public static class CarDatabase
    {
        public static Dictionary<string, CarEntry> CarByInternalName;
        private static Dictionary<string, CarEntry> CarByNetworkIdentifier;
        public static CarEntry CanonicalRevKartEntry { get; private set; }
        public static CarEntry PreferredRevKartEntry { get; private set; }
        private static string LastSelectedKartNetworkIdentifier = string.Empty;

        public static void Initialize()
        {
            CarByInternalName = new Dictionary<string, CarEntry>();
            CarByNetworkIdentifier = new Dictionary<string, CarEntry>(StringComparer.OrdinalIgnoreCase);
            var bundles = CarAssets.Instance.Bundles;
            foreach (var bundle in bundles)
                LoadBundle(bundle);

            CanonicalRevKartEntry = FindCanonicalRevKartEntry();
            PreferredRevKartEntry = FindPreferredRevKartEntry() ?? CanonicalRevKartEntry;

            if (CarByInternalName.Count == 0)
                throw new InvalidDataException("No compatible cars were found. Bundles must contain Revline.Common.DrivableCar or CarJack.Common.DrivableCar prefabs.");
        }


        private static void LoadBundle(CarBundle bundle)
        {
            var assetNames = bundle.Bundle.GetAllAssetNames();
            foreach (var assetName in assetNames)
            {
                if (!assetName.EndsWith(".prefab", StringComparison.OrdinalIgnoreCase))
                    continue;

                GameObject prefab;
                try
                {
                    prefab = bundle.Bundle.LoadAsset<GameObject>(assetName);
                }
                catch (Exception e)
                {
                    Debug.LogError($"Revline failed to load prefab '{assetName}' from '{bundle.Path}'.\n{e}");
                    continue;
                }

                if (prefab == null)
                    continue;

                var drivableCar = prefab.GetComponent<DrivableCar>();
                var legacyCar = drivableCar == null ? prefab.GetComponents<Component>()
                    .FirstOrDefault(component => component != null && component.GetType().FullName == "CarJack.Common.DrivableCar") : null;
                if (drivableCar == null && legacyCar == null)
                    continue;

                var internalName = drivableCar != null ? drivableCar.InternalName : GetLegacyInternalName(legacyCar);
                if (string.IsNullOrWhiteSpace(internalName))
                    internalName = $"{bundle.Name}.{prefab.name}";
                var selectionKey = internalName;
                if (CarByInternalName.TryGetValue(selectionKey, out var existingEntry))
                {
                    if (string.Equals(existingEntry.DisplayName, existingEntry.Prefab.name, StringComparison.Ordinal))
                        existingEntry.DisplayName = $"{existingEntry.Prefab.name} ({existingEntry.Bundle.Name})";
                    var suffix = 2;
                    while (CarByInternalName.ContainsKey($"{internalName} {suffix}"))
                        suffix++;
                    selectionKey = $"{internalName} {suffix}";
                }

                var entry = new CarEntry
                {
                    Bundle = bundle,
                    Prefab = prefab,
                    DisplayName = selectionKey == internalName ? prefab.name : $"{prefab.name} ({bundle.Name})",
                    LegacyCarJack = legacyCar != null,
                    NetworkIdentifier = BuildNetworkIdentifier(bundle, assetName, internalName)
                };
                CarByInternalName.Add(selectionKey, entry);
                if (!string.IsNullOrEmpty(entry.NetworkIdentifier) && !CarByNetworkIdentifier.ContainsKey(entry.NetworkIdentifier))
                    CarByNetworkIdentifier.Add(entry.NetworkIdentifier, entry);
            }
        }

        public static bool TryGetByNetworkIdentifier(string networkIdentifier, out CarEntry entry)
        {
            entry = null;
            return !string.IsNullOrEmpty(networkIdentifier) &&
                   CarByNetworkIdentifier != null &&
                   CarByNetworkIdentifier.TryGetValue(networkIdentifier, out entry);
        }

        // remember last kart for online races
        public static void RememberSelectedKart(CarEntry entry)
        {
            if (entry == null || string.IsNullOrEmpty(entry.NetworkIdentifier))
                return;
            LastSelectedKartNetworkIdentifier = entry.NetworkIdentifier;
        }

        public static void RememberSelectedKart(DrivableCar car)
        {
            if (car == null || string.IsNullOrEmpty(car.SelectedKartNetworkId))
                return;
            LastSelectedKartNetworkIdentifier = car.SelectedKartNetworkId;
        }

        public static CarEntry GetLastSelectedKartOrPreferred()
        {
            if (!string.IsNullOrEmpty(LastSelectedKartNetworkIdentifier) &&
                TryGetByNetworkIdentifier(LastSelectedKartNetworkIdentifier, out var entry) &&
                entry != null && !object.ReferenceEquals(entry, CanonicalRevKartEntry) && RevlineKartUnlocks.IsUnlocked(entry))
                return entry;
            return GetSelectedKart();
        }

        public static CarEntry GetSelectedKart()
        {
            var selected = PlayerData.Instance != null ? PlayerData.Instance.SelectedKart : null;
            if (TryGetByNetworkIdentifier(selected, out var entry) && entry != null && !object.ReferenceEquals(entry, CanonicalRevKartEntry) && RevlineKartUnlocks.IsUnlocked(entry))
                return entry;
            return PreferredRevKartEntry ?? CanonicalRevKartEntry;
        }


        private static string BuildNetworkIdentifier(CarBundle bundle, string assetName, string internalName)
        {
            var bundleName = bundle?.Bundle != null && !string.IsNullOrEmpty(bundle.Bundle.name) ? bundle.Bundle.name : bundle?.Name;
            return string.Concat(
                (bundleName ?? string.Empty).Trim().ToLowerInvariant(), "|",
                (assetName ?? string.Empty).Trim().Replace('\\', '/').ToLowerInvariant(), "|",
                (internalName ?? string.Empty).Trim().ToLowerInvariant());
        }



        private static CarEntry FindCanonicalRevKartEntry()
        {
            var mainBundle = CarAssets.Instance.MainBundle;
            var entry = CarByInternalName.Values.FirstOrDefault(value =>
            {
                if (value.LegacyCarJack || value.Prefab == null || value.Bundle != mainBundle)
                    return false;
                var car = value.Prefab.GetComponent<DrivableCar>();
                return car != null &&
                    (string.Equals(car.InternalName, "carjack.revkart", StringComparison.OrdinalIgnoreCase) ||
                     string.Equals(car.InternalName, "revkart", StringComparison.OrdinalIgnoreCase) ||
                     string.Equals(car.InternalName, "revlinekart", StringComparison.OrdinalIgnoreCase) ||
                     string.Equals(value.Prefab.name, "RevKart", StringComparison.OrdinalIgnoreCase) ||
                     string.Equals(value.Prefab.name, "Rev Kart", StringComparison.OrdinalIgnoreCase) ||
                     string.Equals(value.Prefab.name, "RevlineKart", StringComparison.OrdinalIgnoreCase) ||
                     string.Equals(value.Prefab.name, "Revline Kart", StringComparison.OrdinalIgnoreCase));
            });

            if (entry == null)
                throw new InvalidDataException("The main Revline bundle does not contain a compatible RevKart prefab.");

            return entry;
        }

        private static CarEntry FindPreferredRevKartEntry()
        {
            return CarByInternalName.Values
                .Where(value => MatchesKartsBundleFile(value, "revline.revbundle")) // force revkart as fallback
                .FirstOrDefault();

        }

        private static bool MatchesKartsBundleFile(CarEntry value, string bundleFileName)
        {
            return value.Bundle != null &&
                   value.Bundle != CarAssets.Instance.MainBundle &&
                   string.Equals(Path.GetFileName(value.Bundle.Path), bundleFileName, StringComparison.OrdinalIgnoreCase);
        }

        private static bool MatchesKart(CarEntry value, string targetName)
        {
            if (value.Prefab == null)
                return false;

            var car = value.Prefab.GetComponent<DrivableCar>();
            return car != null &&
                   (IsKartIdentifier(car.InternalName, targetName)  ||
                    IsKartIdentifier(value.Prefab.name, targetName) ||
                    IsKartIdentifier(value.DisplayName, targetName));
        }

        private static bool IsKartIdentifier(string value, string targetName)
        {
            if (string.IsNullOrWhiteSpace(value))
                return false;

            var normalized = value.Trim();
            if (normalized.EndsWith("(Clone)", StringComparison.OrdinalIgnoreCase))
                normalized = normalized.Substring(0, normalized.Length - 7).TrimEnd();

            var separatorIndex = normalized.LastIndexOf('.');
            if (separatorIndex >= 0 && separatorIndex < normalized.Length - 1)
                normalized = normalized.Substring(separatorIndex + 1);

            normalized = normalized.Replace(" ", string.Empty).Replace("_", string.Empty).Replace("-", string.Empty);
            return string.Equals(normalized, targetName, StringComparison.OrdinalIgnoreCase);

        }

        private static string GetLegacyInternalName(Component legacyCar)
        {
            var type = legacyCar.GetType();
            var field = type.GetField("InternalName", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
            if (field != null)
                return field.GetValue(legacyCar) as string;
            var property = type.GetProperty("InternalName", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
            return property?.GetValue(legacyCar, null) as string;
        }

    }


}
