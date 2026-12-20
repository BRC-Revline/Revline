using Revline.AllCityNetwork;
using Revline.Common;
using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace Revline.Plugin
{
    internal static class ItemBoxVisibilityManager
    {
        private const int StagingLayer = 31;
        private const float DiscoveryRetryInterval = 1f;
        private const int MaxDiscoveryAttempts = 4;
        private static readonly List<Transform> Boxes = new List<Transform>();
        private static int _sceneHandle = int.MinValue;
        private static bool? _lastHidden;
        private static float _nextDiscoveryTime;
        private static int _discoveryAttempts;
        private static bool _discoveryComplete;

        public static void Update()
        {
            var activeScene = SceneManager.GetActiveScene();
            var sceneChanged = _sceneHandle != activeScene.handle;
            if (sceneChanged)
            {
                _sceneHandle = activeScene.handle;
                Boxes.Clear();
                _lastHidden = null;
                _nextDiscoveryTime = 0f;
                _discoveryAttempts = 0;
                _discoveryComplete = false;
            }

            var controller = CarController.Instance;
            var hidden = controller != null && controller.CurrentCar != null && !ItemRaceActive();

            if (!_discoveryComplete && Time.unscaledTime >= _nextDiscoveryTime)
            {
                CacheItemBoxes(activeScene);
                _lastHidden = null;
                _discoveryAttempts++;
                if (Boxes.Count > 0 || _discoveryAttempts >= MaxDiscoveryAttempts)
                    _discoveryComplete = true;
                else
                    _nextDiscoveryTime = Time.unscaledTime + DiscoveryRetryInterval;
            }

            if (_lastHidden == hidden)
                return;

            SetItemBoxesActive(!hidden);
            _lastHidden = hidden;
        }

        private static bool ItemRaceActive()
        {
            if (CarController.OnlineRaceActive)
                return CarController.OnlineRaceItemsEnabled;
            var online = OnlineRaceManager.Instance;
            var quickRace = QuickRaceManager.Instance;
            return online != null && online.QuickRaceArrivalActive && quickRace != null && quickRace.IsActive && (!quickRace.IsCustomRaceActive || quickRace.ItemsEnabled);
        }

        private static void CacheItemBoxes(Scene activeScene)
        {
            Boxes.Clear();
            var transforms = Resources.FindObjectsOfTypeAll<Transform>();
            for (var i = 0; i < transforms.Length; i++)
            {
                var candidate = transforms[i];
                if (candidate == null)
                    continue;
                var itemBox = candidate.GetComponent<Revline.TrackToolbox.RevlineItemBox>();
                if (itemBox == null && candidate.name.IndexOf("ItemBox", StringComparison.OrdinalIgnoreCase) < 0)
                    continue;

                var scene = candidate.gameObject.scene;
                if (!scene.IsValid() || !scene.isLoaded || scene.handle != activeScene.handle || candidate.gameObject.layer == StagingLayer)
                    continue;

                Transform box;
                Transform breakParticles;
                TrackToolboxLookup.GetItemBoxParts(itemBox, candidate, out box, out breakParticles);
                if (box == null)
                    box = FindNamedDescendant(candidate, "Box");
                if (breakParticles == null)
                    breakParticles = FindNamedDescendant(candidate, "BreakParticles");
                if (box == null || breakParticles == null || Boxes.Contains(box))
                    continue;

                Boxes.Add(box);
            }
        }

        private static Transform FindNamedDescendant(Transform root, string name)
        {
            if (root == null)
                return null;

            for (var i = 0; i < root.childCount; i++)
            {
                var child = root.GetChild(i);
                if (child == null)
                    continue;
                if (string.Equals(child.name, name, StringComparison.OrdinalIgnoreCase))
                    return child;

                var nested = FindNamedDescendant(child, name);
                if (nested != null)
                    return nested;
            }

            return null;
        }

        private static void SetItemBoxesActive(bool active)
        {
            for (var i = Boxes.Count - 1; i >= 0; i--)
            {
                var box = Boxes[i];
                if (box == null)
                {
                    Boxes.RemoveAt(i);
                    continue;
                }

                box.gameObject.SetActive(active);
            }
        }
    }
}
