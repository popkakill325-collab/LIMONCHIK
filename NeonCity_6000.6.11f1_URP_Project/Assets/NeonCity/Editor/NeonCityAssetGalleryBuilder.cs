using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace NeonCity.Editor
{
    /// <summary>
    /// Builds an editor-only scene containing every source model in ASSET_LIBRARY.
    /// Source files are copied into an ignored generated folder; original packs stay untouched.
    /// </summary>
    public static class NeonCityAssetGalleryBuilder
    {
        const string SourceFolder = "ASSET_LIBRARY/SourcePacks";
        const string GeneratedRoot = "Assets/NeonCity/EditorGenerated/AssetGallery";
        const string GeneratedModelsRoot = GeneratedRoot + "/SourcePacks";
        const string GeneratedMaterialsRoot = GeneratedRoot + "/Materials";
        const string IdManifestPath = "Assets/NeonCity/Editor/AssetGalleryIds.json";
        const string ScenePath = "Assets/Scenes/AssetGallery.unity";
        const float VariantGap = 1.5f;
        const float AssetGap = 4f;

        [Serializable]
        sealed class IdManifest
        {
            public List<IdRecord> assets = new List<IdRecord>();
        }

        [Serializable]
        sealed class IdRecord
        {
            public int id;
            public string sourcePath;
        }

        sealed class TextureVariant
        {
            public string label;
            public Texture2D baseMap;
            public Texture2D emissionMap;
            public Texture2D metallicMap;
        }

        sealed class ModelRecord
        {
            public int id;
            public string sourcePath;
            public string packName;
            public string originalName;
            public string assetPath;
            public GameObject prefab;
            public TextureVariant textureVariant;
        }

        struct ModelBounds
        {
            public Bounds bounds;
            public bool valid;
        }

        struct ModelMetrics
        {
            public Bounds bounds;
            public bool valid;
            public int rendererCount;
            public int meshCount;
            public long vertexCount;
            public long triangleCount;
            public int materialCount;
        }

        [MenuItem("Neon City/Галерея ассетов/Открыть или создать", priority = 30)]
        public static void OpenOrBuild()
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode)
            {
                EditorUtility.DisplayDialog("Галерея ассетов",
                    "Сначала останови Play Mode.", "Понятно");
                return;
            }

            if (File.Exists(ProjectAbsolutePath(ScenePath)))
            {
                if (SceneManager.GetActiveScene().path == ScenePath)
                    return;

                if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo())
                    return;

                EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Single);
                return;
            }

            BuildNewGallery();
        }

        [MenuItem("Neon City/Галерея ассетов/Пересобрать (сбросить ручную раскладку)", priority = 31)]
        public static void RebuildAndOpen()
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode)
            {
                EditorUtility.DisplayDialog("Галерея ассетов",
                    "Сначала останови Play Mode.", "Понятно");
                return;
            }

            if (File.Exists(ProjectAbsolutePath(ScenePath)) &&
                !EditorUtility.DisplayDialog(
                    "Пересобрать галерею?",
                    "Сцена будет создана заново. Все ручные перемещения, переименования и категории в AssetGallery.unity будут сброшены. Реестр ID сохранится.",
                    "Пересобрать",
                    "Отмена"))
                return;

            BuildNewGallery();
        }

        static void BuildNewGallery()
        {
            try
            {
                if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo())
                    return;

                string projectRoot = Directory.GetParent(Application.dataPath).FullName;
                string sourceRoot = Path.Combine(projectRoot, SourceFolder);
                if (!Directory.Exists(sourceRoot))
                    throw new DirectoryNotFoundException("Не найдена папка " + SourceFolder);

                EditorUtility.DisplayProgressBar("Галерея ассетов", "Копирование моделей и текстур…", 0.05f);
                List<string> sourceModels = CopyGallerySources(sourceRoot, projectRoot);
                if (sourceModels.Count == 0)
                    throw new InvalidOperationException("В ASSET_LIBRARY/SourcePacks не найдено ни одной 3D-модели.");

                AssetDatabase.Refresh(ImportAssetOptions.ForceSynchronousImport);
                EditorUtility.DisplayProgressBar("Галерея ассетов", "Импорт Unity и чтение материалов…", 0.3f);

                IdManifest manifest = LoadOrCreateIdManifest(sourceModels);
                SaveIdManifest(manifest);

                List<ModelRecord> models = LoadModelRecords(sourceModels, manifest);
                if (models.Count != sourceModels.Count)
                {
                    throw new InvalidOperationException(
                        "Каталог неполный: в ASSET_LIBRARY найдено " + sourceModels.Count +
                        " моделей, Unity импортировала " + models.Count + ". " +
                        "Смотри предупреждения выше в Console — там перечислены файлы без GameObject. " +
                        "Галерея не была пересоздана, чтобы не показывать неполный результат.");
                }

                RebuildMaterialsFolder();
                Scene scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
                BuildGalleryScene(scene, models);

                EditorSceneManager.MarkSceneDirty(scene);
                if (!EditorSceneManager.SaveScene(scene, ScenePath))
                    throw new IOException("Unity не смогла сохранить сцену: " + ScenePath);

                Selection.activeObject = AssetDatabase.LoadAssetAtPath<SceneAsset>(ScenePath);
                AssetDatabase.Refresh();
                Debug.Log("[Neon City] Галерея создана: " + models.Count + " моделей, " +
                          manifest.assets.Count + " постоянных ID. Сцена: " + ScenePath +
                          ". Исходные текстуры/палитры показаны отдельными вариантами там, где они предусмотрены паком.");
                EditorUtility.DisplayDialog("Галерея ассетов готова",
                    "Сцена создана и открыта.\n\nМоделей в сцене: " + models.Count +
                    "\nПостоянных ID в реестре: " + manifest.assets.Count +
                    "\n\nID находятся над моделями. Под ними указаны исходный пак и имя файла. " +
                    "Для каждого ID показан один вариант: текстурная палитра пака, если она доступна; без дублирующей белой копии оригинала.",
                    "Открыть сцену");
            }
            catch (Exception exception)
            {
                Debug.LogError("[Neon City] Не удалось построить галерею ассетов.");
                Debug.LogException(exception);
                EditorUtility.DisplayDialog("Ошибка галереи ассетов", exception.Message, "Закрыть");
            }
            finally
            {
                EditorUtility.ClearProgressBar();
            }
        }

        static List<string> CopyGallerySources(string sourceRoot, string projectRoot)
        {
            string targetRoot = Path.Combine(projectRoot, GeneratedModelsRoot.Replace('/', Path.DirectorySeparatorChar));
            Directory.CreateDirectory(targetRoot);

            string[] files = Directory.GetFiles(sourceRoot, "*", SearchOption.AllDirectories);
            List<string> modelPaths = new List<string>();
            HashSet<string> expectedGeneratedFiles = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            for (int i = 0; i < files.Length; i++)
            {
                string source = files[i];
                string extension = Path.GetExtension(source);
                bool isModel = IsModelExtension(extension);
                bool isTexture = IsTextureExtension(extension);
                if (!isModel && !isTexture)
                    continue;

                string relative = source.Substring(sourceRoot.Length)
                    .TrimStart(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar)
                    .Replace(Path.DirectorySeparatorChar, '/')
                    .Replace(Path.AltDirectorySeparatorChar, '/');

                string destination = Path.Combine(targetRoot, relative.Replace('/', Path.DirectorySeparatorChar));
                expectedGeneratedFiles.Add(destination);
                Directory.CreateDirectory(Path.GetDirectoryName(destination));

                FileInfo sourceInfo = new FileInfo(source);
                FileInfo destinationInfo = File.Exists(destination) ? new FileInfo(destination) : null;
                if (destinationInfo == null ||
                    destinationInfo.Length != sourceInfo.Length ||
                    destinationInfo.LastWriteTimeUtc != sourceInfo.LastWriteTimeUtc)
                {
                    File.Copy(source, destination, true);
                    File.SetLastWriteTimeUtc(destination, sourceInfo.LastWriteTimeUtc);
                }

                if (isModel)
                    modelPaths.Add(relative);
            }

            // Remove stale generated model/texture files only. Do not touch Unity metadata for
            // files that still exist, since their GUIDs are used by the generated scene.
            string[] generatedFiles = Directory.GetFiles(targetRoot, "*", SearchOption.AllDirectories);
            for (int i = 0; i < generatedFiles.Length; i++)
            {
                string file = generatedFiles[i];
                if (!IsModelExtension(Path.GetExtension(file)) &&
                    !IsTextureExtension(Path.GetExtension(file)))
                    continue;

                if (!expectedGeneratedFiles.Contains(file))
                {
                    File.Delete(file);
                    string meta = file + ".meta";
                    if (File.Exists(meta)) File.Delete(meta);
                }
            }

            modelPaths.Sort(StringComparer.OrdinalIgnoreCase);
            Debug.Log("[Neon City] Каталог галереи: " + modelPaths.Count + " моделей и " +
                      expectedGeneratedFiles.Count.ToString() + " исходных файлов моделей/текстур.");
            return modelPaths;
        }

        static bool IsModelExtension(string extension)
        {
            return extension.Equals(".fbx", StringComparison.OrdinalIgnoreCase) ||
                   extension.Equals(".glb", StringComparison.OrdinalIgnoreCase) ||
                   extension.Equals(".obj", StringComparison.OrdinalIgnoreCase);
        }

        static bool IsTextureExtension(string extension)
        {
            return extension.Equals(".png", StringComparison.OrdinalIgnoreCase) ||
                   extension.Equals(".jpg", StringComparison.OrdinalIgnoreCase) ||
                   extension.Equals(".jpeg", StringComparison.OrdinalIgnoreCase) ||
                   extension.Equals(".tga", StringComparison.OrdinalIgnoreCase) ||
                   extension.Equals(".tif", StringComparison.OrdinalIgnoreCase) ||
                   extension.Equals(".tiff", StringComparison.OrdinalIgnoreCase) ||
                   extension.Equals(".psd", StringComparison.OrdinalIgnoreCase) ||
                   extension.Equals(".bmp", StringComparison.OrdinalIgnoreCase) ||
                   extension.Equals(".exr", StringComparison.OrdinalIgnoreCase);
        }

        static IdManifest LoadOrCreateIdManifest(List<string> sourceModels)
        {
            IdManifest manifest = new IdManifest();
            string manifestAbsolutePath = ProjectAbsolutePath(IdManifestPath);
            if (File.Exists(manifestAbsolutePath))
            {
                try
                {
                    IdManifest loaded = JsonUtility.FromJson<IdManifest>(File.ReadAllText(manifestAbsolutePath));
                    if (loaded != null && loaded.assets != null)
                        manifest = loaded;
                }
                catch (Exception exception)
                {
                    Debug.LogWarning("[Neon City] Реестр ID повреждён; будет создан новый. " + exception.Message);
                }
            }

            HashSet<string> known = new HashSet<string>(
                manifest.assets.Where(record => record != null && !string.IsNullOrEmpty(record.sourcePath))
                    .Select(record => NormalizePath(record.sourcePath)),
                StringComparer.OrdinalIgnoreCase);
            int nextId = manifest.assets.Where(record => record != null).Select(record => record.id)
                .DefaultIfEmpty(0).Max() + 1;

            for (int i = 0; i < sourceModels.Count; i++)
            {                string path = NormalizePath(sourceModels[i]);
                if (known.Add(path))
                {
                    manifest.assets.Add(new IdRecord { id = nextId++, sourcePath = path });
                }
            }

            manifest.assets = manifest.assets
                .Where(record => record != null && !string.IsNullOrEmpty(record.sourcePath) && record.id > 0)
                .OrderBy(record => record.id)
                .ToList();
            return manifest;
        }

        static void SaveIdManifest(IdManifest manifest)
        {
            string absolute = ProjectAbsolutePath(IdManifestPath);
            Directory.CreateDirectory(Path.GetDirectoryName(absolute));
            File.WriteAllText(absolute, JsonUtility.ToJson(manifest, true), new UTF8Encoding(false));
            AssetDatabase.ImportAsset(IdManifestPath, ImportAssetOptions.ForceUpdate);
        }

        static List<ModelRecord> LoadModelRecords(List<string> sourcePaths, IdManifest manifest)
        {
            Dictionary<string, int> ids = manifest.assets.ToDictionary(
                record => NormalizePath(record.sourcePath), record => record.id,
                StringComparer.OrdinalIgnoreCase);
            List<ModelRecord> result = new List<ModelRecord>(sourcePaths.Count);

            for (int i = 0; i < sourcePaths.Count; i++)
            {
                string sourcePath = NormalizePath(sourcePaths[i]);
                string assetPath = GeneratedModelsRoot + "/" + sourcePath;
                GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(assetPath);
                if (prefab == null)
                {
                    Debug.LogWarning("[Neon City] Модель не импортирована как GameObject: " + assetPath);
                    continue;
                }

                string[] segments = sourcePath.Split('/');
                result.Add(new ModelRecord
                {
                    id = ids[sourcePath],
                    sourcePath = sourcePath,
                    packName = segments.Length > 0 ? segments[0] : "Unknown pack",
                    originalName = Path.GetFileName(sourcePath),
                    assetPath = assetPath,
                    prefab = prefab,
                    textureVariant = FindTextureVariant(sourcePath)
                });
            }

            result.Sort((a, b) => a.id.CompareTo(b.id));
            return result;
        }

        static TextureVariant FindTextureVariant(string sourcePath)
        {
            string baseTexture = null;
            string emissionTexture = null;
            string metallicTexture = null;
            string label = null;

            if (sourcePath.StartsWith("City_Street_Props_FREE_v2/", StringComparison.OrdinalIgnoreCase))
            {
                baseTexture = "City_Street_Props_FREE_v2/City_Street_Props_FREE_v2/Textures/T_DS_Palette.png";
                emissionTexture = "City_Street_Props_FREE_v2/City_Street_Props_FREE_v2/Textures/T_DS_Palette_E.png";
                label = "T_DS_Palette.png";
            }
            else if (sourcePath.StartsWith("Suburb_Street_Starter_FREE_v2/", StringComparison.OrdinalIgnoreCase))
            {
                baseTexture = "Suburb_Street_Starter_FREE_v2/Suburb_Street_Starter_FREE_v2/Textures/T_DS_Palette.png";
                emissionTexture = "Suburb_Street_Starter_FREE_v2/Suburb_Street_Starter_FREE_v2/Textures/T_DS_Palette_E.png";
                label = "T_DS_Palette.png";
            }
            else if (sourcePath.StartsWith("Free Shrubs Flowers and Mushrooms 3D Low Poly Pack/", StringComparison.OrdinalIgnoreCase))
            {
                baseTexture = "Free Shrubs Flowers and Mushrooms 3D Low Poly Pack/texture/Ekfs_bush_map.png";
                label = "Ekfs_bush_map.png";
            }
            else if (sourcePath.StartsWith("KSK_Alley_Sample_v1.0.2/", StringComparison.OrdinalIgnoreCase))
            {
                baseTexture = "KSK_Alley_Sample_v1.0.2/KSK_Alley_Sample_v1.0.2/textures/KSK_Palette.png";
                emissionTexture = "KSK_Alley_Sample_v1.0.2/KSK_Alley_Sample_v1.0.2/textures/KSK_Palette_E.png";
                metallicTexture = "KSK_Alley_Sample_v1.0.2/KSK_Alley_Sample_v1.0.2/textures/KSK_Palette_MR.png";
                label = "KSK_Palette.png";
            }
            else if (sourcePath.StartsWith("Store-Simulator-Lite-44-Models-All-Formats-v1.0.1/", StringComparison.OrdinalIgnoreCase))
            {
                baseTexture = "Store-Simulator-Lite-44-Models-All-Formats-v1.0.1/SSK_Atlas.png";
                label = "SSK_Atlas.png";
            }
            else if (sourcePath.StartsWith("LowPolyJapaneseTownBuildings_GLB_v1.2.1 (1)/", StringComparison.OrdinalIgnoreCase))
            {
                baseTexture = "LowPolyJapaneseTownBuildings_GLB_v1.2.1 (1)/LowPolyJapaneseTownBuildings/palette/palette32_tone.png";
                label = "palette32_tone.png";
            }

            if (string.IsNullOrEmpty(baseTexture) || string.IsNullOrEmpty(label))
                return null;

            string basePath = GeneratedModelsRoot + "/" + baseTexture;
            Texture2D baseMap = AssetDatabase.LoadAssetAtPath<Texture2D>(basePath);
            if (baseMap == null)
                return null;

            Texture2D emission = string.IsNullOrEmpty(emissionTexture) ? null :
                AssetDatabase.LoadAssetAtPath<Texture2D>(GeneratedModelsRoot + "/" + emissionTexture);
            Texture2D metallic = string.IsNullOrEmpty(metallicTexture) ? null :
                AssetDatabase.LoadAssetAtPath<Texture2D>(GeneratedModelsRoot + "/" + metallicTexture);

            return new TextureVariant
            {
                label = label,
                baseMap = baseMap,
                emissionMap = emission,
                metallicMap = metallic
            };
        }

        static void RebuildMaterialsFolder()
        {
            string absolute = ProjectAbsolutePath(GeneratedMaterialsRoot);
            Directory.CreateDirectory(absolute);

            // Keep each .meta file so material GUIDs remain stable between gallery rebuilds.
            string[] oldMaterials = Directory.GetFiles(absolute, "*.mat", SearchOption.AllDirectories);
            for (int i = 0; i < oldMaterials.Length; i++)
                File.Delete(oldMaterials[i]);

            AssetDatabase.Refresh();
        }

        static void BuildGalleryScene(Scene scene, List<ModelRecord> models)
        {
            RenderSettings.ambientMode = UnityEngine.Rendering.AmbientMode.Trilight;
            RenderSettings.ambientSkyColor = new Color(0.52f, 0.56f, 0.62f);
            RenderSettings.ambientEquatorColor = new Color(0.30f, 0.33f, 0.38f);
            RenderSettings.ambientGroundColor = new Color(0.12f, 0.14f, 0.17f);
            RenderSettings.fog = false;

            const float minimumRowWidth = 300f;
            const float horizontalClearance = 6f;
            const float rowClearance = 6f;
            const float packGap = 24f;
            const float boardMargin = 16f;

            GameObject root = new GameObject("ASSET GALLERY — PACK GRID");
            SceneManager.MoveGameObjectToScene(root, scene);

            Material floorMaterial = CreateSimpleMaterial(
                "Gallery_Floor", new Color(0.105f, 0.12f, 0.145f), false);
            Material markerMaterial = CreateSimpleMaterial(
                "Gallery_Pack_Marker", new Color(0.18f, 0.22f, 0.27f), false);
            Material signMaterial = CreateSimpleMaterial(
                "Gallery_Pack_Sign", new Color(0.075f, 0.095f, 0.12f), false);

            // Measure actual imported geometry before arranging it. The previous fixed
            // 14x14 m cells caused large buildings and multi-part props to overlap.
            Dictionary<int, ModelMetrics> metricsById = new Dictionary<int, ModelMetrics>();
            float widestAssetGroup = 0f;
            for (int i = 0; i < models.Count; i++)
            {
                ModelRecord model = models[i];
                ModelMetrics metrics = MeasureModel(model.prefab, scene);
                metricsById[model.id] = metrics;
                float width = metrics.valid ? Mathf.Max(0.65f, metrics.bounds.size.x) : 4f;
                int variantCount = 1;
                float groupWidth = width * variantCount + VariantGap * (variantCount - 1);
                widestAssetGroup = Mathf.Max(widestAssetGroup, groupWidth);
            }

            // Special review assets are pulled out of the dense pack rows. The two
            // requested houses get their own clearly named section.
            List<IGrouping<string, ModelRecord>> packs = models
                .GroupBy(GetGallerySection)
                .OrderBy(group => GetSectionOrder(group.Key))
                .ThenBy(group => group.Key, StringComparer.OrdinalIgnoreCase)
                .ToList();

            float boardWidth = Mathf.Max(minimumRowWidth, widestAssetGroup + horizontalClearance * 2f);
            float packZ = 0f;
            float globalTop = 0f;
            int built = 0;

            for (int packIndex = 0; packIndex < packs.Count; packIndex++)
            {
                IGrouping<string, ModelRecord> pack = packs[packIndex];
                List<ModelRecord> packModels = pack
                    .OrderBy(model => IsIdSortedSection(pack.Key) ? model.id : int.MaxValue)
                    .ThenBy(model => NormalizeGalleryModelName(model.originalName), StringComparer.OrdinalIgnoreCase)
                    .ThenBy(model => IsLodModel(model.originalName) ? 0 : 1)
                    .ThenBy(model => model.id)
                    .ToList();

                float sectionSpacing = 1f;
                float sectionHorizontalClearance = horizontalClearance * sectionSpacing;
                float sectionRowClearance = rowClearance * sectionSpacing;
                float sectionVariantGap = VariantGap * sectionSpacing;
                float packStartZ = packZ;
                float cursorX = 0f;
                float rowZ = packStartZ;
                float rowDepth = 0f;

                GameObject packRoot = new GameObject(
                    "SECTION " + (packIndex + 1).ToString("00") + " — " + pack.Key);
                packRoot.transform.SetParent(root.transform, false);

                GameObject sign = GameObject.CreatePrimitive(PrimitiveType.Cube);
                sign.name = "Section title board";
                sign.transform.SetParent(packRoot.transform, false);
                sign.transform.position = new Vector3(boardWidth * 0.5f, 3.2f, packStartZ - 5.5f);
                sign.transform.localScale = new Vector3(boardWidth - 2f, 6.4f, 0.45f);
                sign.GetComponent<Renderer>().sharedMaterial = signMaterial;
                Collider signCollider = sign.GetComponent<Collider>();
                if (signCollider != null) UnityEngine.Object.DestroyImmediate(signCollider);

                CreateText(packRoot.transform, pack.Key,
                    new Vector3(boardWidth * 0.5f, 3.2f, packStartZ - 5.2f),
                    0.30f, new Color(0.92f, 0.95f, 1f), 72);

                for (int i = 0; i < packModels.Count; i++)
                {
                    ModelRecord model = packModels[i];
                    ModelMetrics metrics = metricsById[model.id];
                    float modelWidth = metrics.valid ? Mathf.Max(0.65f, metrics.bounds.size.x) : 4f;
                    float modelDepth = metrics.valid ? Mathf.Max(0.65f, metrics.bounds.size.z) : 4f;
                    int variantCount = model.textureVariant != null ? 2 : 1;
                    float groupWidth = modelWidth * variantCount + sectionVariantGap * (variantCount - 1);

                    if (cursorX > 0f && cursorX + groupWidth > boardWidth - sectionHorizontalClearance)
                    {
                        cursorX = 0f;
                        rowZ += rowDepth + sectionRowClearance;
                        rowDepth = 0f;
                    }

                    float groupStartX = cursorX;
                    float cellCenterX = groupStartX + groupWidth * 0.5f;
                    float cellCenterZ = rowZ + modelDepth * 0.5f;

                    EditorUtility.DisplayProgressBar(
                        "Галерея ассетов",
                        "Секция " + (packIndex + 1) + "/" + packs.Count +
                        " — ID " + model.id + " — " + model.originalName,
                        0.38f + 0.55f * (built / (float)Mathf.Max(1, models.Count)));

                    GameObject itemRoot = new GameObject(
                        "ID " + model.id + " — " + Path.GetFileNameWithoutExtension(model.originalName));
                    itemRoot.transform.SetParent(packRoot.transform, false);

                    // Show exactly one model per ID. If the pack has a mapped palette,
                    // display that textured version instead of a separate white/original copy.
                    List<string> variantNames = new List<string>();
                    List<TextureVariant> textureVariants = new List<TextureVariant>();
                    if (model.textureVariant != null)
                    {
                        textureVariants.Add(model.textureVariant);
                        variantNames.Add("ТЕКСТУРА: " + model.textureVariant.label);
                    }
                    else
                    {
                        textureVariants.Add(null);
                        variantNames.Add("МАТЕРИАЛЫ ПАКА");
                    }

                    float itemTop = 0f;
                    float variantCursor = 0f;
                    float groupMinX = float.MaxValue;
                    float groupMaxX = float.MinValue;
                    Bounds firstBounds = new Bounds(Vector3.zero, Vector3.one);
                    bool hasFirstBounds = false;

                    for (int variantIndex = 0; variantIndex < variantNames.Count; variantIndex++)
                    {
                        GameObject instance = (GameObject)PrefabUtility.InstantiatePrefab(model.prefab, scene);
                        if (instance == null)
                        {
                            Debug.LogWarning("[Neon City] Не удалось создать экземпляр: " + model.assetPath);
                            continue;
                        }

                        instance.name = model.originalName +
                            (model.textureVariant != null ? " — " + textureVariants[variantIndex].label : " — материалы пака");
                        instance.transform.SetParent(itemRoot.transform, true);

                        Renderer[] renderers = instance.GetComponentsInChildren<Renderer>(true);
                        if (renderers.Length == 0)
                        {
                            Debug.LogWarning("[Neon City] Модель без Renderer: " + model.assetPath);
                            CreateText(itemRoot.transform, "NO RENDERER",
                                new Vector3(cellCenterX, 0.3f, cellCenterZ),
                                0.18f, Color.yellow, 56);
                            continue;
                        }

                        ModelBounds before = GetBounds(renderers);
                        if (!before.valid)
                            continue;

                        float variantOffset = variantCursor + modelWidth * 0.5f;
                        float targetX = groupStartX + variantOffset;
                        Vector3 correction = new Vector3(
                            targetX - before.bounds.center.x,
                            -before.bounds.min.y,
                            cellCenterZ - before.bounds.center.z);
                        instance.transform.position += correction;

                        ModelBounds after = GetBounds(instance.GetComponentsInChildren<Renderer>(true));
                        if (!after.valid)
                            continue;

                        TextureVariant textures = textureVariants[variantIndex];
                        AssignGalleryMaterials(instance, model.id, variantIndex, textures);

                        itemTop = Mathf.Max(itemTop, after.bounds.max.y);
                        groupMinX = Mathf.Min(groupMinX, after.bounds.min.x);
                        groupMaxX = Mathf.Max(groupMaxX, after.bounds.max.x);

                        if (!hasFirstBounds)
                        {
                            firstBounds = after.bounds;
                            hasFirstBounds = true;
                        }

                        CreateText(itemRoot.transform, variantNames[variantIndex],
                            new Vector3(after.bounds.center.x, 0.16f, after.bounds.max.z + 1.2f),
                            0.105f, new Color(0.76f, 0.84f, 0.93f), 48);

                        if (model.id == 19 || model.id == 20 || model.id == 62)
                            LogReviewAssetMaterials(model.id, instance);

                        variantCursor += modelWidth + sectionVariantGap;
                    }

                    if (hasFirstBounds)
                    {
                        float maxDimension = Mathf.Max(
                            firstBounds.size.x, firstBounds.size.y, firstBounds.size.z);
                        float idSize = Mathf.Clamp(maxDimension * 0.045f, 0.20f, 0.62f);
                        float groupCenterX = (groupMinX + groupMaxX) * 0.5f;

                        Color statusColor = GetAssetStatusColor(model.id);
                        CreateText(itemRoot.transform, "ID " + model.id,
                            new Vector3(groupCenterX, itemTop + Mathf.Max(1.0f, maxDimension * 0.18f),
                                firstBounds.center.z),
                            idSize, statusColor, 112);

                        string statusLabel = GetAssetStatusLabel(model.id);
                        if (!string.IsNullOrEmpty(statusLabel))
                        {
                            CreateText(itemRoot.transform, statusLabel,
                                new Vector3(groupCenterX, itemTop + Mathf.Max(0.35f, maxDimension * 0.18f) - 0.45f,
                                    firstBounds.center.z),
                                Mathf.Clamp(idSize * 0.34f, 0.09f, 0.20f), statusColor, 42);
                        }

                        string stats =
                            "RENDERERS " + metrics.rendererCount +
                            "  MESHES " + metrics.meshCount +
                            "\nVERTICES " + metrics.vertexCount.ToString("N0") +
                            "  TRIANGLES " + metrics.triangleCount.ToString("N0") +
                            "\nBOUNDS " + firstBounds.size.x.ToString("0.0") + " × " +                            firstBounds.size.y.ToString("0.0") + " × " +
                            firstBounds.size.z.ToString("0.0") + " m";
                        CreateText(itemRoot.transform, stats,
                            new Vector3(cellCenterX, 0.13f, cellCenterZ - modelDepth * 0.5f - 1.5f),
                            0.075f, new Color(0.73f, 0.82f, 0.91f), 34);

                        GameObject marker = GameObject.CreatePrimitive(PrimitiveType.Cube);
                        marker.name = "Measured asset footprint";
                        marker.transform.SetParent(itemRoot.transform, false);
                        marker.transform.position = new Vector3(cellCenterX, -0.08f, cellCenterZ);
                        marker.transform.localScale = new Vector3(
                            groupWidth + horizontalClearance,
                            0.10f,
                            modelDepth + rowClearance);
                        marker.GetComponent<Renderer>().sharedMaterial = markerMaterial;
                        Collider markerCollider = marker.GetComponent<Collider>();
                        if (markerCollider != null) UnityEngine.Object.DestroyImmediate(markerCollider);

                        globalTop = Mathf.Max(globalTop, itemTop + 3f);
                    }

                    cursorX += groupWidth + sectionHorizontalClearance;
                    rowDepth = Mathf.Max(rowDepth, modelDepth);
                    built++;
                }

                float packDepth = rowZ - packStartZ + rowDepth;
                packZ += Mathf.Max(1f, packDepth) + packGap;
            }

            float totalDepth = Mathf.Max(30f, packZ - packGap);
            float floorWidth = boardWidth + boardMargin * 2f;
            float floorDepth = totalDepth + boardMargin * 2f;

            GameObject floor = GameObject.CreatePrimitive(PrimitiveType.Cube);
            floor.name = "Gallery floor — editor reference only";
            floor.transform.SetParent(root.transform, false);
            floor.transform.position = new Vector3(boardWidth * 0.5f, -0.32f, totalDepth * 0.5f);
            floor.transform.localScale = new Vector3(floorWidth, 0.5f, floorDepth);
            floor.GetComponent<Renderer>().sharedMaterial = floorMaterial;
            Collider floorCollider = floor.GetComponent<Collider>();
            if (floorCollider != null) UnityEngine.Object.DestroyImmediate(floorCollider);

            GameObject lightObject = new GameObject("Gallery directional light");
            lightObject.transform.SetParent(root.transform, false);
            lightObject.transform.rotation = Quaternion.Euler(48f, -28f, 0f);
            Light directional = lightObject.AddComponent<Light>();
            directional.type = LightType.Directional;
            directional.intensity = 1.25f;
            directional.shadows = LightShadows.Soft;

            GameObject cameraObject = new GameObject("Gallery overview camera");
            cameraObject.transform.SetParent(root.transform, false);
            Camera camera = cameraObject.AddComponent<Camera>();
            camera.clearFlags = CameraClearFlags.SolidColor;
            camera.backgroundColor = new Color(0.075f, 0.09f, 0.115f);
            camera.orthographic = true;
            camera.orthographicSize = Mathf.Clamp(Mathf.Max(floorWidth, floorDepth) * 0.48f, 35f, 1200f);
            camera.farClipPlane = Mathf.Max(1500f, floorDepth * 2.5f);
            camera.nearClipPlane = 0.1f;
            Vector3 target = new Vector3(boardWidth * 0.5f, Mathf.Min(8f, globalTop * 0.25f), totalDepth * 0.5f);
            cameraObject.transform.position = target +
                new Vector3(0f, Mathf.Max(65f, floorDepth * 0.10f), -Mathf.Max(100f, floorDepth * 0.12f));
            cameraObject.transform.rotation = Quaternion.LookRotation(target - cameraObject.transform.position, Vector3.up);

            Selection.activeGameObject = root;
            SceneView sceneView = SceneView.lastActiveSceneView;
            if (sceneView != null)
            {
                sceneView.pivot = new Vector3(boardWidth * 0.5f, Mathf.Min(4f, globalTop * 0.15f), totalDepth * 0.5f);
                sceneView.rotation = Quaternion.Euler(24f, 0f, 0f);
                sceneView.size = Mathf.Clamp(Mathf.Max(floorWidth, floorDepth) * 0.55f, 50f, 1500f);
                sceneView.Repaint();
            }

            Debug.Log("[Neon City] Галерея размещена по " + packs.Count + " секциям: " +
                      built + " из " + models.Count + " моделей. Размер площадки: " +
                      floorWidth.ToString("0") + " x " + floorDepth.ToString("0") + " м. " +
                      "Положение рассчитано по реальным bounds; геометрия показана в статистике под каждым ID.");
        }

        static string GetGallerySection(ModelRecord model)
        {
            int id = model.id;

            if (id == 19) return "SPECIAL — ID 19 / EVERYTHING LIBRARY";
            if (id == 20) return "SPECIAL — ID 20 / ALL VEHICLES";
            if (id == 62) return "SPECIAL — ID 62 / KSK DEMO SCENE";
            if (id == 265) return "UNSORTED / REVIEW — ID 265 / JAPANESE TOWN SCENE";

            if ((id >= 21 && id <= 41) || (id >= 266 && id <= 272))
                return "CARS — МАШИНЫ";

            if ((id >= 72 && id <= 76) || (id >= 327 && id <= 329))
                return "ROADS — ДОРОГИ И ТРОТУАРЫ";

            if (IsBuildingAsset(id))
                return "BUILDINGS — ДОМА";

            if (IsYellowHouseAddition(id))
                return "HOUSE ADDITIONS — НА РАССМОТРЕНИИ";

            if (id >= 158 && id <= 264)
                return "REJECTED — ОТКЛОНЕНО";

            return "PACK — " + model.packName;
        }

        static bool IsYellowHouseAddition(int id)
        {
            return id == 168 || id == 169 || id == 208 ||
                   id == 220 || id == 221 || id == 252;
        }

        static bool IsBuildingAsset(int id)
        {
            return (id >= 158 && id <= 164) ||
                   (id >= 170 && id <= 184) ||
                   (id >= 187 && id <= 193) ||
                   (id >= 195 && id <= 207) ||
                   (id >= 209 && id <= 212) ||
                   (id >= 222 && id <= 236) ||
                   (id >= 244 && id <= 250) ||
                   (id >= 254 && id <= 264);
        }

        static bool IsRejectedHouseAddition(int id)
        {
            return id >= 158 && id <= 264 &&
                   !IsBuildingAsset(id) && !IsYellowHouseAddition(id);
        }

        static bool IsApprovedRoadAsset(int id)
        {
            return (id >= 72 && id <= 76) || (id >= 327 && id <= 329);
        }

        static bool IsRejectedSpecialAsset(int id)
        {
            return id == 20 || id == 265;
        }

        static Color GetAssetStatusColor(int id)
        {
            if (IsApprovedRoadAsset(id))
                return new Color(0.20f, 0.82f, 0.38f);
            if (IsYellowHouseAddition(id))
                return new Color(1f, 0.78f, 0.18f);
            if (IsRejectedHouseAddition(id) || IsRejectedSpecialAsset(id))
                return new Color(0.92f, 0.24f, 0.22f);
            return new Color(1f, 0.82f, 0.35f);
        }

        static string GetAssetStatusLabel(int id)
        {
            if (IsApprovedRoadAsset(id))
                return "УТВЕРЖДЁН";
            if (IsYellowHouseAddition(id))
                return "НА РАССМОТРЕНИИ";
            if (IsRejectedHouseAddition(id) || IsRejectedSpecialAsset(id))
                return "ОТКЛОНЁН";
            return null;
        }

        static bool IsIdSortedSection(string section)
        {
            return section.StartsWith("CARS —", StringComparison.Ordinal) ||
                   section.StartsWith("ROADS —", StringComparison.Ordinal) ||
                   section.StartsWith("BUILDINGS —", StringComparison.Ordinal) ||
                   section.StartsWith("HOUSE ADDITIONS —", StringComparison.Ordinal) ||
                   section.StartsWith("REJECTED —", StringComparison.Ordinal);
        }

        static int GetSectionOrder(string section)
        {
            if (section.StartsWith("BUILDINGS —", StringComparison.Ordinal)) return 0;
            if (section.StartsWith("HOUSE ADDITIONS —", StringComparison.Ordinal)) return 1;
            if (section.StartsWith("REJECTED —", StringComparison.Ordinal)) return 2;
            if (section.StartsWith("ROADS —", StringComparison.Ordinal)) return 3;
            if (section.StartsWith("CARS —", StringComparison.Ordinal)) return 3;
            if (section.StartsWith("SPECIAL — ID 19", StringComparison.Ordinal)) return 4;
            if (section.StartsWith("SPECIAL — ID 20", StringComparison.Ordinal)) return 5;
            if (section.StartsWith("SPECIAL — ID 62", StringComparison.Ordinal)) return 6;
            if (section.StartsWith("UNSORTED / REVIEW", StringComparison.Ordinal)) return 7;
            return 8;
        }

        static ModelMetrics MeasureModel(GameObject prefab, Scene scene)
        {
            ModelMetrics result = new ModelMetrics();
            if (prefab == null) return result;

            GameObject instance = (GameObject)PrefabUtility.InstantiatePrefab(prefab, scene);
            if (instance == null) return result;

            try
            {
                Renderer[] renderers = instance.GetComponentsInChildren<Renderer>(true);
                ModelBounds bounds = GetBounds(renderers);
                result.valid = bounds.valid;
                result.bounds = bounds.bounds;
                result.rendererCount = renderers.Length;

                HashSet<Mesh> uniqueMeshes = new HashSet<Mesh>();
                for (int i = 0; i < renderers.Length; i++)
                    result.materialCount += renderers[i].sharedMaterials != null
                        ? renderers[i].sharedMaterials.Length
                        : 0;

                MeshFilter[] filters = instance.GetComponentsInChildren<MeshFilter>(true);
                for (int i = 0; i < filters.Length; i++)
                    AddMeshMetrics(filters[i] != null ? filters[i].sharedMesh : null,
                        uniqueMeshes, ref result);

                SkinnedMeshRenderer[] skinned = instance.GetComponentsInChildren<SkinnedMeshRenderer>(true);
                for (int i = 0; i < skinned.Length; i++)
                    AddMeshMetrics(skinned[i] != null ? skinned[i].sharedMesh : null,
                        uniqueMeshes, ref result);
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(instance);
            }

            return result;
        }

        static void AddMeshMetrics(Mesh mesh, HashSet<Mesh> uniqueMeshes, ref ModelMetrics metrics)
        {
            if (mesh == null || !uniqueMeshes.Add(mesh)) return;
            metrics.meshCount++;
            metrics.vertexCount += mesh.vertexCount;
            for (int subMesh = 0; subMesh < mesh.subMeshCount; subMesh++)
                metrics.triangleCount += (long)(mesh.GetIndexCount(subMesh) / 3u);
        }

        static void LogReviewAssetMaterials(int id, GameObject instance)
        {
            Renderer[] renderers = instance.GetComponentsInChildren<Renderer>(true);
            for (int i = 0; i < renderers.Length; i++)
            {
                Material[] materials = renderers[i].sharedMaterials;
                if (materials == null) continue;
                for (int j = 0; j < materials.Length; j++)
                {
                    Material material = materials[j];
                    if (material == null)
                    {
                        Debug.LogWarning("[Neon City] ID " + id + " has a missing material at renderer " + i + ".");
                        continue;
                    }

                    Color color = GetColor(material, Color.white, "_BaseColor", "_Color");
                    Texture texture = GetTexture(material, "_BaseMap", "_MainTex", "_BaseColorMap");
                    Debug.Log("[Neon City] ID " + id + " material: " + material.name +
                              " | shader=" + (material.shader != null ? material.shader.name : "NULL") +
                              " | color=" + ColorUtility.ToHtmlStringRGBA(color) +
                              " | baseTexture=" + (texture != null ? texture.name : "NONE"));
                }
            }
        }

        static bool IsLodModel(string fileName)
        {
            string name = Path.GetFileNameWithoutExtension(fileName);
            return name.IndexOf("_LOD", StringComparison.OrdinalIgnoreCase) >= 0 ||
                   name.EndsWith("LOD", StringComparison.OrdinalIgnoreCase);
        }

        static string NormalizeGalleryModelName(string fileName)
        {
            string name = Path.GetFileNameWithoutExtension(fileName);
            int lodIndex = name.IndexOf("_LOD", StringComparison.OrdinalIgnoreCase);
            if (lodIndex >= 0)
                name = name.Substring(0, lodIndex);
            return name;
        }

        static void AssignGalleryMaterials(
            GameObject instance,
            int assetId,
            int variantIndex,
            TextureVariant textureVariant)
        {
            Renderer[] renderers = instance.GetComponentsInChildren<Renderer>(true);
            for (int rendererIndex = 0; rendererIndex < renderers.Length; rendererIndex++)
            {
                Material[] sourceMaterials = renderers[rendererIndex].sharedMaterials;
                Material[] resultMaterials = new Material[sourceMaterials.Length];

                for (int materialIndex = 0; materialIndex < sourceMaterials.Length; materialIndex++)
                {
                    Material source = sourceMaterials[materialIndex];
                    string variantSuffix = textureVariant != null ? "Texture" : "PackMaterials";
                    string path = GeneratedMaterialsRoot + "/ID_" + assetId + "_" + variantSuffix +
                                  "_R" + rendererIndex + "_M" + materialIndex + ".mat";

                    Material material = CreateDisplayMaterial(source, textureVariant);
                    material.name = "ID " + assetId + " " + variantSuffix + " R" +
                                    rendererIndex + " M" + materialIndex;
                    AssetDatabase.CreateAsset(material, path);
                    resultMaterials[materialIndex] = material;
                }

                renderers[rendererIndex].sharedMaterials = resultMaterials;
            }
        }

        static Material CreateDisplayMaterial(Material source, TextureVariant textureVariant)
        {
            Shader urpLit = Shader.Find("Universal Render Pipeline/Lit");
            Shader shader = urpLit != null ? urpLit :
                (source != null && source.shader != null ? source.shader : Shader.Find("Standard"));

            Material material = source != null ? new Material(source) : new Material(shader);
            if (shader != null && material.shader != shader)
                material.shader = shader;

            Texture baseTexture = GetTexture(source, "_BaseMap", "_MainTex", "_BaseColorMap");
            Color baseColor = GetColor(source, Color.white, "_BaseColor", "_Color");
            int sourceRenderQueue = source != null ? source.renderQueue : -1;
            bool sourceGlass = source != null &&
                source.name.IndexOf("glass", StringComparison.OrdinalIgnoreCase) >= 0;
            float sourceMode = source != null && source.HasProperty("_Mode")
                ? source.GetFloat("_Mode")
                : 0f;
            bool sourceAlphaClip = source != null && sourceMode > 0.5f && sourceMode < 1.5f;
            bool sourceTransparent = source != null &&
                (sourceRenderQueue >= 3000 ||
                 (source.HasProperty("_Surface") && source.GetFloat("_Surface") > 0.5f) ||
                 sourceMode >= 2f ||
                 sourceGlass ||
                 baseColor.a < 0.98f);
            Texture emissionTexture = GetTexture(source, "_EmissionMap");
            Color emissionColor = GetColor(source, Color.white, "_EmissionColor");
            Texture metallicTexture = GetTexture(source, "_MetallicGlossMap");
            Texture normalTexture = GetTexture(source, "_BumpMap", "_NormalMap");
            float metallic = GetFloat(source, 0f, "_Metallic");
            float smoothness = GetFloat(source, 0.35f, "_Smoothness", "_Glossiness");

            if (textureVariant != null && textureVariant.baseMap != null &&
                !sourceTransparent && !sourceGlass)
                baseTexture = textureVariant.baseMap;
            if (textureVariant != null && textureVariant.emissionMap != null &&
                !sourceTransparent && !sourceGlass)
                emissionTexture = textureVariant.emissionMap;
            if (textureVariant != null && textureVariant.metallicMap != null &&
                !sourceTransparent && !sourceGlass)
                metallicTexture = textureVariant.metallicMap;

            SetTexture(material, baseTexture, "_BaseMap", "_MainTex");
            SetColor(material, baseColor, "_BaseColor", "_Color");
            SetTexture(material, emissionTexture, "_EmissionMap");
            SetColor(material, emissionColor, "_EmissionColor");
            SetTexture(material, metallicTexture, "_MetallicGlossMap");
            SetTexture(material, normalTexture, "_BumpMap");
            SetFloat(material, metallic, "_Metallic");
            SetFloat(material, smoothness, "_Smoothness");
            if (sourceTransparent)
            {
                if (material.HasProperty("_Surface")) material.SetFloat("_Surface", 1f);
                if (material.HasProperty("_ZWrite")) material.SetFloat("_ZWrite", 0f);
                material.SetOverrideTag("RenderType", "Transparent");
                material.renderQueue = 3000;
                material.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
            }
            else
            {
                if (sourceAlphaClip && material.HasProperty("_AlphaClip"))
                {
                    material.SetFloat("_AlphaClip", 1f);
                    material.EnableKeyword("_ALPHATEST_ON");
                }

                if (source != null && sourceRenderQueue >= 0)
                    material.renderQueue = sourceRenderQueue;
            }

            material.enableInstancing = true;

            if (emissionTexture != null && material.HasProperty("_EmissionMap"))
                material.EnableKeyword("_EMISSION");
            if (metallicTexture != null && material.HasProperty("_MetallicGlossMap"))
                material.EnableKeyword("_METALLICSPECGLOSSMAP");
            if (normalTexture != null && material.HasProperty("_BumpMap"))
                material.EnableKeyword("_NORMALMAP");

            return material;
        }

        static Texture GetTexture(Material material, params string[] properties)
        {
            if (material == null) return null;
            for (int i = 0; i < properties.Length; i++)
                if (material.HasProperty(properties[i]))
                {
                    Texture value = material.GetTexture(properties[i]);
                    if (value != null) return value;
                }
            return null;
        }

        static Color GetColor(Material material, Color fallback, params string[] properties)
        {
            if (material == null) return fallback;
            for (int i = 0; i < properties.Length; i++)
                if (material.HasProperty(properties[i]))
                    return material.GetColor(properties[i]);
            return fallback;
        }

        static float GetFloat(Material material, float fallback, params string[] properties)
        {
            if (material == null) return fallback;
            for (int i = 0; i < properties.Length; i++)
                if (material.HasProperty(properties[i]))
                    return material.GetFloat(properties[i]);
            return fallback;
        }

        static void SetTexture(Material material, Texture texture, params string[] properties)
        {
            if (material == null || texture == null) return;
            for (int i = 0; i < properties.Length; i++)
                if (material.HasProperty(properties[i]))
                    material.SetTexture(properties[i], texture);
        }

        static void SetColor(Material material, Color color, params string[] properties)
        {
            if (material == null) return;
            for (int i = 0; i < properties.Length; i++)
                if (material.HasProperty(properties[i]))
                    material.SetColor(properties[i], color);
        }

        static void SetFloat(Material material, float value, params string[] properties)
        {
            if (material == null) return;
            for (int i = 0; i < properties.Length; i++)
                if (material.HasProperty(properties[i]))
                    material.SetFloat(properties[i], value);
        }

        static ModelBounds GetBounds(Renderer[] renderers)
        {
            ModelBounds result = new ModelBounds { valid = false };
            if (renderers == null) return result;

            for (int i = 0; i < renderers.Length; i++)
            {
                Renderer renderer = renderers[i];
                if (renderer == null || !renderer.enabled) continue;
                if (!result.valid)
                {
                    result.bounds = renderer.bounds;
                    result.valid = true;
                }
                else
                {
                    result.bounds.Encapsulate(renderer.bounds);
                }
            }
            return result;
        }

        static void CreateText(
            Transform parent,
            string text,
            Vector3 position,
            float characterSize,
            Color color,
            int fontSize)
        {
            GameObject label = new GameObject("Label — " + text);
            label.transform.SetParent(parent, false);
            label.transform.position = position;
            label.transform.rotation = Quaternion.Euler(0f, 180f, 0f);

            TextMesh mesh = label.AddComponent<TextMesh>();
            mesh.text = text;
            mesh.anchor = TextAnchor.MiddleCenter;
            mesh.alignment = TextAlignment.Center;
            mesh.fontSize = fontSize;
            mesh.characterSize = Mathf.Max(0.055f, characterSize);
            mesh.color = color;
            mesh.richText = false;
            mesh.font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            mesh.fontStyle = FontStyle.Bold;

            MeshRenderer renderer = label.GetComponent<MeshRenderer>();
            if (renderer != null)
            {
                renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                renderer.receiveShadows = false;
            }
        }

        static Material CreateSimpleMaterial(string name, Color color, bool emission)
        {
            string path = GeneratedMaterialsRoot + "/" + name + ".mat";
            Material material = new Material(Shader.Find("Universal Render Pipeline/Lit") ??
                                             Shader.Find("Standard"));
            material.name = name;
            if (material.HasProperty("_BaseColor")) material.SetColor("_BaseColor", color);
            if (material.HasProperty("_Color")) material.SetColor("_Color", color);
            if (emission && material.HasProperty("_EmissionColor"))
            {
                material.SetColor("_EmissionColor", color);
                material.EnableKeyword("_EMISSION");
            }
            AssetDatabase.CreateAsset(material, path);
            return material;
        }

        static string ProjectAbsolutePath(string assetPath)
        {
            return Path.Combine(
                Directory.GetParent(Application.dataPath).FullName,
                assetPath.Replace('/', Path.DirectorySeparatorChar));
        }

        static string NormalizePath(string path)
        {
            return (path ?? string.Empty).Replace('\\', '/').TrimStart('/');
        }
    }
}