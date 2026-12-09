using System;
using System.IO;
using System.IO.Compression;
using UnityEditor;
using UnityEngine;

namespace NeonCity
{
    /// <summary>Imports the committed, mobile-sized Kenney pattern source into Resources.</summary>
    [InitializeOnLoad]
    public static class NeonCityPrototypeTextureImporter
    {
        const string SourceArchive = "PrototypeSources/kenney-prototype-patterns.zip";
        const string ResourceRoot = "Assets/NeonCity/Resources/NeonCity/PrototypeTextures";
        const string LicensePath = "Assets/NeonCity/Prototype/License-Kenney.txt";
        const int ExpectedPatterns = 13;

        static NeonCityPrototypeTextureImporter()
        {
            EditorApplication.delayCall += ImportCommittedArchiveIfNeeded;
        }

        [MenuItem("Neon City/Import Kenney Prototype Textures")]
        public static void Import()
        {
            string committedPath = Path.Combine(ProjectRoot, SourceArchive);
            string zipPath = File.Exists(committedPath)
                ? committedPath
                : EditorUtility.OpenFilePanel("Select Kenney Prototype Textures ZIP", "", "zip");

            if (!string.IsNullOrEmpty(zipPath))
                ImportArchive(zipPath);
        }

        static string ProjectRoot => Directory.GetParent(Application.dataPath).FullName;

        static void ImportCommittedArchiveIfNeeded()
        {
            string resourcePath = Path.Combine(ProjectRoot, ResourceRoot);
            if (Directory.Exists(resourcePath) &&
                Directory.GetFiles(resourcePath, "texture_*.png", SearchOption.TopDirectoryOnly).Length == ExpectedPatterns)
                return;

            string archivePath = Path.Combine(ProjectRoot, SourceArchive);
            if (File.Exists(archivePath))
                ImportArchive(archivePath);
        }

        static void ImportArchive(string zipPath)
        {
            try
            {
                string resourcePath = Path.Combine(ProjectRoot, ResourceRoot);
                Directory.CreateDirectory(resourcePath);
                int imported = 0;

                using (FileStream stream = File.OpenRead(zipPath))
                using (ZipArchive archive = new ZipArchive(stream, ZipArchiveMode.Read))
                {
                    foreach (ZipArchiveEntry entry in archive.Entries)
                    {
                        if (!entry.FullName.StartsWith("Patterns/", StringComparison.OrdinalIgnoreCase) ||
                            !entry.FullName.EndsWith(".png", StringComparison.OrdinalIgnoreCase))
                            continue;

                        string fileName = Path.GetFileName(entry.FullName);
                        if (!fileName.StartsWith("texture_", StringComparison.OrdinalIgnoreCase))
                            continue;

                        string destination = Path.Combine(resourcePath, fileName);
                        using (Stream input = entry.Open())
                        using (FileStream output = File.Create(destination))
                            input.CopyTo(output);
                        imported++;
                    }

                    ZipArchiveEntry license = archive.GetEntry("License.txt");
                    if (license != null)
                    {
                        string licenseAbsolutePath = Path.Combine(ProjectRoot, LicensePath);
                        Directory.CreateDirectory(Path.GetDirectoryName(licenseAbsolutePath));
                        using (Stream input = license.Open())
                        using (FileStream output = File.Create(licenseAbsolutePath))
                            input.CopyTo(output);
                    }
                }

                if (imported != ExpectedPatterns)
                    throw new InvalidDataException("Expected 13 Kenney patterns, found " + imported + ".");

                AssetDatabase.Refresh(ImportAssetOptions.ForceSynchronousImport);
                ConfigureImportedTextures(resourcePath);
                NeonCityPrototypeTextures.ClearCache();
                WorldConfig.ApplyPrototypeTexturesToCachedMaterials();
                AssetDatabase.SaveAssets();
                Debug.Log("NeonCity: imported " + imported + " Kenney prototype patterns (six runtime palette colors).");
            }
            catch (Exception exception)
            {
                Debug.LogException(exception);
            }
        }

        static void ConfigureImportedTextures(string resourcePath)
        {
            foreach (string file in Directory.GetFiles(resourcePath, "texture_*.png", SearchOption.TopDirectoryOnly))
            {
                string assetPath = file.Substring(ProjectRoot.Length + 1).Replace('\\', '/');
                TextureImporter importer = AssetImporter.GetAtPath(assetPath) as TextureImporter;
                if (importer == null)
                    continue;

                importer.textureType = TextureImporterType.Default;
                importer.sRGBTexture = true;
                importer.mipmapEnabled = true;
                importer.wrapMode = TextureWrapMode.Repeat;
                importer.filterMode = FilterMode.Bilinear;
                importer.maxTextureSize = 64;
                importer.textureCompression = TextureImporterCompression.Compressed;
                importer.compressionQuality = 50;
                importer.SaveAndReimport();
            }
        }
    }
}