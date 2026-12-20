using BepInEx;
using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;

namespace Revline.Music
{
    internal static class CurrentMapFileResolver
    {
        internal static string FindBrcMap(MapStationStageInfo stage)
        {
            if (stage == null)
            {
                return null;
            }

            string runtimePath = FindRuntimePath(stage.RuntimeStage, 0, new HashSet<object>());
            if (!string.IsNullOrEmpty(runtimePath))
            {
                return runtimePath;
            }

            string[] names =
            {
                stage.InternalName,
                stage.DisplayName
            };

            foreach (string name in names)
            {
                string path = FindByName(name);
                if (!string.IsNullOrEmpty(path))
                {
                    return path;
                }
            }

            return FindBySidecar(stage);
        }

        private static string FindRuntimePath(object instance, int depth, HashSet<object> visited)
        {
            if (instance == null || depth > 2 || !visited.Add(instance))
            {
                return null;
            }

            Type type = instance.GetType();
            BindingFlags flags = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;

            foreach (PropertyInfo property in type.GetProperties(flags))
            {
                if (property.GetIndexParameters().Length != 0)
                {
                    continue;
                }

                object value;
                try
                {
                    value = property.GetValue(instance);
                }
                catch
                {
                    continue;
                }

                string path = ResolveValue(value, depth, visited);
                if (!string.IsNullOrEmpty(path))
                {
                    return path;
                }
            }

            foreach (FieldInfo field in type.GetFields(flags))
            {
                object value;
                try
                {
                    value = field.GetValue(instance);
                }
                catch
                {
                    continue;
                }

                string path = ResolveValue(value, depth, visited);
                if (!string.IsNullOrEmpty(path))
                {
                    return path;
                }
            }

            return null;
        }

        private static string ResolveValue(object value, int depth, HashSet<object> visited)
        {
            if (value is string text)
            {
                if (text.EndsWith(".brcmap", StringComparison.OrdinalIgnoreCase) && File.Exists(text))
                {
                    return Path.GetFullPath(text);
                }

                return null;
            }

            if (value == null)
            {
                return null;
            }

            Type type = value.GetType();
            if (type.IsPrimitive || type.IsEnum || type == typeof(decimal))
            {
                return null;
            }

            return FindRuntimePath(value, depth + 1, visited);
        }

        private static string FindByName(string name)
        {
            if (string.IsNullOrWhiteSpace(name))
            {
                return null;
            }

            string expectedFileName = SanitizeFileName(name) + ".brcmap";

            try
            {
                foreach (string path in Directory.EnumerateFiles(Paths.PluginPath, expectedFileName, SearchOption.AllDirectories))
                {
                    return path;
                }
            }
            catch (Exception exception)
            {
                Plugin.LogSource.LogWarning($"Couldn't search for '{expectedFileName}': {exception.Message}");
            }

            return null;
        }

        private static string FindBySidecar(MapStationStageInfo stage)
        {
            string match = null;

            try
            {
                foreach (string metadataPath in Directory.EnumerateFiles(Paths.PluginPath, "*.music.json", SearchOption.AllDirectories))
                {
                    string directory = Path.GetDirectoryName(metadataPath);
                    string stem = Path.GetFileName(metadataPath).Substring(0, Path.GetFileName(metadataPath).Length - ".music.json".Length);
                    string brcmapPath = Path.Combine(directory, stem + ".brcmap");
                    if (!File.Exists(brcmapPath))
                    {
                        continue;
                    }

                    if (NamesMatch(stem, stage.InternalName) || NamesMatch(stem, stage.DisplayName))
                    {
                        return brcmapPath;
                    }

                    if (match != null)
                    {
                        match = null;
                        break;
                    }

                    match = brcmapPath;
                }
            }
            catch (Exception exception)
            {
                Plugin.LogSource.LogWarning($"Could not locate map music metadata: {exception.Message}");
            }

            return match;
        }

        private static bool NamesMatch(string left, string right)
        {
            return !string.IsNullOrWhiteSpace(left)
                && !string.IsNullOrWhiteSpace(right)
                && string.Equals(Normalize(left), Normalize(right), StringComparison.OrdinalIgnoreCase);
        }

        private static string Normalize(string value)
        {
            char[] chars = value.ToCharArray();
            int length = 0;
            foreach (char character in chars)
            {
                if (char.IsLetterOrDigit(character))
                {
                    chars[length++] = char.ToLowerInvariant(character);
                }
            }

            return new string(chars, 0, length);
        }

        private static string SanitizeFileName(string value)
        {
            foreach (char invalidCharacter in Path.GetInvalidFileNameChars())
            {
                value = value.Replace(invalidCharacter, '_');
            }

            return value;
        }
    }
}
