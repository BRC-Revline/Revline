using Reptile;
using System;
using System.IO;
using System.Reflection;
using UnityEngine;

namespace Revline.Plugin
{
    internal static class RevlineItemAssets
    {

        internal static readonly bool ItemDebug = false;
        private const string BundleName = "revline-items";
        private const string BoostModelPath = "assets/revlineitems/source/dynamicboostcharge.fbx";
        private const string LandMineModelPath = "assets/revlineitems/generated/djlandminebrc.prefab";
        private const string VinylProjectileModelPath = "assets/revlineitems/source/vinylprojectile.fbx";
        private const string VinylPrefabPath = "assets/characters/test/vinyl/vinylprop.prefab";
        private const string DJPropsMaterialPath = "assets/characters/test/vinyl/misc/djprops.mat";
        private const string BoomBoxPrefabPath = "assets/characters/test/boombox/boomboxprop.prefab";
        private const string BowlingBombPrefabPath = "assets/characters/test/dotexeball/ballprop.prefab";
        private static readonly string[] BowlingBombTexturePaths =
        {
            "assets/characters/test/dotexeball/misc/tex/twoballtex.png",
            "assets/characters/test/dotexeball/misc/tex/eightballbosstex 1.png",
            "assets/characters/test/dotexeball/misc/tex/eightballbosstex1.png",
            "assets/characters/test/dotexeball/misc/tex/eightballbosstex2.png",
            "assets/characters/test/dotexeball/misc/tex/eightballbosstex3.png",
            "assets/characters/test/dotexeball/misc/tex/eightballdeadheadtex.png",
            "assets/characters/test/dotexeball/misc/tex/fiveballtex.png",
            "assets/characters/test/dotexeball/misc/tex/sixballtex.png"
        };
        private const string MissilePrefabPath = "assets/revlineitems/source/revline missile.prefab";
        private const string OilPrefab1Path = "assets/characters/test/oil/oilprefab1.prefab";
        private const string OilPrefab2Path = "assets/characters/test/oil/oilprefab2.prefab";
        private const string OilPrefab3Path = "assets/characters/test/oil/oilprefab3.prefab";
        private const string OilPrefab4Path = "assets/characters/test/oil/oil4prefab.prefab";
        private const string MaskPrefabPath = "assets/characters/test/mask/maskprop.prefab";
        private const string ShieldShaderPath = "assets/revlineshieldshader/revlineshieldshader.shader";
        private const string ShieldMaterialPath = "assets/revlineshieldshader/revlineshieldmaterial.mat";
        private const string ShieldNoisePath = "assets/revlineshieldshader/honeycombinv.png";
        private const string InkMaterialPath = "assets/revline/revlineinkshader/revlineinkshader.mat";
        private const string InkUiShaderPath = "assets/revline/revlineinkshader/revlineinkui.shader";
        private const string LightningStruckPrefabPath = "assets/revline/revlinelightningstruckparticles/revlinelightningstruckparticles.prefab";
        private const string BoostAnimationPath = "assets/revlineitems/generated/boostchargeanimation.anim";
        private const string BoostTexturePath = "assets/revlineitems/source/boostchargetex.png";
        private const string BoostBigTexturePath = "assets/revlineitems/source/boostchargebigtex.png";
        private const string GameplayRampPath = "assets/revlineitems/source/gameplayramp.png";
        private const string LandMineTexturePath = "assets/revlineitems/source/djlandminetex.png";
        private const string LandMineEmissionTexturePath = "assets/revlineitems/source/djlandmineemissiontex.png";
        private const string LandMineGlowTexturePath = "assets/revlineitems/source/djlandmineglow.png";
        private const string DjTexturePath = "assets/revlineitems/source/djtex.png";
        private const string HudFolder = "assets/revlineplugin/assets/items/";
        private const string EngineFolder = "assets/revlineplugin/assets/engines/";
        private static bool _initialized;
        private static AssetBundle _bundle;
        private static GameObject[] _oilSpillPrefabs;
        private static Texture2D[] _bowlingBombTextures;

        internal static GameObject BoostChargeModel { get; private set; }
        internal static GameObject LandMineModel { get; private set; }
        internal static GameObject VinylProjectileModel { get; private set; }
        internal static GameObject VinylPrefab { get; private set; }
        internal static Material DJPropsMaterial { get; private set; }
        internal static GameObject BoomBoxPrefab { get; private set; }
        internal static GameObject BowlingBombPrefab { get; private set; }
        internal static GameObject MissilePrefab { get; private set; }
        internal static GameObject MaskPrefab { get; private set; }
        internal static Material ShieldMaterial { get; private set; }
        internal static Material InkMaterial { get; private set; }
        internal static Shader InkUiShader { get; private set; }
        internal static GameObject LightningStruckPrefab { get; private set; }
        internal static AnimationClip BoostChargeAnimation { get; private set; }
        internal static Texture2D BoostChargeTexture { get; private set; }
        internal static Texture2D BoostBigChargeTexture { get; private set; }
        internal static Texture2D GameplayRampTexture { get; private set; }
        internal static Texture2D LandMineTexture { get; private set; }
        internal static Texture2D LandMineEmissionTexture { get; private set; }
        internal static Texture2D LandMineGlowTexture { get; private set; }
        internal static Texture2D DjTexture { get; private set; }
        internal static GameObject VanillaBoostChargeModel { get; private set; }
        internal static Material VanillaBoostChargeMaterial { get; private set; }
        internal static Material VanillaBoostBigChargeMaterial { get; private set; }
        private static bool _vanillaBoostAssetsResolved;
        internal static GameObject VanillaLandMineModel { get; private set; }
        internal static GameObject VanillaVinylProjectileModel { get; private set; }
        internal static GameObject VanillaProximityMinePrefab { get; private set; }
        internal static AudioClip VanillaMineBeepClip { get; private set; }
        internal static AudioClip VanillaMineExplosionClip { get; private set; }
        private static bool _vanillaDebugItemAssetsResolved;

        internal static bool Loaded => _bundle != null;

        internal static void Initialize()
        {
            if (_initialized)
                return;
            _initialized = true;

            var path = ResolveBundlePath();
            if (path == null)
            {
                Debug.LogWarning("[Revline] Item bundle '" + BundleName + "' was not found in assets/gfx.");
                return;
            }

            try
            {
                _bundle = AssetBundle.LoadFromFile(path);
                if (_bundle == null)
                {
                    Debug.LogWarning("[Revline] Failed to load item bundle at " + path + ".");
                    return;
                }

                BoostChargeModel = _bundle.LoadAsset<GameObject>(BoostModelPath);
                LandMineModel = _bundle.LoadAsset<GameObject>(LandMineModelPath);
                VinylProjectileModel = _bundle.LoadAsset<GameObject>(VinylProjectileModelPath);
                VinylPrefab = LoadGameObject(VinylPrefabPath, "/vinylprop.prefab");
                DJPropsMaterial = LoadMaterial(DJPropsMaterialPath, "/djprops.mat");
                BoomBoxPrefab = LoadGameObject(BoomBoxPrefabPath, "/boomboxprop.prefab");
                BowlingBombPrefab = LoadGameObject(BowlingBombPrefabPath, "/ballprop.prefab");
                _bowlingBombTextures = new Texture2D[BowlingBombTexturePaths.Length];
                for (var i = 0; i < BowlingBombTexturePaths.Length; i++)
                    _bowlingBombTextures[i] = LoadTexture(BowlingBombTexturePaths[i], "/" + Path.GetFileName(BowlingBombTexturePaths[i]));
                MissilePrefab = _bundle.LoadAsset<GameObject>(MissilePrefabPath);
                MaskPrefab = _bundle.LoadAsset<GameObject>(MaskPrefabPath);
                _oilSpillPrefabs = new[]
                {
                    _bundle.LoadAsset<GameObject>(OilPrefab1Path),
                    _bundle.LoadAsset<GameObject>(OilPrefab2Path),
                    _bundle.LoadAsset<GameObject>(OilPrefab3Path),
                    _bundle.LoadAsset<GameObject>(OilPrefab4Path)
                };
                var shieldShader = _bundle.LoadAsset<Shader>(ShieldShaderPath);
                InkMaterial = _bundle.LoadAsset<Material>(InkMaterialPath);
                InkUiShader = _bundle.LoadAsset<Shader>(InkUiShaderPath);
                LightningStruckPrefab = _bundle.LoadAsset<GameObject>(LightningStruckPrefabPath);
                var authoredShieldMaterial = _bundle.LoadAsset<Material>(ShieldMaterialPath);
                var shieldNoiseTexture = _bundle.LoadAsset<Texture2D>(ShieldNoisePath);
                if (shieldNoiseTexture != null)
                {
                    shieldNoiseTexture.wrapMode = TextureWrapMode.Repeat;
                    shieldNoiseTexture.filterMode = FilterMode.Bilinear;
                    shieldNoiseTexture.anisoLevel = 1;
                    shieldNoiseTexture.mipMapBias = 0f;
                    shieldNoiseTexture.ignoreMipmapLimit = true;
                    shieldNoiseTexture.requestedMipmapLevel = 0;
                }
                if (authoredShieldMaterial != null && shieldShader != null)
                {
                    ShieldMaterial = new Material(shieldShader);
                    ShieldMaterial.name = authoredShieldMaterial.name + " Runtime";
                    ShieldMaterial.CopyPropertiesFromMaterial(authoredShieldMaterial);
                    ShieldMaterial.renderQueue = authoredShieldMaterial.renderQueue;
                }
                else
                {
                    ShieldMaterial = authoredShieldMaterial;
                }
                BoostChargeAnimation = _bundle.LoadAsset<AnimationClip>(BoostAnimationPath);
                BoostChargeTexture = _bundle.LoadAsset<Texture2D>(BoostTexturePath);
                BoostBigChargeTexture = _bundle.LoadAsset<Texture2D>(BoostBigTexturePath);
                GameplayRampTexture = _bundle.LoadAsset<Texture2D>(GameplayRampPath);
                LandMineTexture = _bundle.LoadAsset<Texture2D>(LandMineTexturePath);
                LandMineEmissionTexture = _bundle.LoadAsset<Texture2D>(LandMineEmissionTexturePath);
                LandMineGlowTexture = _bundle.LoadAsset<Texture2D>(LandMineGlowTexturePath);
                DjTexture = _bundle.LoadAsset<Texture2D>(DjTexturePath);

                // Debug.Log("[Revline] revline-items: bundle=True, BoostModel=" + (BoostChargeModel != null) + ", BoostAnimation=" + (BoostChargeAnimation != null) + ", BoostTexture=" + (BoostChargeTexture != null) + ", BoostBigTexture=" + (BoostBigChargeTexture != null) + ", GameplayRamp=" + (GameplayRampTexture != null) + ", DJLandMine=" + (LandMineModel != null) + ", VinylProjectile=" + (VinylProjectileModel != null) + ", DJVinyl=" + (VinylPrefab != null) + ", DJPROPS=" + (DJPropsMaterial != null) + ", BoomBox=" + (BoomBoxPrefab != null) + ", BowlingBomb=" + (BowlingBombPrefab != null) + ", Missile=" + (MissilePrefab != null) + ", DJMask=" + (MaskPrefab != null) + ", OilSpills=" + CountLoadedOilSpillPrefabs() + "/4, ShieldMaterial=" + (ShieldMaterial != null) + ", InkMaterial=" + (InkMaterial != null) + ", InkUiShader=" + (InkUiShader != null) + ", LightningStruck=" + (LightningStruckPrefab != null) + ", LandMineTexture=" + (LandMineTexture != null) + ", LandMineEmission=" + (LandMineEmissionTexture != null) + ", LandMineGlow=" + (LandMineGlowTexture != null) + ", DjTexture=" + (DjTexture != null) + ".");

                if (BoostChargeModel == null || LandMineModel == null || VinylProjectileModel == null || VinylPrefab == null || DJPropsMaterial == null || BoomBoxPrefab == null || BowlingBombPrefab == null || MissilePrefab == null || MaskPrefab == null || CountLoadedOilSpillPrefabs() != 4 || shieldShader == null || ShieldMaterial == null || shieldNoiseTexture == null || InkMaterial == null || InkUiShader == null || LightningStruckPrefab == null || BoostChargeAnimation == null || BoostChargeTexture == null || BoostBigChargeTexture == null || GameplayRampTexture == null || LandMineTexture == null || LandMineEmissionTexture == null || LandMineGlowTexture == null || DjTexture == null)
                    Debug.LogWarning("[Revline] revline-items assets: " + string.Join(", ", _bundle.GetAllAssetNames()));
            }
            catch (Exception e)
            {
                _bundle = null;
                Debug.LogError("[Revline] Failed to load item bundle at " + path + ".\n" + e);
            }
        }

        private static GameObject LoadGameObject(string exactPath, string suffix)
        {
            var asset = _bundle.LoadAsset<GameObject>(exactPath);
            if (asset != null)
                return asset;

            var assetNames = _bundle.GetAllAssetNames();
            for (var i = 0; i < assetNames.Length; i++)
            {
                var assetName = assetNames[i];
                if (!assetName.EndsWith(suffix, StringComparison.OrdinalIgnoreCase))
                    continue;
                asset = _bundle.LoadAsset<GameObject>(assetName);
                if (asset != null)
                    return asset;
            }

            return null;
        }

        private static Material LoadMaterial(string exactPath, string suffix)
        {
            var asset = _bundle.LoadAsset<Material>(exactPath);
            if (asset != null)
                return asset;

            var assetNames = _bundle.GetAllAssetNames();
            for (var i = 0; i < assetNames.Length; i++)
            {
                var assetName = assetNames[i];
                if (!assetName.EndsWith(suffix, StringComparison.OrdinalIgnoreCase))
                    continue;
                asset = _bundle.LoadAsset<Material>(assetName);
                if (asset != null)
                    return asset;
            }

            return null;
        }

        private static Texture2D LoadTexture(string exactPath, string suffix)
        {
            var asset = _bundle.LoadAsset<Texture2D>(exactPath);
            if (asset != null)
                return asset;

            var assetNames = _bundle.GetAllAssetNames();
            for (var i = 0; i < assetNames.Length; i++)
            {
                var assetName = assetNames[i];
                if (!assetName.EndsWith(suffix, StringComparison.OrdinalIgnoreCase))
                    continue;
                asset = _bundle.LoadAsset<Texture2D>(assetName);
                if (asset != null)
                    return asset;
            }

            return null;
        }

        internal static Texture2D GetBowlingBombTexture(ushort networkOwnerPlayerId, uint networkInstanceId)
        {
            if (_bowlingBombTextures == null || _bowlingBombTextures.Length == 0)
                return null;

            var startIndex = 0;
            if (networkInstanceId == 0 && networkOwnerPlayerId == 0)
            {
                startIndex = UnityEngine.Random.Range(0, _bowlingBombTextures.Length);
            }
            else
            {
                var hash = networkInstanceId ^ ((uint)networkOwnerPlayerId << 16) ^ networkOwnerPlayerId;
                hash ^= hash >> 16;
                hash *= 0x7feb352dU;
                hash ^= hash >> 15;
                hash *= 0x846ca68bU;
                hash ^= hash >> 16;
                startIndex = (int)(hash % (uint)_bowlingBombTextures.Length);
            }

            for (var i = 0; i < _bowlingBombTextures.Length; i++)
            {
                var texture = _bowlingBombTextures[(startIndex + i) % _bowlingBombTextures.Length];
                if (texture != null)
                    return texture;
            }

            return null;
        }

        internal static Texture2D GetHudTexture(string fileName)
        {
            return _bundle != null ? _bundle.LoadAsset<Texture2D>(HudFolder + fileName.ToLowerInvariant()) : null;
        }

        internal static Texture2D GetEngineTexture(string fileName)
        {
            return _bundle != null ? _bundle.LoadAsset<Texture2D>(EngineFolder + fileName) : null;
        }

        internal static GameObject GetRandomOilSpillPrefab()
        {
            if (_oilSpillPrefabs == null || _oilSpillPrefabs.Length == 0)
                return null;

            var startIndex = UnityEngine.Random.Range(0, _oilSpillPrefabs.Length);
            for (var i = 0; i < _oilSpillPrefabs.Length; i++)
            {
                var prefab = _oilSpillPrefabs[(startIndex + i) % _oilSpillPrefabs.Length];
                if (prefab != null)
                    return prefab;
            }

            return null;
        }

        private static int CountLoadedOilSpillPrefabs()
        {
            if (_oilSpillPrefabs == null)
                return 0;

            var count = 0;
            for (var i = 0; i < _oilSpillPrefabs.Length; i++)
            {
                if (_oilSpillPrefabs[i] != null)
                    count++;
            }
            return count;
        }

        private static string ResolveBundlePath()
        {
            var assemblyLocation = Assembly.GetExecutingAssembly().Location;
            if (string.IsNullOrEmpty(assemblyLocation))
                return null;
            var assemblyDirectory = Path.GetDirectoryName(assemblyLocation);
            if (string.IsNullOrEmpty(assemblyDirectory))
                return null;

            var path = Path.Combine(assemblyDirectory, "assets", "gfx", BundleName);
            if (File.Exists(path))
                return path;

            var bundlePath = path + ".bundle";
            return File.Exists(bundlePath) ? bundlePath : null;
        }
        internal static bool ResolveVanillaBoostChargeAssets()
        {
            if (_vanillaBoostAssetsResolved &&
                VanillaBoostChargeModel != null &&
                VanillaBoostChargeMaterial != null &&
                VanillaBoostBigChargeMaterial != null)
                return true;

            VanillaBoostChargeModel = null;
            VanillaBoostChargeMaterial = null;
            VanillaBoostBigChargeMaterial = null;
            _vanillaBoostAssetsResolved = true;

            try
            {
                var core = Core.Instance;
                if (core == null || core.Assets == null || core.Assets.availableBundles == null)
                    return false;

                string modelPath = null;
                string regularMaterialPath = null;
                string bigMaterialPath = null;

                foreach (var bundleEntry in core.Assets.availableBundles)
                {
                    var bundleContainer = bundleEntry.Value;
                    if (bundleContainer == null || bundleContainer.AssetBundle == null)
                        continue;

                    var bundle = bundleContainer.AssetBundle;
                    var assetNames = bundle.GetAllAssetNames();
                    for (var assetIndex = 0; assetIndex < assetNames.Length; assetIndex++)
                    {
                        var assetPath = assetNames[assetIndex];
                        if (string.IsNullOrEmpty(assetPath))
                            continue;

                        var lowerPath = assetPath.ToLowerInvariant();
                        if (!lowerPath.Contains("boostcharge"))
                            continue;

                        if (VanillaBoostChargeModel == null && lowerPath.Contains("dynamicboostcharge"))
                        {
                            var model = bundle.LoadAsset<GameObject>(assetPath);
                            if (model != null)
                            {
                                VanillaBoostChargeModel = model;
                                modelPath = bundleEntry.Key + ":" + assetPath;
                            }
                        }

                        if (VanillaBoostChargeMaterial == null || VanillaBoostBigChargeMaterial == null)
                        {
                            var directMaterial = bundle.LoadAsset<Material>(assetPath);
                            if (directMaterial != null)
                            {
                                if (string.Equals(directMaterial.name, "boostChargeMat", StringComparison.OrdinalIgnoreCase))
                                {
                                    VanillaBoostChargeMaterial = directMaterial;
                                    regularMaterialPath = bundleEntry.Key + ":" + assetPath;
                                }
                                else if (string.Equals(directMaterial.name, "boostChargeBigMat", StringComparison.OrdinalIgnoreCase))
                                {
                                    VanillaBoostBigChargeMaterial = directMaterial;
                                    bigMaterialPath = bundleEntry.Key + ":" + assetPath;
                                }
                            }

                            var subAssets = bundle.LoadAssetWithSubAssets(assetPath);
                            if (subAssets != null)
                            {
                                for (var subAssetIndex = 0; subAssetIndex < subAssets.Length; subAssetIndex++)
                                {
                                    var material = subAssets[subAssetIndex] as Material;
                                    if (material == null)
                                        continue;

                                    if (VanillaBoostChargeMaterial == null && string.Equals(material.name, "boostChargeMat", StringComparison.OrdinalIgnoreCase))
                                    {
                                        VanillaBoostChargeMaterial = material;
                                        regularMaterialPath = bundleEntry.Key + ":" + assetPath + ":" + material.name;
                                    }
                                    else if (VanillaBoostBigChargeMaterial == null && string.Equals(material.name, "boostChargeBigMat", StringComparison.OrdinalIgnoreCase))
                                    {
                                        VanillaBoostBigChargeMaterial = material;
                                        bigMaterialPath = bundleEntry.Key + ":" + assetPath + ":" + material.name;
                                    }
                                }
                            }
                        }
                    }
                }

                if (ItemDebug)
                    Debug.Log("[Revline] vanilla boost assets: Model=" + (VanillaBoostChargeModel != null) +
                              ", RegularMaterial=" + (VanillaBoostChargeMaterial != null) +
                              ", BigMaterial=" + (VanillaBoostBigChargeMaterial != null) +
                              ", ModelPath=" + (modelPath ?? "<none>") +
                              ", RegularMaterialPath=" + (regularMaterialPath ?? "<none>") +
                              ", BigMaterialPath=" + (bigMaterialPath ?? "<none>"));
            }
            catch (Exception ex)
            {
                Debug.LogWarning("[Revline] Failed to resolve vanilla boost charge assets: " + ex.Message);
            }

            return VanillaBoostChargeModel != null && VanillaBoostChargeMaterial != null && VanillaBoostBigChargeMaterial != null;

        }

        internal static bool ResolveVanillaDebugItemAssets()
        {
            if (_vanillaDebugItemAssetsResolved &&
                VanillaLandMineModel != null &&
                VanillaVinylProjectileModel != null &&
                VanillaProximityMinePrefab != null &&
                VanillaMineBeepClip != null &&
                VanillaMineExplosionClip != null)
                return true;

            VanillaLandMineModel = null;
            VanillaVinylProjectileModel = null;
            VanillaProximityMinePrefab = null;
            VanillaMineBeepClip = null;
            VanillaMineExplosionClip = null;
            _vanillaDebugItemAssetsResolved = true;

            try
            {
                var core = Core.Instance;
                if (core == null || core.Assets == null || core.Assets.availableBundles == null)
                    return false;

                string minePath = null;
                string vinylPath = null;
                string mineBeepPath = null;
                string mineExplosionPath = null;

                foreach (var bundleEntry in core.Assets.availableBundles)
                {
                    var bundleContainer = bundleEntry.Value;
                    if (bundleContainer == null || bundleContainer.AssetBundle == null)
                        continue;

                    var bundle = bundleContainer.AssetBundle;
                    var assetNames = bundle.GetAllAssetNames();
                    for (var assetIndex = 0; assetIndex < assetNames.Length; assetIndex++)
                    {
                        var assetPath = assetNames[assetIndex];
                        if (string.IsNullOrEmpty(assetPath))
                            continue;

                        var lowerPath = assetPath.ToLowerInvariant();

                        if (VanillaLandMineModel == null &&
                            (lowerPath.Contains("djlandmines") || lowerPath.Contains("djlandmine")))
                        {
                            var asset = bundle.LoadAsset<GameObject>(assetPath);
                            if (asset != null)
                            {
                                VanillaLandMineModel = asset;
                                minePath = bundleEntry.Key + ":" + assetPath;
                            }
                        }

                        if (VanillaVinylProjectileModel == null &&
                            lowerPath.Contains("vinylprojectile"))
                        {
                            var asset = bundle.LoadAsset<GameObject>(assetPath);
                            if (asset != null)
                            {
                                VanillaVinylProjectileModel = asset;
                                vinylPath = bundleEntry.Key + ":" + assetPath;
                            }
                        }

                        if (VanillaProximityMinePrefab == null &&
                            lowerPath.EndsWith("/proximitymine.prefab"))
                        {
                            var asset = bundle.LoadAsset<GameObject>(assetPath);
                            if (asset != null)
                                VanillaProximityMinePrefab = asset;
                        }

                        if (VanillaMineBeepClip == null &&
                            (lowerPath.Contains("minebeep") || lowerPath.Contains("mine_beep")))
                        {
                            var clip = bundle.LoadAsset<AudioClip>(assetPath);
                            if (clip != null)
                            {
                                VanillaMineBeepClip = clip;
                                mineBeepPath = bundleEntry.Key + ":" + assetPath;
                            }
                        }

                        if (VanillaMineExplosionClip == null &&
                            (lowerPath.Contains("mineexplosion") || lowerPath.Contains("mine_explosion")))
                        {
                            var clip = bundle.LoadAsset<AudioClip>(assetPath);
                            if (clip != null)
                            {
                                VanillaMineExplosionClip = clip;
                                mineExplosionPath = bundleEntry.Key + ":" + assetPath;
                            }
                        }

                        if (VanillaLandMineModel != null &&
                            VanillaVinylProjectileModel != null &&
                            VanillaProximityMinePrefab != null &&
                            VanillaMineBeepClip != null &&
                            VanillaMineExplosionClip != null)
                            break;
                    }

                    if (VanillaLandMineModel != null &&
                        VanillaVinylProjectileModel != null &&
                        VanillaProximityMinePrefab != null &&
                        VanillaMineBeepClip != null &&
                        VanillaMineExplosionClip != null)
                        break;
                }

                if (ItemDebug)
                {
                    Debug.Log("[Revline] vanilla debug item assets: LandMine=" + (VanillaLandMineModel != null) +
                              ", VinylProjectile=" + (VanillaVinylProjectileModel != null) +
                              ", ProximityMinePrefab=" + (VanillaProximityMinePrefab != null) +
                              ", MineBeep=" + (VanillaMineBeepClip != null) +
                              ", MineExplosion=" + (VanillaMineExplosionClip != null) +
                              ", LandMinePath=" + (minePath ?? "<none>") +
                              ", VinylPath=" + (vinylPath ?? "<none>") +
                              ", MineBeepPath=" + (mineBeepPath ?? "<none>") +
                              ", MineExplosionPath=" + (mineExplosionPath ?? "<none>"));
                }
            }
            catch (Exception ex)
            {
                Debug.LogWarning("[Revline] Failed to resolve vanilla debug item assets: " + ex.Message);
            }

            return VanillaLandMineModel != null || VanillaVinylProjectileModel != null;
        }


    }
}
