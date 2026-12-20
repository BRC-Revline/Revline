using Revline.Common;
using Reptile;
using System.IO;
using UnityEngine;
using TMPro;

namespace Revline.Plugin
{
    internal sealed partial class TimeTrialManager : MonoBehaviour
    {
        // UI font loading
        internal static TMP_FontAsset GetPlasticAlp50Font()
        {
            return CarSpeedometerHud.GetHudFont() ?? GetPlasticFont();
        }

        internal static TMP_FontAsset GetPlasticFont()
        {
            if (_plasticFontLoadAttempted)
                return _plasticFont;
            _plasticFontLoadAttempted = true;
            try
            {
                var assemblyDirectory = Path.GetDirectoryName(typeof(TimeTrialManager).Assembly.Location);
                if (string.IsNullOrEmpty(assemblyDirectory))
                    return null;
                var fontPath = Path.Combine(assemblyDirectory, "assets", "fonts", "2051PLASTIC-ALP51.otf");
                if (!File.Exists(fontPath))
                    return null;
                var sourceFont = new Font(fontPath);
                if (sourceFont == null)
                    return null;
                _plasticFont = RevlineTextOutline.CreateFontAsset(sourceFont);
                if (_plasticFont != null)
                    _plasticFont.name = "2051PLASTIC-ALP51";
            }
            catch
            {
                _plasticFont = null;
            }
            return _plasticFont;
        }
    }
}
