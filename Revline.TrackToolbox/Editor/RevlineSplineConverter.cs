#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

public static class RevlineSplineConverter
{
    private const string BakeRootName = "RevlineRaceSplineBake";
    private const string IntroBakeRootName = "RevlineIntroSplineBake";
    private const string VellaIntroBakeRootName = "RevlineVellaIntroSplineBake";

    [MenuItem("Tools/Revline/Convert and Bake-In RaceSpline Points", false, 100)]
    private static void ConvertAndBakeSplinePoints()
    {
        var splines = Resources.FindObjectsOfTypeAll<MonoBehaviour>()
            .Where(component => component != null && component.gameObject != null && component.gameObject.scene.IsValid() && component.gameObject.scene.isLoaded)
            .Where(component => IsSplineComputer(component.GetType()))
            .Where(component => IsMainSplineName(component.gameObject.name) || IsBranchSplineName(component.gameObject.name))
            .OrderBy(component => IsMainSplineName(component.gameObject.name) ? 0 : 1)
            .ThenBy(component => component.gameObject.name, StringComparer.OrdinalIgnoreCase)
            .ToList();

        if (splines.Count == 0)
        {
            Debug.LogError("Revline Spline Converter: No Dreamteck RaceSpline objects were found in the loaded scene.");
            return;
        }

        var existing = GameObject.Find(BakeRootName);
        if (existing != null)
            UnityEngine.Object.DestroyImmediate(existing);

        var root = new GameObject(BakeRootName);
        Undo.RegisterCreatedObjectUndo(root, "Convert and Bake-In Revline Spline Points");

        var baked = 0;
        foreach (var spline in splines)
        {
            if (!TryBakeSpline(spline, root.transform, out var error))
            {
                Debug.LogError("Revline Spline Converter: Could not convert and bake-in " + spline.gameObject.name + ": " + error, spline);
                continue;
            }
            baked++;
        }

        if (baked == 0)
        {
            UnityEngine.Object.DestroyImmediate(root);
            return;
        }

        EditorSceneManager.MarkSceneDirty(root.scene);
        Selection.activeGameObject = root;
        EditorUtility.DisplayDialog("Revline Spline Converter", "The stars align! RaceSpline baked successfully!", "DIG IT!");
    }

    [MenuItem("Tools/Revline/Convert and Bake-In IntroSpline Points", false, 101)]
    private static void ConvertAndBakeIntroSplinePoints()
    {
        var introSplines = Resources.FindObjectsOfTypeAll<MonoBehaviour>()
            .Where(component => component != null && component.gameObject != null && component.gameObject.scene.IsValid() && component.gameObject.scene.isLoaded)
            .Where(component => component.gameObject.activeInHierarchy && IsSplineComputer(component.GetType()))
            .Select(component => new { Component = component, Index = GetIntroSplineIndex(component.gameObject.name) })
            .Where(item => item.Index >= 1)
            .OrderBy(item => item.Index)
            .ToList();

        if (introSplines.Count == 0)
        {
            Debug.LogError("Revline Spline Converter: No Dreamteck IntroSpline1, IntroSpline2, or IntroSpline3 objects were found in the loaded scene.");
            return;
        }

        if (introSplines.Count > 3)
        {
	    Debug.LogError($"Revline Spline Converter: Incorrect IntroSpline total! Found {introSplines.Count}, expected 3.");
            EditorUtility.DisplayDialog("Revline Spline Converter", "Yo dawg, you have too many IntroSplines. You gotta fix those.", "OK");
            return;
        }

        var existing = GameObject.Find(IntroBakeRootName);
        if (existing != null)
            UnityEngine.Object.DestroyImmediate(existing);

        var root = new GameObject(IntroBakeRootName);
        Undo.RegisterCreatedObjectUndo(root, "Convert and Bake-In Revline Intro Spline Points");

        var baked = 0;
        foreach (var item in introSplines)
        {
            if (!TryBakeIntroSpline(item.Component, item.Index, root.transform, "INTRO", out var error))
            {
                Debug.LogError("Revline Spline Converter: Could not convert and bake-in " + item.Component.gameObject.name + ": " + error, item.Component);
                continue;
            }
            baked++;
        }

        if (baked == 0)
        {
            UnityEngine.Object.DestroyImmediate(root);
            return;
        }

        EditorSceneManager.MarkSceneDirty(root.scene);
        Selection.activeGameObject = root;
        if (introSplines.Count < 3)
        {
            Debug.LogError($"Revline Spline Converter: Incorrect IntroSpline total! Found {introSplines.Count}, expected 3.");
            EditorUtility.DisplayDialog("Revline Spline Converter", "Yo dawg, I converted your IntroSplines, but it looks like you have less than three. Don't love that.", "OK");
        }
        else
        {
            EditorUtility.DisplayDialog("Revline Spline Converter", "DIG IT! IntroSplines baked successfully!", "DIG IT!");
        }

    }

    [MenuItem("Tools/Revline/Convert and Bake-In VellaIntroSpline Points", false, 102)]
    private static void ConvertAndBakeVellaIntroSplinePoints()
    {
        var introSplines = Resources.FindObjectsOfTypeAll<MonoBehaviour>()
            .Where(component => component != null && component.gameObject != null && component.gameObject.scene.IsValid() && component.gameObject.scene.isLoaded)
            .Where(component => component.gameObject.activeInHierarchy && IsSplineComputer(component.GetType()))
            .Select(component => new { Component = component, Index = GetVellaIntroSplineIndex(component.gameObject.name) })
            .Where(item => item.Index >= 1 && item.Index <= 3)
            .OrderBy(item => item.Index)
            .ToList();

        if (introSplines.Count == 0)
        {
            Debug.LogError("Revline Spline Converter: No Dreamteck VellaIntroSpline1, VellaIntroSpline2, or VellaIntroSpline3 objects were found in the loaded scene.");
            return;
        }

        var duplicate = introSplines.GroupBy(item => item.Index).FirstOrDefault(group => group.Count() > 1);
        if (duplicate != null)
        {
            Debug.LogError("Revline Spline Converter: Found " + duplicate.Count() + " active VellaIntroSpline" + duplicate.Key + " objects. Disable or delete the extra copies, then bake again.", duplicate.First().Component);
            return;
        }

        var existing = GameObject.Find(VellaIntroBakeRootName);
        if (existing != null)
            UnityEngine.Object.DestroyImmediate(existing);

        var root = new GameObject(VellaIntroBakeRootName);
        Undo.RegisterCreatedObjectUndo(root, "Convert and Bake-In Revline Vella Intro Spline Points");

        var baked = 0;
        foreach (var item in introSplines)
        {
            if (!TryBakeIntroSpline(item.Component, item.Index, root.transform, "VELLAINTRO", out var error))
            {
                Debug.LogError("Revline Spline Converter: Could not convert and bake-in " + item.Component.gameObject.name + ": " + error, item.Component);
                continue;
            }
            baked++;
        }

        if (baked == 0)
        {
            UnityEngine.Object.DestroyImmediate(root);
            return;
        }

        EditorSceneManager.MarkSceneDirty(root.scene);
        Selection.activeGameObject = root;
        EditorUtility.DisplayDialog("Revline Spline Converter", "DIG IT! VellaIntroSplines baked successfully!", "DIG IT!");
    }

    private static int GetVellaIntroSplineIndex(string name)
    {
        if (string.IsNullOrWhiteSpace(name))
            return -1;
        var normalized = name.Replace(" ", string.Empty).Replace("_", string.Empty).Replace("-", string.Empty);
        if (!normalized.StartsWith("VellaIntroSpline", StringComparison.OrdinalIgnoreCase))
            return -1;
        return int.TryParse(normalized.Substring(16), out var index) ? index : -1;
    }

    private static bool TryBakeIntroSpline(Component spline, int index, Transform root, string prefix, out string error)
    {
        error = string.Empty;
        var type = spline.GetType();
        const BindingFlags flags = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
        var evaluatePosition = FindEvaluatePosition(type, flags, out var evaluateByRef);
        if (evaluatePosition == null)
        {
            error = "EvaluatePosition unavailable";
            return false;
        }

        var route = new GameObject(spline.gameObject.name);
        route.transform.SetParent(root, false);
        var percents = new[] { 0.0, 0.5, 1.0 };
        var names = new[] { prefix + "START" + index, prefix + "MID" + index, prefix + "END" + index };
        var lookAt = spline.transform.Find("Focus");
        for (var i = 0; i < percents.Length; i++)
        {
            var point = new GameObject(names[i]);
            point.transform.SetParent(route.transform, false);
            point.transform.position = EvaluatePosition(spline, evaluatePosition, evaluateByRef, percents[i]);
            point.transform.rotation = lookAt != null && (lookAt.position - point.transform.position).sqrMagnitude > 0.0001f
                ? Quaternion.LookRotation(lookAt.position - point.transform.position, Vector3.up)
                : EvaluateSplineRotation(spline, type, flags, evaluatePosition, evaluateByRef, percents[i]);
        }

        return true;
    }

    internal static int GetIntroSplineIndex(string name)
    {
        if (string.IsNullOrWhiteSpace(name))
            return -1;
        var normalized = name.Replace(" ", string.Empty).Replace("_", string.Empty).Replace("-", string.Empty);
        if (!normalized.StartsWith("IntroSpline", StringComparison.OrdinalIgnoreCase))
            return -1;
        return int.TryParse(normalized.Substring(11), out var index) ? index : -1;
    }

    private static Quaternion EvaluateSplineRotation(Component spline, Type type, BindingFlags flags, MethodInfo evaluatePosition, bool evaluateByRef, double percent)
    {
        foreach (var method in type.GetMethods(flags))
        {
            if (!string.Equals(method.Name, "Evaluate", StringComparison.Ordinal) || method.ReturnType == typeof(void))
                continue;
            var parameters = method.GetParameters();
            if (parameters.Length != 1 || parameters[0].ParameterType != typeof(double))
                continue;
            try
            {
                var sample = method.Invoke(spline, new object[] { percent });
                if (sample != null)
                {
                    var sampleType = sample.GetType();
                    var rotationProperty = sampleType.GetProperty("rotation", flags);
                    if (rotationProperty != null && rotationProperty.PropertyType == typeof(Quaternion))
                        return (Quaternion)rotationProperty.GetValue(sample, null);
                    var rotationField = sampleType.GetField("rotation", flags);
                    if (rotationField != null && rotationField.FieldType == typeof(Quaternion))
                        return (Quaternion)rotationField.GetValue(sample);
                    var forward = GetSampleVector(sample, sampleType, flags, "forward");
                    var up = GetSampleVector(sample, sampleType, flags, "up");
                    if (forward.sqrMagnitude > 0.000001f)
                        return Quaternion.LookRotation(forward.normalized, up.sqrMagnitude > 0.000001f ? up.normalized : Vector3.up);
                }
            }
            catch
            {
            }
        }

        var before = EvaluatePosition(spline, evaluatePosition, evaluateByRef, Math.Max(0.0, percent - 0.001));
        var after = EvaluatePosition(spline, evaluatePosition, evaluateByRef, Math.Min(1.0, percent + 0.001));
        var direction = after - before;
        return direction.sqrMagnitude > 0.000001f ? Quaternion.LookRotation(direction.normalized, Vector3.up) : spline.transform.rotation;
    }

    private static Vector3 GetSampleVector(object sample, Type sampleType, BindingFlags flags, string name)
    {
        var property = sampleType.GetProperty(name, flags);
        if (property != null && property.PropertyType == typeof(Vector3))
            return (Vector3)property.GetValue(sample, null);
        var field = sampleType.GetField(name, flags);
        if (field != null && field.FieldType == typeof(Vector3))
            return (Vector3)field.GetValue(sample);
        return Vector3.zero;
    }

    private static bool TryBakeSpline(Component spline, Transform root, out string error)
    {
        error = string.Empty;
        var type = spline.GetType();
        const BindingFlags flags = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;

        var pointCountProperty = type.GetProperty("pointCount", flags);
        var pointCountField = type.GetField("pointCount", flags);
        if (pointCountProperty == null && pointCountField == null)
        {
            error = "pointCount unavailable";
            return false;
        }

        int pointCount;
        try
        {
            pointCount = pointCountProperty != null ? Convert.ToInt32(pointCountProperty.GetValue(spline, null)) : Convert.ToInt32(pointCountField.GetValue(spline));
        }
        catch (Exception e)
        {
            error = e.GetBaseException().Message;
            return false;
        }

        if (pointCount < 2)
        {
            error = "pointCount=" + pointCount;
            return false;
        }

        var getPointPercent = type.GetMethod("GetPointPercent", flags, null, new[] { typeof(int) }, null);
        var evaluatePosition = FindEvaluatePosition(type, flags, out var evaluateByRef);
        if (getPointPercent == null || evaluatePosition == null)
        {
            error = getPointPercent == null ? "GetPointPercent unavailable" : "EvaluatePosition unavailable";
            return false;
        }

        var route = new GameObject(spline.gameObject.name);
        route.transform.SetParent(root, false);
        var samplesRoot = new GameObject("Samples");
        samplesRoot.transform.SetParent(route.transform, false);
        var pointsRoot = new GameObject("Points");
        pointsRoot.transform.SetParent(route.transform, false);

        var closed = GetClosed(spline, type, flags);
        var state = new GameObject(closed ? "Closed" : "Open");
        state.transform.SetParent(route.transform, false);

        var sampleSegments = Math.Max(64, pointCount * 16);
        var sampleCount = closed ? sampleSegments : sampleSegments + 1;
        for (var i = 0; i < sampleCount; i++)
        {
            var percent = closed ? i / (double)sampleSegments : i / (double)(sampleCount - 1);
            var sample = new GameObject("S" + i.ToString("D4"));
            sample.transform.SetParent(samplesRoot.transform, false);
            sample.transform.position = EvaluatePosition(spline, evaluatePosition, evaluateByRef, percent);
        }

        var pointNames = BuildConvertedPointNames(spline.gameObject.name, pointCount);
        for (var i = 0; i < pointCount; i++)
        {
            var percent = Convert.ToDouble(getPointPercent.Invoke(spline, new object[] { i }));
            var point = new GameObject(pointNames[i]);
            point.transform.SetParent(pointsRoot.transform, false);
            point.transform.position = EvaluatePosition(spline, evaluatePosition, evaluateByRef, percent);
        }

        return true;
    }

    private static string[] BuildConvertedPointNames(string splineName, int pointCount)
    {
        var names = new string[pointCount];
        if (TryParseBranchSplineName(splineName, out var branch, out var startIndex, out var endIndex))
        {
            for (var i = 0; i < pointCount; i++)
            {
                var t = pointCount <= 1 ? 0f : i / (float)(pointCount - 1);
                var logicalIndex = Mathf.RoundToInt(Mathf.Lerp(startIndex, endIndex, t));
                names[i] = "SP" + logicalIndex + branch;
            }
            return names;
        }

        for (var i = 0; i < pointCount; i++)
            names[i] = "SP" + i;
        return names;
    }

    private static bool TryParseBranchSplineName(string name, out string branch, out int startIndex, out int endIndex)
    {
        branch = string.Empty;
        startIndex = -1;
        endIndex = -1;
        if (string.IsNullOrWhiteSpace(name))
            return false;

        var normalized = name.Replace(" ", string.Empty).Replace("-", "_");
        string suffix;
        if (normalized.StartsWith("RaceSpline", StringComparison.OrdinalIgnoreCase))
            suffix = normalized.Substring(10);
        else if (normalized.StartsWith("RevlineSpline", StringComparison.OrdinalIgnoreCase))
            suffix = normalized.Substring(13);
        else
            return false;

        suffix = suffix.Trim('_');
        if (suffix.Length == 0)
            return false;

        var parts = suffix.Split(new[] { '_' }, StringSplitOptions.RemoveEmptyEntries);
        if (parts.Length == 3 && parts[0].Length == 1 && char.IsLetter(parts[0][0]))
        {
            branch = char.ToUpperInvariant(parts[0][0]).ToString();
            return int.TryParse(parts[1], out startIndex) && startIndex >= 0
                && int.TryParse(parts[2], out endIndex) && endIndex >= 0 && endIndex != startIndex;
        }

        var branchEnd = 0;
        while (branchEnd < suffix.Length && char.IsLetter(suffix[branchEnd]))
            branchEnd++;
        if (branchEnd != 1)
            return false;
        branch = char.ToUpperInvariant(suffix[0]).ToString();
        var numeric = suffix.Substring(branchEnd).Trim('_');
        var numericParts = numeric.Split(new[] { '_' }, StringSplitOptions.RemoveEmptyEntries);
        return numericParts.Length == 2
            && int.TryParse(numericParts[0], out startIndex) && startIndex >= 0
            && int.TryParse(numericParts[1], out endIndex) && endIndex >= 0 && endIndex != startIndex;
    }

    internal static MethodInfo FindEvaluatePosition(Type type, BindingFlags flags, out bool byRef)
    {
        byRef = false;
        MethodInfo refMethod = null;
        foreach (var method in type.GetMethods(flags))
        {
            if (!string.Equals(method.Name, "EvaluatePosition", StringComparison.Ordinal))
                continue;
            var parameters = method.GetParameters();
            if (parameters.Length == 0 || parameters[0].ParameterType != typeof(double))
                continue;
            if (method.ReturnType == typeof(Vector3))
                return method;
            if (method.ReturnType == typeof(void) && parameters.Length >= 2 && parameters[1].ParameterType.IsByRef && parameters[1].ParameterType.GetElementType() == typeof(Vector3))
                refMethod = method;
        }
        if (refMethod != null)
            byRef = true;
        return refMethod;
    }

    internal static Vector3 EvaluatePosition(Component spline, MethodInfo method, bool byRef, double percent)
    {
        var parameters = method.GetParameters();
        var args = new object[parameters.Length];
        args[0] = percent;
        for (var i = 1; i < parameters.Length; i++)
        {
            var parameterType = parameters[i].ParameterType.IsByRef ? parameters[i].ParameterType.GetElementType() : parameters[i].ParameterType;
            if (parameters[i].HasDefaultValue && parameters[i].DefaultValue != DBNull.Value && parameters[i].DefaultValue != Type.Missing)
                args[i] = parameters[i].DefaultValue;
            else
                args[i] = parameterType != null && parameterType.IsValueType ? Activator.CreateInstance(parameterType) : null;
        }
        var result = method.Invoke(spline, args);
        return byRef ? (Vector3)args[1] : (Vector3)result;
    }

    private static bool GetClosed(Component spline, Type type, BindingFlags flags)
    {
        try
        {
            var property = type.GetProperty("isClosed", flags);
            if (property != null)
                return Convert.ToBoolean(property.GetValue(spline, null));
            var field = type.GetField("isClosed", flags) ?? type.GetField("_isClosed", flags);
            if (field != null)
                return Convert.ToBoolean(field.GetValue(spline));
        }
        catch
        {
        }
        return IsMainSplineName(spline.gameObject.name);
    }

    internal static bool IsSplineComputer(Type type)
    {
        while (type != null)
        {
            if (string.Equals(type.FullName, "Dreamteck.Splines.SplineComputer", StringComparison.Ordinal))
                return true;
            type = type.BaseType;
        }
        return false;
    }

    private static bool IsMainSplineName(string name)
    {
        if (string.IsNullOrWhiteSpace(name))
            return false;
        var normalized = name.Replace(" ", string.Empty).Replace("_", string.Empty).Replace("-", string.Empty);
        return string.Equals(normalized, "RaceSpline", StringComparison.OrdinalIgnoreCase)
            || string.Equals(normalized, "RevlineSpline", StringComparison.OrdinalIgnoreCase);
    }

    private static bool IsBranchSplineName(string name)
    {
        if (string.IsNullOrWhiteSpace(name))
            return false;
        var normalized = name.Replace(" ", string.Empty).Replace("-", "_");
        if (string.Equals(normalized, "RaceSplineMain", StringComparison.OrdinalIgnoreCase)
            || string.Equals(normalized, "RevlineSplineMain", StringComparison.OrdinalIgnoreCase))
            return false;
        return TryParseBranchSplineName(name, out _, out _, out _);
    }
}
#endif
