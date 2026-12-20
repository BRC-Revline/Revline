using System;
using System.Collections.Generic;
using Reptile;
using UnityEngine;

namespace Revline.Plugin
{
    internal static class ItemHazardInteraction
    {

        private static readonly List<ItemOilSpill> OilSpills = new List<ItemOilSpill>();
        private static readonly List<ItemProximityMine> ProximityMines = new List<ItemProximityMine>();
        private static readonly List<ItemBoomBox> BoomBoxes = new List<ItemBoomBox>();
        private static long _nextSpawnSequence;
        private static readonly Dictionary<int, bool> SplinePointColliders = new Dictionary<int, bool>();

        internal static bool IsNonAuthoritativeDamageTrigger(Transform trigger)
        {
            if (trigger == null)
                return false;
            var bomb = trigger.GetComponent<ItemBowlingBombProjectile>();
            if (bomb != null)
                return Revline.AllCityNetwork.NetworkController.IsNonAuthoritativeItem(bomb.OwnerCar);
            var vinyl = trigger.GetComponent<ItemVinylProjectile>();
            if (vinyl != null)
                return Revline.AllCityNetwork.NetworkController.IsNonAuthoritativeItem(vinyl.OwnerCar);
            var mask = trigger.GetComponent<DJMaskSpinoutTrigger>();
            if (mask != null)
                return Revline.AllCityNetwork.NetworkController.IsNonAuthoritativeItem(mask.OwnerCar);
            return false;
        }

        internal static bool IsSplinePointCollider(Collider collider)
        {
            var id = collider.GetInstanceID();
            if (SplinePointColliders.TryGetValue(id, out var splinePoint))
                return splinePoint;
            var transform = collider.transform;
            splinePoint = TimeTrialManager.TryParseRaceSplinePoint(transform.name, out _, out _)
                || (transform.parent != null && TimeTrialManager.TryParseRaceSplinePoint(transform.parent.name, out _, out _));
            SplinePointColliders[id] = splinePoint;
            return splinePoint;
        }

        internal static long Register(ItemOilSpill oilSpill)
        {
            CleanupHazards();
            OilSpills.Add(oilSpill);
            return ++_nextSpawnSequence;
        }

        internal static long Register(ItemProximityMine mine)
        {
            CleanupHazards();
            ProximityMines.Add(mine);
            return ++_nextSpawnSequence;
        }

        internal static long Register(ItemBoomBox boomBox)
        {
            CleanupHazards();
            BoomBoxes.Add(boomBox);
            return ++_nextSpawnSequence;
        }

        internal static void Unregister(ItemOilSpill oilSpill)
        {
            OilSpills.Remove(oilSpill);
        }

        internal static void Unregister(ItemProximityMine mine)
        {
            ProximityMines.Remove(mine);
        }

        internal static void Unregister(ItemBoomBox boomBox)
        {
            BoomBoxes.Remove(boomBox);
        }

        internal static void ResolveStacking(ItemOilSpill current)
        {
            if (current == null || !current.IsStackCandidate)
                return;

            Bounds currentBounds;
            if (!current.TryGetStackBounds(out currentBounds))
                return;

            CleanupHazards();

            for (var i = OilSpills.Count - 1; i >= 0; i--)
            {
                var other = OilSpills[i];
                if (other == null || other == current || !other.IsStackCandidate)
                    continue;

                Bounds otherBounds;
                if (!other.TryGetStackBounds(out otherBounds) || !currentBounds.Intersects(otherBounds))
                    continue;

                if (other.SpawnSequence > current.SpawnSequence)
                {
                    current.RemoveForStacking();
                    return;
                }

                if (other.SpawnSequence < current.SpawnSequence)
                    other.RemoveForStacking();
            }

            for (var i = ProximityMines.Count - 1; i >= 0; i--)
            {
                var other = ProximityMines[i];
                if (other == null || !other.IsStackCandidate)
                    continue;

                Bounds otherBounds;
                if (!other.TryGetStackBounds(out otherBounds) || !currentBounds.Intersects(otherBounds))
                    continue;

                if (other.SpawnSequence > current.SpawnSequence)
                {
                    current.RemoveForStacking();
                    return;
                }

                if (other.SpawnSequence < current.SpawnSequence)
                    other.RemoveForStacking();
            }

            for (var i = BoomBoxes.Count - 1; i >= 0; i--)
            {
                var other = BoomBoxes[i];
                if (other == null || !other.IsStackCandidate)
                    continue;

                Bounds otherBounds;
                if (!other.TryGetStackBounds(out otherBounds) || !currentBounds.Intersects(otherBounds))
                    continue;

                if (other.SpawnSequence > current.SpawnSequence)
                {
                    current.RemoveForStacking();
                    return;
                }

                if (other.SpawnSequence < current.SpawnSequence)
                    other.RemoveForStacking();
            }
        }

        internal static void ResolveStacking(ItemProximityMine current)
        {
            if (current == null || !current.IsStackCandidate)
                return;

            Bounds currentBounds;
            if (!current.TryGetStackBounds(out currentBounds))
                return;

            CleanupHazards();

            for (var i = OilSpills.Count - 1; i >= 0; i--)
            {
                var other = OilSpills[i];
                if (other == null || !other.IsStackCandidate)
                    continue;

                Bounds otherBounds;
                if (!other.TryGetStackBounds(out otherBounds) || !currentBounds.Intersects(otherBounds))
                    continue;

                if (other.SpawnSequence > current.SpawnSequence)
                {
                    current.RemoveForStacking();
                    return;
                }

                if (other.SpawnSequence < current.SpawnSequence)
                    other.RemoveForStacking();
            }

            for (var i = ProximityMines.Count - 1; i >= 0; i--)
            {
                var other = ProximityMines[i];
                if (other == null || other == current || !other.IsStackCandidate)
                    continue;

                Bounds otherBounds;
                if (!other.TryGetStackBounds(out otherBounds) || !currentBounds.Intersects(otherBounds))
                    continue;

                if (other.SpawnSequence > current.SpawnSequence)
                {
                    current.RemoveForStacking();
                    return;
                }

                if (other.SpawnSequence < current.SpawnSequence)
                    other.RemoveForStacking();
            }

            for (var i = BoomBoxes.Count - 1; i >= 0; i--)
            {
                var other = BoomBoxes[i];
                if (other == null || !other.IsStackCandidate)
                    continue;

                Bounds otherBounds;
                if (!other.TryGetStackBounds(out otherBounds) || !currentBounds.Intersects(otherBounds))
                    continue;

                if (other.SpawnSequence > current.SpawnSequence)
                {
                    current.RemoveForStacking();
                    return;
                }

                if (other.SpawnSequence < current.SpawnSequence)
                    other.RemoveForStacking();
            }
        }


        internal static void ResolveStacking(ItemBoomBox current)
        {
            if (current == null || !current.IsStackCandidate)
                return;

            Bounds currentBounds;
            if (!current.TryGetStackBounds(out currentBounds))
                return;

            CleanupHazards();

            for (var i = OilSpills.Count - 1; i >= 0; i--)
            {
                var other = OilSpills[i];
                if (other == null || !other.IsStackCandidate)
                    continue;

                Bounds otherBounds;
                if (!other.TryGetStackBounds(out otherBounds) || !currentBounds.Intersects(otherBounds))
                    continue;

                if (other.SpawnSequence > current.SpawnSequence)
                {
                    current.RemoveForStacking();
                    return;
                }

                if (other.SpawnSequence < current.SpawnSequence)
                    other.RemoveForStacking();
            }

            for (var i = ProximityMines.Count - 1; i >= 0; i--)
            {
                var other = ProximityMines[i];
                if (other == null || !other.IsStackCandidate)
                    continue;

                Bounds otherBounds;
                if (!other.TryGetStackBounds(out otherBounds) || !currentBounds.Intersects(otherBounds))
                    continue;

                if (other.SpawnSequence > current.SpawnSequence)
                {
                    current.RemoveForStacking();
                    return;
                }

                if (other.SpawnSequence < current.SpawnSequence)
                    other.RemoveForStacking();
            }

            for (var i = BoomBoxes.Count - 1; i >= 0; i--)
            {
                var other = BoomBoxes[i];
                if (other == null || other == current || !other.IsStackCandidate)
                    continue;

                Bounds otherBounds;
                if (!other.TryGetStackBounds(out otherBounds) || !currentBounds.Intersects(otherBounds))
                    continue;

                if (other.SpawnSequence > current.SpawnSequence)
                {
                    current.RemoveForStacking();
                    return;
                }

                if (other.SpawnSequence < current.SpawnSequence)
                    other.RemoveForStacking();
            }
        }

        private static void CleanupHazards()
        {
            for (var i = OilSpills.Count - 1; i >= 0; i--)
            {
                if (OilSpills[i] == null)
                    OilSpills.RemoveAt(i);
            }

            for (var i = ProximityMines.Count - 1; i >= 0; i--)
            {
                if (ProximityMines[i] == null)
                    ProximityMines.RemoveAt(i);
            }

            for (var i = BoomBoxes.Count - 1; i >= 0; i--)
            {
                if (BoomBoxes[i] == null)
                    BoomBoxes.RemoveAt(i);
            }
        }
        internal static int FindOverlappingDamageTriggers(Collider source, Collider[] results)
        {
            if (source == null || results == null || results.Length == 0 || !source.enabled)
                return 0;

            var bounds = source.bounds;
            if (bounds.extents.sqrMagnitude <= 0.000001f)
                return 0;

            return Physics.OverlapBoxNonAlloc(
                bounds.center,
                bounds.extents,
                results,
                Quaternion.identity,
                ~0,
                QueryTriggerInteraction.Collide);
        }

        internal static bool IsDamageTrigger(Collider other)
        {
            if (other == null)
                return false;
            if (Revline.Common.TrackToolboxLookup.Get(other.transform).Hazard != null)
                return true;

            var candidate = other.transform;
            while (candidate != null)
            {
                var name = candidate.name;
                if (NormalizedNameEquals(name, "spinouttrigger")
                    || NormalizedNameEquals(name, "squashtrigger")
                    || NormalizedNameEquals(name, "squishtrigger")
                    || NormalizedNameEquals(name, "tumbletrigger"))
                    return true;

                candidate = candidate.parent;
            }

            return false;
        }

        internal static bool IsDeathPlaneTrigger(Collider other)
        {
            if (other == null)
                return false;
            if (other.GetComponentInParent<Teleport>() == null)
                return false;

            return Revline.Common.TrackToolboxLookup.Get(other.transform).DeathPlane != null || other.transform.name.IndexOf("Death", StringComparison.OrdinalIgnoreCase) >= 0;
        }

        private static bool NormalizedNameEquals(string name, string target)
        {
            var targetIndex = 0;
            for (var i = 0; i < name.Length; i++)
            {
                var c = name[i];
                if (c == ' ' || c == '_' || c == '-')
                    continue;
                if (targetIndex >= target.Length)
                    return false;
                if (char.ToLowerInvariant(c) != target[targetIndex])
                    return false;
                targetIndex++;
            }
            return targetIndex == target.Length;
        }
    }
}
