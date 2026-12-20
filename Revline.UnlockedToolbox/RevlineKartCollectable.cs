using UnityEngine;

namespace Revline.UnlockedToolbox
{
    [AddComponentMenu("Revline/Unlocks/Kart Collectable")]
    public sealed class RevlineKartCollectable : RevlineUnlockCollectable
    {
        [Tooltip("The gem kart unlocked when collected.")]
        public RevlineKartId Kart = RevlineKartId.Alexandrite;
        [Tooltip("Kart preview.")]
        public Transform KartAnchor;

#if UNITY_EDITOR
        public const string PreviewName = "KartPreview";

        private void OnValidate()
        {
            if (KartAnchor == null || UnityEditor.EditorUtility.IsPersistent(this) || UnityEditor.SceneManagement.PrefabStageUtility.GetPrefabStage(gameObject) != null)
                return;
            var kart = Kart;
            UnityEditor.EditorApplication.delayCall += () =>
            {
                if (this != null && Kart == kart)
                    RefreshPreview();
            };
        }

        public void RefreshPreview()
        {
            if (KartAnchor == null || UnityEditor.EditorUtility.IsPersistent(this) || UnityEditor.SceneManagement.PrefabStageUtility.GetPrefabStage(gameObject) != null)
                return;

            var prefabName = Kart + " Kart Preview";
            GameObject prefab = null;
            foreach (var guid in UnityEditor.AssetDatabase.FindAssets(prefabName + " t:Prefab"))
            {
                var path = UnityEditor.AssetDatabase.GUIDToAssetPath(guid);
                if (System.IO.Path.GetFileNameWithoutExtension(path) != prefabName)
                    continue;
                prefab = UnityEditor.AssetDatabase.LoadAssetAtPath<GameObject>(path);
                break;
            }
            if (prefab == null)
                return;

            var existing = KartAnchor.Find(PreviewName);
            if (existing != null)
            {
                var sources = new System.Collections.Generic.Dictionary<string, Renderer>();
                foreach (var renderer in prefab.GetComponentsInChildren<Renderer>(true))
                    sources[renderer.name] = renderer;
					
                foreach (var renderer in existing.GetComponentsInChildren<Renderer>(true))
                {
                    Renderer source;
                    if (!sources.TryGetValue(renderer.name, out source))
                        continue;
                    UnityEditor.Undo.RecordObject(renderer, "Change Kart Preview");
                    renderer.sharedMaterials = source.sharedMaterials;
                    UnityEditor.PrefabUtility.RecordPrefabInstancePropertyModifications(renderer);
                }
                return;
				
            }

            var preview = new GameObject(PreviewName);
            preview.tag = "EditorOnly";
            preview.transform.SetParent(KartAnchor, false);
            var model = (GameObject)UnityEditor.PrefabUtility.InstantiatePrefab(prefab, preview.transform);
            model.name = prefabName;
        }
#endif
    }
	
}
