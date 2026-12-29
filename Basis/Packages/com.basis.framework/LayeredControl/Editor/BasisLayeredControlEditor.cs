using System.Collections.Generic;
using System.Globalization;
using System.Text;
using UnityEditor;
using UnityEngine;

namespace Basis.Scripts.LayeredControl.Editor
{
    /// The authored properties as usual, then (in play mode, or whenever there are some) a read-only view of the runtime
    /// properties: the ones Register made, and the authored ones that got runtime layers. For debugging; nothing here is
    /// serialized or editable.
    [CustomEditor(typeof(BasisLayeredControl))]
    public class BasisLayeredControlEditor : UnityEditor.Editor
    {
        // Drawing hundreds of properties every frame makes the inspector slow: past this, ask for a filter.
        private const int MaxShown = 100;

        private readonly Dictionary<ControlledProperty, bool> _expanded = new Dictionary<ControlledProperty, bool>();
        private bool _runtimeFoldout = true;
        private string _filter = "";
        private bool _onlyVisible;
        private readonly List<ControlledProperty> _shown = new List<ControlledProperty>();

        public override bool RequiresConstantRepaint() => Application.isPlaying;

        public override void OnInspectorGUI()
        {
            DrawDefaultInspector();

            var layered = (BasisLayeredControl)target;
            var runtime = layered.RuntimeProperties;
            var authoredWithLayers = 0;
            foreach (var property in layered.properties) if (HasRegistryLayer(property)) authoredWithLayers++;
            if (!Application.isPlaying && runtime.Count == 0 && authoredWithLayers == 0) return;

            EditorGUILayout.Space();
            _runtimeFoldout = EditorGUILayout.Foldout(_runtimeFoldout, $"Runtime properties ({runtime.Count}, and {authoredWithLayers} authored with runtime layers)", true, EditorStyles.foldoutHeader);
            if (!_runtimeFoldout) return;

            EditorGUILayout.HelpBox("Read only. These properties are made at runtime by Register (e.g. by Vixxy controls); they are not serialized. Layers: most priority first, lower priority number wins.", MessageType.None);
            _filter = EditorGUILayout.TextField("Filter", _filter);
            _onlyVisible = EditorGUILayout.Toggle(new GUIContent("Only with a visible layer", "Hide the properties whose layers all have opacity 0: those show their base value."), _onlyVisible);

            _shown.Clear();
            var matching = 0;
            foreach (var property in layered.properties)
            {
                if (HasRegistryLayer(property) && Matches(property)) { matching++; if (_shown.Count < MaxShown) _shown.Add(property); }
            }
            foreach (var property in runtime)
            {
                if (Matches(property)) { matching++; if (_shown.Count < MaxShown) _shown.Add(property); }
            }

            foreach (var property in _shown) DrawProperty(property, layered.properties.Contains(property));
            if (matching > _shown.Count) EditorGUILayout.HelpBox($"{matching - _shown.Count} more properties are not shown. Use the filter.", MessageType.Info);
            if (matching == 0) EditorGUILayout.LabelField("No property matches.", EditorStyles.miniLabel);
        }

        private static bool HasRegistryLayer(ControlledProperty property)
        {
            if (property?.overrides == null) return false;
            foreach (var layer in property.overrides) if (layer != null && layer.isRegistryLayer) return true;
            return false;
        }

        private bool Matches(ControlledProperty property)
        {
            if (property == null) return false;
            if (_onlyVisible)
            {
                var anyVisible = false;
                foreach (var layer in property.overrides) if (layer != null && layer.ClampedOpacity > 0f) { anyVisible = true; break; }
                if (!anyVisible) return false;
            }
            if (string.IsNullOrEmpty(_filter)) return true;

            bool Has(string text) => text != null && text.IndexOf(_filter, System.StringComparison.OrdinalIgnoreCase) >= 0;
            if (property.target != null && (Has(property.target.name) || Has(property.target.GetType().Name))) return true;
            if (Has(PathText(property))) return true;
            foreach (var layer in property.overrides)
            {
                if (layer?.registryOwner != null && Has(layer.registryOwner.name)) return true;
            }
            return false;
        }

        private void DrawProperty(ControlledProperty property, bool authored)
        {
            _expanded.TryGetValue(property, out var expanded);
            var targetName = property.target != null ? $"{property.target.name} ({property.target.GetType().Name})" : "(missing target)";
            var current = property.TryGetLastWritten(out var written) ? Format(written) : "not written";
            var title = $"{targetName} › {PathText(property)}{(authored ? "  [authored]" : "")}";

            var rect = EditorGUILayout.GetControlRect();
            var valueWidth = Mathf.Min(rect.width * 0.4f, 220f);
            var foldoutRect = new Rect(rect.x, rect.y, rect.width - valueWidth, rect.height);
            var valueRect = new Rect(rect.xMax - valueWidth, rect.y, valueWidth, rect.height);
            var nowExpanded = EditorGUI.Foldout(foldoutRect, expanded, new GUIContent(title, title), true);
            EditorGUI.LabelField(valueRect, new GUIContent(current, "Last written value"), EditorStyles.miniLabel);
            if (nowExpanded != expanded) _expanded[property] = nowExpanded;
            if (!nowExpanded) return;

            EditorGUI.indentLevel++;
            using (new EditorGUI.DisabledScope(true))
            {
                EditorGUILayout.ObjectField("Target", property.target, typeof(Component), true);
            }
            EditorGUILayout.LabelField("Base value", Format(property.initialValue?.Get()));
            EditorGUILayout.LabelField("Last written", current);
            EditorGUILayout.LabelField("Interpolation", property.interpolation.ToString());
            EditorGUILayout.LabelField($"Layers ({property.overrides.Count})", EditorStyles.boldLabel);
            for (var i = 0; i < property.overrides.Count; i++) DrawLayer(i, property.overrides[i]);
            EditorGUI.indentLevel--;
        }

        private static void DrawLayer(int index, ControlledOverride layer)
        {
            if (layer == null)
            {
                EditorGUILayout.LabelField($"#{index}", "null");
                return;
            }

            var kind = layer.isRegistryLayer ? $"priority {layer.registryPriority}" : "authored";
            var value = layer.type == ControlledOverrideType.Mix ? $"Mix of {layer.items?.Count ?? 0}" : Format(layer.value?.Get());
            var line = $"opacity {layer.opacity.ToString("0.###", CultureInfo.InvariantCulture)}   {value}";

            var rect = EditorGUILayout.GetControlRect();
            var hasOwner = layer.registryOwner != null;
            var ownerWidth = hasOwner ? Mathf.Min(rect.width * 0.35f, 200f) : 0f;
            var labelRect = new Rect(rect.x, rect.y, rect.width - ownerWidth, rect.height);
            var style = layer.ClampedOpacity > 0f ? EditorStyles.label : EditorStyles.miniLabel;
            EditorGUI.LabelField(labelRect, new GUIContent($"#{index} {kind}", kind), new GUIContent(line, line), style);
            if (hasOwner)
            {
                // A disabled object field still pings the owner when clicked.
                using (new EditorGUI.DisabledScope(true))
                {
                    var indent = EditorGUI.indentLevel;
                    EditorGUI.indentLevel = 0;
                    EditorGUI.ObjectField(new Rect(rect.xMax - ownerWidth, rect.y, ownerWidth, rect.height), layer.registryOwner, typeof(Object), true);
                    EditorGUI.indentLevel = indent;
                }
            }
        }

        private static string PathText(ControlledProperty property)
        {
            if (property.accessor == null || property.accessor.Count == 0) return "(no path)";
            var builder = new StringBuilder();
            foreach (var step in property.accessor)
            {
                if (step == null) continue;
                if (builder.Length > 0 && step.type != ControlledAccessorType.Index) builder.Append('.');
                switch (step.type)
                {
                    case ControlledAccessorType.Index: builder.Append('[').Append(step.index).Append(']'); break;
                    case ControlledAccessorType.ShaderProperty: builder.Append("shader ").Append(step.name); break;
                    case ControlledAccessorType.BlendShape: builder.Append("blendShape ").Append(step.name); break;
                    case ControlledAccessorType.Toggle: builder.Append("(toggle)"); break;
                    default: builder.Append(step.name); break;
                }
            }
            return builder.ToString();
        }

        private static string Format(object value)
        {
            switch (value)
            {
                case null: return "null";
                case float f: return f.ToString("0.###", CultureInfo.InvariantCulture);
                case double d: return d.ToString("0.###", CultureInfo.InvariantCulture);
                case bool b: return b ? "true" : "false";
                case string s: return $"\"{s}\"";
                case Vector2 v: return v.ToString("0.###");
                case Vector3 v: return v.ToString("0.###");
                case Vector4 v: return v.ToString("0.###");
                case Quaternion q: return q.eulerAngles.ToString("0.#") + " (euler)";
                case Color c: return string.Format(CultureInfo.InvariantCulture, "RGBA({0:0.###}, {1:0.###}, {2:0.###}, {3:0.###})", c.r, c.g, c.b, c.a);
                case Object o: return o != null ? $"{o.name} ({o.GetType().Name})" : "null (missing)";
                default: return value.ToString();
            }
        }
    }
}
