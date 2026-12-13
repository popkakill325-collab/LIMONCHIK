using System;
using System.IO;
using UnityEditor;
using UnityEngine;

namespace NeonCity.Editor
{
    /// <summary>
    /// Restores package-owned TMP assets referenced by the vehicle prefab on clean imports.
    /// Package code alone does not install TMP Essential Resources into the project.
    /// </summary>
    [InitializeOnLoad]
    internal static class NeonCityEditorBootstrap
    {
        const string DefaultTmpFontGuid = "8f586378b4e144a9851e7b34d9b748ee";
        const string TmpEssentialsPackageName = "TMP Essential Resources.unitypackage";

        static bool importStarted;

        static NeonCityEditorBootstrap()
        {
            EditorApplication.delayCall += EnsureTmpEssentialResources;
        }

        static void EnsureTmpEssentialResources()
        {
            if (EditorApplication.isCompiling || EditorApplication.isUpdating)
            {
                EditorApplication.delayCall += EnsureTmpEssentialResources;
                return;
            }

            string fontAssetPath = AssetDatabase.GUIDToAssetPath(DefaultTmpFontGuid);
            if (!string.IsNullOrEmpty(fontAssetPath) &&
                AssetDatabase.LoadMainAssetAtPath(fontAssetPath) != null)
                return;

            if (importStarted)
                return;

            string packagePath = FindTmpEssentialResourcesPackage();
            if (string.IsNullOrEmpty(packagePath))
            {
                Debug.LogError(
                    "Neon City: TMP Essential Resources.unitypackage was not found in the resolved " +
                    "com.unity.ugui package cache. Let Unity finish resolving packages, then restart the Editor. " +
                    "The vehicle dashboard references LiberationSans SDF and cannot render correctly without it.");
                return;
            }

            importStarted = true;
            AssetDatabase.importPackageCompleted += OnTmpResourcesImported;
            AssetDatabase.importPackageCancelled += OnTmpResourcesImportCancelled;
            AssetDatabase.importPackageFailed += OnTmpResourcesImportFailed;

            try
            {
                UnityEditor.AssetPackage.Package.Import(packagePath, false);
                Debug.Log("Neon City: importing TMP Essential Resources required by the vehicle dashboard.");
            }
            catch (Exception exception)
            {
                StopImportTracking();
                Debug.LogException(exception);
            }
        }

        static string FindTmpEssentialResourcesPackage()
        {
            string projectRoot = Directory.GetParent(Application.dataPath).FullName;
            string packageCache = Path.Combine(projectRoot, "Library", "PackageCache");

            if (Directory.Exists(packageCache))
            {
                string[] packageDirectories = Directory.GetDirectories(
                    packageCache, "com.unity.ugui@*", SearchOption.TopDirectoryOnly);

                foreach (string packageDirectory in packageDirectories)
                {
                    string candidate = Path.Combine(
                        packageDirectory, "Package Resources", TmpEssentialsPackageName);
                    if (File.Exists(candidate))
                        return candidate;
                }
            }

            string directPackagePath = Path.Combine(
                projectRoot, "Packages", "com.unity.ugui",
                "Package Resources", TmpEssentialsPackageName);
            return File.Exists(directPackagePath) ? directPackagePath : null;
        }

        static void StopImportTracking()
        {
            AssetDatabase.importPackageCompleted -= OnTmpResourcesImported;
            AssetDatabase.importPackageCancelled -= OnTmpResourcesImportCancelled;
            AssetDatabase.importPackageFailed -= OnTmpResourcesImportFailed;
            importStarted = false;
        }

        static void OnTmpResourcesImported(string packageName)
        {
            StopImportTracking();

            string fontAssetPath = AssetDatabase.GUIDToAssetPath(DefaultTmpFontGuid);
            if (string.IsNullOrEmpty(fontAssetPath) ||
                AssetDatabase.LoadMainAssetAtPath(fontAssetPath) == null)
            {
                Debug.LogError(
                    "Neon City: TMP Essential Resources import finished, but LiberationSans SDF is still missing. " +
                    "The vehicle dashboard font reference could not be restored.");
                return;
            }

            Debug.Log("Neon City: TMP Essential Resources imported; vehicle dashboard font reference is valid.");
        }

        static void OnTmpResourcesImportCancelled(string packageName)
        {
            StopImportTracking();
            Debug.LogError(
                "Neon City: TMP Essential Resources import was cancelled. " +
                "Use Window > TextMeshPro > Import TMP Essential Resources, then reopen the starter scene.");
        }

        static void OnTmpResourcesImportFailed(string packageName, string error)
        {
            StopImportTracking();
            Debug.LogError(
                "Neon City: TMP Essential Resources import failed for " + packageName + ". " + error);
        }
    }
}
