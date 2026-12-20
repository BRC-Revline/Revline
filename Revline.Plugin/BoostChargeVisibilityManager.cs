using Reptile;
using Revline.Common;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace Revline.Plugin
{
    internal static class BoostChargeVisibilityManager
    {
        private const int StagingLayer = 31;
        private const float DiscoveryRetryInterval = 1f;
        private const int MaxDiscoveryAttempts = 4;
        private static readonly List<Pickup> CachedPickups = new List<Pickup>();
        private static bool? _lastHidden;
        private static bool _allowActivation;
        private static int _sceneHandle = int.MinValue;
        private static float _nextDiscoveryTime;
        private static int _discoveryAttempts;
        private static bool _discoveryComplete;

        public static void Update()
        {
            var activeScene = SceneManager.GetActiveScene();
            if (_sceneHandle != activeScene.handle)
            {
                _sceneHandle = activeScene.handle;
                CachedPickups.Clear();
                _lastHidden = null;
                _nextDiscoveryTime = 0f;
                _discoveryAttempts = 0;
                _discoveryComplete = false;
            }

            var controller = CarController.Instance;
            var hidden = controller != null && controller.CurrentCar != null && PluginCarConfig.IsRaceSessionActive() && (!CarController.OnlineRaceActive || !CarController.OnlineRaceItemsEnabled);

            if (!_discoveryComplete && Time.unscaledTime >= _nextDiscoveryTime)
            {
                CacheBoostCharges(activeScene);
                _discoveryAttempts++;
                if (CachedPickups.Count > 0 || _discoveryAttempts >= MaxDiscoveryAttempts)
                    _discoveryComplete = true;
                else
                    _nextDiscoveryTime = Time.unscaledTime + DiscoveryRetryInterval;
            }

            if (_lastHidden == hidden)
                return;

            SetBoostChargesActive(!hidden);
            _lastHidden = hidden;
        }

        internal static bool ShouldBlockActivation(Pickup pickup)
        {
            if (_allowActivation || pickup == null)
                return false;

            if (pickup.pickupType != Pickup.PickUpType.BOOST_CHARGE && pickup.pickupType != Pickup.PickUpType.BOOST_BIG_CHARGE)
                return false;

            var controller = CarController.Instance;
            return controller != null && controller.CurrentCar != null && PluginCarConfig.IsRaceSessionActive() && (!CarController.OnlineRaceActive || !CarController.OnlineRaceItemsEnabled);
        }

        internal static void SetPickupActive(Pickup pickup, bool active)
        {
            if (pickup == null)
                return;

            if (!active)
            {
                pickup.SetPickupActive(false);
                return;
            }

            _allowActivation = true;
            try
            {
                pickup.SetPickupActive(true);
            }
            finally
            {
                _allowActivation = false;
            }
        }

        private static void CacheBoostCharges(Scene activeScene)
        {
            CachedPickups.Clear();
            var pickups = Resources.FindObjectsOfTypeAll<Pickup>();
            for (var index = 0; index < pickups.Length; index++)
            {
                var pickup = pickups[index];
                if (pickup == null || (pickup.pickupType != Pickup.PickUpType.BOOST_CHARGE && pickup.pickupType != Pickup.PickUpType.BOOST_BIG_CHARGE))
                    continue;

                var scene = pickup.gameObject.scene;
                if (!scene.IsValid() || !scene.isLoaded || scene.handle != activeScene.handle || pickup.gameObject.layer == StagingLayer)
                    continue;

                CachedPickups.Add(pickup);
            }
        }

        private static void SetBoostChargesActive(bool active)
        {
            for (var index = CachedPickups.Count - 1; index >= 0; index--)
            {
                var pickup = CachedPickups[index];
                if (pickup == null)
                {
                    CachedPickups.RemoveAt(index);
                    continue;
                }

                SetPickupActive(pickup, active);
            }
        }
    }
}
