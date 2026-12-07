#if UNITY_EDITOR && UI_TMP

using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Text;
using TMPro;
using UnityEditor;
using UnityEngine;
using UnityEngine.UI;

// Unity 6000.6 deprecates the int InstanceID APIs used below (Object.GetInstanceID,
// SerializedProperty.objectReferenceInstanceIDValue) in favor of the EntityId struct
// (Object.GetEntityId, SerializedProperty.objectReferenceEntityIdValue). Alias the id type
// so the rest of the file (older Unity versions included) is untouched.
#if UNITY_6000_6_0
using InstanceIdType = UnityEngine.EntityId;
#else
using InstanceIdType = System.Int32;
#endif

namespace SilkTouch.Tools.Converters
{
    /// <summary>
    /// Replaces legacy <see cref="Text"/> components with <see cref="TextMeshProUGUI"/> in prefab assets.
    ///
    /// What it does per Text:
    /// - copies the settings (text, color, size, style, alignment, best fit, wrapping / overflow, line spacing,
    ///   rich text, raycastTarget, maskable, raycast padding, enabled) onto a new TextMeshProUGUI;
    /// - finds every serialized reference to that Text inside the same prefab (script fields, lists, UnityEvent
    ///   targets / object arguments) and points it to the new component.
    ///
    /// What it leaves alone (reported as skipped):
    /// - Texts that belong to a legacy InputField (textComponent / placeholder) or Dropdown (caption / item text,
    ///   anything under the template) — those controls need the legacy Text and are rebuilt separately;
    /// - Texts inside a nested prefab instance (convert the source prefab instead).
    ///
    /// The fields that reference Texts must already accept TMP (TMP_Text / Graphic / Component...).
    /// "Scan" lists every reference whose field type would reject the new component; convert only when it is 0,
    /// otherwise those references end up empty. Commit before converting: there is no undo, git is the undo.
    /// </summary>
    public class LegacyTextToTMPConverter : EditorWindow
    {
        private const string MenuPath = "Tools/Editors/Legacy Text → TMP Converter";

        [SerializeField] private TMP_FontAsset defaultFont;
        [SerializeField] private List<FontMapping> fontMappings = new List<FontMapping>();

        private readonly List<PrefabReport> reports = new List<PrefabReport>();
        private Vector2 scroll;
        private string lastResult;

        [Serializable]
        private class FontMapping
        {
            public Font legacy;
            public TMP_FontAsset tmp;
        }

        [MenuItem(MenuPath)]
        private static void Open()
        {
            GetWindow<LegacyTextToTMPConverter>(false, "Text → TMP");
        }

        #region GUI

        private void OnGUI()
        {
            if (TMP_Settings.LoadDefaultSettings() == null)
            {
                EditorGUILayout.HelpBox("TMP Settings not found. Import them first: Window → TextMeshPro → Import TMP Essential Resources.", MessageType.Error);
                return;
            }

            EditorGUILayout.HelpBox("Select prefabs (or folders with prefabs) in the Project window, then Scan. " +
                                    "Commit before Convert — git is the undo.", MessageType.Info);

            defaultFont = (TMP_FontAsset)EditorGUILayout.ObjectField("Default TMP font", defaultFont, typeof(TMP_FontAsset), false);
            if (fontMappings.Count > 0)
            {
                EditorGUILayout.LabelField("Per legacy font (empty = default):", EditorStyles.miniBoldLabel);
                foreach (FontMapping m in fontMappings)
                {
                    m.tmp = (TMP_FontAsset)EditorGUILayout.ObjectField(m.legacy != null ? m.legacy.name : "<no font>", m.tmp, typeof(TMP_FontAsset), false);
                }
            }

            EditorGUILayout.Space();
            List<string> selected = SelectedPrefabPaths();
            EditorGUILayout.LabelField($"Selected prefabs: {selected.Count}");

            using (new EditorGUILayout.HorizontalScope())
            {
                GUI.enabled = selected.Count > 0;
                if (GUILayout.Button("Scan"))
                {
                    Scan(selected);
                }

                int blocking = reports.Sum(r => r.rejectedRefs.Count);
                GUI.enabled = selected.Count > 0 && defaultFont != null && reports.Count > 0 && blocking == 0;
                if (GUILayout.Button(blocking > 0 ? $"Convert (blocked: {blocking} refs)" : "Convert"))
                {
                    if (EditorUtility.DisplayDialog("Convert legacy Text to TMP",
                            $"Convert Texts in {selected.Count} prefab(s)? There is no undo (use git).", "Convert", "Cancel"))
                    {
                        Convert(selected);
                    }
                }
                GUI.enabled = true;
            }

            if (!string.IsNullOrEmpty(lastResult))
            {
                EditorGUILayout.HelpBox(lastResult, MessageType.None);
            }

            scroll = EditorGUILayout.BeginScrollView(scroll);
            foreach (PrefabReport r in reports)
            {
                EditorGUILayout.LabelField(r.path, EditorStyles.boldLabel);
                EditorGUILayout.LabelField($"  convert: {r.toConvert.Count}, refs to rewire: {r.refCount}, skipped: {r.skipped.Count}");
                foreach (string s in r.rejectedRefs)
                {
                    EditorGUILayout.LabelField("  ✖ field rejects TMP: " + s, EditorStyles.wordWrappedMiniLabel);
                }
                foreach (string s in r.warnings)
                {
                    EditorGUILayout.LabelField("  ⚠ " + s, EditorStyles.wordWrappedMiniLabel);
                }
                foreach (string s in r.skipped)
                {
                    EditorGUILayout.LabelField("  – skipped: " + s, EditorStyles.wordWrappedMiniLabel);
                }
            }
            EditorGUILayout.EndScrollView();
        }

        private void OnSelectionChange()
        {
            Repaint();
        }

        private static List<string> SelectedPrefabPaths()
        {
            return Selection.GetFiltered<UnityEngine.Object>(SelectionMode.DeepAssets)
                .Select(AssetDatabase.GetAssetPath)
                .Where(p => p.EndsWith(".prefab", StringComparison.OrdinalIgnoreCase) && p.StartsWith("Assets/"))
                .Distinct()
                .OrderBy(p => p)
                .ToList();
        }

        #endregion

        #region scan / convert

        private class PrefabReport
        {
            public string path;
            public readonly List<string> toConvert = new List<string>();
            public readonly List<string> skipped = new List<string>();
            public readonly List<string> rejectedRefs = new List<string>();
            public readonly List<string> warnings = new List<string>();
            public int refCount;
            public int converted;
            public int rewired;
            public readonly List<string> lostRefs = new List<string>();
        }

        private class RefSlot
        {
            public Component owner;
            public string propertyPath;
        }

        private void Scan(List<string> paths)
        {
            reports.Clear();
            lastResult = null;
            HashSet<Font> fonts = new HashSet<Font>();

            foreach (string path in paths)
            {
                GameObject root = PrefabUtility.LoadPrefabContents(path);
                try
                {
                    PrefabReport report = new PrefabReport { path = path };
                    Analyze(root, report, fonts, null);
                    if (report.toConvert.Count > 0 || report.skipped.Count > 0)
                    {
                        reports.Add(report);
                    }
                }
                finally
                {
                    PrefabUtility.UnloadPrefabContents(root);
                }
            }

            foreach (Font f in fonts)
            {
                if (fontMappings.All(m => m.legacy != f))
                {
                    fontMappings.Add(new FontMapping { legacy = f });
                }
            }

            lastResult = $"Scan: {reports.Sum(r => r.toConvert.Count)} Text(s) to convert, {reports.Sum(r => r.skipped.Count)} skipped, " +
                         $"{reports.Sum(r => r.rejectedRefs.Count)} reference(s) in fields that reject TMP.";
        }

        private void Convert(List<string> paths)
        {
            reports.Clear();
            int total = 0;
            int lost = 0;
            StringBuilder log = new StringBuilder("[Text→TMP] conversion report\n");

            try
            {
                for (int i = 0; i < paths.Count; i++)
                {
                    string path = paths[i];
                    EditorUtility.DisplayProgressBar("Text → TMP", path, (float)i / paths.Count);

                    GameObject root = PrefabUtility.LoadPrefabContents(path);
                    try
                    {
                        PrefabReport report = new PrefabReport { path = path };
                        List<(Text text, List<RefSlot> refs)> work = new List<(Text, List<RefSlot>)>();
                        Analyze(root, report, new HashSet<Font>(), work);

                        foreach ((Text text, List<RefSlot> refs) in work)
                        {
                            ConvertOne(text, refs, report);
                        }

                        if (report.converted > 0)
                        {
                            PrefabUtility.SaveAsPrefabAsset(root, path);
                        }

                        total += report.converted;
                        lost += report.lostRefs.Count;
                        reports.Add(report);

                        log.AppendLine($"{path}: converted {report.converted}, rewired {report.rewired}, skipped {report.skipped.Count}, lost refs {report.lostRefs.Count}");
                        foreach (string s in report.lostRefs) log.AppendLine("   LOST: " + s);
                        foreach (string s in report.warnings) log.AppendLine("   warning: " + s);
                    }
                    finally
                    {
                        PrefabUtility.UnloadPrefabContents(root);
                    }
                }
            }
            finally
            {
                EditorUtility.ClearProgressBar();
            }

            AssetDatabase.SaveAssets();
            lastResult = $"Converted {total} Text(s). Lost references: {lost}. Full report in the Console.";
            if (lost > 0)
            {
                Debug.LogError(log.ToString());
            }
            else
            {
                Debug.Log(log.ToString());
            }
        }

        /// <summary>
        /// Fills the report; if <paramref name="work"/> is given, also collects what to convert with its references.
        /// </summary>
        private static void Analyze(GameObject root, PrefabReport report, HashSet<Font> fonts, List<(Text, List<RefSlot>)> work)
        {
            Text[] texts = root.GetComponentsInChildren<Text>(true);
            Dictionary<Text, string> owned = FindControlOwnedTexts(root);
            Dictionary<InstanceIdType, Text> byId = new Dictionary<InstanceIdType, Text>();

            foreach (Text t in texts)
            {
                string where = HierarchyPath(t.transform, root.transform);
                if (owned.TryGetValue(t, out string owner))
                {
                    report.skipped.Add($"{where} ({owner})");
                    continue;
                }
                if (PrefabUtility.IsPartOfPrefabInstance(t))
                {
                    report.skipped.Add($"{where} (inside a nested prefab instance — convert its source prefab)");
                    continue;
                }

                byId[IdOf(t)] = t;
                report.toConvert.Add(where);
                fonts.Add(t.font);

                if (t.material != null && t.material != t.defaultMaterial && t.material != Canvas.GetDefaultCanvasMaterial())
                {
                    report.warnings.Add($"{where}: custom material '{t.material.name}' is not carried over");
                }
                if (t.alignByGeometry)
                {
                    report.warnings.Add($"{where}: 'Align By Geometry' has no TMP equivalent");
                }
                foreach (Component c in t.GetComponents<Component>())
                {
                    if (c is BaseMeshEffect)
                    {
                        report.warnings.Add($"{where}: {c.GetType().Name} does not work on TMP and is left as is");
                    }
                }
            }

            Dictionary<Text, List<RefSlot>> refs = byId.Values.ToDictionary(t => t, _ => new List<RefSlot>());

            foreach (Component component in root.GetComponentsInChildren<Component>(true))
            {
                if (component == null || component is Transform || byId.ContainsKey(IdOf(component)))
                {
                    continue;
                }

                SerializedObject so = new SerializedObject(component);
                SerializedProperty p = so.GetIterator();
                while (p.Next(true))
                {
                    if (p.propertyType != SerializedPropertyType.ObjectReference || p.name == "m_Script")
                    {
                        continue;
                    }
                    if (!byId.TryGetValue(IdOf(p), out Text target))
                    {
                        continue;
                    }

                    report.refCount++;
                    refs[target].Add(new RefSlot { owner = component, propertyPath = p.propertyPath });

                    if (!FieldAccepts(component.GetType(), p.propertyPath, typeof(TextMeshProUGUI)))
                    {
                        report.rejectedRefs.Add($"{component.GetType().Name}.{p.propertyPath} on {HierarchyPath(component.transform, root.transform)}");
                    }
                }
            }

            if (work != null)
            {
                foreach (KeyValuePair<Text, List<RefSlot>> pair in refs)
                {
                    work.Add((pair.Key, pair.Value));
                }
            }
        }

        private void ConvertOne(Text text, List<RefSlot> refs, PrefabReport report)
        {
            GameObject go = text.gameObject;
            string where = go.name;

            LegacySettings s = LegacySettings.From(text);

            UnityEngine.Object.DestroyImmediate(text, true);
            if (go.GetComponent<Text>() != null)
            {
                report.lostRefs.Add($"{where}: could not remove Text (another component requires it) — not converted");
                return;
            }

            TextMeshProUGUI tmp = go.AddComponent<TextMeshProUGUI>();
            s.ApplyTo(tmp, ResolveFont(s.font));
            report.converted++;

            foreach (RefSlot slot in refs)
            {
                if (slot.owner == null)
                {
                    continue;
                }

                SerializedObject so = new SerializedObject(slot.owner);
                SerializedProperty p = so.FindProperty(slot.propertyPath);
                if (p == null)
                {
                    report.lostRefs.Add($"{slot.owner.GetType().Name}.{slot.propertyPath}: property not found");
                    continue;
                }

                p.objectReferenceValue = tmp;

                // UnityEvent persistent call: keep the stored target type in sync with the new target.
                if (slot.propertyPath.EndsWith(".m_Target", StringComparison.Ordinal))
                {
                    string typePath = slot.propertyPath.Substring(0, slot.propertyPath.Length - ".m_Target".Length) + ".m_TargetAssemblyTypeName";
                    SerializedProperty typeName = so.FindProperty(typePath);
                    if (typeName != null)
                    {
                        typeName.stringValue = typeof(TextMeshProUGUI).FullName + ", " + typeof(TextMeshProUGUI).Assembly.GetName().Name;
                        report.warnings.Add($"{slot.owner.GetType().Name}.{slot.propertyPath}: UnityEvent now targets TMP — check that the method still exists");
                    }
                }

                so.ApplyModifiedPropertiesWithoutUndo();

                if (p.objectReferenceValue == tmp)
                {
                    report.rewired++;
                }
                else
                {
                    report.lostRefs.Add($"{slot.owner.GetType().Name}.{slot.propertyPath} on {slot.owner.name}: field rejected TextMeshProUGUI");
                }
            }
        }

        private TMP_FontAsset ResolveFont(Font legacy)
        {
            FontMapping mapping = fontMappings.FirstOrDefault(m => m.legacy == legacy);
            return mapping != null && mapping.tmp != null ? mapping.tmp : defaultFont;
        }

        #endregion

        #region settings mapping

        private struct LegacySettings
        {
            public string text;
            public Font font;
            public int fontSize;
            public FontStyle fontStyle;
            public Color color;
            public TextAnchor alignment;
            public bool bestFit;
            public int minSize;
            public int maxSize;
            public HorizontalWrapMode horizontalOverflow;
            public VerticalWrapMode verticalOverflow;
            public float lineSpacing;
            public bool richText;
            public bool raycastTarget;
            public bool maskable;
            public Vector4 raycastPadding;
            public bool enabled;

            public static LegacySettings From(Text t)
            {
                return new LegacySettings
                {
                    text = t.text,
                    font = t.font,
                    fontSize = t.fontSize,
                    fontStyle = t.fontStyle,
                    color = t.color,
                    alignment = t.alignment,
                    bestFit = t.resizeTextForBestFit,
                    minSize = t.resizeTextMinSize,
                    maxSize = t.resizeTextMaxSize,
                    horizontalOverflow = t.horizontalOverflow,
                    verticalOverflow = t.verticalOverflow,
                    lineSpacing = t.lineSpacing,
                    richText = t.supportRichText,
                    raycastTarget = t.raycastTarget,
                    maskable = t.maskable,
                    raycastPadding = t.raycastPadding,
                    enabled = t.enabled,
                };
            }

            public void ApplyTo(TextMeshProUGUI tmp, TMP_FontAsset fontAsset)
            {
                if (fontAsset != null)
                {
                    tmp.font = fontAsset;
                }

                tmp.text = text;
                tmp.fontSize = fontSize;
                tmp.fontStyle = fontStyle switch
                {
                    FontStyle.Bold => FontStyles.Bold,
                    FontStyle.Italic => FontStyles.Italic,
                    FontStyle.BoldAndItalic => FontStyles.Bold | FontStyles.Italic,
                    _ => FontStyles.Normal
                };
                tmp.color = color;

                tmp.horizontalAlignment = alignment switch
                {
                    TextAnchor.UpperLeft or TextAnchor.MiddleLeft or TextAnchor.LowerLeft => HorizontalAlignmentOptions.Left,
                    TextAnchor.UpperRight or TextAnchor.MiddleRight or TextAnchor.LowerRight => HorizontalAlignmentOptions.Right,
                    _ => HorizontalAlignmentOptions.Center
                };
                tmp.verticalAlignment = alignment switch
                {
                    TextAnchor.UpperLeft or TextAnchor.UpperCenter or TextAnchor.UpperRight => VerticalAlignmentOptions.Top,
                    TextAnchor.LowerLeft or TextAnchor.LowerCenter or TextAnchor.LowerRight => VerticalAlignmentOptions.Bottom,
                    _ => VerticalAlignmentOptions.Middle
                };

                tmp.enableAutoSizing = bestFit;
                if (bestFit)
                {
                    tmp.fontSizeMin = minSize;
                    tmp.fontSizeMax = maxSize;
                }

                // Legacy: horizontal Wrap / Overflow, vertical Truncate / Overflow.
                // Horizontal overflow means "let it run past the rect", so TMP must not clip in that case.
                tmp.textWrappingMode = horizontalOverflow == HorizontalWrapMode.Wrap ? TextWrappingModes.Normal : TextWrappingModes.NoWrap;
                tmp.overflowMode = horizontalOverflow == HorizontalWrapMode.Wrap && verticalOverflow == VerticalWrapMode.Truncate
                    ? TextOverflowModes.Truncate
                    : TextOverflowModes.Overflow;

                // Legacy line spacing is a multiplier (1 = normal); TMP adds em/100 on top of the font's line height.
                tmp.lineSpacing = (lineSpacing - 1f) * 100f;

                tmp.richText = richText;
                tmp.raycastTarget = raycastTarget;
                tmp.maskable = maskable;
                tmp.raycastPadding = raycastPadding;
                tmp.enabled = enabled;
            }
        }

        #endregion

        #region helpers

        private static InstanceIdType IdOf(UnityEngine.Object obj)
        {
#if UNITY_6000_6_0
            return obj.GetEntityId();
#else
            return obj.GetInstanceID();
#endif
        }

        private static InstanceIdType IdOf(SerializedProperty p)
        {
#if UNITY_6000_6_0
            return p.objectReferenceEntityIdValue;
#else
            return p.objectReferenceInstanceIDValue;
#endif
        }

        /// <summary>
        /// Texts that legacy controls need: InputField text / placeholder, Dropdown caption / item text and
        /// everything under a Dropdown template.
        /// </summary>
        private static Dictionary<Text, string> FindControlOwnedTexts(GameObject root)
        {
            Dictionary<Text, string> owned = new Dictionary<Text, string>();

            foreach (InputField input in root.GetComponentsInChildren<InputField>(true))
            {
                if (input.textComponent != null) owned[input.textComponent] = "InputField text";
                if (input.placeholder is Text placeholder) owned[placeholder] = "InputField placeholder";
            }

            foreach (Dropdown dropdown in root.GetComponentsInChildren<Dropdown>(true))
            {
                if (dropdown.captionText != null) owned[dropdown.captionText] = "Dropdown caption";
                if (dropdown.itemText != null) owned[dropdown.itemText] = "Dropdown item";
                if (dropdown.template != null)
                {
                    foreach (Text t in dropdown.template.GetComponentsInChildren<Text>(true))
                    {
                        if (!owned.ContainsKey(t)) owned[t] = "inside Dropdown template";
                    }
                }
            }

            return owned;
        }

        /// <summary>
        /// Whether the serialized field at <paramref name="propertyPath"/> can hold <paramref name="value"/>.
        /// Resolves plain fields, arrays / lists and nested serializable classes; unknown paths (e.g. native
        /// components) count as accepting, the real assignment is checked again after conversion.
        /// </summary>
        private static bool FieldAccepts(Type ownerType, string propertyPath, Type value)
        {
            Type current = ownerType;
            string[] parts = propertyPath.Split('.');
            for (int i = 0; i < parts.Length; i++)
            {
                string part = parts[i];
                if (part == "Array")
                {
                    i++; // skip "data[n]"
                    current = ElementType(current);
                    if (current == null) return true;
                    continue;
                }

                FieldInfo field = FindField(current, part);
                if (field == null)
                {
                    return true;
                }
                current = field.FieldType;
            }

            return current.IsAssignableFrom(value);
        }

        private static Type ElementType(Type collection)
        {
            if (collection.IsArray) return collection.GetElementType();
            if (collection.IsGenericType && typeof(IList).IsAssignableFrom(collection)) return collection.GetGenericArguments()[0];
            return null;
        }

        private static FieldInfo FindField(Type type, string name)
        {
            for (Type t = type; t != null && t != typeof(object); t = t.BaseType)
            {
                FieldInfo f = t.GetField(name, BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly);
                if (f != null) return f;
            }
            return null;
        }

        private static string HierarchyPath(Transform t, Transform root)
        {
            List<string> names = new List<string>();
            for (Transform c = t; c != null && c != root; c = c.parent)
            {
                names.Add(c.name);
            }
            names.Reverse();
            return names.Count == 0 ? root.name : string.Join("/", names);
        }

        #endregion
    }
}

#endif
