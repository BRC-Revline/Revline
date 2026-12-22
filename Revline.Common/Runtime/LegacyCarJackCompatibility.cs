using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using UnityEngine;

namespace Revline.Common
{
    public static class LegacyCarJackCompatibility
    {
        // bell needs to rebuild w revline components, the gems STILL use carjack ffffffff
        // temp caching fix for carjack compat
        private static readonly Dictionary<GameObject, GameObject> ConvertedTemplates = new Dictionary<GameObject, GameObject>();

        public static GameObject InstantiateConverted(GameObject prefab)
        {
            if (!ConvertedTemplates.TryGetValue(prefab, out var template) || template == null)
            {
                template = ConvertPrefab(prefab);
                template.name = prefab.name;
                UnityEngine.Object.DontDestroyOnLoad(template);
                ConvertedTemplates[prefab] = template;
            }
            var instance = UnityEngine.Object.Instantiate(template);
            instance.name = prefab.name + "(Clone)";
            return instance;
        }

        private static GameObject ConvertPrefab(GameObject prefab)
        {
            var wasActive = prefab.activeSelf;
            prefab.SetActive(false);
            GameObject instance;
            try
            {
                instance = UnityEngine.Object.Instantiate(prefab);
            }
            finally
            {
                prefab.SetActive(wasActive);
            }
            var legacyComponents = instance.GetComponentsInChildren<Component>(true)
                .Where(component => component != null && component.GetType().FullName.StartsWith("CarJack.Common.", StringComparison.Ordinal))
                .ToArray();
            var componentMap = new Dictionary<object, object>();

            foreach (var legacyComponent in legacyComponents)
            {
                var targetType = FindRevlineType(legacyComponent.GetType());
                if (targetType == null || !typeof(Component).IsAssignableFrom(targetType))
                    continue;
                var replacement = legacyComponent.gameObject.GetComponent(targetType) ?? legacyComponent.gameObject.AddComponent(targetType);
                componentMap[legacyComponent] = replacement;
            }

            foreach (var pair in componentMap)
                CopyFields(pair.Key, pair.Value, componentMap);

            foreach (var legacyComponent in legacyComponents)
            {
                if (legacyComponent is Behaviour behaviour)
                    behaviour.enabled = false;
            }

            foreach (var legacyComponent in legacyComponents
                .Where(component => componentMap.ContainsKey(component))
                .OrderBy(component => GetRemovalPriority(component.GetType())))
            {
                UnityEngine.Object.DestroyImmediate(legacyComponent);
            }

            return instance;
        }

        private static int GetRemovalPriority(Type componentType)
        {
            var typeName = componentType.FullName;
            if (string.Equals(typeName, "CarJack.Common.RecolorableCar", StringComparison.Ordinal))
                return 0;
            if (string.Equals(typeName, "CarJack.Common.DrivableCar", StringComparison.Ordinal))
                return 100;
            return 50;
        }

        private static Type FindRevlineType(Type legacyType)
        {
            var fullName = "Revline.Common." + legacyType.FullName.Substring("CarJack.Common.".Length);
            return AppDomain.CurrentDomain.GetAssemblies()
                .Select(assembly => assembly.GetType(fullName, false))
                .FirstOrDefault(type => type != null);
        }

        private static void CopyFields(object source, object target, Dictionary<object, object> componentMap)
        {
            for (var sourceType = source.GetType(); sourceType != null && sourceType != typeof(MonoBehaviour) && sourceType != typeof(Behaviour) && sourceType != typeof(Component); sourceType = sourceType.BaseType)
            {
                foreach (var sourceField in sourceType.GetFields(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly))
                {
                    if (sourceField.IsStatic || sourceField.IsLiteral || sourceField.IsInitOnly)
                        continue;
                    var targetField = FindField(target.GetType(), sourceField.Name);
                    if (targetField == null || targetField.IsStatic || targetField.IsLiteral || targetField.IsInitOnly)
                        continue;
                    try
                    {
                        var value = ConvertValue(sourceField.GetValue(source), targetField.FieldType, componentMap);
                        targetField.SetValue(target, value);
                    }
                    catch(Exception e)
                    {
                        Debug.LogWarning($"Revline could not copy legacy field {sourceType.FullName}.{sourceField.Name}: {e.Message}");
                    }
                }
            }
        }

        private static FieldInfo FindField(Type type, string name)
        {
            for (var current = type; current != null; current = current.BaseType)
            {
                var field = current.GetField(name, BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly);
                if (field != null)
                    return field;
            }
            return null;
        }

        private static object ConvertValue(object value, Type targetType, Dictionary<object, object> componentMap)
        {
            if (value == null)
                return null;
            if (componentMap.TryGetValue(value, out var mappedValue) && targetType.IsInstanceOfType(mappedValue))
                return mappedValue;
            if (targetType.IsInstanceOfType(value))
                return value;
            if (targetType.IsEnum && value.GetType().IsEnum)
                return Enum.ToObject(targetType, Convert.ToInt32(value));
            if (targetType.IsArray && value is Array sourceArray)
            {
                var elementType = targetType.GetElementType();
                var targetArray = Array.CreateInstance(elementType, sourceArray.Length);
                for (var index = 0; index < sourceArray.Length; index++)
                    targetArray.SetValue(ConvertValue(sourceArray.GetValue(index), elementType, componentMap), index);
                return targetArray;
            }
            if (typeof(IList).IsAssignableFrom(targetType) && value is IList sourceList)
            {
                var targetList = Activator.CreateInstance(targetType) as IList;
                var elementType = targetType.IsGenericType ? targetType.GetGenericArguments()[0] : typeof(object);
                foreach (var item in sourceList)
                    targetList.Add(ConvertValue(item, elementType, componentMap));
                return targetList;
            }
            if (!targetType.IsPrimitive && targetType != typeof(string) && !typeof(UnityEngine.Object).IsAssignableFrom(targetType))
            {
                var converted = Activator.CreateInstance(targetType);
                CopyFields(value, converted, componentMap);
                return converted;
            }
            return Convert.ChangeType(value, targetType);
        }
    }
}
