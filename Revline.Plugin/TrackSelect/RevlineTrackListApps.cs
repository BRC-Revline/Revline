using CommonAPI;
using CommonAPI.Phone;
using Reptile;
using System;
using System.Collections.Generic;
using System.IO;
using System.Threading.Tasks;
using UnityEngine;
using UnityEngine.UI;

namespace Revline.Plugin.TrackSelect
{
    public abstract class RevlineTrackListApp : CustomApp
    {
        internal const float MinimapSize = 100f;
        private const float MinimapDistance = MinimapSize + 5f;
        private readonly List<TrackSelectEntry> _entries = new List<TrackSelectEntry>();
        private readonly List<ThumbnailRequest> _thumbnailRequests = new List<ThumbnailRequest>();
        private Task<List<TrackSelectEntry>> _scanTask;
        private Task<ThumbnailBytes> _thumbnailTask;
        private int _thumbnailIndex;
        private bool _menuBuilt;
        protected abstract TrackSet Set { get; }
        protected abstract string Title { get; }
        public override bool Available => false;

        public override void OnAppInit()
        {
            base.OnAppInit();
            CreateIconlessTitleBar(Title, 70f);
            ScrollView = PhoneScrollView.Create(this);
        }

        public override void OnAppEnable()
        {
            base.OnAppEnable();
            BeginLoad();
        }

        public override void OnAppUpdate()
        {
            base.OnAppUpdate();
            FinishScanIfReady();
            ProcessThumbnailLoading();
        }

        private void BeginLoad()
        {
            _menuBuilt = false;
            _entries.Clear();
            _thumbnailRequests.Clear();
            _thumbnailIndex = 0;
            _thumbnailTask = null;
            ScrollView.RemoveAllButtons();
            ScrollView.AddButton(PhoneUIUtility.CreateSimpleButton("Loading Tracks..."));
            _scanTask = TrackSelectCatalog.GetEntriesAsync();
            FinishScanIfReady();
        }

        private void FinishScanIfReady()
        {
            if (_menuBuilt || _scanTask == null || !_scanTask.IsCompleted)
                return;

            _menuBuilt = true;
            if (_scanTask.Status == TaskStatus.RanToCompletion && _scanTask.Result != null)
                _entries.AddRange(_scanTask.Result);
            TrackSelectMapStation.ResolveStages(_entries);
            _entries.RemoveAll(entry => TrackSets.Get(entry) != Set);
            if (Set == TrackSet.Custom)
                _entries.Sort((a, b) => StringComparer.OrdinalIgnoreCase.Compare(a.DisplayName, b.DisplayName));
            else
                _entries.Sort((a, b) => TrackSets.GetOrder(a).CompareTo(TrackSets.GetOrder(b)));
            BuildMenu();
        }

        private void BuildMenu()
        {
            ScrollView.RemoveAllButtons();
            _thumbnailRequests.Clear();
            _thumbnailIndex = 0;
            _thumbnailTask = null;

            var count = 0;
            foreach (var entry in _entries)
            {
                var button = PhoneUIUtility.CreateSimpleButton(entry.DisplayName);
                var selectedEntry = entry;
                button.OnConfirm += () => SelectTrack(selectedEntry);
                ScrollView.AddButton(button);
                ApplyCachedOrQueueMinimap(button, entry.MinimapPath);
                count++;
            }

            if (count == 0)
                ScrollView.AddButton(PhoneUIUtility.CreateSimpleButton("No Tracks Found"));
        }

        internal virtual void SelectTrack(TrackSelectEntry entry)
        {
            if (entry.StageId == int.MinValue)
            {
                Core.Instance.UIManager.ShowNotification("This track is not currently loaded. Are you missing MapStation?");
                return;
            }

            if (RevlineRaceMenuApp.IsOpen)
                RevlineRaceMenuApp.ForceClose();
            TimeTrialManager.GoToTrackInKart(entry.StageId);
        }

        private void ApplyCachedOrQueueMinimap(SimplePhoneButton button, string path)
        {
            if (TrackMinimapCache.TryGet(path, out var sprite))
            {
                ApplyMinimap(button, sprite);
                return;
            }

            _thumbnailRequests.Add(new ThumbnailRequest
            {
                Button = button,
                Path = path
            });
        }

        private void ProcessThumbnailLoading()
        {
            if (!_menuBuilt)
                return;

            if (_thumbnailTask != null)
            {
                if (!_thumbnailTask.IsCompleted)
                    return;

                if (_thumbnailTask.Status == TaskStatus.RanToCompletion)
                {
                    var result = _thumbnailTask.Result;
                    if (result != null && result.Bytes != null && result.Bytes.Length > 0)
                    {
                        var sprite = TrackMinimapCache.CreateAndStore(result.Path, result.LastWriteTimeUtc, result.Bytes);
                        if (sprite != null && result.RequestIndex >= 0 && result.RequestIndex < _thumbnailRequests.Count)
                        {
                            var button = _thumbnailRequests[result.RequestIndex].Button;
                            if (button != null)
                                ApplyMinimap(button, sprite);
                        }
                    }
                }

                _thumbnailTask = null;
                _thumbnailIndex++;
            }

            while (_thumbnailTask == null && _thumbnailIndex < _thumbnailRequests.Count)
            {
                var request = _thumbnailRequests[_thumbnailIndex];
                if (request.Button == null)
                {
                    _thumbnailIndex++;
                    continue;
                }

                if (TrackMinimapCache.TryGet(request.Path, out var sprite))
                {
                    ApplyMinimap(request.Button, sprite);
                    _thumbnailIndex++;
                    continue;
                }

                var index = _thumbnailIndex;
                var path = request.Path;
                _thumbnailTask = Task.Run(() => TrackMinimapCache.ReadBytes(path, index));
            }
        }

        private static void ApplyMinimap(SimplePhoneButton button, Sprite sprite)
        {
            if (button == null || sprite == null)
                return;

            var existing = button.Label.transform.Find("Track Minimap");
            if (existing != null)
            {
                var existingImage = existing.GetComponent<Image>();
                if (existingImage != null)
                    existingImage.sprite = sprite;
                return;
            }

            var minimap = new GameObject("Track Minimap");
            var image = minimap.AddComponent<Image>();
            minimap.RectTransform().sizeDelta = new Vector2(MinimapSize, MinimapSize);
            image.sprite = sprite;
            image.preserveAspect = true;
            image.raycastTarget = false;

            button.Label.transform.localPosition += new Vector3(MinimapDistance, 0f, 0f);
            button.Label.RectTransform().sizeDelta -= new Vector2(MinimapDistance, 0f);
            minimap.transform.SetParent(button.Label.gameObject.transform, false);
            minimap.RectTransform().localPosition -= new Vector3(MinimapDistance + 350f, 0f, 0f);
        }

        private sealed class ThumbnailRequest
        {
            internal SimplePhoneButton Button;
            internal string Path;
        }
    }

    public class RevlineTracksApp : RevlineTrackListApp
    {
        protected override TrackSet Set => TrackSet.Tracks;
        protected override string Title => "Tracks";
    }

    public class RevlineEncoreTracksApp : RevlineTrackListApp
    {
        protected override TrackSet Set => TrackSet.EncoreTracks;
        protected override string Title => "Encore Tracks";
    }

    public class RevlineCommunityTracksApp : RevlineTrackListApp
    {
        protected override TrackSet Set => TrackSet.CommunityTracks;
        protected override string Title => "Community Tracks";
    }

    public class RevlineCTRPortsApp : RevlineTrackListApp
    {
        protected override TrackSet Set => TrackSet.CTRPack;
        protected override string Title => "CTR Ports";
    }

    public class RevlineMarioKartPortsApp : RevlineTrackListApp
    {
        protected override TrackSet Set => TrackSet.MarioKartPack;
        protected override string Title => "Mario Kart Ports";
    }

    public class RevlineCustomTracksApp : RevlineTrackListApp
    {
        protected override TrackSet Set => TrackSet.Custom;
        protected override string Title => "Custom Tracks";
    }

    internal static class TrackMinimapCache
    {
        private sealed class CachedMinimap
        {
            internal DateTime LastWriteTimeUtc;
            internal Sprite Sprite;
        }

        private static readonly Dictionary<string, CachedMinimap> Cache = new Dictionary<string, CachedMinimap>(StringComparer.OrdinalIgnoreCase);

        internal static bool TryGet(string path, out Sprite sprite)
        {
            sprite = null;
            if (string.IsNullOrEmpty(path))
                return false;

            try
            {
                var lastWrite = File.GetLastWriteTimeUtc(path);
                if (Cache.TryGetValue(path, out var cached) && cached.Sprite != null && cached.LastWriteTimeUtc == lastWrite)
                {
                    sprite = cached.Sprite;
                    return true;
                }
            }
            catch
            {
            }

            return false;
        }

        internal static ThumbnailBytes ReadBytes(string path, int requestIndex)
        {
            try
            {
                return new ThumbnailBytes
                {
                    RequestIndex = requestIndex,
                    Path = path,
                    LastWriteTimeUtc = File.GetLastWriteTimeUtc(path),
                    Bytes = File.ReadAllBytes(path)
                };
            }
            catch
            {
                return new ThumbnailBytes
                {
                    RequestIndex = requestIndex,
                    Path = path
                };
            }
        }

        internal static Sprite CreateAndStore(string path, DateTime lastWriteTimeUtc, byte[] bytes)
        {
            if (bytes == null || bytes.Length == 0)
                return null;

            var texture = new Texture2D(2, 2, TextureFormat.RGBA32, true);
            if (!texture.LoadImage(bytes, false))
            {
                UnityEngine.Object.Destroy(texture);
                return null;
            }
            texture = Downscale(texture);

            texture.name = "Revline Track Select " + Path.GetFileNameWithoutExtension(path);
            texture.wrapMode = TextureWrapMode.Clamp;
            texture.filterMode = FilterMode.Trilinear;
            var sprite = TextureUtility.CreateSpriteFromTexture(texture);
            Cache[path] = new CachedMinimap
            {
                LastWriteTimeUtc = lastWriteTimeUtc,
                Sprite = sprite
            };
            return sprite;
        }

        private static Texture2D Downscale(Texture2D texture)
        {
            var targetSize = RevlineTrackListApp.MinimapSize * 2f;
            var level = 0;
            while (level + 1 < texture.mipmapCount && Mathf.Max(texture.width >> (level + 1), texture.height >> (level + 1)) >= targetSize)
                level++;
            if (level == 0 || SystemInfo.copyTextureSupport == UnityEngine.Rendering.CopyTextureSupport.None)
            {
                texture.Apply(true, true);
                return texture;
            }

            texture.Apply(true, false);
            var small = new Texture2D(Mathf.Max(1, texture.width >> level), Mathf.Max(1, texture.height >> level), texture.format, true);
            var mipCount = Mathf.Min(small.mipmapCount, texture.mipmapCount - level);
            for (var mip = 0; mip < mipCount; mip++)
                Graphics.CopyTexture(texture, 0, level + mip, small, 0, mip);
            UnityEngine.Object.Destroy(texture);
            return small;
        }
    }

    internal sealed class ThumbnailBytes
    {
        internal int RequestIndex;
        internal string Path;
        internal DateTime LastWriteTimeUtc;
        internal byte[] Bytes;
    }

}