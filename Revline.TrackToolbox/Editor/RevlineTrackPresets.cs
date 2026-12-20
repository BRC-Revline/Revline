#if UNITY_EDITOR
using System.Text.RegularExpressions;
using Revline.TrackToolbox;
using UnityEditor;
using UnityEngine;

public static class RevlineTrackPresets
{
    private const string MenuRoot = "GameObject/Revline/";
    private const int Priority = -29;
    private const int TriggerLayer = 0;
    private const string ItemBoxPrefabGuid = "3e2adf765a1d40643ab5f603d22e8bf8";
    private const string BoostPadPrefabGuid = "d041e0ac63b59704d82bcc09c41d6953";
    private const string TurboPadPrefabGuid = "e23f8b9fa8e660944863d71dacf527c7";
    private const string BoostRampPrefabGuid = "48995349619973945aeed57b6e4ad796";
    private const string MapStationTeleporterGuid = "00a5037afae9e7146914b7196d89554b";
    private const string MapStationBoostChargeGuid = "1177001e014dfb54eb7fb9482cdda6ca";
    private const string MapStationBoostChargeBigGuid = "cc7b700f9be245d43af401c5c7e35ab5";
    private const string MapStationSpawnPointGuid = "b936540debf7c9c489d530ce6894e626";
    private const string MapStationPrefabPath = "Packages/com.brcmapstation.tools/Assets/MapComponents/";
    private const float GridColumnSpacing = 5f;
    private const float GridRowSpacing = 6f;
    private const float BoostChargeScale = 3f;

    [MenuItem(MenuRoot + "Checkpoint", false, Priority)]
    private static void CreateCheckpoint(MenuCommand command)
    {
        var index = GetNextCheckpointIndex();
        var checkpoint = CreateEmpty("Checkpoint " + index, command);
        checkpoint.layer = TriggerLayer;
        var collider = checkpoint.AddComponent<BoxCollider>();
        collider.isTrigger = true;
        collider.size = new Vector3(2.6f, 20f, 30f);
        collider.center = new Vector3(0f, 8f, 0f);
        checkpoint.AddComponent<RevlineCheckpoint>().Index = index;
        Finish(checkpoint);
    }

    [MenuItem(MenuRoot + "Starting Grid", false, Priority)]
    private static void CreateStartingGrid(MenuCommand command)
    {
        var spawnPrefab = LoadPrefab(MapStationSpawnPointGuid, MapStationPrefabPath + "Player Spawn Point.prefab");
        if (spawnPrefab == null)
        {
            ShowMissingPrefab("Player Spawn Point", true);
            return;
        }
        var grid = CreateEmpty("Starting Grid", command);
        for (var position = 1; position <= 8; position++)
        {
            var row = (position - 1) / 4;
            var column = (position - 1) % 4;
            var spot = (GameObject)PrefabUtility.InstantiatePrefab(spawnPrefab);
            spot.name = "P" + position;
            spot.transform.SetParent(grid.transform, false);
            spot.transform.localPosition = new Vector3((column - 1.5f) * GridColumnSpacing, 0f, -row * GridRowSpacing);
            spot.transform.localRotation = Quaternion.identity;
            SetSerializedBool(spot, "isDefaultSpawnPoint", false);
            spot.AddComponent<RevlineGridSpot>().Position = position;
        }
        Finish(grid);
    }

    [MenuItem(MenuRoot + "Item Box", false, Priority)]
    private static void CreateItemBox(MenuCommand command)
    {
        var itemBox = InstantiatePrefab(ItemBoxPrefabGuid, null, "Item Box", command, false);
        if (itemBox == null)
            return;
        itemBox.transform.localRotation = Quaternion.identity;
        var marker = itemBox.AddComponent<RevlineItemBox>();
        var box = FindChild(itemBox.transform, "Box");
        var breakParticles = FindChild(itemBox.transform, "BreakParticles");
        marker.Box = box != null ? box.gameObject : null;
        marker.BreakParticles = breakParticles != null ? breakParticles.GetComponent<ParticleSystem>() : null;
        Finish(itemBox);
    }

    [MenuItem(MenuRoot + "Boost Pad", false, Priority)]
    private static void CreateBoostPad(MenuCommand command)
    {
        CreatePad(BoostPadPrefabGuid, "Boost Pad", RevlineBoostPadType.Boost, command);
    }

    [MenuItem(MenuRoot + "Turbo Pad", false, Priority)]
    private static void CreateTurboPad(MenuCommand command)
    {
        CreatePad(TurboPadPrefabGuid, "Turbo Pad", RevlineBoostPadType.Turbo, command);
    }

    [MenuItem(MenuRoot + "Boost Ramp", false, Priority)]
    private static void CreateBoostRamp(MenuCommand command)
    {
        var ramp = InstantiatePrefab(BoostRampPrefabGuid, null, "Boost Ramp", command, false);
        if (ramp == null)
            return;
        var meshFilter = ramp.GetComponentInChildren<MeshFilter>();
        if (meshFilter != null && meshFilter.GetComponent<Collider>() == null)
            meshFilter.gameObject.AddComponent<MeshCollider>().sharedMesh = meshFilter.sharedMesh;
        var trigger = new GameObject("Boost Trigger");
        trigger.layer = TriggerLayer;
        trigger.transform.SetParent(ramp.transform, false);
        AddFittedTrigger(trigger, ramp);
        trigger.AddComponent<RevlineBoostPad>().Type = RevlineBoostPadType.Boost;
        Finish(ramp);
    }

    [MenuItem(MenuRoot + "Boost Charge", false, Priority)]
    private static void CreateBoostCharge(MenuCommand command)
    {
        var charge = InstantiatePrefab(MapStationBoostChargeGuid, MapStationPrefabPath + "Pickups/Boost Charge.prefab", "Boost Charge", command, false);
        if (charge == null)
            return;
        charge.transform.localScale *= BoostChargeScale;
        Finish(charge);
    }

    [MenuItem(MenuRoot + "Boost Charge Big", false, Priority)]
    private static void CreateBoostChargeBig(MenuCommand command)
    {
        var charge = InstantiatePrefab(MapStationBoostChargeBigGuid, MapStationPrefabPath + "Pickups/Boost Charge Big.prefab", "Boost Charge Big", command, false);
        if (charge == null)
            return;
        charge.transform.localScale *= BoostChargeScale;
        Finish(charge);
    }

    [MenuItem(MenuRoot + "Death Plane", false, Priority)]
    private static void CreateDeathPlane(MenuCommand command)
    {
        var teleport = CreateDeathTeleport("Death Plane", command);
        if (teleport != null)
            Finish(teleport);
    }

    private static GameObject CreateDeathTeleport(string name, MenuCommand command)
    {
        var teleport = InstantiatePrefab(MapStationTeleporterGuid, MapStationPrefabPath + "TeleporterPrefab.prefab", name, command, true);
        if (teleport == null)
            return null;
        SetSerializedBool(teleport, "doDamage", true);
        var killZone = FindChild(teleport.transform, "TouchThisToRespawn");
        if (killZone != null)
        {
            killZone.name = "DeathPlane";
            killZone.gameObject.AddComponent<RevlineDeathPlane>();
        }
        return teleport;
    }

    private static void CreatePad(string prefabGuid, string name, RevlineBoostPadType type, MenuCommand command)
    {
        var pad = InstantiatePrefab(prefabGuid, null, name, command, false);
        if (pad == null)
            return;
        pad.layer = TriggerLayer;
        AddFittedTrigger(pad, pad);
        pad.AddComponent<RevlineBoostPad>().Type = type;
        Finish(pad);
    }

    private static void AddFittedTrigger(GameObject target, GameObject visualRoot)
    {
        var collider = target.AddComponent<BoxCollider>();
        collider.isTrigger = true;
        var renderers = visualRoot.GetComponentsInChildren<Renderer>();
        if (renderers.Length == 0)
            return;
        var bounds = renderers[0].bounds;
        for (var i = 1; i < renderers.Length; i++)
            bounds.Encapsulate(renderers[i].bounds);
        var min = target.transform.InverseTransformPoint(bounds.min);
        var max = target.transform.InverseTransformPoint(bounds.max);
        var localMin = Vector3.Min(min, max);
        var localMax = Vector3.Max(min, max);
        localMax.y = Mathf.Max(localMax.y, localMin.y + 2f);
        collider.center = (localMin + localMax) * 0.5f;
        collider.size = localMax - localMin;
    }

    private static GameObject LoadPrefab(string guid, string fallbackPath)
    {
        var path = AssetDatabase.GUIDToAssetPath(guid);
        if (string.IsNullOrEmpty(path))
            path = fallbackPath;
        return string.IsNullOrEmpty(path) ? null : AssetDatabase.LoadAssetAtPath<GameObject>(path);
    }

    private static void ShowMissingPrefab(string name, bool fromMapStation)
    {
        var source = fromMapStation ? "BRC MapStation" : "the Revline Track Toolbox package";
        EditorUtility.DisplayDialog("Revline", "Couldn't find the " + name + " prefab. Make sure " + source + " is installed in this project.", "OK");
    }

    private static void SetSerializedBool(GameObject target, string propertyName, bool value)
    {
        foreach (var component in target.GetComponents<MonoBehaviour>())
        {
            if (component == null)
                continue;
            var serialized = new SerializedObject(component);
            var property = serialized.FindProperty(propertyName);
            if (property == null)
                continue;
            property.boolValue = value;
            serialized.ApplyModifiedPropertiesWithoutUndo();
        }
    }

    private static GameObject InstantiatePrefab(string guid, string fallbackPath, string name, MenuCommand command, bool unpack)
    {
        var prefab = LoadPrefab(guid, fallbackPath);
        if (prefab == null)
        {
            ShowMissingPrefab(name, fallbackPath != null);
            return null;
        }
        var instance = (GameObject)PrefabUtility.InstantiatePrefab(prefab);
        if (unpack)
            PrefabUtility.UnpackPrefabInstance(instance, PrefabUnpackMode.Completely, InteractionMode.AutomatedAction);
        instance.name = name;
        Place(instance, command);
        return instance;
    }

    private static GameObject CreateEmpty(string name, MenuCommand command)
    {
        var gameObject = new GameObject(name);
        Place(gameObject, command);
        return gameObject;
    }

    private static void Place(GameObject gameObject, MenuCommand command)
    {
        var parent = command.context as GameObject;
        if (parent != null)
            gameObject.transform.SetParent(parent.transform, false);
        var view = SceneView.lastActiveSceneView;
        if (view != null)
            gameObject.transform.position = view.pivot;
    }

    private static void Finish(GameObject gameObject)
    {
        Undo.RegisterCreatedObjectUndo(gameObject, "Create " + gameObject.name);
        Selection.activeGameObject = gameObject;
    }

    private static Transform FindChild(Transform root, string name)
    {
        for (var i = 0; i < root.childCount; i++)
        {
            var child = root.GetChild(i);
            if (child.name == name)
                return child;
            var nested = FindChild(child, name);
            if (nested != null)
                return nested;
        }
        return null;
    }

    private static int GetNextCheckpointIndex()
    {
        var next = 0;
        foreach (var checkpoint in Object.FindObjectsOfType<RevlineCheckpoint>(true))
            next = Mathf.Max(next, checkpoint.Index + 1);
        foreach (var collider in Object.FindObjectsOfType<Collider>(true))
        {
            var match = Regex.Match(collider.gameObject.name.Trim(), "^(?:CP|Checkpoint)\\s*(\\d+)$", RegexOptions.IgnoreCase);
            if (match.Success)
                next = Mathf.Max(next, int.Parse(match.Groups[1].Value) + 1);
        }
        return next;
    }

}
#endif
