using BombRushMP.Plugin;
using UnityEngine;

namespace Revline.AllCityNetwork
{
    public sealed class MinimapController : MonoBehaviour
    {
        private static MinimapController _instance;
        private bool _suppressed;
        private bool _previousShowMinimap;
        private bool _hasPreviousShowMinimap;

        public static void Initialize()
        {
            if (_instance != null)
                return;

            var gameObject = new GameObject("Revline Minimap Controller");
            DontDestroyOnLoad(gameObject);
            _instance = gameObject.AddComponent<MinimapController>();
        }

        public static void SetRaceSuppressed(bool suppressed)
        {
            if (_instance == null)
                Initialize();
            if (_instance != null)
                _instance.SetSuppressed(suppressed);
        }

        private void SetSuppressed(bool suppressed)
        {
            if (_suppressed == suppressed)
                return;

            if (suppressed)
            {
                var settings = MPSettings.Instance;
                if (settings == null)
                    return;

                _previousShowMinimap = settings.ShowMinimap;
                _hasPreviousShowMinimap = true;
                _suppressed = true;
                settings.ShowMinimap = false;
                return;
            }

            _suppressed = false;
            RestoreMinimapPreference();
        }

        private void Update()
        {
            if (!_suppressed)
                return;

            var settings = MPSettings.Instance;
            if (settings != null && settings.ShowMinimap)
                settings.ShowMinimap = false;
        }

        private void RestoreMinimapPreference()
        {
            if (!_hasPreviousShowMinimap)
                return;

            var settings = MPSettings.Instance;
            if (settings != null)
                settings.ShowMinimap = _previousShowMinimap;
            _hasPreviousShowMinimap = false;
        }

        private void OnDestroy()
        {
            _suppressed = false;
            RestoreMinimapPreference();
            if (_instance == this)
                _instance = null;
        }
    }
}
