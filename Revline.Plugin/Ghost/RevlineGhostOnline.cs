using Reptile;
using Revline.Common;
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Net;
using System.Reflection;
using System.Security.Cryptography;
using System.Text;
using System.Threading.Tasks;
using UnityEngine;
using UnityEngine.Networking;

namespace Revline.Plugin.Ghost
{
    internal sealed class RevlineTrackInfo
    {
        internal Guid Guid;
        internal string Name;
        internal string Author;
        internal string StageType;
        internal string StageName;
        internal string InternalName;
        internal int LeaderboardRevision = 1;
        internal string MapVersion = string.Empty;
        internal string VersionSuffix = string.Empty;
        internal bool HasKnownVersion => StageType == "basegame" || (StageType == "mapstation" && !string.IsNullOrEmpty(MapVersion));
    }

    internal static class RevlineGhostOnline
    {
        private const string ApiBaseUrl = "https://api.revlinegame.com";
        internal const int PhysicsVersion = 1;
        private static readonly Dictionary<int, RevlineTrackInfo> TrackInfoByStage = new Dictionary<int, RevlineTrackInfo>();
        private static readonly Dictionary<string, CachedOnlineGhost> GhostCache = new Dictionary<string, CachedOnlineGhost>(StringComparer.OrdinalIgnoreCase);
        private static bool _steamResolved;
        private static MethodInfo _getSteamId;
        private static MethodInfo _getPersonaName;

        private sealed class CachedOnlineGhost
        {
            internal DateTime LastWriteTimeUtc;
            internal RevlineGhost Ghost;
        }

        [Serializable]
        private sealed class OnlineRunResponse
        {
            public string runId;
            public string playerName;
            public int finishTimeMs;
        }

        [Serializable]
        private sealed class NextBestResponse
        {
            public OnlineRunResponse nextBest;
        }

        internal static RevlineTrackInfo GetTrackInfo(Stage stage)
        {
            var stageId = (int)stage;
            if (TrackInfoByStage.TryGetValue(stageId, out var cached))
                return cached;

            var info = IsBaseGameStage(stage) ? ResolveBaseGameTrack(stage) : ResolveMapStationTrack(stageId);
            if (info == null)
                return new RevlineTrackInfo { Name = stage.ToString(), StageType = "unknown" };
            if (!info.HasKnownVersion)
                return info;
            if (info.StageType == "mapstation")
            {
                using (var sha = SHA256.Create())
                    info.VersionSuffix = ".mapversion-" + BitConverter.ToString(sha.ComputeHash(Encoding.UTF8.GetBytes(info.MapVersion))).Replace("-", string.Empty).ToLowerInvariant();
            }
            info.StageName = RevlineGhostManager.GetPersonalStageName(stage);
            TrackInfoByStage[stageId] = info;
            return info;
        }

        internal static bool IsCompatibleGhost(RevlineTrackInfo info, RevlineGhost ghost)
        {
            if (!info.HasKnownVersion || ghost == null || ghost.Frames.Count == 0)
                return false;
            if (info.StageType == "mapstation" && ghost.Version < 9)
                return false;
            if (ghost.Version < 8)
                return info.LeaderboardRevision == 1;
            return ghost.TrackGuid == info.Guid && ghost.LeaderboardRevision == info.LeaderboardRevision
                && string.Equals(ghost.MapVersion, info.MapVersion, StringComparison.Ordinal);
        }

        internal static bool TryGetSteamIdentity(out string steamId, out string playerName)
        {
            steamId = null;
            playerName = null;
            ResolveSteamMethods();
            if (_getSteamId == null)
                return false;

            try
            {
                var id = _getSteamId.Invoke(null, null);
                if (id == null)
                    return false;
                var idType = id.GetType();
                var idField = idType.GetField("m_SteamID", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
                if (idField != null)
                    steamId = Convert.ToUInt64(idField.GetValue(id)).ToString();
                else
                    steamId = id.ToString();
                if (_getPersonaName != null)
                    playerName = _getPersonaName.Invoke(null, null) as string;
                return !string.IsNullOrWhiteSpace(steamId);
            }
            catch
            {
                steamId = null;
                playerName = null;
                return false;
            }
        }

        [Serializable]
        private sealed class ContributorsResponse
        {
            public string[] steamIds;
        }

        internal static IEnumerator CheckContributorKart()
        {
            var data = PlayerData.Instance;
            if (data == null || data.IsKartUnlocked(RevlineKartUnlocks.ContributorKart))
                yield break;

            string steamId;
            while (!TryGetSteamIdentity(out steamId, out _) || steamId.Length != 17 || !ulong.TryParse(steamId, out _))
            {
                yield return new WaitForSecondsRealtime(5f);
                if (data.IsKartUnlocked(RevlineKartUnlocks.ContributorKart))
                    yield break;
            }

            using (var request = UnityWebRequest.Get(ApiBaseUrl + "/api/v1/contributors"))
            {
                request.timeout = 10;
                yield return request.SendWebRequest();
                if (request.result != UnityWebRequest.Result.Success)
                {
                    Plugin.LogWarning("Contributor Kart check failed: " + request.error);
                    yield break;
                }

                ContributorsResponse response;
                try
                {
                    response = JsonUtility.FromJson<ContributorsResponse>(request.downloadHandler.text);
                }
                catch (Exception)
                {
                    response = null;
                }
                if (response?.steamIds == null)
                {
                    Plugin.LogWarning("Contributor Kart check returned an invalid list.");
                    yield break;
                }
                if (Array.IndexOf(response.steamIds, steamId) < 0 || data.IsKartUnlocked(RevlineKartUnlocks.ContributorKart))
                    yield break;

                RevlineKartUnlocks.UnlockContributorKart();
                RevetteMessages.QueueContributorReward();
            }
        }

        internal static string GetSteamDisplayName()
        {
            return TryGetSteamIdentity(out _, out var playerName) && !string.IsNullOrWhiteSpace(playerName) ? playerName : null;
        }

        private static int _completedUploads;

        internal static int CompletedUploads => System.Threading.Volatile.Read(ref _completedUploads);

        private static int _failedUploads;

        internal static int FailedUploads => System.Threading.Volatile.Read(ref _failedUploads);

        internal static void QueueUpload(Stage stage, string path, RevlineGhost ghost)
        {
            if (!Plugin.TimeTrialPBAutoUpload || string.IsNullOrEmpty(path) || ghost == null || ghost.TrackGuid == Guid.Empty)
                return;
            if (!TryGetSteamIdentity(out var steamId, out _))
                return;

            var trackInfo = GetTrackInfo(stage);
            if (!IsCompatibleGhost(trackInfo, ghost))
                return;
            var playerName = string.IsNullOrWhiteSpace(ghost.PlayerName) ? "Mystery Driver" : ghost.PlayerName;
            Task.Run(() => Upload(path, ghost, trackInfo, steamId, playerName));
        }

        internal static bool HasCachedOnlineGhosts(Stage stage)
        {
            var info = GetTrackInfo(stage);
            return info.HasKnownVersion && (File.Exists(GetCachedGhostPath(info, RevlineGhostKind.WorldRecord)) || File.Exists(GetCachedGhostPath(info, RevlineGhostKind.NextBest)));
        }

        internal static int DeleteCachedOnlineGhosts(Stage stage)
        {
            var info = GetTrackInfo(stage);
            if (!info.HasKnownVersion)
                return 0;
            var deleted = 0;
            deleted += DeleteCachedOnlineGhost(info, RevlineGhostKind.WorldRecord);
            deleted += DeleteCachedOnlineGhost(info, RevlineGhostKind.NextBest);
            RevlineGhostManager.DeselectGhostKind(stage, RevlineGhostKind.WorldRecord);
            RevlineGhostManager.DeselectGhostKind(stage, RevlineGhostKind.NextBest);
            return deleted;
        }

        private static int DeleteCachedOnlineGhost(RevlineTrackInfo info, RevlineGhostKind kind)
        {
            var path = GetCachedGhostPath(info, kind);
            var deleted = 0;
            try
            {
                if (File.Exists(path))
                {
                    File.Delete(path);
                    deleted = 1;
                }
                var runIdPath = path + ".runid";
                if (File.Exists(runIdPath))
                    File.Delete(runIdPath);
                var tempPath = path + ".tmp";
                if (File.Exists(tempPath))
                    File.Delete(tempPath);
            }
            catch
            {
            }
            GhostCache.Remove(path);
            return deleted;
        }

        internal static RevlineGhost LoadCachedGhost(Stage stage, RevlineGhostKind kind)
        {
            var info = GetTrackInfo(stage);
            if (!info.HasKnownVersion)
                return null;
            var path = GetCachedGhostPath(info, kind);
            try
            {
                if (!File.Exists(path))
                    return null;
                var lastWrite = File.GetLastWriteTimeUtc(path);
                if (GhostCache.TryGetValue(path, out var cached) && cached.LastWriteTimeUtc == lastWrite)
                    return IsCompatibleGhost(info, cached.Ghost) && cached.Ghost.Version >= 8 ? cached.Ghost : null;
                var ghost = RevlineGhost.Load(path);
                if (!IsCompatibleGhost(info, ghost) || ghost.Version < 8)
                    return null;
                GhostCache[path] = new CachedOnlineGhost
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

        internal static IEnumerator RefreshWorldRecord(Stage stage, Action<bool, string> completed)
        {
            var info = GetTrackInfo(stage);
            if (!info.HasKnownVersion)
            {
                completed?.Invoke(false, "Track version unavailable.");
                yield break;
            }
            var url = ApiBaseUrl + "/api/v1/tracks/" + Uri.EscapeDataString(info.Guid.ToString()) + "/wr" + "?mapVersion=" + Uri.EscapeDataString(info.MapVersion);
            using (var request = UnityWebRequest.Get(url))
            {
                request.timeout = 10;
                yield return request.SendWebRequest();
                if (request.result != UnityWebRequest.Result.Success)
                {
                    completed?.Invoke(false, "World Record ghost unavailable.");
                    yield break;
                }

                OnlineRunResponse response;
                try
                {
                    response = JsonUtility.FromJson<OnlineRunResponse>(request.downloadHandler.text);
                }
                catch
                {
                    response = null;
                }
                if (response == null || string.IsNullOrEmpty(response.runId))
                {
                    completed?.Invoke(false, "World Record ghost unavailable.");
                    yield break;
                }

                yield return DownloadRun(info, RevlineGhostKind.WorldRecord, response.runId, completed);
            }
        }

        internal static IEnumerator CheckBeatsWorldRecord(Stage stage, float finishTime, Action<bool> completed)
        {
            var info = GetTrackInfo(stage);
            if (!info.HasKnownVersion)
            {
                completed?.Invoke(false);
                yield break;
            }
            var url = ApiBaseUrl + "/api/v1/tracks/" + Uri.EscapeDataString(info.Guid.ToString()) + "/wr" + "?mapVersion=" + Uri.EscapeDataString(info.MapVersion);
            using (var request = UnityWebRequest.Get(url))
            {
                request.timeout = 10;
                yield return request.SendWebRequest();
                if (request.result != UnityWebRequest.Result.Success)
                {
                    completed?.Invoke(false);
                    yield break;
                }

                OnlineRunResponse response;
                try
                {
                    response = JsonUtility.FromJson<OnlineRunResponse>(request.downloadHandler.text);
                }
                catch
                {
                    response = null;
                }
                completed?.Invoke(response == null || string.IsNullOrEmpty(response.runId) || ToMilliseconds(finishTime) < response.finishTimeMs);
            }
        }

        internal static IEnumerator RefreshNextBest(Stage stage, float currentTime, Action<bool, string> completed)
        {
            yield return RefreshNextBest(stage, ToMilliseconds(currentTime), completed, "No faster ghost found! Dang, you're fast! :D", true);
        }

        internal static IEnumerator RefreshWorst(Stage stage, Action<bool, string> completed)
        {
            var info = GetTrackInfo(stage);
            if (!info.HasKnownVersion)
            {
                completed?.Invoke(false, "Track version unavailable.");
                yield break;
            }
            var url = ApiBaseUrl + "/api/v1/tracks/" + Uri.EscapeDataString(info.Guid.ToString()) + "/worst" + "?mapVersion=" + Uri.EscapeDataString(info.MapVersion);
            using (var request = UnityWebRequest.Get(url))
            {
                request.timeout = 10;
                yield return request.SendWebRequest();
                if (request.result != UnityWebRequest.Result.Success)
                {
                    completed?.Invoke(false, "No leaderboard ghosts available.");
                    yield break;
                }

                OnlineRunResponse response;
                try
                {
                    response = JsonUtility.FromJson<OnlineRunResponse>(request.downloadHandler.text);
                }
                catch
                {
                    response = null;
                }
                if (response == null || string.IsNullOrEmpty(response.runId))
                {
                    completed?.Invoke(false, "No leaderboard ghosts available.");
                    yield break;
                }

                yield return DownloadRun(info, RevlineGhostKind.NextBest, response.runId, completed);
            }
        }

        private static IEnumerator RefreshNextBest(Stage stage, int timeMs, Action<bool, string> completed, string emptyMessage, bool excludeCurrentPlayer)
        {
            string steamId = null;
            if (excludeCurrentPlayer && !TryGetSteamIdentity(out steamId, out _))
            {
                completed?.Invoke(false, "Steam player identity unavailable.");
                yield break;
            }

            var info = GetTrackInfo(stage);
            if (!info.HasKnownVersion)
            {
                completed?.Invoke(false, "Track version unavailable.");
                yield break;
            }
            var url = ApiBaseUrl + "/api/v1/tracks/" + Uri.EscapeDataString(info.Guid.ToString()) + "/next-best?timeMs=" + timeMs + "&mapVersion=" + Uri.EscapeDataString(info.MapVersion);
            if (excludeCurrentPlayer)
                url += "&steamId=" + Uri.EscapeDataString(steamId);
            using (var request = UnityWebRequest.Get(url))
            {
                request.timeout = 10;
                yield return request.SendWebRequest();
                if (request.result != UnityWebRequest.Result.Success)
                {
                    completed?.Invoke(false, "Next Best ghost unavailable.");
                    yield break;
                }

                NextBestResponse response;
                try
                {
                    response = JsonUtility.FromJson<NextBestResponse>(request.downloadHandler.text);
                }
                catch
                {
                    response = null;
                }
                if (response == null || response.nextBest == null || string.IsNullOrEmpty(response.nextBest.runId))
                {
                    completed?.Invoke(false, emptyMessage);
                    yield break;
                }

                yield return DownloadRun(info, RevlineGhostKind.NextBest, response.nextBest.runId, completed);
            }
        }

        private static IEnumerator DownloadRun(RevlineTrackInfo info, RevlineGhostKind kind, string runId, Action<bool, string> completed)
        {
            var path = GetCachedGhostPath(info, kind);
            var runIdPath = path + ".runid";
            try
            {
                if (File.Exists(path) && File.Exists(runIdPath) && string.Equals(File.ReadAllText(runIdPath).Trim(), runId, StringComparison.Ordinal))
                {
                    var cached = RevlineGhost.Load(path);
                    if (IsCompatibleGhost(info, cached) && cached.Version >= 8)
                    {
                        completed?.Invoke(true, null);
                        yield break;
                    }
                }
            }
            catch
            {
            }

            var directory = Path.GetDirectoryName(path);
            try
            {
                Directory.CreateDirectory(directory);
            }
            catch
            {
                completed?.Invoke(false, "Could not create online ghost cache.");
                yield break;
            }

            var tempPath = path + ".tmp";
            try
            {
                if (File.Exists(tempPath))
                    File.Delete(tempPath);
            }
            catch
            {
            }

            var url = ApiBaseUrl + "/api/v1/runs/" + Uri.EscapeDataString(runId) + "/ghost?revision=" + info.LeaderboardRevision + "&mapVersion=" + Uri.EscapeDataString(info.MapVersion);
            using (var request = UnityWebRequest.Get(url))
            {
                var handler = new DownloadHandlerFile(tempPath) { removeFileOnAbort = true };
                request.downloadHandler = handler;
                request.timeout = 15;
                yield return request.SendWebRequest();
                if (request.result != UnityWebRequest.Result.Success)
                {
                    TryDelete(tempPath);
                    completed?.Invoke(false, "Ghost download failed.");
                    yield break;
                }
            }

            var ghost = RevlineGhost.Load(tempPath);
            if (!IsCompatibleGhost(info, ghost) || ghost.Version < 8)
            {
                TryDelete(tempPath);
                completed?.Invoke(false, "Downloaded ghost was invalid.");
                yield break;
            }

            try
            {
                if (File.Exists(path))
                    File.Delete(path);
                File.Move(tempPath, path);
                File.WriteAllText(runIdPath, runId);
                GhostCache[path] = new CachedOnlineGhost
                {
                    LastWriteTimeUtc = File.GetLastWriteTimeUtc(path),
                    Ghost = ghost
                };
            }
            catch
            {
                TryDelete(tempPath);
                completed?.Invoke(false, "Could not save downloaded ghost.");
                yield break;
            }

            completed?.Invoke(true, null);
        }

        private static void Upload(string path, RevlineGhost ghost, RevlineTrackInfo trackInfo, string steamId, string playerName)
        {
            Plugin.LogInfo("Uploading time trial personal best ghost to the Revline leaderboard.");
            try
            {
                var boundary = "---------------------------" + Guid.NewGuid().ToString("N");
                var request = (HttpWebRequest)WebRequest.Create(ApiBaseUrl + "/api/v1/runs");
                request.Method = "POST";
                request.ContentType = "multipart/form-data; boundary=" + boundary;
                request.Timeout = 15000;
                request.ReadWriteTimeout = 15000;

                using (var stream = request.GetRequestStream())
                {
                    WriteField(stream, boundary, "trackGuid", trackInfo.Guid.ToString());
                    WriteField(stream, boundary, "trackName", trackInfo.Name ?? string.Empty);
                    WriteField(stream, boundary, "trackAuthor", trackInfo.Author ?? string.Empty);
                    WriteField(stream, boundary, "stageType", trackInfo.StageType ?? string.Empty);
                    WriteField(stream, boundary, "leaderboardRevision", ghost.LeaderboardRevision.ToString());
                    WriteField(stream, boundary, "mapVersion", ghost.MapVersion);
                    WriteField(stream, boundary, "playerSteamId", steamId);
                    WriteField(stream, boundary, "playerName", playerName ?? "Mystery Driver");
                    WriteField(stream, boundary, "finishTimeMs", ToMilliseconds(ghost.FinishTime).ToString());
                    WriteField(stream, boundary, "lapTimesJson", BuildLapTimesJson(ghost.LapTimes));
                    WriteField(stream, boundary, "revlineVersion", ghost.RevlineVersion ?? string.Empty);
                    WriteField(stream, boundary, "ghostVersion", ghost.Version.ToString());
                    WriteField(stream, boundary, "physicsVersion", ghost.PhysicsVersion.ToString());
                    WriteField(stream, boundary, "kartName", ghost.CarInternalName ?? string.Empty);
                    WriteField(stream, boundary, "characterName", GetCharacterName(ghost));
                    WriteFile(stream, boundary, path);
                    WriteUtf8(stream, "\r\n--" + boundary + "--\r\n");
                }

                using (var response = (HttpWebResponse)request.GetResponse())
                {
                    if ((int)response.StatusCode < 200 || (int)response.StatusCode >= 300)
                    {
                        Plugin.LogWarning("Time trial personal best ghost upload failed with HTTP status " + (int)response.StatusCode + ".");
                        System.Threading.Interlocked.Increment(ref _failedUploads);
                        return;
                    }
                }
                Plugin.LogInfo("Time trial personal best ghost upload completed successfully.");
                System.Threading.Interlocked.Increment(ref _completedUploads);
            }
            catch (WebException exception)
            {
                var detail = exception.Message;
                if (exception.Response != null)
                {
                    try
                    {
                        using (var responseStream = exception.Response.GetResponseStream())
                        using (var reader = responseStream == null ? null : new StreamReader(responseStream))
                        {
                            var body = reader?.ReadToEnd();
                            if (!string.IsNullOrWhiteSpace(body))
                                detail += " " + body;
                        }
                    }
                    catch
                    {
                    }
                }
                Plugin.LogWarning("Time trial personal best ghost upload failed: " + detail);
                System.Threading.Interlocked.Increment(ref _failedUploads);
            }
            catch (Exception exception)
            {
                Plugin.LogWarning("Time trial personal best ghost upload failed: " + exception.Message);
                System.Threading.Interlocked.Increment(ref _failedUploads);
            }
        }

        private static void WriteField(Stream stream, string boundary, string name, string value)
        {
            WriteUtf8(stream, "--" + boundary + "\r\nContent-Disposition: form-data; name=\"" + name + "\"\r\n\r\n");
            WriteUtf8(stream, value ?? string.Empty);
            WriteUtf8(stream, "\r\n");
        }

        private static void WriteFile(Stream stream, string boundary, string path)
        {
            WriteUtf8(stream, "--" + boundary + "\r\nContent-Disposition: form-data; name=\"ghost\"; filename=\"" + Path.GetFileName(path) + "\"\r\nContent-Type: application/octet-stream\r\n\r\n");
            using (var file = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read))
                file.CopyTo(stream, 81920);
        }

        private static void WriteUtf8(Stream stream, string value)
        {
            var bytes = Encoding.UTF8.GetBytes(value);
            stream.Write(bytes, 0, bytes.Length);
        }

        private static string BuildLapTimesJson(List<float> lapTimes)
        {
            var builder = new StringBuilder();
            builder.Append('[');
            for (var i = 0; i < lapTimes.Count; i++)
            {
                if (i > 0)
                    builder.Append(',');
                builder.Append(ToMilliseconds(lapTimes[i]));
            }
            builder.Append(']');
            return builder.ToString();
        }

        internal static int ToMilliseconds(float time)
        {
            return Math.Max(1, (int)Math.Round(time * 1000f));
        }

        private static string GetCharacterName(RevlineGhost ghost)
        {
            if (ghost.Character >= 0 && ghost.Character <= (int)Characters.MAX)
                return ((Characters)ghost.Character).ToString();
            return ghost.CharacterGuid != Guid.Empty ? ghost.CharacterGuid.ToString() : ghost.Character.ToString();
        }

        private static string GetCachedGhostPath(RevlineTrackInfo info, RevlineGhostKind kind)
        {
            var documents = Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments, Environment.SpecialFolderOption.DoNotVerify);
            var fileName = kind == RevlineGhostKind.WorldRecord ? "world-record.revghost" : "next-best.revghost";
            var folderName = GetRevisionGhostName(info);
            return Path.Combine(documents, "Bomb Rush Cyberfunk Modding", "Revline", "ghosts", "online", folderName, fileName);
        }

        internal static string GetGhostNamePrefix(Stage stage)
        {
            return GetRevisionGhostName(GetTrackInfo(stage));
        }

        private static string GetRevisionGhostName(RevlineTrackInfo info)
        {
            var name = GetOnlineGhostFolderName(info);
            return name + info.VersionSuffix + (info.LeaderboardRevision == 1 ? string.Empty : ".revision-" + info.LeaderboardRevision);
        }

        private static string GetOnlineGhostFolderName(RevlineTrackInfo info)
        {
            if (!string.IsNullOrWhiteSpace(info.StageName))
                return info.StageName;
            var author = NormalizeOnlineGhostFolderPart(info.Author);
            var name = NormalizeOnlineGhostFolderPart(info.Name);
            return author + "." + name;
        }

        private static string NormalizeOnlineGhostFolderPart(string value)
        {
            if (string.IsNullOrWhiteSpace(value))
                return "unknown";
            var builder = new StringBuilder(value.Length);
            foreach (var c in value.Trim().ToLowerInvariant())
            {
                if (char.IsLetterOrDigit(c) || c == '-' || c == '_')
                    builder.Append(c);
            }
            return builder.Length > 0 ? builder.ToString() : "unknown";
        }


        private static bool IsBaseGameStage(Stage stage)
        {
            switch (stage)
            {
                case Stage.hideout:
                case Stage.downhill:
                case Stage.square:
                case Stage.tower:
                case Stage.Mall:
                case Stage.osaka:
                case Stage.pyramid:
                case Stage.Prelude:
                    return true;
                default:
                    return false;
            }
        }

        private static RevlineTrackInfo ResolveMapStationTrack(int stageId)
        {
            try
            {
                var apiManagerType = FindType("MapStation.API.APIManager");
                var apiType = FindType("MapStation.API.IMapStationAPI");
                var stageType = FindType("MapStation.API.ICustomStage");
                if (apiManagerType == null || apiType == null || stageType == null)
                    return null;
                var api = apiManagerType.GetField("API", BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic)?.GetValue(null);
                var customStage = apiType.GetMethod("GetCustomStageByID")?.Invoke(api, new object[] { stageId });
                if (customStage == null)
                    return null;
                var internalName = stageType.GetProperty("InternalName")?.GetValue(customStage) as string;
                var displayName = stageType.GetProperty("DisplayName")?.GetValue(customStage) as string;
                var authorName = stageType.GetProperty("AuthorName")?.GetValue(customStage) as string;
                var entry = customStage.GetType().GetField("MapEntry")?.GetValue(customStage);
                var properties = entry?.GetType().GetField("Properties")?.GetValue(entry);
                var mapVersion = (properties?.GetType().GetField("version")?.GetValue(properties) as string)?.Trim();
                var identity = "mapstation|" + (authorName ?? string.Empty).Trim().ToLowerInvariant() + "|" + (internalName ?? displayName ?? stageId.ToString()).Trim().ToLowerInvariant();
                return new RevlineTrackInfo
                {
                    Guid = CreateTrackGuid(identity),
                    Name = string.IsNullOrWhiteSpace(displayName) ? internalName : displayName,
                    Author = authorName,
                    InternalName = internalName,
                    StageType = "mapstation",
                    MapVersion = !string.IsNullOrEmpty(mapVersion) && mapVersion.Length <= 128 ? mapVersion : string.Empty,
                    LeaderboardRevision = 1
                };
            }
            catch
            {
            }
            return null;
        }

        private static RevlineTrackInfo ResolveBaseGameTrack(Stage stage)
        {
            var name = GetBaseGameTrackName(stage);
            return new RevlineTrackInfo
            {
                Guid = CreateTrackGuid("basegame|" + stage.ToString().ToLowerInvariant()),
                Name = name,
                Author = "Team Reptile",
                StageType = "basegame",
                LeaderboardRevision = 1
            };
        }

        private static string GetBaseGameTrackName(Stage stage)
        {
            switch (stage)
            {
                case Stage.hideout: return "Hideout";
                case Stage.downhill: return "Versum Hill";
                case Stage.square: return "Millennium Square";
                case Stage.tower: return "Brink Terminal";
                case Stage.Mall: return "Millennium Mall";
                case Stage.osaka: return "Mataan";
                case Stage.pyramid: return "Pyramid Island";
                case Stage.Prelude: return "Police Station";
                default: return stage.ToString();
            }
        }

        private static Guid CreateTrackGuid(string identity)
        {
            using (var sha = SHA256.Create())
            {
                var hash = sha.ComputeHash(Encoding.UTF8.GetBytes("revline-track-v1|" + identity));
                var bytes = new byte[16];
                Buffer.BlockCopy(hash, 0, bytes, 0, bytes.Length);
                bytes[7] = (byte)((bytes[7] & 0x0f) | 0x50);
                bytes[8] = (byte)((bytes[8] & 0x3f) | 0x80);
                return new Guid(bytes);
            }
        }

        private static void ResolveSteamMethods()
        {
            if (_steamResolved && _getSteamId != null)
                return;
            _steamResolved = true;
            var steamUser = FindType("Steamworks.SteamUser");
            var steamFriends = FindType("Steamworks.SteamFriends");
            _getSteamId = steamUser?.GetMethod("GetSteamID", BindingFlags.Static | BindingFlags.Public, null, Type.EmptyTypes, null);
            _getPersonaName = steamFriends?.GetMethod("GetPersonaName", BindingFlags.Static | BindingFlags.Public, null, Type.EmptyTypes, null);
        }

        private static Type FindType(string fullName)
        {
            var assemblies = AppDomain.CurrentDomain.GetAssemblies();
            for (var i = 0; i < assemblies.Length; i++)
            {
                var type = assemblies[i].GetType(fullName, false);
                if (type != null)
                    return type;
            }
            return null;
        }

        private static void TryDelete(string path)
        {
            try
            {
                if (File.Exists(path))
                    File.Delete(path);
            }
            catch
            {
            }
        }

    }
}
