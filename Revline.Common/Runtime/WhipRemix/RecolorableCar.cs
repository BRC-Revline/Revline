using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using UnityEngine;

namespace Revline.Common.WhipRemix
{
    [RequireComponent(typeof(DrivableCar))]
    public class RecolorableCar : MonoBehaviour
    {
        public Material[] RecolorableMaterials;
        [NonSerialized]
        public DrivableCar Car;
        [NonSerialized]
        public Recolor CurrentRecolor = null;
        private List<RecolorableRenderer> _recolorableRenderers;

        private void Awake()
        {
            Car = GetComponent<DrivableCar>();
            RebuildRendererBindings();
        }

        public void RebuildRendererBindings()
        {
            if (Car == null)
                Car = GetComponent<DrivableCar>();
            _recolorableRenderers = new();
            if (RecolorableMaterials == null || RecolorableMaterials.Length == 0)
                return;
            var renderers = GetComponentsInChildren<Renderer>(true);
            foreach(var renderer in renderers)
            {
                var sharedMats = renderer.sharedMaterials;
                for(var i = 0; i < sharedMats.Length; i++)
                {
                    var sharedMat = sharedMats[i];
                    if (sharedMat == null)
                        continue;
                    for(var n = 0; n < RecolorableMaterials.Length; n++)
                    {
                        var recolorableMat = RecolorableMaterials[n];
                        if (recolorableMat == null)
                            continue;
                        if (sharedMat == recolorableMat || MaterialNamesMatch(sharedMat.name, recolorableMat.name))
                        {
                            var recolorable = new RecolorableRenderer();
                            recolorable.Renderer = renderer;
                            recolorable.MaterialIndex = i;
                            recolorable.OriginalMaterial = sharedMat;
                            _recolorableRenderers.Add(recolorable);
                            break;
                        }
                    }
                }
            }
        }

        public void ApplyDefaultColor()
        {
            CurrentRecolor = null;
            foreach(var recolorable in _recolorableRenderers)
            {
                var sharedMats = recolorable.Renderer.sharedMaterials;
                sharedMats[recolorable.MaterialIndex] = recolorable.OriginalMaterial;
                recolorable.Renderer.sharedMaterials = sharedMats;
            }
        }

        public void ApplyRecolor(Recolor recolor)
        {
            CurrentRecolor = recolor;
            var applied = false;
            foreach (var recolorable in _recolorableRenderers)
            {
                foreach(var recolored in recolor.RecoloredMaterialByName)
                {
                    if (MaterialNamesMatch(recolored.Key, recolorable.OriginalMaterial.name))
                    {
                        var mat = GetOrCreateRecolorMaterial(recolor, recolored.Value, recolorable.OriginalMaterial);
                        var sharedMats = recolorable.Renderer.sharedMaterials;
                        sharedMats[recolorable.MaterialIndex] = mat;
                        recolorable.Renderer.sharedMaterials = sharedMats;
                        applied = true;
                    }
                }
            }

            if (applied || Car == null || !string.Equals(Car.InternalName, "revline_kart", StringComparison.OrdinalIgnoreCase))
                return;

            var visualRoot = Car.VisualRoot != null ? Car.VisualRoot : transform;
            foreach (var renderer in visualRoot.GetComponentsInChildren<Renderer>(true))
            {
                if (renderer == null)
                    continue;
                var sharedMats = renderer.sharedMaterials;
                var changed = false;
                for (var i = 0; i < sharedMats.Length; i++)
                {
                    var original = sharedMats[i];
                    if (original == null)
                        continue;
                    foreach (var recolored in recolor.RecoloredMaterialByName)
                    {
                        if (!MaterialNamesMatch(recolored.Key, original.name))
                            continue;
                        _recolorableRenderers.Add(new RecolorableRenderer { Renderer = renderer, MaterialIndex = i, OriginalMaterial = original });
                        sharedMats[i] = GetOrCreateRecolorMaterial(recolor, recolored.Value, original);
                        changed = true;
                        break;
                    }
                }
                if (changed)
                    renderer.sharedMaterials = sharedMats;
            }
        }

        private static Material GetOrCreateRecolorMaterial(Recolor recolor, Recolor.RecolorMaterial recolored, Material originalMaterial)
        {
            var mat = recolored.Material;
            if (mat != null)
                return mat;
            mat = new Material(originalMaterial);
            if (recolored.MainTexture != null)
                mat.SetTexture("_MainTex", recolored.MainTexture);
            if (recolored.EmissionTexture != null)
                mat.SetTexture("_Emission", recolored.EmissionTexture);
            mat.shader = originalMaterial.shader;
            recolored.Material = mat;
            recolor.AddResourceToCleanUp(mat);
            return mat;
        }

        public void ApplySavedRecolor()
        {
#if PLUGIN
            if (Car == null)
                Car = GetComponent<DrivableCar>();
            if (Car != null && string.Equals(Car.InternalName, "revline_kart", StringComparison.OrdinalIgnoreCase) && CarController.Config != null)
            {
                var configuredRecolorGUID = GetRevlineKartRecolorGUID(CarController.Config.PlayerIconColor);
                if (string.IsNullOrEmpty(configuredRecolorGUID))
                {
                    ApplyDefaultColor();
                    return;
                }
                if (RecolorManager.RecolorsByGUID != null && RecolorManager.RecolorsByGUID.TryGetValue(configuredRecolorGUID, out var configuredRecolor) && configuredRecolor.Properties.CarInternalName == Car.InternalName)
                    ApplyRecolor(configuredRecolor);
                else
                    ApplyDefaultColor();
                return;
            }

            var saveData = RecolorSaveData.Instance;
            if (saveData == null) return;
            var recolorGUID = saveData.GetRecolorGUIDForCar(Car.InternalName);
            if (string.IsNullOrEmpty(recolorGUID))
                ApplyDefaultColor();
            else
            {
                if (RecolorManager.RecolorsByGUID.TryGetValue(recolorGUID, out var result))
                {
                    if (result.Properties.CarInternalName == Car.InternalName)
                        ApplyRecolor(result);
                    else
                        ApplyDefaultColor();
                }
                else
                    ApplyDefaultColor();
            }
#endif
        }

        public void ApplyExplicitFavoriteColor(FavoriteColor color)
        {
#if PLUGIN
            if (Car == null)
                Car = GetComponent<DrivableCar>();
            if (Car == null || !string.Equals(Car.InternalName, "revline_kart", StringComparison.OrdinalIgnoreCase))
                return;
            var recolorGUID = GetRevlineKartRecolorGUID(color);
            if (string.IsNullOrEmpty(recolorGUID))
            {
                ApplyDefaultColor();
                return;
            }
            if (RecolorManager.RecolorsByGUID != null && RecolorManager.RecolorsByGUID.TryGetValue(recolorGUID, out var recolor) && recolor.Properties.CarInternalName == Car.InternalName)
                ApplyRecolor(recolor);
            else
                ApplyDefaultColor();
#endif
        }

        public static string GetRevlineKartRecolorGUID(FavoriteColor color)
        {
            switch ((int)color)
            {
                case 1: return "6afd4ba4-0a57-495c-9411-5d13f87e0494";
                case 2: return "5f8a03a3-d7b8-4c31-be43-29b38b12ff21";
                case 3: return "460a2941-978f-4bd0-be2d-073278874a67";
                case 4: return "a274e144-c965-440b-81da-7f6739c189f1";
                case 5: return "2670e6e7-e205-4c7a-87b4-4ae2407a5c66";
                case 6: return "69f9b479-9aa2-4969-954a-92d870daa978";
                case 7: return "ba8d35c7-3310-4222-86b8-c6231c601f1a";
                case 8: return "3084f3f5-652c-4aba-ae6c-d341d9e37c70";
                case 9: return "d2915de4-238f-4f4e-bd56-0cb307e6d4af";
                case 10: return "e7358865-3060-4c24-a3dd-d98ab926e811";
                default: return string.Empty;
            }
        }


        private static bool MaterialNamesMatch(string left, string right)
        {
            return string.Equals(NormalizeMaterialName(left), NormalizeMaterialName(right), StringComparison.OrdinalIgnoreCase);
        }

        private static string NormalizeMaterialName(string value)
        {
            if (string.IsNullOrEmpty(value))
                return string.Empty;
            const string instanceSuffix = " (Instance)";
            return value.EndsWith(instanceSuffix, StringComparison.Ordinal)
                ? value.Substring(0, value.Length - instanceSuffix.Length)
                : value;
        }

        public class RecolorableRenderer
        {
            public Renderer Renderer;
            public int MaterialIndex = 0;
            public Material OriginalMaterial;
        }
    }
}
