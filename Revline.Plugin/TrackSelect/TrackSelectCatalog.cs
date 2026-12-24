using BepInEx;
using BepInEx.Bootstrap;
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Threading.Tasks;
using Revline.ExpansionPak;

namespace Revline.Plugin.TrackSelect
{
    internal sealed class TrackSelectEntry
    {
        internal string BrcMapPath;
        internal string MinimapPath;
        internal string DisplayName;
        internal string InternalName;
        internal int StageId = int.MinValue;
        internal int DiscoveryIndex;
    }

    internal static class TrackSelectCatalog
    {
        private static readonly object Sync = new object();
        private static readonly HashSet<string> ExcludedMaps = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { "revline.vellacity" };
        private static Task<List<TrackSelectEntry>> _entriesTask;

        internal static Task<List<TrackSelectEntry>> GetEntriesAsync()
        {
            lock (Sync)
                return _entriesTask ?? (_entriesTask = Task.Run(() => Scan()));
        }

        private static List<TrackSelectEntry> Scan()
        {
            var entries = new List<TrackSelectEntry>();
            var root = Paths.PluginPath;
            if (string.IsNullOrEmpty(root) || !Directory.Exists(root))
                return entries;

            try
            {
                var index = 0;
                foreach (var brcMapPath in Directory.EnumerateFiles(root, "*.brcmap", SearchOption.AllDirectories))
                {
                    var directory = Path.GetDirectoryName(brcMapPath);
                    var stem = Path.GetFileNameWithoutExtension(brcMapPath);
                    if (ExcludedMaps.Contains(stem))
                        continue;
                    var minimapPath = Path.Combine(directory, stem + ".minimap.png");
                    if (!File.Exists(minimapPath))
                        continue;

                    entries.Add(new TrackSelectEntry
                    {
                        BrcMapPath = Path.GetFullPath(brcMapPath),
                        MinimapPath = Path.GetFullPath(minimapPath),
                        DisplayName = stem,
                        InternalName = stem,
                        DiscoveryIndex = index++
                    });
                }
            }
            catch
            {
            }

            return entries;
        }
    }

    public enum TrackSet
    {
        Tracks,
        EncoreTracks,
        CommunityTracks,
        CTRPack,
        MarioKartPack,
        Custom
    }

    internal static class TrackSets
    {
        internal static int QuickRaceRevision { get; private set; }

        private static string[] Tracks =
        {
            "constructionsite",
            "sealine",
            "seaport",
            "lavacrusher",
            "reugendarx",
            "voidcircuit"
        };

        private static string[] EncoreTracks = Array.Empty<string>();
        private static string[] CommunityTracks = Array.Empty<string>();
        private static string[] CTRPack = Array.Empty<string>();
        private static string[] MarioKartPack = Array.Empty<string>();

        internal static string[] RevlineTracks => Tracks;

        private static readonly Dictionary<string, TrackSet> SetsByName = new Dictionary<string, TrackSet>();
        private static readonly Dictionary<string, int> OrderByName = new Dictionary<string, int>();

        static TrackSets()
        {
            if (Chainloader.PluginInfos.ContainsKey(Plugin.ExpansionPakGuid))
                LoadExpansionPak();
            Add(Tracks, TrackSet.Tracks);
            Add(CTRPack, TrackSet.CTRPack);
            Add(MarioKartPack, TrackSet.MarioKartPack);
            Add(EncoreTracks, TrackSet.EncoreTracks);
            Add(CommunityTracks, TrackSet.CommunityTracks);
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        private static void LoadExpansionPak()
        {
            QuickRaceRevision = QuickRaceQueue.Revision;
            Tracks = QuickRaceQueue.Tracks;
            EncoreTracks = QuickRaceQueue.EncoreTracks;
            CommunityTracks = QuickRaceQueue.CommunityTracks;
            CTRPack = QuickRaceQueue.CTRPack;
            MarioKartPack = QuickRaceQueue.MarioKartPack;
        }

        private static void Add(string[] names, TrackSet set)
        {
            for (var i = 0; i < names.Length; i++)
            {
                var name = TrackSelectMapStation.NormalizeName(names[i]);
                SetsByName[name] = set;
                OrderByName[name] = i;
            }
        }

        internal static TrackSet Get(TrackSelectEntry entry)
        {
            return SetsByName.TryGetValue(GetKey(entry), out var set) ? set : TrackSet.Custom;
        }

        internal static int GetOrder(TrackSelectEntry entry)
        {
            return OrderByName.TryGetValue(GetKey(entry), out var order) ? order : int.MaxValue;
        }

        private static string GetKey(TrackSelectEntry entry)
        {
            return GetKey(entry.InternalName);
        }

        internal static string GetKey(string internalName)
        {
            var name = internalName ?? string.Empty;
            var separator = name.IndexOf('.');
            return TrackSelectMapStation.NormalizeName(separator >= 0 ? name.Substring(separator + 1) : name);
        }

        internal static List<string> GetMissingQuickRaceTracks(List<TrackSelectEntry> entries)
        {
            var installed = new HashSet<string>();
            if (entries != null)
            {
                for (var i = 0; i < entries.Count; i++)
                {
                    if (entries[i].StageId != int.MinValue)
                        installed.Add(GetKey(entries[i]));
                }
            }
            var missing = new List<string>();
            AddMissing(Tracks, installed, missing);
            AddMissing(EncoreTracks, installed, missing);
            AddMissing(CommunityTracks, installed, missing);
            AddMissing(CTRPack, installed, missing);
            AddMissing(MarioKartPack, installed, missing);
            return missing;
        }

        private static void AddMissing(string[] names, HashSet<string> installed, List<string> missing)
        {
            for (var i = 0; i < names.Length; i++)
            {
                if (!installed.Contains(TrackSelectMapStation.NormalizeName(names[i])))
                    missing.Add(names[i]);
            }
        }

        // Everything but defined are pulled in Quick Race
        internal static bool InQuickRace(TrackSelectEntry entry)
        {
            return Get(entry) != TrackSet.Custom;
        }
    }

    internal static class TrackSelectMapStation
    {
        private sealed class StageInfo
        {
            internal int StageId;
            internal string DisplayName;
            internal string InternalName;
            internal string BrcMapPath;
        }

        private static List<StageInfo> _stages;

        internal static int GetStageId(string trackKey)
        {
            if (_stages == null || _stages.Count == 0)
                _stages = GetStages();
            for (var i = 0; i < _stages.Count; i++)
            {
                if (TrackSets.GetKey(_stages[i].InternalName) == trackKey)
                    return _stages[i].StageId;
            }
            return int.MinValue;
        }

        internal static void ResolveStages(List<TrackSelectEntry> entries)
        {
            if (entries == null || entries.Count == 0)
                return;

            if (_stages == null || _stages.Count == 0)
                _stages = GetStages();
            var stages = _stages;
            if (stages.Count == 0)
                return;

            var byPath = new Dictionary<string, StageInfo>(StringComparer.OrdinalIgnoreCase);
            var byInternalName = BuildUniqueNameMap(stages, stage => stage.InternalName);
            var byDisplayName = BuildUniqueNameMap(stages, stage => stage.DisplayName);

            for (var i = 0; i < stages.Count; i++)
            {
                var stage = stages[i];
                if (!string.IsNullOrEmpty(stage.BrcMapPath))
                    byPath[NormalizePath(stage.BrcMapPath)] = stage;
            }

            for (var i = 0; i < entries.Count; i++)
            {
                var entry = entries[i];
                StageInfo stage = null;
                byPath.TryGetValue(NormalizePath(entry.BrcMapPath), out stage);
                if (stage == null)
                    byInternalName.TryGetValue(NormalizeName(entry.InternalName), out stage);
                if (stage == null)
                    byDisplayName.TryGetValue(NormalizeName(entry.DisplayName), out stage);
                if (stage == null)
                    continue;

                entry.StageId = stage.StageId;
                if (!string.IsNullOrWhiteSpace(stage.DisplayName))
                    entry.DisplayName = stage.DisplayName;
                if (!string.IsNullOrWhiteSpace(stage.InternalName))
                    entry.InternalName = stage.InternalName;
            }
        }

        private static Dictionary<string, StageInfo> BuildUniqueNameMap(List<StageInfo> stages, Func<StageInfo, string> selector)
        {
            var result = new Dictionary<string, StageInfo>(StringComparer.OrdinalIgnoreCase);
            var duplicates = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            for (var i = 0; i < stages.Count; i++)
            {
                var name = NormalizeName(selector(stages[i]));
                if (string.IsNullOrEmpty(name))
                    continue;
                if (result.ContainsKey(name))
                {
                    duplicates.Add(name);
                    continue;
                }
                result[name] = stages[i];
            }

            foreach (var duplicate in duplicates)
                result.Remove(duplicate);
            return result;
        }

        private static List<StageInfo> GetStages()
        {
            var result = new List<StageInfo>();
            try
            {
                var apiManagerType = FindType("MapStation.API.APIManager");
                var apiType = FindType("MapStation.API.IMapStationAPI");
                var stageType = FindType("MapStation.API.ICustomStage");
                if (apiManagerType == null || apiType == null || stageType == null)
                    return result;

                var apiField = apiManagerType.GetField("API", BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic);
                var api = apiField?.GetValue(null);
                if (api == null)
                    return result;

                var customStagesProperty = apiType.GetProperty("CustomStages", BindingFlags.Instance | BindingFlags.Public);
                var customStages = customStagesProperty?.GetValue(api) as IEnumerable;
                if (customStages == null)
                    return result;

                var stageIdProperty = stageType.GetProperty("StageID");
                var displayNameProperty = stageType.GetProperty("DisplayName");
                var internalNameProperty = stageType.GetProperty("InternalName");
                foreach (var customStage in customStages)
                {
                    if (customStage == null)
                        continue;
                    result.Add(new StageInfo
                    {
                        StageId = Convert.ToInt32(stageIdProperty.GetValue(customStage)),
                        DisplayName = displayNameProperty?.GetValue(customStage) as string,
                        InternalName = internalNameProperty?.GetValue(customStage) as string,
                        BrcMapPath = FindRuntimePath(customStage, 0, new HashSet<object>())
                    });
                }
            }
            catch
            {
            }

            return result;
        }

        private static string FindRuntimePath(object instance, int depth, HashSet<object> visited)
        {
            if (instance == null || depth > 2 || !visited.Add(instance))
                return null;

            var type = instance.GetType();
            var flags = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
            foreach (var property in type.GetProperties(flags))
            {
                if (property.GetIndexParameters().Length != 0)
                    continue;
                object value;
                try
                {
                    value = property.GetValue(instance);
                }
                catch
                {
                    continue;
                }
                var path = ResolveRuntimeValue(value, depth, visited);
                if (!string.IsNullOrEmpty(path))
                    return path;
            }

            foreach (var field in type.GetFields(flags))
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
                var path = ResolveRuntimeValue(value, depth, visited);
                if (!string.IsNullOrEmpty(path))
                    return path;
            }

            return null;
        }

        private static string ResolveRuntimeValue(object value, int depth, HashSet<object> visited)
        {
            if (value is string text)
            {
                if (text.EndsWith(".brcmap", StringComparison.OrdinalIgnoreCase) && File.Exists(text))
                    return Path.GetFullPath(text);
                return null;
            }

            if (value == null || value is UnityEngine.Object)
                return null;
            var type = value.GetType();
            if (type.IsPrimitive || type.IsEnum || type == typeof(decimal))
                return null;
            return FindRuntimePath(value, depth + 1, visited);
        }

        private static string NormalizePath(string path)
        {
            if (string.IsNullOrEmpty(path))
                return string.Empty;
            try
            {
                return Path.GetFullPath(path).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
            }
            catch
            {
                return path;
            }
        }

        internal static string NormalizeName(string value)
        {
            if (string.IsNullOrWhiteSpace(value))
                return string.Empty;
            var chars = value.ToCharArray();
            var length = 0;
            for (var i = 0; i < chars.Length; i++)
            {
                if (char.IsLetterOrDigit(chars[i]))
                    chars[length++] = char.ToLowerInvariant(chars[i]);
            }
            return new string(chars, 0, length);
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
