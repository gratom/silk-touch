#if UNITY_EDITOR

using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.PackageManager;
using PackageInfo = UnityEditor.PackageManager.PackageInfo;

namespace SilkTouch.Tools.UIChecker
{
    // Lives in its own assembly (SilkTouch.UIChecker.HierarchyGate, zero references beyond
    // UnityEditor) so it ALWAYS compiles, independent of whatever state the rest of RT Checker is in.
    // That matters because the thing it's gating — RTCheckerHierarchyIconNew.cs, which talks to the
    // Unity.Hierarchy API — can only exist as compiled code while the optional "Hierarchy" built-in
    // package is enabled; if that module isn't loaded, any assembly containing a hard reference to
    // Unity.Hierarchy types fails to compile outright (CS1069), and no #if can express "is this
    // optional package currently enabled" — Unity's own versionDefines mechanism doesn't track this
    // particular kind of built-in module (confirmed: the asmdef Inspector shows no entry for it at
    // all once added), so there's no compile-time symbol to gate on in the first place.
    //
    // So instead of a #if, this gates by controlling whether that dependent .cs file *exists* on
    // disk at all: it's checked in as a plain .cs.txt template (never compiled, since .txt isn't a
    // recognized script extension) right next to this file, and gets copied to a sibling .cs only
    // when this menu item runs and confirms UnityEngine.HierarchyModule is actually loaded — or
    // deleted if it isn't, so the project always keeps compiling either way.
    //
    // Deliberately NOT [InitializeOnLoad]: that ran this on every domain reload (every recompile,
    // every play-mode entry), and File.Copy/AssetDatabase.ImportAsset/DeleteAsset themselves trigger
    // another reload — if PackageManager's resolved package list isn't fully settled yet at that
    // early point (it ran once, saw "loaded", generated the file; the resulting reload ran this
    // again before Package Manager state had caught up, saw "not loaded", deleted it; that reload
    // triggered another run, and so on), that's a self-triggering reimport loop with no built-in
    // exit. A manual menu item has no such reentrancy risk — it only ever runs once, on request.
    internal static class RTCheckerHierarchyModuleGate
    {
        private const string TemplatePath = "Assets/Scripts/silk-touch/tools/Addons/UIChecker/Editor/RTCheckerHierarchyIconNew.cs.txt";
        private const string GeneratedPath = "Assets/Scripts/silk-touch/tools/Addons/UIChecker/Editor/RTCheckerHierarchyIconNew.cs";

        [MenuItem("Tools/Editors/RT Checker/Sync Hierarchy Column")]
        private static void Sync()
        {
            bool moduleLoaded = PackageInfo.GetAllRegisteredPackages()
                .Any(p => p.name == "com.unity.modules.hierarchy");
            bool generatedExists = File.Exists(GeneratedPath);

            if (moduleLoaded)
            {
                if (!File.Exists(TemplatePath))
                {
                    UnityEngine.Debug.LogWarning("[RTCheck] RTCheckerHierarchyIconNew.cs.txt template is missing, nothing to generate.");
                    return;
                }

                File.Copy(TemplatePath, GeneratedPath, true);
                AssetDatabase.ImportAsset(GeneratedPath);
                UnityEngine.Debug.Log("[RTCheck] Hierarchy module is enabled — (re)generated RTCheckerHierarchyIconNew.cs.");
            }
            else if (generatedExists)
            {
                AssetDatabase.DeleteAsset(GeneratedPath);
                UnityEngine.Debug.Log("[RTCheck] Hierarchy module is not enabled — removed RTCheckerHierarchyIconNew.cs so the project keeps compiling without it.");
            }
            else
            {
                UnityEngine.Debug.Log("[RTCheck] Hierarchy module is not enabled — nothing to do.");
            }
        }
    }
}
#endif
