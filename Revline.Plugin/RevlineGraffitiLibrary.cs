using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using HarmonyLib;
using Reptile;
using Reptile.Phone;
using Revline.Common;
using Revline.UnlockedToolbox;
using UnityEngine;

namespace Revline.Plugin
{
    internal sealed class RevlineGraffitiEntry : GraffitiAppEntry
    {
        public UnlockableSaveData SaveData;
        public GraffitiArt Art;
    }

    internal static class RevlineGraffitiLibrary
    {
        private const int GraffitiUnlockSfxCollection = 23;
        private const int GraffitiUnlockSfxClip = 371;

        private struct Definition
        {
            public RevlineGraffitiId Id;
            public string Uid;
            public string Title;
            public string Artist;
            public GraffitiSize Size;
            public int Combo;
            public string Texture;

            public Definition(RevlineGraffitiId id, string uid, string title, string artist, GraffitiSize size, int combo, string texture)
            {
                Id = id;
                Uid = uid;
                Title = title;
                Artist = artist;
                Size = size;
                Combo = combo;
                Texture = texture;
            }
        }

        private static readonly Definition[] Definitions =
        {
            new Definition(RevlineGraffitiId.RevetteGraff1, "revline.graffiti.vroomvroom", "VROOM VROOM", "WirdHere", GraffitiSize.M, 2314, "REVLINEGrafTex_M.png"),
            new Definition(RevlineGraffitiId.RevetteGraff2, "revline.graffiti.overlap", "OVERLAP", "WirdHere", GraffitiSize.L, 23145, "REVLINEGrafTex_L.png"),
            new Definition(RevlineGraffitiId.RevetteGraff3, "revline.graffiti.smokeout", "SMOKEOUT", "WirdHere", GraffitiSize.XL, 231456, "SMOKEOUTGrafTex_XL.png"),
            new Definition(RevlineGraffitiId.CelineGraff1, "revline.graffiti.deadline", "DEADLINE", "ubiZergio", GraffitiSize.M, 3214, "DEADLINEGrafTex_M.png"),
            new Definition(RevlineGraffitiId.CelineGraff2, "revline.graffiti.revup", "REV UP", "ubiZergio", GraffitiSize.L, 32145, "REVUPGrafTex_L.png"),
            new Definition(RevlineGraffitiId.CelineGraff3, "revline.graffiti.batbrat", "BAT BRAT", "ubiZergio", GraffitiSize.XL, 321456, "BATBRATGrafTex_XL.png"),
            new Definition(RevlineGraffitiId.DevGraff1, "revline.graffiti.fun2run", "FUN 2 RUN", "LuizZz", GraffitiSize.M, 3421, "FUN2RUNGrafTex_M.png"),
            new Definition(RevlineGraffitiId.Fusion, "revline.graffiti.fusion", "2SHARPPP", "SleepyBoi", GraffitiSize.L, 34215, "FUSIONGrafTex_L.png"),
            new Definition(RevlineGraffitiId.TransRights, "revline.graffiti.blahajbomb", "BLAHAJ BOMBER", "WirdHere", GraffitiSize.L, 34251, "TRANSRIGHTSGrafTex_L.png"),
            new Definition(RevlineGraffitiId.DevGraff4, "revline.graffiti.freesoul", "Freesoul", "ADB", GraffitiSize.XL, 342156, "FREESOULGrafTex_XL.png")
        };

        private static readonly RevlineGraffitiEntry[] Entries = new RevlineGraffitiEntry[Definitions.Length];
        private static readonly List<AUnlockable> CombinedBuffer = new List<AUnlockable>();
        private static AssetBundle _bundle;
        private static AUnlockable[] _sourceUnlockables;
        private static AUnlockable[] _combinedUnlockables;
        private static GraffitiArtInfo _injectedInfo;
        private static int _injectedCount = -1;

        private static bool DeveloperMode => CarController.Config != null && CarController.Config.DeveloperMode;

        internal static void Initialize(string directory)
        {
            var textures = new Dictionary<string, Texture2D>();
            var bundlePath = Path.Combine(directory, "assets", "gfx", "revline-graff");
            if (_bundle == null && File.Exists(bundlePath))
                _bundle = AssetBundle.LoadFromFile(bundlePath);
            if (_bundle == null)
                Debug.LogWarning("[Revline] Graffiti bundle was not found at " + bundlePath + ".");
            for (var i = 0; i < Definitions.Length; i++)
            {
                var definition = Definitions[i];
                Texture2D texture;
                if (!textures.TryGetValue(definition.Texture, out texture))
                {
                    texture = LoadTexture(definition.Texture);
                    textures[definition.Texture] = texture;
                }

                var entry = ScriptableObject.CreateInstance<RevlineGraffitiEntry>();
                entry.name = definition.Uid;
                entry.hideFlags = HideFlags.DontUnloadUnusedAsset;
                entry.Uid = definition.Uid;
                entry.Title = definition.Title;
                entry.Artist = definition.Artist;
                entry.Size = definition.Size;
                entry.Combos = (GraffitiArt.Combos)definition.Combo;
                entry.GraffitiTexture = texture;
                entry.SaveData = new UnlockableSaveData(definition.Uid);
                Entries[i] = entry;
            }

            StageManager.OnStagePostInitialization += OnStagePostInitialization;
        }

        internal static RevlineGraffitiEntry GetEntry(RevlineGraffitiId id)
        {
            for (var i = 0; i < Definitions.Length; i++)
            {
                if (Definitions[i].Id == id)
                    return Entries[i];
            }
            return null;
        }

        internal static bool IsCollected(RevlineGraffitiEntry entry)
        {
            return PlayerData.Instance != null && PlayerData.Instance.IsGraffitiUnlocked(entry.Uid);
        }

        internal static UnlockableSaveData GetSaveData(RevlineGraffitiEntry entry)
        {
            entry.SaveData.IsUnlocked = (DeveloperMode && RevlineKartUnlocks.IsContributor) || IsCollected(entry);
            entry.SaveData.HasSeen = PlayerData.Instance != null && PlayerData.Instance.HasSeenGraffiti(entry.Uid);
            return entry.SaveData;
        }

        internal static void Unlock(RevlineGraffitiEntry entry)
        {
            if (PlayerData.Instance == null || PlayerData.Instance.IsGraffitiUnlocked(entry.Uid))
                return;
            PlayerData.Instance.UnlockGraffiti(entry.Uid);
            PlayerData.Instance.Save();
        }

        internal static void SetSeen(RevlineGraffitiEntry entry, bool seen)
        {
            if (PlayerData.Instance == null)
                return;
            PlayerData.Instance.SetGraffitiSeen(entry.Uid, seen);
            PlayerData.Instance.SaveIfDirty();
        }

        internal static AUnlockable[] GetUnlockables(App app, AUnlockable[] source)
        {
            if (!(app is AppGraffiti) || source == null || Entries[0] == null || source == _combinedUnlockables)
                return source;

            if (source != _sourceUnlockables)
            {
                CombinedBuffer.Clear();
                CombinedBuffer.AddRange(source);
                for (var i = 0; i < Entries.Length; i++)
                    CombinedBuffer.Add(Entries[i]);
                _sourceUnlockables = source;
                _combinedUnlockables = CombinedBuffer.ToArray();
            }

            return _combinedUnlockables;
        }

        internal static void Inject(GraffitiArtInfo info)
        {
            if (info == null || info.graffitiArt == null || Entries[0] == null)
                return;
            if (info == _injectedInfo && info.graffitiArt.Count == _injectedCount)
                return;

            var newInfo = info != _injectedInfo;
            for (var i = 0; i < Entries.Length; i++)
            {
                var entry = Entries[i];
                if (entry.Art == null || newInfo)
                {
                    var art = CreateArt(info, entry);
                    if (art != null)
                        entry.Art = art;
                }
                if (entry.Art != null && !info.graffitiArt.Contains(entry.Art))
                    info.graffitiArt.Add(entry.Art);
            }

            _injectedInfo = info;
            _injectedCount = info.graffitiArt.Count;
        }

        internal static void RemoveCustomGraffitiConflicts(Type customGraffitiType)
        {
            var loaded = AccessTools.Field(customGraffitiType, "LoadedGraffiti")?.GetValue(null) as IList;
            if (loaded == null)
                return;
            var loader = Core.Instance != null && Core.Instance.Assets != null ? Core.Instance.Assets.GetAssetsLoader<GraffitiLoader>() : null;
            var artList = loader != null && loader.GraffitiArtInfo != null ? loader.GraffitiArtInfo.graffitiArt : null;
            for (var i = loaded.Count - 1; i >= 0; i--)
            {
                var graffiti = Traverse.Create(loaded[i]);
                if (!IsRevlineCombo((int)graffiti.Property<GraffitiArt.Combos>("Combo").Value))
                    continue;
                artList?.Remove(graffiti.Property<GraffitiArt>("Art").Value);
                loaded.RemoveAt(i);
                Debug.LogWarning("Custom graffiti " + graffiti.Property<string>("Name").Value + " uses the same combo as a Revline graffiti and was skipped.");
            }
        }

        internal static GraffitiArt GetPreferredArt(GraffitiArt art)
        {
            if (art == null || art.unlockable is RevlineGraffitiEntry || !PreferRevlineArt())
                return art;
            for (var i = 0; i < Entries.Length; i++)
            {
                var entry = Entries[i];
                if (entry != null && entry.Art != null && entry.Size == art.graffitiSize && entry.Combos == art.combos && GetSaveData(entry).IsUnlocked)
                    return entry.Art;
            }
            return art;
        }

        private static bool PreferRevlineArt()
        {
            var mode = CarController.Config != null ? CarController.Config.MediumGraffitiReplacement : MediumGraffitiReplacement.Hybrid;
            if (mode == MediumGraffitiReplacement.Never)
                return false;
            return mode == MediumGraffitiReplacement.Always || CarController.KartGraffitiActive || CarController.GetSprayButtonHeld();
        }

        private static bool IsRevlineCombo(int combo)
        {
            for (var i = 0; i < Definitions.Length; i++)
            {
                if (Definitions[i].Combo == combo)
                    return true;
            }
            return false;
        }

        internal static void Collect(RevlineGraffitiEntry entry, Vector3 position)
        {
            var core = Core.Instance;
            var player = WorldHandler.instance != null ? WorldHandler.instance.GetCurrentPlayer() : null;
            if (core == null || player == null)
                return;

            var controller = CarController.Instance;
            if ((controller == null || controller.CurrentCar == null) && player.gameObject.activeInHierarchy)
            {
                Pickup.ApplyPickupType(core.SaveManager, core.AudioManager, core.Platform.User, player, entry, Pickup.PickUpType.GRAFFITI_UNLOCKABLE, position, null);
                return;
            }

            Unlock(entry);
            try
            {
                var app = player.phone != null ? player.phone.GetAppInstance<AppGraffiti>() : null;
                if (app != null)
                    app.PushNotification(entry.Title, entry);
            }
            catch (Exception exception)
            {
                Debug.LogWarning("Could not show the graffiti unlock notification: " + exception.Message);
            }

            core.AudioManager.PlaySfxGameplay((SfxCollectionID)GraffitiUnlockSfxCollection, (AudioClipID)GraffitiUnlockSfxClip, 0f);
        }

        private static GraffitiArt CreateArt(GraffitiArtInfo info, RevlineGraffitiEntry entry)
        {
            if (entry.GraffitiTexture == null)
                return null;

            GraffitiArt source = null;
            for (var i = 0; i < info.graffitiArt.Count; i++)
            {
                var art = info.graffitiArt[i];
                if (art != null && art.graffitiSize == entry.Size && art.graffitiMaterial != null && art.unlockable != null && art.unlockable.GraffitiTexture != null)
                {
                    source = art;
                    break;
                }
            }
            if (source == null)
                return null;

            var material = new Material(source.graffitiMaterial);
            material.name = entry.Uid;
            material.hideFlags = HideFlags.DontUnloadUnusedAsset;
            var textureProperty = FindTextureProperty(source.graffitiMaterial, source.unlockable.GraffitiTexture);
            if (textureProperty != null)
                material.SetTexture(textureProperty, entry.GraffitiTexture);
            else
                material.mainTexture = entry.GraffitiTexture;

            return new GraffitiArt
            {
                graffitiMaterial = material,
                title = entry.Title,
                artistName = entry.Artist,
                graffitiSize = entry.Size,
                unlockable = entry,
                combos = entry.Combos
            };
        }

        private static string FindTextureProperty(Material material, Texture texture)
        {
            var names = material.GetTexturePropertyNames();
            for (var i = 0; i < names.Length; i++)
            {
                if (material.GetTexture(names[i]) == texture)
                    return names[i];
            }
            return null;
        }

        private static Texture2D LoadTexture(string fileName)
        {
            var texture = _bundle != null ? _bundle.LoadAsset<Texture2D>("assets/revlineplugin/assets/graff/" + fileName.ToLowerInvariant()) : null;
            if (texture == null)
            {
                Debug.LogWarning("Revline graffiti texture not found: " + fileName);
                return null;
            }

            texture.hideFlags = HideFlags.DontUnloadUnusedAsset;
            return texture;
        }

        private static void OnStagePostInitialization()
        {
            if (WorldHandler.instance != null)
                Inject(WorldHandler.instance.graffitiArtInfo);

            var collectables = UnityEngine.Object.FindObjectsOfType<RevlineGraffitiCollectable>(true);
            for (var i = 0; i < collectables.Length; i++)
            {
                var collectable = collectables[i];
                if (collectable.GetComponent<RevlineGraffitiCollectableRuntime>() == null)
                    collectable.gameObject.AddComponent<RevlineGraffitiCollectableRuntime>().Initialize(collectable);
            }
        }
    }
}
