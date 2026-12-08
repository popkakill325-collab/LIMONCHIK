using System;
using System.IO;
using System.IO.Compression;
using UnityEditor;
using UnityEngine;

namespace NeonCity
{
    /// <summary>One-time importer for the Kenney Prototype Textures ZIP.</summary>
    public static class NeonCityPrototypeTextureImporter
    {
        const string ResourceRoot = "Assets/NeonCity/Resources/NeonCity/PrototypeTextures";
        static readonly string[] ColorSets = { "Dark", "Green", "Light", "Orange", "Purple", "Red" };

        [MenuItem("Neon City/Import Kenney Prototype Textures...")]
        public static void Import()
        {
            string zipPath = EditorUtility.OpenFilePanel(
                "Select Kenney Prototype Textures ZIP", "", "zip");
            if (string.IsNullOrEmpty(zipPath))
                return;

            int imported = 0;
            try
            {
                using (FileStream stream = File.OpenRead(zipPath))
                using (ZipArchive archive = new ZipArchive(stream, ZipArchiveMode.Read))
                {
                    foreach (string color in ColorSets)
                    {
                        string prefix = "PNG/" + color + "/";
                        foreach (ZipArchiveEntry entry in archive.Entries)
                        {
                            if (!entry.FullName.StartsWith(prefix, StringComparison.OrdinalIgnoreCase) ||
                                !entry.FullName.EndsWith(".png", StringComparison.OrdinalIgnoreCase))
                                continue;

                            string fileName = Path.GetFileName(entry.FullName);
                            if (!fileName.StartsWith("texture_", StringComparison.OrdinalIgnoreCase))
                                continue;

                            string destination = Path.Combine(ResourceRoot, color, fileName);
                            Directory.CreateDirectory(Path.GetDirectoryName(destination));
                            using (Stream input = entry.Open())
                            using (FileStream output = File.Create(destination))
                                input.CopyTo(output);
                            imported++;
                        }
                    }

                    ZipArchiveEntry license = archive.GetEntry("License.txt");
                    if (license != null)
                    {
                        const string licensePath = "Assets/NeonCity/Prototype/License-Kenney.txt";
                        Directory.CreateDirectory(Path.GetDirectoryName(licensePath));
                        using (Stream input = license.Open())
                        using (FileStream output = File.Create(licensePath))
                            input.CopyTo(output);
                    }
                }

                if (imported != 78)
                    throw new InvalidDataException("Expected 78 PNG files (6 color sets x 13 patterns), found " + imported + ".");

                AssetDatabase.Refresh(ImportAssetOptions.ForceSynchronousImport);
                ConfigureImportedTextures();
                NeonCityPrototypeTextures.ClearCache();
                WorldConfig.ApplyPrototypeTexturesToCachedMaterials();
                AssetDatabase.SaveAssets();
                EditorUtility.DisplayDialog(
                    "Kenney Prototype Textures",
                    "Imported " + imported + " texture files. Procedural NeonCity materials will now use deterministic color and pattern variants.",
                    "OK");
            }
            catch (Exception exception)
            {
                Debug.LogException(exception);
                EditorUtility.DisplayDialog(
                    "Kenney import failed",
                    exception.Message,
                    "OK");
            }
        }

        static void ConfigureImportedTextures()
        {
            foreach (string color in ColorSets)
            {
                string folder = ResourceRoot + "/" + color;
                if (!Directory.Exists(folder))
                    continue;

                string[] files = Directory.GetFiles(folder, "*.png", SearchOption.TopDirectoryOnly);
                foreach (string file in files)
                {
                    string assetPath = file.Replace('\\', '/');
                    TextureImporter importer = AssetImporter.GetAtPath(assetPath) as TextureImporter;
                    if (importer == null)
                        continue;

                    importer.textureType = TextureImporterType.Default;
                    importer.sRGBTexture = true;
                    importer.mipmapEnabled = true;
                    importer.wrapMode = TextureWrapMode.Repeat;
                    importer.filterMode = FilterMode.Bilinear;
                    importer.maxTextureSize = 256;
                    importer.textureCompression = TextureImporterCompression.Compressed;
                    importer.compressionQuality = 50;
                    importer.SaveAndReimport();
                }
            }
        }
    }
}