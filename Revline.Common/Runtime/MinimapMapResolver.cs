using BepInEx;
using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;

namespace Revline.Common
{
    internal static class MinimapMapResolver
    {
        private static Type apiManagerType;
        private static Type apiType;
        private static Type stageType;
        private static object api;
        private static bool apiResolveAttempted;
        private static readonly Dictionary<int, string> InternalNameByStageId = new Dictionary<int, string>();
        private static readonly Dictionary<string, string> BrcMapDirectoryByInternalName = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

        internal static bool TryGetCurrentMapDirectory(int stageId, out string directory, out string mapName)
        {
            directory = null;
            mapName = null;

            if (!InternalNameByStageId.TryGetValue(stageId, out var internalName))
            {
                internalName = ResolveInternalName(stageId);
                if (!string.IsNullOrEmpty(internalName))
                    InternalNameByStageId[stageId] = internalName;
            }

            if (string.IsNullOrEmpty(internalName))
                return false;

            if (BrcMapDirectoryByInternalName.TryGetValue(internalName, out directory))
            {
                mapName = internalName;
                return !string.IsNullOrEmpty(directory);
            }

            directory = FindBrcMapDirectory(internalName);
            BrcMapDirectoryByInternalName[internalName] = directory;
            mapName = internalName;
            return !string.IsNullOrEmpty(directory);
        }

        private static string ResolveInternalName(int stageId)
        {
            try
            {
                ResolveApi();
                if (api == null)
                    return null;

                var getStageMethod = apiType.GetMethod("GetCustomStageByID", BindingFlags.Instance | BindingFlags.Public);
                var customStage = getStageMethod?.Invoke(api, new object[] { stageId });
                if (customStage == null)
                    return null;

                var internalNameProperty = stageType.GetProperty("InternalName");
                return internalNameProperty?.GetValue(customStage) as string;
            }
            catch
            {
                return null;
            }
        }

        private static void ResolveApi()
        {
            if (apiResolveAttempted)
                return;
            apiResolveAttempted = true;

            apiManagerType = FindType("MapStation.API.APIManager");
            apiType = FindType("MapStation.API.IMapStationAPI");
            stageType = FindType("MapStation.API.ICustomStage");
            if (apiManagerType == null || apiType == null || stageType == null)
                return;

            var field = apiManagerType.GetField("API", BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic);
            api = field?.GetValue(null);
        }

        private static string FindBrcMapDirectory(string internalName)
        {
            if (string.IsNullOrEmpty(Paths.PluginPath) || !Directory.Exists(Paths.PluginPath))
                return null;

            try
            {
                var fileName = internalName + ".brcmap";
                foreach (var candidate in Directory.EnumerateFiles(Paths.PluginPath, fileName, SearchOption.AllDirectories))
                    return Path.GetDirectoryName(candidate);

                foreach (var candidate in Directory.EnumerateFiles(Paths.PluginPath, "*.brcmap", SearchOption.AllDirectories))
                {
                    if (string.Equals(Path.GetFileNameWithoutExtension(candidate), internalName, StringComparison.OrdinalIgnoreCase))
                        return Path.GetDirectoryName(candidate);
                }
            }
            catch
            {
                return null;
            }

            return null;
        }

        private static Type FindType(string fullName)
        {
            foreach (var assembly in AppDomain.CurrentDomain.GetAssemblies())
            {
                var type = assembly.GetType(fullName, false);
                if (type != null)
                    return type;
            }
            return null;
        }


    }
}
