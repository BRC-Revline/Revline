#if UNITY_EDITOR
using System.Collections.Generic;
using Revline.UnlockedToolbox;
using UnityEditor;
using UnityEngine;

[CustomPropertyDrawer(typeof(RevlineMusicTrackId))]
public sealed class RevlineMusicTrackIdDrawer : PropertyDrawer
{
    public override void OnGUI(Rect position, SerializedProperty property, GUIContent label)
    {
        var names = property.enumNames;
        var displayNames = property.enumDisplayNames;
        var hidden = RevlineMusicTrackId.SlipstreamShuffleMixtape.ToString(); // hide mixtape since it autounlocks
        var indices = new List<int>();
        var options = new List<GUIContent>();
        var selected = -1;
        for (var i = 0; i < names.Length; i++)
        {
            if (names[i] == hidden)
                continue;
            if (i == property.enumValueIndex)
                selected = options.Count;
            indices.Add(i);
            options.Add(new GUIContent(displayNames[i]));
        }

        EditorGUI.BeginProperty(position, label, property);
        EditorGUI.BeginChangeCheck();
        var choice = EditorGUI.Popup(position, label, selected, options.ToArray());
        if (EditorGUI.EndChangeCheck())
            property.enumValueIndex = indices[choice];
        EditorGUI.EndProperty();
    }
	
}
#endif
