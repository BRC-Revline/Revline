#if UNITY_EDITOR
using Revline.TrackToolbox;
using UnityEditor;

[CustomEditor(typeof(RevlineBoostPad))]
[CanEditMultipleObjects]
public sealed class RevlineBoostPadEditor : Editor
{
    private SerializedProperty _type;
    private SerializedProperty _boostReserveSeconds;
    private SerializedProperty _turboReserveSeconds;
    private SerializedProperty _turboSpeedBonus;

    private void OnEnable()
    {
        _type = serializedObject.FindProperty("Type");
        _boostReserveSeconds = serializedObject.FindProperty("BoostReserveSeconds");
        _turboReserveSeconds = serializedObject.FindProperty("TurboReserveSeconds");
        _turboSpeedBonus = serializedObject.FindProperty("TurboSpeedBonus");
    }

    public override void OnInspectorGUI()
    {
        serializedObject.Update();
        EditorGUILayout.PropertyField(_type);
        if (_type.hasMultipleDifferentValues)
        {
            EditorGUILayout.PropertyField(_boostReserveSeconds, new UnityEngine.GUIContent("Boost Reserves Given (Seconds)", _boostReserveSeconds.tooltip));
            EditorGUILayout.PropertyField(_turboReserveSeconds, new UnityEngine.GUIContent("Turbo Reserves Given (Seconds)", _turboReserveSeconds.tooltip));
            EditorGUILayout.PropertyField(_turboSpeedBonus, new UnityEngine.GUIContent("Turbo Speed Multiplier", _turboSpeedBonus.tooltip));
        }
        else if (_type.intValue == (int)RevlineBoostPadType.Turbo)
        {
            EditorGUILayout.PropertyField(_turboReserveSeconds, new UnityEngine.GUIContent("Reserves Given (Seconds)", _turboReserveSeconds.tooltip));
            EditorGUILayout.PropertyField(_turboSpeedBonus, new UnityEngine.GUIContent("Speed Multiplier", _turboSpeedBonus.tooltip));
        }
        else
        {
            EditorGUILayout.PropertyField(_boostReserveSeconds, new UnityEngine.GUIContent("Reserves Given (Seconds)", _boostReserveSeconds.tooltip));
        }
        serializedObject.ApplyModifiedProperties();
    }
}
#endif
