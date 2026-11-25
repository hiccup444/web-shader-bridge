using System;
using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

namespace Fieldwork.WebShaderBridge.Editor
{
    [CustomPropertyDrawer(typeof(PropertyMap))]
    internal sealed class PropertyMapDrawer : PropertyDrawer
    {
        public override float GetPropertyHeight(SerializedProperty property, GUIContent label) =>
            EditorGUIUtility.singleLineHeight * 2 + EditorGUIUtility.standardVerticalSpacing;

        public override void OnGUI(Rect position, SerializedProperty property, GUIContent label)
        {
            var from = property.FindPropertyRelative("from");
            var to = property.FindPropertyRelative("to");
            int split = property.propertyPath.LastIndexOf(".properties.Array.data[", StringComparison.Ordinal);
            var rule = split < 0 ? null : property.serializedObject.FindProperty(property.propertyPath.Substring(0, split));
            var material = rule?.FindPropertyRelative("material")?.objectReferenceValue as Material;
            var source = material ? material.shader : rule?.FindPropertyRelative("shader")?.objectReferenceValue as Shader;
            var target = rule?.FindPropertyRelative("fallback")?.objectReferenceValue as Shader;
            position.height = EditorGUIUtility.singleLineHeight;
            Draw(position, from, "From", source, null, -1);
            position.y += position.height + EditorGUIUtility.standardVerticalSpacing;
            Draw(position, to, "To", target, source, source ? source.FindPropertyIndex(from.stringValue) : -1);
        }

        static void Draw(Rect row, SerializedProperty field, string label, Shader shader, Shader source, int from)
        {
            if (!shader)
            {
                EditorGUI.PropertyField(row, field, new GUIContent(label));
                return;
            }
            var names = new List<string> { "" };
            var labels = new List<string> { "Choose a property" };
            for (int i = 0; i < shader.GetPropertyCount(); i++)
            {
                if (source && from >= 0 && !MaterialBuilder.Compatible(source, from, shader, i)) continue;
                string name = shader.GetPropertyName(i);
                string description = shader.GetPropertyDescription(i);
                names.Add(name);
                labels.Add(string.IsNullOrWhiteSpace(description) ? name : name + " (" + description.Replace('/', '-') + ")");
            }
            int selected = names.IndexOf(field.stringValue);
            if (selected < 0)
            {
                selected = names.Count;
                names.Add(field.stringValue);
                labels.Add(field.stringValue + " (check mapping)");
            }
            int next = EditorGUI.Popup(row, label, selected, labels.ToArray());
            if (next != selected) field.stringValue = names[next];
        }

    }
}
