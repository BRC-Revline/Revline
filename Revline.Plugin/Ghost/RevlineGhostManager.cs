using BepInEx.Bootstrap;
using Reptile;
using System;
using System.Collections.Generic;
using System.IO;
using Revline.Plugin.TrackSelect;

namespace Revline.Plugin.Ghost
{
    internal enum RevlineGhostKind
    {
        None,
        PersonalBest,
        WorldRecord,
        NextBest,
        Revette,
        Developer,
        Celine
    }

    internal static class RevlineGhostManager
    {
        private const string GhostFileExtension = ".revghost";
        private const string TempGhostFileExtension = ".tempghost";
        private static string _pluginGhostsDirectory;
        private static readonly Dictionary<Stage, HashSet<RevlineGhostKind>> SelectedGhostKindsByStage = new Dictionary<Stage, HashSet<RevlineGhostKind>>();
        private static readonly Dictionary<Stage, HashSet<string>> SelectedPersonalGhostPathsByStage = new Dictionary<Stage, HashSet<string>>();
        private static readonly Dictionary<string, CachedDocumentGhost> DocumentGhostCache = new Dictionary<string, CachedDocumentGhost>(StringComparer.OrdinalIgnoreCase);

        private sealed class CachedDocumentGhost
        {
            internal DateTime LastWriteTimeUtc;
            internal RevlineGhost Ghost;
        }

        internal static void Initialize(string pluginDirectory)
        {
            _pluginGhostsDirectory = Path.Combine(pluginDirectory, "ghosts");
            try
            {
                Directory.CreateDirectory(_pluginGhostsDirectory);
            }
            catch
            {
            }
        }

        private static string DocumentsGhostsDirectory
        {
            get
            {
                var documents = Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments, Environment.SpecialFolderOption.DoNotVerify);
                return Path.Combine(documents, "Bomb Rush Cyberfunk Modding", "Revline", "ghosts");
            }
        }

        internal static bool IsGhostKindSelected(Stage stage, RevlineGhostKind kind)
        {
            return SelectedGhostKindsByStage.TryGetValue(stage, out var kinds) && kinds.Contains(kind);
        }

        internal static void ToggleGhostKind(Stage stage, RevlineGhostKind kind)
        {
            if (!SelectedGhostKindsByStage.TryGetValue(stage, out var kinds))
            {
                kinds = new HashSet<RevlineGhostKind>();
                SelectedGhostKindsByStage[stage] = kinds;
            }
            if (!kinds.Remove(kind))
                kinds.Add(kind);
        }

        internal static void DeselectGhostKind(Stage stage, RevlineGhostKind kind)
        {
            if (SelectedGhostKindsByStage.TryGetValue(stage, out var kinds))
                kinds.Remove(kind);
        }

        internal static bool IsPersonalGhostPathSelected(Stage stage, string path)
        {
            return !string.IsNullOrEmpty(path) && SelectedPersonalGhostPathsByStage.TryGetValue(stage, out var paths) && paths.Contains(path);
        }

        internal static void TogglePersonalGhostPath(Stage stage, string path)
        {
            if (string.IsNullOrEmpty(path))
                return;
            if (!SelectedPersonalGhostPathsByStage.TryGetValue(stage, out var paths))
            {
                paths = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                SelectedPersonalGhostPathsByStage[stage] = paths;
            }
            if (!paths.Remove(path))
                paths.Add(path);
        }

        internal static bool HasSelectedGhosts(Stage stage)
        {
            return (SelectedGhostKindsByStage.TryGetValue(stage, out var kinds) && kinds.Count > 0)
                || (SelectedPersonalGhostPathsByStage.TryGetValue(stage, out var paths) && paths.Count > 0);
        }

        internal static void ClearSelectedGhosts(Stage stage)
        {
            SelectedGhostKindsByStage.Remove(stage);
            SelectedPersonalGhostPathsByStage.Remove(stage);
        }

        internal static void GetSelectedGhosts(Stage stage, List<RevlineGhost> ghosts)
        {
            ghosts.Clear();
            if (SelectedGhostKindsByStage.TryGetValue(stage, out var kinds))
            {
                foreach (var kind in kinds)
                    AddSelectedGhost(ghosts, LoadGhostKind(stage, kind));
            }
            if (SelectedPersonalGhostPathsByStage.TryGetValue(stage, out var paths))
            {
                foreach (var path in paths)
                {
                    if (File.Exists(path))
                    {
                        var ghost = LoadCachedDocumentGhost(path);
                        if (IsDocumentGhostForStage(path, stage, true) && IsPlaybackCompatibleGhost(RevlineGhostOnline.GetTrackInfo(stage), ghost))
                            AddSelectedGhost(ghosts, ghost);
                    }
                }
            }
            ghosts.Sort((left, right) => left.FinishTime.CompareTo(right.FinishTime));
        }

        private static void AddSelectedGhost(List<RevlineGhost> ghosts, RevlineGhost ghost)
        {
            if (ghost != null && ghost.Frames.Count > 0 && !ghosts.Contains(ghost))
                ghosts.Add(ghost);
        }

        private static RevlineGhost LoadGhostKind(Stage stage, RevlineGhostKind kind)
        {
            switch (kind)
            {
                case RevlineGhostKind.PersonalBest:
                    return LoadPersonalBest(stage);
                case RevlineGhostKind.WorldRecord:
                case RevlineGhostKind.NextBest:
                    return RevlineGhostOnline.LoadCachedGhost(stage, kind);
                case RevlineGhostKind.Revette:
                    return LoadPackagedGhost(stage, "revette");
                case RevlineGhostKind.Developer:
                    return LoadPackagedGhost(stage, "developer");
                case RevlineGhostKind.Celine:
                    return LoadPackagedGhost(stage, "celine");
                default:
                    return null;
            }
        }

        internal static RevlineGhost LoadPersonalBest(Stage stage)
        {
            var entry = GetLocalPersonalBest(stage);
            return entry.Ghost;
        }

        internal static (string Path, RevlineGhost Ghost) GetLocalPersonalBest(Stage stage)
        {
            var ghosts = GetPersonalGhosts(stage);
            for (var i = 0; i < ghosts.Count; i++)
            {
                if (IsLocalPlayerGhost(ghosts[i].Ghost))
                    return ghosts[i];
            }
            return (null, null);
        }

        internal static List<(string Path, RevlineGhost Ghost)> GetPersonalGhosts(Stage stage, bool allowOlderVersions = false)
        {
            var ghosts = new List<(string Path, RevlineGhost Ghost)>();
            var directory = DocumentsGhostsDirectory;
            var trackInfo = RevlineGhostOnline.GetTrackInfo(stage);
            if (!trackInfo.HasKnownVersion && (!allowOlderVersions || trackInfo.StageType != "mapstation"))
                return ghosts;

            try
            {
                Directory.CreateDirectory(directory);
                var files = Directory.GetFiles(directory, "*" + GhostFileExtension, SearchOption.TopDirectoryOnly);
                for (var i = 0; i < files.Length; i++)
                {
                    var path = files[i];
                    if (!IsDocumentGhostForStage(path, stage, allowOlderVersions))
                        continue;
                    var ghost = LoadCachedDocumentGhost(path);
                    if (allowOlderVersions ? IsPlaybackCompatibleGhost(trackInfo, ghost) : RevlineGhostOnline.IsCompatibleGhost(trackInfo, ghost))
                        ghosts.Add((path, ghost));
                }

                var stale = new List<string>();
                foreach (var pair in DocumentGhostCache)
                {
                    if (!File.Exists(pair.Key))
                        stale.Add(pair.Key);
                }
                for (var i = 0; i < stale.Count; i++)
                    DocumentGhostCache.Remove(stale[i]);
            }
            catch
            {
            }

            ghosts.Sort((left, right) => left.Ghost.FinishTime.CompareTo(right.Ghost.FinishTime));
            return ghosts;
        }

        internal static bool DeleteDocumentGhost(string path)
        {
            if (string.IsNullOrEmpty(path))
                return false;
            try
            {
                var fullPath = Path.GetFullPath(path);
                var root = Path.GetFullPath(DocumentsGhostsDirectory + Path.DirectorySeparatorChar);
                if (!fullPath.StartsWith(root, StringComparison.OrdinalIgnoreCase) || !File.Exists(fullPath))
                    return false;
                File.Delete(fullPath);
                DocumentGhostCache.Remove(fullPath);
                foreach (var paths in SelectedPersonalGhostPathsByStage.Values)
                    paths.Remove(fullPath);
                return true;
            }
            catch
            {
                return false;
            }
        }

        internal static int DeleteAllDocumentGhosts(Stage stage)
        {
            var ghosts = GetPersonalGhosts(stage, true);
            var deleted = 0;
            for (var i = 0; i < ghosts.Count; i++)
            {
                if (DeleteDocumentGhost(ghosts[i].Path))
                    deleted++;
            }
            return deleted;
        }

        internal static int DeleteSlowerGhosts(Stage stage)
        {
            var personalBest = GetLocalPersonalBest(stage);
            if (personalBest.Ghost == null)
                return -1;

            var ghosts = GetPersonalGhosts(stage, true);
            var bestTime = personalBest.Ghost.FinishTime;
            var deleted = 0;
            for (var i = 0; i < ghosts.Count; i++)
            {
                if (ghosts[i].Ghost.FinishTime <= bestTime)
                    continue;
                if (DeleteDocumentGhost(ghosts[i].Path))
                    deleted++;
            }
            return deleted;
        }

        private static RevlineGhost LoadCachedDocumentGhost(string path)
        {
            try
            {
                var lastWrite = File.GetLastWriteTimeUtc(path);
                if (DocumentGhostCache.TryGetValue(path, out var cached) && cached.LastWriteTimeUtc == lastWrite)
                    return cached.Ghost;
                var ghost = RevlineGhost.Load(path);
                DocumentGhostCache[path] = new CachedDocumentGhost
                {
                    LastWriteTimeUtc = lastWrite,
                    Ghost = ghost
                };
                return ghost;
            }
            catch
            {
                return null;
            }
        }

        private static bool IsDocumentGhostForStage(string path, Stage stage, bool allowOlderVersions)
        {
            var fileName = Path.GetFileName(path);
            if (string.IsNullOrEmpty(fileName))
                return false;
            var personalPrefix = RevlineGhostOnline.GetGhostNamePrefix(stage) + "-";
            if (fileName.StartsWith(personalPrefix, StringComparison.OrdinalIgnoreCase) && fileName.EndsWith(GhostFileExtension, StringComparison.OrdinalIgnoreCase))
                return true;
            var info = RevlineGhostOnline.GetTrackInfo(stage);
            if (allowOlderVersions && info.StageType == "mapstation")
            {
                var name = GetPersonalStageName(stage);
                return string.Equals(fileName, name + GhostFileExtension, StringComparison.OrdinalIgnoreCase)
                    || fileName.StartsWith(name + "-", StringComparison.OrdinalIgnoreCase)
                    || fileName.StartsWith(name + ".mapversion-", StringComparison.OrdinalIgnoreCase)
                    || fileName.StartsWith(name + ".revision-", StringComparison.OrdinalIgnoreCase);
            }
            return info.StageType == "basegame" && string.Equals(fileName, GetLegacyStageName(stage) + GhostFileExtension, StringComparison.OrdinalIgnoreCase);
        }

        private static bool IsPlaybackCompatibleGhost(RevlineTrackInfo info, RevlineGhost ghost)
        {
            if (info.StageType != "mapstation")
                return RevlineGhostOnline.IsCompatibleGhost(info, ghost);
            return ghost != null && ghost.Frames.Count > 0
                && (ghost.Version < 8 || ghost.TrackGuid == info.Guid);
        }

        internal static void CheckGhostChallenges()
        {
            var data = Revline.Common.PlayerData.Instance;
            if (data == null)
                return;
            // if (!data.IsChallengeCompleted(Revline.Common.RevlineChallenges.ThinkYoureFast) && HasBeatenAllPackagedGhosts("revette"))
            //     Revline.Common.RevlineChallenges.Complete(Revline.Common.RevlineChallenges.ThinkYoureFast);
            // if (!data.IsChallengeCompleted(Revline.Common.RevlineChallenges.OkayYoureFast) && HasBeatenAllPackagedGhosts("celine"))
            //     Revline.Common.RevlineChallenges.Complete(Revline.Common.RevlineChallenges.OkayYoureFast);
            if (!data.IsChallengeCompleted(Revline.Common.RevlineChallenges.ThinkYoureFast) && HasBeatenAnyPackagedGhost("revette"))
                Revline.Common.RevlineChallenges.Complete(Revline.Common.RevlineChallenges.ThinkYoureFast);
            if (!data.IsChallengeCompleted(Revline.Common.RevlineChallenges.OkayYoureFast) && HasBeatenAnyPackagedGhost("celine"))
                Revline.Common.RevlineChallenges.Complete(Revline.Common.RevlineChallenges.OkayYoureFast);
            if (!data.IsChallengeCompleted(Revline.Common.RevlineChallenges.TwoSecPerSecond) && HasBeatenAllPackagedGhosts("revette"))
                Revline.Common.RevlineChallenges.Complete(Revline.Common.RevlineChallenges.TwoSecPerSecond);
            if (!data.IsChallengeCompleted(Revline.Common.RevlineChallenges.NoWeakShit) && HasBeatenAllPackagedGhosts("celine"))
                Revline.Common.RevlineChallenges.Complete(Revline.Common.RevlineChallenges.NoWeakShit);
        }

        private static bool HasBeatenAnyPackagedGhost(string suffix)
        {
            if (string.IsNullOrEmpty(_pluginGhostsDirectory))
                return false;
            var tracks = TrackSets.RevlineTracks;
            for (var i = 0; i < tracks.Length; i++)
            {
                var stageId = TrackSelectMapStation.GetStageId(tracks[i]);
                if (stageId == int.MinValue)
                    continue;
                if (!TryGetPackagedGhostTime(tracks[i], suffix, out var ghostTime))
                    continue;
                var personalBest = GetLocalPersonalBest((Stage)stageId).Ghost;
                if (personalBest != null && personalBest.FinishTime < ghostTime)
                    return true;
            }
            return false;
        }

        private static bool HasBeatenAllPackagedGhosts(string suffix)
        {
            if (string.IsNullOrEmpty(_pluginGhostsDirectory))
                return false;
            var tracks = TrackSets.RevlineTracks;
            for (var i = 0; i < tracks.Length; i++)
            {
                var stageId = TrackSelectMapStation.GetStageId(tracks[i]);
                if (stageId == int.MinValue)
                    return false;
                if (!TryGetPackagedGhostTime(tracks[i], suffix, out var ghostTime))
                    return false;
                var personalBest = GetLocalPersonalBest((Stage)stageId).Ghost;
                if (personalBest == null || personalBest.FinishTime >= ghostTime)
                    return false;
            }
            return true;
        }

        internal static bool TryGetPackagedGhostTime(Stage stage, string suffix, out float finishTime)
        {
            return TryGetPackagedGhostTime(TrackSets.GetKey(RevlineGhostOnline.GetTrackInfo(stage).InternalName), suffix, out finishTime);
        }

        private static bool TryGetPackagedGhostTime(string trackKey, string suffix, out float finishTime)
        {
            finishTime = 0f;
            if (string.IsNullOrEmpty(_pluginGhostsDirectory) || string.IsNullOrEmpty(trackKey))
                return false;
            return RevlineGhost.TryReadFinishTime(Path.Combine(_pluginGhostsDirectory, trackKey + "." + suffix + GhostFileExtension), out finishTime);
        }

        internal static RevlineGhost LoadPackagedGhost(Stage stage, string suffix)
        {
            if (string.IsNullOrEmpty(_pluginGhostsDirectory))
                return null;
            var info = RevlineGhostOnline.GetTrackInfo(stage);
            var trackKey = TrackSets.GetKey(info.InternalName);
            if (!string.IsNullOrEmpty(trackKey))
            {
                var trackGhost = LoadCachedDocumentGhost(Path.Combine(_pluginGhostsDirectory, trackKey + "." + suffix + GhostFileExtension));
                if (trackGhost != null && trackGhost.Frames.Count > 0)
                    return trackGhost;
            }
            var currentPath = GetPackagedGhostPath(stage, suffix);
            var ghost = LoadCachedDocumentGhost(currentPath);
            if (IsPlaybackCompatibleGhost(info, ghost))
                return ghost;
            if (info.StageType != "mapstation")
                return null;

            var name = GetLegacyStageName(stage);
            var ending = "." + suffix + GhostFileExtension;
            var legacyPath = Path.Combine(_pluginGhostsDirectory, name + ending);
            if (!string.Equals(currentPath, legacyPath, StringComparison.OrdinalIgnoreCase))
            {
                ghost = LoadCachedDocumentGhost(legacyPath);
                if (IsPlaybackCompatibleGhost(info, ghost))
                    return ghost;
            }

            try
            {
                var files = Directory.GetFiles(_pluginGhostsDirectory, name + ".*" + ending, SearchOption.TopDirectoryOnly);
                Array.Sort(files, StringComparer.OrdinalIgnoreCase);
                for (var i = 0; i < files.Length; i++)
                {
                    var path = files[i];
                    if (string.Equals(path, currentPath, StringComparison.OrdinalIgnoreCase))
                        continue;
                    var fileName = Path.GetFileName(path);
                    if (!fileName.StartsWith(name + ".mapversion-", StringComparison.OrdinalIgnoreCase)
                        && !fileName.StartsWith(name + ".revision-", StringComparison.OrdinalIgnoreCase))
                        continue;
                    ghost = LoadCachedDocumentGhost(path);
                    if (IsPlaybackCompatibleGhost(info, ghost))
                        return ghost;
                }
            }
            catch
            {
            }
            return null;
        }


        internal static string SaveTempGhostFile(Stage stage, RevlineGhost ghost)
        {
            if (!RevlineGhostOnline.IsCompatibleGhost(RevlineGhostOnline.GetTrackInfo(stage), ghost))
                return null;
            try
            {
                var path = Path.Combine(DocumentsGhostsDirectory, "temp", RevlineGhostOnline.GetGhostNamePrefix(stage) + TempGhostFileExtension);
                return ghost.Save(path) ? path : null;
            }
            catch
            {
                return null;
            }
        }

        internal static string SavePersonalBestFile(Stage stage, RevlineGhost ghost)
        {
            if (!RevlineGhostOnline.IsCompatibleGhost(RevlineGhostOnline.GetTrackInfo(stage), ghost))
                return null;
            try
            {
                Directory.CreateDirectory(DocumentsGhostsDirectory);
                var path = GetTimedPersonalGhostPath(stage, ghost.FinishTime);
                return ghost.Save(path) ? path : null;
            }
            catch
            {
                return null;
            }
        }

        internal static void RegisterSavedPersonalBest(string path, RevlineGhost ghost)
        {
            if (string.IsNullOrEmpty(path) || ghost == null)
                return;
            try
            {
                DocumentGhostCache[path] = new CachedDocumentGhost
                {
                    LastWriteTimeUtc = File.GetLastWriteTimeUtc(path),
                    Ghost = ghost
                };
            }
            catch
            {
            }
        }

        internal static string GetLocalPlayerDisplayName()
        {
            if (!Chainloader.PluginInfos.ContainsKey("BombRushMP.Plugin"))
                return null;
            try
            {
                return Revline.AllCityNetwork.Utility.GetLocalPlayerDisplayName();
            }
            catch
            {
                return null;
            }
        }

        internal static bool IsLocalPlayerGhost(RevlineGhost ghost)
        {
            if (ghost == null || string.IsNullOrWhiteSpace(ghost.PlayerName))
                return false;
            var ghostName = NormalizePlayerName(ghost.PlayerName);
            var localPlayerName = GetLocalPlayerDisplayName();
            if (!string.IsNullOrWhiteSpace(localPlayerName) && string.Equals(ghostName, NormalizePlayerName(localPlayerName), StringComparison.OrdinalIgnoreCase))
                return true;
            if (!Chainloader.PluginInfos.ContainsKey("BombRushMP.Plugin"))
                return false;
            try
            {
                var networkName = Revline.AllCityNetwork.Utility.GetLocalPlayerDisplayName();
                return !string.IsNullOrWhiteSpace(networkName) && string.Equals(ghostName, NormalizePlayerName(networkName), StringComparison.OrdinalIgnoreCase);
            }
            catch
            {
                return false;
            }
        }

        private static string NormalizePlayerName(string value)
        {
            if (string.IsNullOrEmpty(value))
                return string.Empty;
            var result = new System.Text.StringBuilder(value.Length);
            var insideTag = false;
            for (var i = 0; i < value.Length; i++)
            {
                var character = value[i];
                if (character == '<')
                {
                    insideTag = true;
                    continue;
                }
                if (insideTag)
                {
                    if (character == '>')
                        insideTag = false;
                    continue;
                }
                result.Append(character);
            }
            return result.ToString().Trim();
        }

        private static string GetTimedPersonalGhostPath(Stage stage, float finishTime)
        {
            var baseName = RevlineGhostOnline.GetGhostNamePrefix(stage) + "-" + FormatGhostTime(finishTime);
            var path = Path.Combine(DocumentsGhostsDirectory, baseName + GhostFileExtension);
            if (!File.Exists(path))
                return path;

            var suffix = 2;
            do
            {
                path = Path.Combine(DocumentsGhostsDirectory, baseName + "-" + suffix + GhostFileExtension);
                suffix++;
            }
            while (File.Exists(path));

            return path;
        }

        private static string FormatGhostTime(float finishTime)
        {
            var totalHundredths = Math.Max(0, (int)Math.Floor(finishTime * 100f));
            var minutes = totalHundredths / 6000;
            var seconds = (totalHundredths / 100) % 60;
            var hundredths = totalHundredths % 100;
            return minutes.ToString("00") + seconds.ToString("00") + hundredths.ToString("00");
        }

        private static string GetPackagedGhostPath(Stage stage, string suffix)
        {
            var info = RevlineGhostOnline.GetTrackInfo(stage);
            var name = GetLegacyStageName(stage) + info.VersionSuffix;
            if (info.LeaderboardRevision != 1)
                name += ".revision-" + info.LeaderboardRevision;
            return Path.Combine(_pluginGhostsDirectory, name + "." + suffix + GhostFileExtension);
        }

        internal static string GetPersonalStageName(Stage stage)
        {
            var cleanStageName = GetLegacyStageName(stage);
            const string mapStationPrefix = "mapstation.";
            if (cleanStageName.StartsWith(mapStationPrefix, StringComparison.OrdinalIgnoreCase))
                cleanStageName = cleanStageName.Substring(mapStationPrefix.Length);
            return cleanStageName;
        }

        private static string GetLegacyStageName(Stage stage)
        {
            var cleanStageName = stage switch
            {
                Stage.hideout => "hideout",
                Stage.downhill => "versum_hill",
                Stage.square => "millennium_square",
                Stage.tower => "brink_terminal",
                Stage.Mall => "millennium_mall",
                Stage.osaka => "mataan",
                Stage.pyramid => "pyramid_island",
                Stage.Prelude => "police_station",
                _ => stage.ToString().ToLowerInvariant()
            };

            return cleanStageName
                .Replace(@"/", ".")
                .Replace(@"\", ".")
                .Replace("-", ".")
                .Replace("..", ".");
        }

    }
}
