using UnityEditor;
using UnityEngine;

namespace Basis.Scripts.LayeredControl.Editor
{
    /// Shows the type selector, then only the field of the selected type.
    [CustomPropertyDrawer(typeof(ControlValue))]
    public class ControlValueDrawer : PropertyDrawer
    {
        private const float Gap = 2f;

        private static string FieldFor(ControlValueType type)
        {
            switch (type)
            {
                case ControlValueType.Float: return "floatValue";
                case ControlValueType.Double: return "doubleValue";
                case ControlValueType.Int: return "intValue";
                case ControlValueType.Bool: return "boolValue";
                case ControlValueType.String: return "stringValue";
                case ControlValueType.Vector2: return "vector2Value";
                case ControlValueType.Vector3: return "vector3Value";
                case ControlValueType.Vector4: return "vector4Value";
                case ControlValueType.Color: return "colorValue";
                case ControlValueType.Quaternion: return "quaternionValue";
                case ControlValueType.Object: return "objectValue";
                default: return null;
            }
        }

        public override float GetPropertyHeight(SerializedProperty property, GUIContent label)
        {
            var typeProp = property.FindPropertyRelative("type");
            var fieldName = FieldFor((ControlValueType)typeProp.enumValueIndex);
            var height = EditorGUIUtility.singleLineHeight;
            if (fieldName != null)
            {
                height += Gap + EditorGUI.GetPropertyHeight(property.FindPropertyRelative(fieldName), GUIContent.none, true);
            }
            return height;
        }

        public override void OnGUI(Rect position, SerializedProperty property, GUIContent label)
        {
            EditorGUI.BeginProperty(position, label, property);
            var typeProp = property.FindPropertyRelative("type");
            var line = new Rect(position.x, position.y, position.width, EditorGUIUtility.singleLineHeight);
            EditorGUI.PropertyField(line, typeProp, label);

            var fieldName = FieldFor((ControlValueType)typeProp.enumValueIndex);
            if (fieldName != null)
            {
                var valueProp = property.FindPropertyRelative(fieldName);
                var valueRect = new Rect(position.x, line.yMax + Gap, position.width, EditorGUI.GetPropertyHeight(valueProp, GUIContent.none, true));
                EditorGUI.indentLevel++;
                EditorGUI.PropertyField(valueRect, valueProp, new GUIContent("Value"), true);
                EditorGUI.indentLevel--;
            }
            EditorGUI.EndProperty();
        }
    }
}
