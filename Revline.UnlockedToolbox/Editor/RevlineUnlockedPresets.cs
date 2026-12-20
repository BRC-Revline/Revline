#if UNITY_EDITOR
using Revline.UnlockedToolbox;
using UnityEditor;
using UnityEngine;

public static class RevlineUnlockedPresets
{
    private const string MenuRoot = "GameObject/Revline/Unlocks/";
    private const int Priority = -28;
    private const string GraffitiPrefabGuid = "07f15366a9693454284d834a8628bb3c";
    private const string OutfitPrefabGuid = "81f97d2fefa722742a93113001d5d806";
    private const string MusicPrefabGuid = "c22c26787e9ddcf438302d1c8c58bc19";
    private const string KartPrefabGuid = "0ef4105763164af79810da6e07e7aaf4";

    [MenuItem(MenuRoot + "Music Collectable", false, Priority)]
    private static void CreateMusicCollectable(MenuCommand command)
    {
        CreatePickup(MusicPrefabGuid, "Music Collectable", command);
    }

    [MenuItem(MenuRoot + "Graffiti Collectable", false, Priority)]
    private static void CreateGraffitiCollectable(MenuCommand command)
    {
        CreatePickup(GraffitiPrefabGuid, "Graffiti Collectable", command);
    }

    [MenuItem(MenuRoot + "Outfit Collectable", false, Priority)]
    private static void CreateOutfitCollectable(MenuCommand command)
    {
        CreatePickup(OutfitPrefabGuid, "Outfit Collectable", command);
    }

    [MenuItem(MenuRoot + "Kart Collectable", false, Priority)]
    private static void CreateKartCollectable(MenuCommand command)
    {
        var collectable = CreatePickup(KartPrefabGuid, "Kart Collectable", command);
        if (collectable != null)
            collectable.GetComponent<RevlineKartCollectable>().RefreshPreview();
    }

    private static GameObject CreatePickup(string guid, string name, MenuCommand command)
    {
        var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(AssetDatabase.GUIDToAssetPath(guid));
        if (prefab == null)
            prefab = FindPrefab(name);
        if (prefab == null)
        {
            EditorUtility.DisplayDialog("Revline", "The " + name + " prefab is missing!!", "OK");
            return null;
        }

        var collectable = (GameObject)PrefabUtility.InstantiatePrefab(prefab);
        collectable.name = name;
        var parent = command.context as GameObject;
        if (parent != null)
            collectable.transform.SetParent(parent.transform, false);
        collectable.transform.localPosition = Vector3.zero;
        collectable.transform.localRotation = Quaternion.identity;
        var view = SceneView.lastActiveSceneView;
        if (view != null)
            collectable.transform.position = view.pivot;
        Undo.RegisterCreatedObjectUndo(collectable, "Create " + name);
        Selection.activeGameObject = collectable;
        return collectable;
    }

    private static GameObject FindPrefab(string prefabName)
    {
        foreach (var guid in AssetDatabase.FindAssets(prefabName + " t:Prefab"))
        {
            var path = AssetDatabase.GUIDToAssetPath(guid);
            if (System.IO.Path.GetFileNameWithoutExtension(path) != prefabName)
                continue;
            var asset = AssetDatabase.LoadAssetAtPath<GameObject>(path);
            if (asset != null)
                return asset;
        }
        return null;
    }
}
#endif
