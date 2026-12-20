#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Reflection;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

public static class RevlineMinimapGenerator
{
    private const int TextureSize = 1024;
    private const int MinimumTextureDimension = 128;
    private const float BoundsPadding = 0.08f;
    private const float StrokeWidthFraction = 0.012f;
    private const int SamplesPerSpline = 400;
    private const string FlipHorizontalMenuPath = "Tools/Revline/Flip Minimap Left-Right";
    private const string FlipVerticalMenuPath = "Tools/Revline/Flip Minimap Upside Down";
    private const string Rotation0MenuPath = "Tools/Revline/Minimap Rotation/0 Degrees";
    private const string Rotation90MenuPath = "Tools/Revline/Minimap Rotation/90 Degrees Clockwise";
    private const string Rotation180MenuPath = "Tools/Revline/Minimap Rotation/180 Degrees";
    private const string Rotation270MenuPath = "Tools/Revline/Minimap Rotation/270 Degrees Clockwise";
    private const string FlipHorizontalKey = "Revline.Minimap.FlipHorizontal";
    private const string FlipVerticalKey = "Revline.Minimap.FlipVertical";
    private const string RotationKey = "Revline.Minimap.Rotation";

    [MenuItem(FlipHorizontalMenuPath, false, 2020)]
    private static void ToggleFlipHorizontal()
    {
        EditorPrefs.SetBool(FlipHorizontalKey, !EditorPrefs.GetBool(FlipHorizontalKey, true));
    }

    [MenuItem(FlipHorizontalMenuPath, true, 2020)]
    private static bool ToggleFlipHorizontalValidate()
    {
        Menu.SetChecked(FlipHorizontalMenuPath, EditorPrefs.GetBool(FlipHorizontalKey, true));
        return true;
    }

    [MenuItem(FlipVerticalMenuPath, false, 2021)]
    private static void ToggleFlipVertical()
    {
        EditorPrefs.SetBool(FlipVerticalKey, !EditorPrefs.GetBool(FlipVerticalKey, true));
    }

    [MenuItem(FlipVerticalMenuPath, true, 2021)]
    private static bool ToggleFlipVerticalValidate()
    {
        Menu.SetChecked(FlipVerticalMenuPath, EditorPrefs.GetBool(FlipVerticalKey, true));
        return true;
    }

    [MenuItem(Rotation0MenuPath, false, 2022)]
    private static void SetRotation0()
    {
        EditorPrefs.SetInt(RotationKey, 0);
    }

    [MenuItem(Rotation0MenuPath, true, 2022)]
    private static bool SetRotation0Validate()
    {
        Menu.SetChecked(Rotation0MenuPath, GetRotationDegrees() == 0);
        return true;
    }

    [MenuItem(Rotation90MenuPath, false, 2023)]
    private static void SetRotation90()
    {
        EditorPrefs.SetInt(RotationKey, 90);
    }

    [MenuItem(Rotation90MenuPath, true, 2023)]
    private static bool SetRotation90Validate()
    {
        Menu.SetChecked(Rotation90MenuPath, GetRotationDegrees() == 90);
        return true;
    }

    [MenuItem(Rotation180MenuPath, false, 2024)]
    private static void SetRotation180()
    {
        EditorPrefs.SetInt(RotationKey, 180);
    }

    [MenuItem(Rotation180MenuPath, true, 2024)]
    private static bool SetRotation180Validate()
    {
        Menu.SetChecked(Rotation180MenuPath, GetRotationDegrees() == 180);
        return true;
    }

    [MenuItem(Rotation270MenuPath, false, 2025)]
    private static void SetRotation270()
    {
        EditorPrefs.SetInt(RotationKey, 270);
    }

    [MenuItem(Rotation270MenuPath, true, 2025)]
    private static bool SetRotation270Validate()
    {
        Menu.SetChecked(Rotation270MenuPath, GetRotationDegrees() == 270);
        return true;
    }

    private static int GetRotationDegrees()
    {
        var rotation = EditorPrefs.GetInt(RotationKey, 0);
        if (rotation != 90 && rotation != 180 && rotation != 270)
            rotation = 0;
        return rotation;
    }

    [MenuItem("Tools/Revline/Generate Track Minimap", false, 2000)]
    private static void Generate()
    {
        var flipHorizontal = EditorPrefs.GetBool(FlipHorizontalKey, true);
        var flipVertical = EditorPrefs.GetBool(FlipVerticalKey, true);
        var rotationDegrees = GetRotationDegrees();

        var splines = FindTrackSplines();
        if (splines.Count == 0)
        {
            EditorUtility.DisplayDialog("Revline Minimap", "No Spline points were found in the current scene, ya dingus. Please create a spline Dreamteck Splines before generating a minimap.", "OK");
            return;
        }

        var scene = EditorSceneManager.GetActiveScene();
        if (string.IsNullOrEmpty(scene.path))
        {
            EditorUtility.DisplayDialog("Revline Minimap", "Please save the scene before generating a minimap.", "OK");
            return;
        }

        var splineSamples = new List<List<Vector3>>();
        var allSamples = new List<Vector3>();
        for (var i = 0; i < splines.Count; i++)
        {
            var samples = SampleSpline(splines[i]);
            if (samples.Count < 2)
                continue;
            splineSamples.Add(samples);
            allSamples.AddRange(samples);
        }

        if (allSamples.Count < 2)
        {
            EditorUtility.DisplayDialog("Revline Minimap", "No Spline points were found in the current scene, ya dingus. Please create a spline Dreamteck Splines before generating a minimap.", "OK");
            return;
        }

        var bounds = ComputeBounds(allSamples);
        var worldWidth = bounds.max.x - bounds.min.x;
        var worldHeight = bounds.max.z - bounds.min.z;
        var aspect = worldWidth / worldHeight;
        int textureWidth;
        int textureHeight;
        if (aspect >= 1f)
        {
            textureWidth = TextureSize;
            textureHeight = Mathf.Max(MinimumTextureDimension, Mathf.RoundToInt(TextureSize / aspect));
        }
        else
        {
            textureHeight = TextureSize;
            textureWidth = Mathf.Max(MinimumTextureDimension, Mathf.RoundToInt(TextureSize * aspect));
        }

        if (rotationDegrees == 90 || rotationDegrees == 270)
        {
            var swap = textureWidth;
            textureWidth = textureHeight;
            textureHeight = swap;
        }

        var texture = new Texture2D(textureWidth, textureHeight, TextureFormat.RGBA32, false);
        var pixels = new Color32[textureWidth * textureHeight];
        for (var i = 0; i < pixels.Length; i++)
            pixels[i] = new Color32(0, 0, 0, 0);
        texture.SetPixels32(pixels);

        var strokeRadius = Mathf.Max(1f, TextureSize * StrokeWidthFraction * 0.5f);
        var trackColor = new Color32(255, 255, 255, 255);
        for (var s = 0; s < splineSamples.Count; s++)
        {
            var samples = splineSamples[s];
            var pixelPoints = new List<Vector2>(samples.Count);
            for (var i = 0; i < samples.Count; i++)
                pixelPoints.Add(WorldToPixel(samples[i], bounds, flipHorizontal, flipVertical, rotationDegrees, textureWidth, textureHeight));
            for (var i = 0; i < pixelPoints.Count - 1; i++)
                StampLine(texture, pixelPoints[i], pixelPoints[i + 1], strokeRadius, trackColor, textureWidth, textureHeight);
        }

        texture.Apply();

        var sceneDirectory = Path.GetDirectoryName(scene.path);
        var mapName = GetMapName(scene);
        var pngPath = Path.Combine(sceneDirectory, mapName + ".minimap.png");
        var jsonPath = Path.Combine(sceneDirectory, mapName + ".minimap.json");

        File.WriteAllBytes(pngPath, texture.EncodeToPNG());
        File.WriteAllText(jsonPath, JsonUtility.ToJson(new MinimapCalibration
        {
            minX = bounds.min.x,
            minZ = bounds.min.z,
            maxX = bounds.max.x,
            maxZ = bounds.max.z,
            flipHorizontal = flipHorizontal,
            flipVertical = flipVertical,
            rotationDegrees = rotationDegrees
        }, true));

        UnityEngine.Object.DestroyImmediate(texture);
        AssetDatabase.Refresh();
        EditorUtility.DisplayDialog("Revline Minimap", "Minimap generated from " + splineSamples.Count + " spline(s):\n" + pngPath + "\n" + jsonPath, "OK");
    }

    [Serializable]
    private sealed class MinimapCalibration
    {
        public float minX;
        public float minZ;
        public float maxX;
        public float maxZ;
        public bool flipHorizontal;
        public bool flipVertical;
        public int rotationDegrees;
    }

    [MenuItem("Tools/Revline/Export Minimap", false, 2001)]
    private static void Export()
    {
        var scene = EditorSceneManager.GetActiveScene();
        if (string.IsNullOrEmpty(scene.path))
        {
            EditorUtility.DisplayDialog("Revline Minimap", "Please save the scene before exporting a minimap.", "OK");
            return;
        }

        var sceneDirectory = Path.GetDirectoryName(scene.path);
        var mapName = GetMapName(scene);
        var pngPath = Path.Combine(sceneDirectory, mapName + ".minimap.png");
        var jsonPath = Path.Combine(sceneDirectory, mapName + ".minimap.json");

        if (!File.Exists(pngPath) || !File.Exists(jsonPath))
        {
            EditorUtility.DisplayDialog("Revline Minimap", "No minimap has been generated for this scene yet. Run Generate Track Minimap first.", "OK");
            return;
        }

        var zipPath = Path.Combine(sceneDirectory, mapName + "-minimap.zip");
        if (File.Exists(zipPath))
            File.Delete(zipPath);

        using (var zipStream = new FileStream(zipPath, FileMode.Create))
        using (var archive = new ZipArchive(zipStream, ZipArchiveMode.Create))
        {
            archive.CreateEntryFromFile(pngPath, mapName + ".minimap.png", System.IO.Compression.CompressionLevel.Optimal);
            archive.CreateEntryFromFile(jsonPath, mapName + ".minimap.json", System.IO.Compression.CompressionLevel.Optimal);
        }

        AssetDatabase.Refresh();
        EditorUtility.RevealInFinder(zipPath);
        EditorUtility.DisplayDialog("Revline Minimap", "Minimap exported:\n" + zipPath, "OK");
    }

    private static string GetMapName(UnityEngine.SceneManagement.Scene scene)
    {
        var mapName = Path.GetFileNameWithoutExtension(scene.path);
        if (mapName.StartsWith("Scene.", StringComparison.OrdinalIgnoreCase))
            mapName = mapName.Substring(6);
        else if (mapName.StartsWith("Scene_", StringComparison.OrdinalIgnoreCase))
            mapName = mapName.Substring(6);
        return mapName;
    }

    private static List<Component> FindTrackSplines()
    {
        var found = new List<Component>();
        foreach (var component in UnityEngine.Object.FindObjectsOfType<MonoBehaviour>())
        {
            if (component == null || !RevlineSplineConverter.IsSplineComputer(component.GetType()) || RevlineSplineConverter.GetIntroSplineIndex(component.gameObject.name) >= 1 || GetPointCount(component) < 2)
                continue;
            found.Add(component);
        }
        return found;
    }

    private static int GetPointCount(Component spline)
    {
        const BindingFlags flags = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
        var type = spline.GetType();
        try
        {
            var property = type.GetProperty("pointCount", flags);
            if (property != null)
                return Convert.ToInt32(property.GetValue(spline, null));
            var field = type.GetField("pointCount", flags);
            if (field != null)
                return Convert.ToInt32(field.GetValue(spline));
        }
        catch
        {
        }
        return 0;
    }

    private static List<Vector3> SampleSpline(Component spline)
    {
        var samples = new List<Vector3>();
        var evaluatePosition = RevlineSplineConverter.FindEvaluatePosition(spline.GetType(), BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic, out var byRef);
        if (evaluatePosition == null)
            return samples;
        var sampleCount = Mathf.Max(2, SamplesPerSpline);
        for (var i = 0; i <= sampleCount; i++)
        {
            var percent = i / (double)sampleCount;
            samples.Add(RevlineSplineConverter.EvaluatePosition(spline, evaluatePosition, byRef, percent));
        }
        return samples;
    }

    private struct WorldBounds
    {
        public Vector3 min;
        public Vector3 max;
    }

    private static WorldBounds ComputeBounds(List<Vector3> samples)
    {
        var minX = float.MaxValue;
        var minZ = float.MaxValue;
        var maxX = float.MinValue;
        var maxZ = float.MinValue;
        for (var i = 0; i < samples.Count; i++)
        {
            minX = Mathf.Min(minX, samples[i].x);
            minZ = Mathf.Min(minZ, samples[i].z);
            maxX = Mathf.Max(maxX, samples[i].x);
            maxZ = Mathf.Max(maxZ, samples[i].z);
        }

        var width = Mathf.Max(0.01f, maxX - minX);
        var height = Mathf.Max(0.01f, maxZ - minZ);
        var centerX = (minX + maxX) * 0.5f;
        var centerZ = (minZ + maxZ) * 0.5f;
        var halfWidth = (width * 0.5f) * (1f + BoundsPadding);
        var halfHeight = (height * 0.5f) * (1f + BoundsPadding);

        return new WorldBounds
        {
            min = new Vector3(centerX - halfWidth, 0f, centerZ - halfHeight),
            max = new Vector3(centerX + halfWidth, 0f, centerZ + halfHeight)
        };
    }

    private static Vector2 WorldToPixel(Vector3 world, WorldBounds bounds, bool flipHorizontal, bool flipVertical, int rotationDegrees, int textureWidth, int textureHeight)
    {
        var u = (world.x - bounds.min.x) / (bounds.max.x - bounds.min.x);
        var v = (world.z - bounds.min.z) / (bounds.max.z - bounds.min.z);

        if (flipHorizontal)
            u = 1f - u;
        if (flipVertical)
            v = 1f - v;

        float rotatedU;
        float rotatedV;
        switch (rotationDegrees)
        {
            case 90:
                rotatedU = 1f - v;
                rotatedV = u;
                break;
            case 180:
                rotatedU = 1f - u;
                rotatedV = 1f - v;
                break;
            case 270:
                rotatedU = v;
                rotatedV = 1f - u;
                break;
            default:
                rotatedU = u;
                rotatedV = v;
                break;
        }

        return new Vector2(rotatedU * (textureWidth - 1), rotatedV * (textureHeight - 1));
    }

    private static void StampLine(Texture2D texture, Vector2 start, Vector2 end, float radius, Color32 color, int textureWidth, int textureHeight)
    {
        var distance = Vector2.Distance(start, end);
        var stepCount = Mathf.Max(1, Mathf.CeilToInt(distance / Mathf.Max(1f, radius * 0.5f)));
        for (var step = 0; step <= stepCount; step++)
        {
            var t = step / (float)stepCount;
            StampCircle(texture, Vector2.Lerp(start, end, t), radius, color, textureWidth, textureHeight);
        }
    }

    private static void StampCircle(Texture2D texture, Vector2 center, float radius, Color32 color, int textureWidth, int textureHeight)
    {
        var minX = Mathf.Max(0, Mathf.FloorToInt(center.x - radius));
        var maxX = Mathf.Min(textureWidth - 1, Mathf.CeilToInt(center.x + radius));
        var minY = Mathf.Max(0, Mathf.FloorToInt(center.y - radius));
        var maxY = Mathf.Min(textureHeight - 1, Mathf.CeilToInt(center.y + radius));
        var radiusSquared = radius * radius;

        for (var y = minY; y <= maxY; y++)
        {
            for (var x = minX; x <= maxX; x++)
            {
                var dx = x - center.x;
                var dy = y - center.y;
                if ((dx * dx) + (dy * dy) <= radiusSquared)
                    texture.SetPixel(x, y, color);
            }
        }
    }
}
#endif
