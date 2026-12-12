using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using UnityEngine;
using UnityEngine.Rendering;
using Unity.Profiling;
using static NeonCity.WorldMath;
using Object = UnityEngine.Object;

namespace NeonCity
{
    /// <summary>
    /// Создаёт сетку дорог/поверхностей, невидимую коллизию и инстансы импортированных моделей.
    /// Визуальные здания, деревья и пропсы не имеют процедурного box fallback.
    /// </summary>
    public sealed class ChunkBuilder
    {
        sealed class Layer
        {
            public MeshBuilder mb;
            public Material mat;
        }

        sealed class PrefabBatchPart
        {
            public readonly List<CombineInstance> instances = new List<CombineInstance>();
            public int vertexCount;
        }

        sealed class PrefabBatchTemplateEntry
        {
            public Mesh mesh;
            public Material[] materials;
            public Matrix4x4 meshToPrefab;
        }

        sealed class PrefabBatchTemplate
        {
            public bool canBatch;
            public PrefabBatchTemplateEntry[] entries;
        }

        static readonly ProfilerMarker BuildBuildingMarker =
            new ProfilerMarker("GBC.ChunkBuilder.BuildBuilding");
        static readonly ProfilerMarker BuildPrefabBatchesMarker =
            new ProfilerMarker("GBC.ChunkBuilder.BuildPrefabBatches");

        readonly WorldConfig cfg;
        Dictionary<string, Layer> layers;
        Dictionary<Material, Dictionary<Vector2Int, List<PrefabBatchPart>>> prefabBatches;
        static readonly Dictionary<GameObject, PrefabBatchTemplate> SharedPrefabBatchTemplates =
            new Dictionary<GameObject, PrefabBatchTemplate>();
        Transform root;
        MeshBuilder buildingCollider;
        static readonly Dictionary<GameObject, Bounds> PrefabBoundsCache =
            new Dictionary<GameObject, Bounds>();
        static readonly HashSet<string> MissingPrefabWarnings =
            new HashSet<string>(StringComparer.Ordinal);

        public ChunkBuilder(WorldConfig config) { cfg = config; }

        Layer L(string key, Func<Material> material)
        {
            if (!layers.TryGetValue(key, out var layer))
            {
                layer = new Layer
                {
                    mb = new MeshBuilder { UvScale = cfg.uvScale },
                    mat = material()
                };
                layers[key] = layer;
            }
            return layer;
        }

        Layer Surf(SurfaceKind kind) => L("surf_" + kind, () => cfg.Surface(kind));

        Layer Surf(SurfaceKind kind, DistrictType district)
        {
            return cfg.HasSurfaceOverride(kind, district)
                ? L("surf_" + kind + "_" + district, () => cfg.Surface(kind, district))
                : Surf(kind);
        }

        static void Flat(MeshBuilder mb, float x0, float z0, float x1, float z1, float yOffset)
        {
            Vector3 a = new Vector3(x0, Ground(x0, z0) + yOffset, z0);
            Vector3 b = new Vector3(x1, Ground(x1, z0) + yOffset, z0);
            Vector3 c = new Vector3(x1, Ground(x1, z1) + yOffset, z1);
            Vector3 d = new Vector3(x0, Ground(x0, z1) + yOffset, z1);
            mb.Quad(a, b, c, d, Vector3.up);
        }

        public IEnumerator Build(ChunkData data, ChunkView view)
        {
            layers = new Dictionary<string, Layer>();
            prefabBatches = new Dictionary<Material, Dictionary<Vector2Int, List<PrefabBatchPart>>>();
            buildingCollider = new MeshBuilder();
            root = view.transform;
            view.data = data;

            // Persist compact district gameplay metadata into the baked prefab.
            // Runtime can resolve a location's district without keeping editor data
            // or reconstructing the procedural layout.
            var districtBlocks = new BlockData[data.blocks.Count];
            for (int i = 0; i < data.blocks.Count; i++)
            {
                BlockData source = data.blocks[i];
                districtBlocks[i] = new BlockData
                {
                    rect = source.rect,
                    forest = source.forest,
                    density = source.density,
                    district = source.district
                };
            }
            view.districtBlocks = districtBlocks;

            float x0 = data.cx * CH;
            float z0 = data.cz * CH;
            float x1 = x0 + CH;
            float z1 = z0 + CH;

            // 1. Рельеф. Сетка привязана к мировым координатам — границы чанков совпадают.
            Surf(SurfaceKind.Terrain).mb.GridGround(x0, z0, x1, z1, 4f, 0f);
            yield return null;

            // 2. Дороги и разметка.
            foreach (var road in data.roads)
            {
                BuildRoad(road);
                yield return null;
            }

            // 3. Тротуары кварталов и поверхности участков.
            foreach (var block in data.blocks)
                BuildBlockPerimeter(block);
            yield return null;

            foreach (var lot in data.lots)
            {
                int surface = LotSurface(lot.type);
                if (surface >= 0)
                {
                    Surf((SurfaceKind)surface, lot.district).mb.GridGroundOutsideRoads(
                        lot.rect.x, lot.rect.z, lot.rect.Right, lot.rect.Top, 1f, 0.07f);
                }

                if (lot.type == LotType.Parking)
                    BuildParkingMarkings(lot.rect);
            }
            yield return null;

            // 4. Полноценные импортированные модели зданий.
            int count = 0;
            foreach (var building in data.buildings)
            {
                using (BuildBuildingMarker.Auto())
                    BuildBuilding(building);
                if (++count % 4 == 0) yield return null;
            }

            // 5. Деревья и городские объекты.
            count = 0;
            foreach (var tree in data.trees)
            {
                BuildTree(tree);
                if (++count % 40 == 0) yield return null;
            }

            count = 0;
            foreach (var prop in data.props)
            {
                BuildProp(prop);
                if (++count % 40 == 0) yield return null;
            }

            // 6. Один меш на слой/материал. Все вершины хранятся в мировых координатах.
            foreach (var pair in layers)
            {
                if (pair.Value.mb.VertexCount == 0) continue;

                Mesh mesh = pair.Value.mb.ToMesh(pair.Key);
                view.meshes.Add(mesh);

                var go = new GameObject(pair.Key);
                go.transform.SetParent(root, false);
                go.isStatic = true;
                go.AddComponent<MeshFilter>().sharedMesh = mesh;
                go.AddComponent<MeshRenderer>().sharedMaterial = pair.Value.mat;

                if (pair.Key == "surf_Terrain" && cfg.terrainCollider)
                    go.AddComponent<MeshCollider>().sharedMesh = mesh;

                yield return null;
            }

            if (buildingCollider.VertexCount > 0)
            {
                Mesh collisionMesh = buildingCollider.ToMesh("building_collision");
                view.meshes.Add(collisionMesh);

                GameObject collisionObject = new GameObject("collision_buildings");
                collisionObject.transform.SetParent(root, false);
                collisionObject.AddComponent<MeshCollider>().sharedMesh = collisionMesh;
            }

            using (BuildPrefabBatchesMarker.Auto())
                BuildPrefabBatches(view);
            layers = null;
            prefabBatches = null;
            buildingCollider = null;
        }

        static int LotSurface(LotType type)
        {
            switch (type)
            {
                case LotType.House: return (int)SurfaceKind.House;
                case LotType.Park: return (int)SurfaceKind.Park;
                case LotType.Meadow: return (int)SurfaceKind.Meadow;
                case LotType.Forest: return (int)SurfaceKind.Forest;
                case LotType.Plaza: return (int)SurfaceKind.Plaza;
                case LotType.Parking: return (int)SurfaceKind.Parking;
                case LotType.Industrial: return (int)SurfaceKind.Industrial;
                case LotType.Shop: return (int)SurfaceKind.Shop;
                default: return -1;
            }
        }

        void BuildBlockPerimeter(BlockData block)
        {
            // Lots begin 3.2 m inside the block. Keep sidewalks/forest margins in
            // that perimeter only; the old full-block quad sat underneath every lot,
            // causing concrete/grass overlap and z-fighting under buildings.
            float inset = Mathf.Min(3.2f, Mathf.Min(block.rect.w, block.rect.d) * 0.25f);
            if (inset <= 0.1f)
                return;

            MeshBuilder surface = Surf(
                block.forest ? SurfaceKind.Forest : SurfaceKind.Sidewalk,
                block.district).mb;

            void Add(float x0, float z0, float x1, float z1)
            {
                if (x1 - x0 > 0.1f && z1 - z0 > 0.1f)
                    surface.GridGroundOutsideRoads(x0, z0, x1, z1, 2f, 0.07f);
            }

            Add(block.rect.x, block.rect.z, block.rect.Right, block.rect.z + inset);
            Add(block.rect.x, block.rect.Top - inset, block.rect.Right, block.rect.Top);
            Add(block.rect.x, block.rect.z + inset, block.rect.x + inset, block.rect.Top - inset);
            Add(block.rect.Right - inset, block.rect.z + inset, block.rect.Right, block.rect.Top - inset);
        }

        void BuildParkingMarkings(RectF lot)
        {
            MeshBuilder markings = Surf(SurfaceKind.MarkingWhite).mb;
            const float lineWidth = 0.12f;
            const float groundOffset = 0.12f;

            if (lot.w >= lot.d)
            {
                float[] rows = lot.d > 14f
                    ? new[] { lot.z + 1.6f, lot.Top - 5.2f }
                    : new[] { lot.z + Mathf.Max(0f, (lot.d - 3.6f) * 0.5f) };

                foreach (float rowZ in rows)
                {
                    float startZ = rowZ + 0.15f;
                    float endZ = rowZ + 3.45f;
                    for (float x = lot.x + 0.05f; x < lot.Right - 0.05f; x += 2.6f)
                        Flat(markings, x, startZ, x + lineWidth, endZ, groundOffset);

                    Flat(markings, lot.x + 0.05f, startZ, lot.Right - 0.05f, startZ + lineWidth, groundOffset);
                    Flat(markings, lot.x + 0.05f, endZ - lineWidth, lot.Right - 0.05f, endZ, groundOffset);
                }
            }
            else
            {
                float[] columns = lot.w > 14f
                    ? new[] { lot.x + 1.6f, lot.Right - 5.2f }
                    : new[] { lot.x + Mathf.Max(0f, (lot.w - 3.6f) * 0.5f) };

                foreach (float columnX in columns)
                {
                    float startX = columnX + 0.15f;
                    float endX = columnX + 3.45f;
                    for (float z = lot.z + 0.05f; z < lot.Top - 0.05f; z += 2.6f)
                        Flat(markings, startX, z, endX, z + lineWidth, groundOffset);

                    Flat(markings, startX, lot.z + 0.05f, startX + lineWidth, lot.Top - 0.05f, groundOffset);
                    Flat(markings, endX - lineWidth, lot.z + 0.05f, endX, lot.Top - 0.05f, groundOffset);
                }
            }
        }

        // ---------------------------------------------------------------- roads

        void BuildRoad(RoadLine roadLine)
        {
            RoadClass roadClass = roadLine.roadClass;
            MeshBuilder road = L(
                "road_" + roadClass,
                () => cfg.RoadSurface(roadClass)).mb;
            MeshBuilder yellow = Surf(SurfaceKind.Marking).mb;
            MeshBuilder white = Surf(SurfaceKind.MarkingWhite).mb;

            float p0 = roadLine.pos - roadLine.halfW;
            float p1 = roadLine.pos + roadLine.halfW;

            if (roadLine.alongZ)
                road.GridGround(p0, roadLine.from, p1, roadLine.to, 2f, 0.06f);
            else
                road.GridGround(roadLine.from, p0, roadLine.to, p1, 2f, 0.06f);


            for (float p = roadLine.from; p < roadLine.to; p += 4f)
            {
                float middle = p + 1f;

                // Разметка не заходит в зону перекрёстков.
                if (roadLine.alongZ)
                {
                    int j = NearZ(middle);
                    if (Mathf.Abs(middle - LnZ(j)) < Rw(j) + 1.6f) continue;
                }
                else
                {
                    int i = NearX(middle);
                    if (Mathf.Abs(middle - LnX(i)) < Rw(i) + 1.6f) continue;
                }

                if (roadClass == RoadClass.Highway)
                {
                    Line(yellow, roadLine, -0.4f, 0.2f, p, 4f);
                    Line(yellow, roadLine, 0.2f, 0.2f, p, 4f);
                }
                else
                {
                    Line(yellow, roadLine, -0.2f, 0.4f, p, 2f);
                }

                if (roadClass == RoadClass.Highway)
                {
                    // Highways: lane separators and outer carriageway edges.
                    foreach (float offset in new[] { -4f, 4f, -(roadLine.halfW - 0.8f), roadLine.halfW - 0.8f })
                        Line(white, roadLine, offset - 0.1f, 0.2f, p, 2f);
                }
                else if (roadClass == RoadClass.Avenue)
                {
                    // Avenues: continuous visual edge definition without highway lane splits.
                    float edge = roadLine.halfW - 0.8f;
                    Line(white, roadLine, -edge - 0.1f, 0.2f, p, 2f);
                    Line(white, roadLine, edge - 0.1f, 0.2f, p, 2f);
                }
            }

            BuildCrosswalks(white, roadLine);
        }

        void BuildCrosswalks(MeshBuilder markings, RoadLine roadLine)
        {
            // Highways do not receive pedestrian crossings. The crossing road must
            // also be local/arterial, otherwise the junction remains grade-separated
            // in appearance and pedestrians are not routed across it.
            if (roadLine.roadClass == RoadClass.Highway) return;

            int first = Mathf.FloorToInt(roadLine.from / S) - 1;
            int last = Mathf.CeilToInt(roadLine.to / S) + 1;
            float acrossStart = roadLine.pos - roadLine.halfW + 0.7f;
            float acrossEnd = roadLine.pos + roadLine.halfW - 0.7f;

            for (int index = first; index <= last; index++)
            {
                float intersection = roadLine.alongZ ? LnZ(index) : LnX(index);

                // One segment owns each intersection. It may draw the full crossing
                // past a chunk edge, avoiding a seam or a missing half-crosswalk.
                if (intersection < roadLine.from - 0.1f ||
                    intersection >= roadLine.to - 0.1f ||
                    IsHw(index))
                    continue;

                float approachOffset = Rw(index) + 2f;

                for (int side = -1; side <= 1; side += 2)
                {
                    float center = intersection + side * approachOffset;
                    for (int stripe = 0; stripe < 6; stripe++)
                    {
                        float stripeCenter = center + (stripe - 2.5f) * 0.48f;

                        if (roadLine.alongZ)
                            Flat(markings, acrossStart, stripeCenter - 0.14f,
                                acrossEnd, stripeCenter + 0.14f, 0.12f);
                        else
                            Flat(markings, stripeCenter - 0.14f, acrossStart,
                                stripeCenter + 0.14f, acrossEnd, 0.12f);
                    }

                    // Stop bar sits one car-length before the zebra crossing.
                    float stopLine = center + side * 2.1f;
                    if (roadLine.alongZ)
                        Flat(markings, acrossStart, stopLine - 0.12f,
                            acrossEnd, stopLine + 0.12f, 0.12f);
                    else
                        Flat(markings, stopLine - 0.12f, acrossStart,
                            stopLine + 0.12f, acrossEnd, 0.12f);
                }
            }
        }

        static void Line(MeshBuilder mb, RoadLine road, float offset, float width, float start, float length)
        {
            if (road.alongZ)
                Flat(mb, road.pos + offset, start, road.pos + offset + width, start + length, 0.12f);
            else
                Flat(mb, start, road.pos + offset, start + length, road.pos + offset + width, 0.12f);
        }

        // ---------------------------------------------------------------- buildings

        GameObject Spawn(GameObject prefab, Vector3 position, float yaw, Vector3 scale, Transform parent)
        {
            if (TryBatchPrefab(prefab, position, yaw, scale))
                return null;

            GameObject instance = Object.Instantiate(
                prefab, position, Quaternion.Euler(0f, yaw, 0f), parent);
            instance.transform.localScale = scale;
            return instance;
        }

        bool TryBatchPrefab(GameObject prefab, Vector3 position, float yaw, Vector3 scale)
        {
            if (prefab == null || prefabBatches == null)
                return false;

            PrefabBatchTemplate template = GetPrefabBatchTemplate(prefab);
            if (template == null || !template.canBatch || template.entries == null)
                return false;

            Vector3 localPosition = root.InverseTransformPoint(position);
            Vector2Int sector = new Vector2Int(
                Mathf.FloorToInt(localPosition.x / S),
                Mathf.FloorToInt(localPosition.z / S));
            Vector3 sectorOrigin = new Vector3(sector.x * S, 0f, sector.y * S);

            Matrix4x4 prefabToSector =
                Matrix4x4.Translate(-sectorOrigin) *
                root.worldToLocalMatrix *
                Matrix4x4.TRS(position, Quaternion.Euler(0f, yaw, 0f), scale);

            for (int i = 0; i < template.entries.Length; i++)
            {
                PrefabBatchTemplateEntry entry = template.entries[i];
                Matrix4x4 relativeTransform = prefabToSector * entry.meshToPrefab;

                for (int subMesh = 0; subMesh < entry.mesh.subMeshCount; subMesh++)
                {
                    Material material = entry.materials[subMesh];
                    if (!prefabBatches.TryGetValue(
                            material,
                            out Dictionary<Vector2Int, List<PrefabBatchPart>> sectorBatches))
                    {
                        sectorBatches = new Dictionary<Vector2Int, List<PrefabBatchPart>>();
                        prefabBatches.Add(material, sectorBatches);
                    }

                    if (!sectorBatches.TryGetValue(sector, out List<PrefabBatchPart> parts))
                    {
                        parts = new List<PrefabBatchPart>();
                        sectorBatches.Add(sector, parts);
                    }

                    PrefabBatchPart part = parts.Count > 0 ? parts[parts.Count - 1] : null;
                    if (part == null || part.vertexCount + entry.mesh.vertexCount > 60000)
                    {
                        part = new PrefabBatchPart();
                        parts.Add(part);
                    }

                    part.instances.Add(new CombineInstance
                    {
                        mesh = entry.mesh,
                        subMeshIndex = subMesh,
                        transform = relativeTransform
                    });
                    part.vertexCount += entry.mesh.vertexCount;
                }
            }

            return true;
        }

        public static void ClearPrefabBatchTemplateCache()
        {
            SharedPrefabBatchTemplates.Clear();
        }

        PrefabBatchTemplate GetPrefabBatchTemplate(GameObject prefab)
        {
            if (SharedPrefabBatchTemplates.TryGetValue(prefab, out PrefabBatchTemplate cached))
                return cached;

            var template = new PrefabBatchTemplate();
            SharedPrefabBatchTemplates.Add(prefab, template);

            if (prefab.GetComponentInChildren<MonoBehaviour>(true) != null ||
                prefab.GetComponentInChildren<Collider>(true) != null ||
                prefab.GetComponentInChildren<LODGroup>(true) != null ||
                prefab.GetComponentInChildren<Animator>(true) != null ||
                prefab.GetComponentInChildren<Animation>(true) != null ||
                prefab.GetComponentInChildren<ParticleSystem>(true) != null ||
                prefab.GetComponentInChildren<Light>(true) != null ||
                prefab.GetComponentInChildren<AudioSource>(true) != null)
                return template;

            Renderer[] renderers = prefab.GetComponentsInChildren<Renderer>(true);
            if (renderers.Length == 0)
                return template;

            var entries = new List<PrefabBatchTemplateEntry>(renderers.Length);
            Matrix4x4 prefabWorldToLocal = prefab.transform.worldToLocalMatrix;

            for (int i = 0; i < renderers.Length; i++)
            {
                Renderer renderer = renderers[i];
                MeshRenderer meshRenderer = renderer as MeshRenderer;
                if (meshRenderer == null ||
                    !renderer.enabled ||
                    !renderer.gameObject.activeInHierarchy ||
                    renderer.lightmapIndex >= 0 ||
                    renderer.realtimeLightmapIndex >= 0 ||
                    renderer.HasPropertyBlock() ||
                    renderer.shadowCastingMode != ShadowCastingMode.On ||
                    !renderer.receiveShadows ||
                    renderer.lightProbeUsage != LightProbeUsage.BlendProbes ||
                    renderer.reflectionProbeUsage != ReflectionProbeUsage.BlendProbes ||
                    renderer.motionVectorGenerationMode != MotionVectorGenerationMode.Object ||
                    renderer.renderingLayerMask != 1 ||
                    renderer.probeAnchor != null ||
                    renderer.lightProbeProxyVolumeOverride != null ||
                    renderer.forceRenderingOff ||
                    renderer.rendererPriority != 0 ||
                    renderer.sortingLayerID != 0 ||
                    renderer.sortingOrder != 0 ||
                    renderer.gameObject.layer != 0 ||
                    meshRenderer.additionalVertexStreams != null)
                    return template;

                MeshFilter filter = renderer.GetComponent<MeshFilter>();
                Mesh mesh = filter != null ? filter.sharedMesh : null;
                Material[] materials = renderer.sharedMaterials;
                if (mesh == null || !mesh.isReadable || mesh.vertexCount == 0 ||
                    mesh.vertexCount > 60000 || materials == null ||
                    materials.Length < mesh.subMeshCount)
                    return template;

                for (int subMesh = 0; subMesh < mesh.subMeshCount; subMesh++)
                    if (materials[subMesh] == null)
                        return template;

                entries.Add(new PrefabBatchTemplateEntry
                {
                    mesh = mesh,
                    materials = materials,
                    meshToPrefab = prefabWorldToLocal * filter.transform.localToWorldMatrix
                });
            }

            template.entries = entries.ToArray();
            template.canBatch = template.entries.Length > 0;
            return template;
        }

        void BuildPrefabBatches(ChunkView view)
        {
            if (prefabBatches == null || prefabBatches.Count == 0)
                return;

            foreach (KeyValuePair<Material, Dictionary<Vector2Int, List<PrefabBatchPart>>> materialEntry
                     in prefabBatches)
            {
                foreach (KeyValuePair<Vector2Int, List<PrefabBatchPart>> sectorEntry
                         in materialEntry.Value)
                {
                    Vector3 sectorOrigin = new Vector3(
                        sectorEntry.Key.x * S,
                        0f,
                        sectorEntry.Key.y * S);

                    List<PrefabBatchPart> parts = sectorEntry.Value;
                    for (int i = 0; i < parts.Count; i++)
                    {
                        PrefabBatchPart part = parts[i];
                        if (part.instances.Count == 0)
                            continue;

                        string meshName = "prefab_batch_" +
                            SafeMeshName(materialEntry.Key.name) + "_" +
                            sectorEntry.Key.x + "_" + sectorEntry.Key.y + "_" + i;
                        Mesh mesh = new Mesh
                        {
                            name = meshName,
                            indexFormat = IndexFormat.UInt16
                        };
                        mesh.CombineMeshes(part.instances.ToArray(), true, true, false);
                        mesh.RecalculateBounds();

                        if (mesh.vertexCount == 0)
                        {
                            Object.Destroy(mesh);
                            continue;
                        }

                        view.meshes.Add(mesh);
                        GameObject batch = new GameObject(mesh.name);
                        batch.transform.SetParent(root, false);
                        batch.transform.localPosition = sectorOrigin;
                        // Keep sector batches out of Unity Static Batching. They are
                        // already combined and must retain independent spatial culling.
                        batch.AddComponent<MeshFilter>().sharedMesh = mesh;
                        batch.AddComponent<MeshRenderer>().sharedMaterial = materialEntry.Key;
                    }
                }
            }
        }

        static string SafeMeshName(string value)
        {
            if (string.IsNullOrEmpty(value)) return "material";
            foreach (char invalid in Path.GetInvalidFileNameChars())
                value = value.Replace(invalid, '_');
            return value;
        }

        static readonly float[] SideYaw = { 180f, 0f, 270f, 90f };

        static Bounds GetPrefabLocalBounds(GameObject prefab)
        {
            if (PrefabBoundsCache.TryGetValue(prefab, out Bounds cached))
                return cached;

            Renderer[] renderers = prefab.GetComponentsInChildren<Renderer>(true);
            Matrix4x4 worldToRoot = prefab.transform.worldToLocalMatrix;
            Bounds bounds = new Bounds(Vector3.zero, Vector3.zero);
            bool hasBounds = false;

            for (int rendererIndex = 0; rendererIndex < renderers.Length; rendererIndex++)
            {
                Bounds rendererBounds = renderers[rendererIndex].bounds;
                Vector3 min = rendererBounds.min;
                Vector3 max = rendererBounds.max;

                for (int corner = 0; corner < 8; corner++)
                {
                    Vector3 worldCorner = new Vector3(
                        (corner & 1) == 0 ? min.x : max.x,
                        (corner & 2) == 0 ? min.y : max.y,
                        (corner & 4) == 0 ? min.z : max.z);
                    Vector3 localCorner = worldToRoot.MultiplyPoint3x4(worldCorner);

                    if (hasBounds)
                        bounds.Encapsulate(localCorner);
                    else
                    {
                        bounds = new Bounds(localCorner, Vector3.zero);
                        hasBounds = true;
                    }
                }
            }

            if (!hasBounds || bounds.size.x <= 0.001f ||
                bounds.size.y <= 0.001f || bounds.size.z <= 0.001f)
                bounds = new Bounds(Vector3.zero, Vector3.one);

            PrefabBoundsCache[prefab] = bounds;
            return bounds;
        }

        static void WarnMissingPrefab(string key, string message)
        {
            if (MissingPrefabWarnings.Add(key))
                Debug.LogWarning("[NeonCity] " + message);
        }

        sealed class BuildingCandidate
        {
            public GameObject prefab;
            public Bounds bounds;
            public float yaw;
            public float score;
            public string family;
        }

        static string BuildingFamily(string prefabName)
        {
            if (string.IsNullOrEmpty(prefabName) || prefabName.Length < 3)
                return prefabName;

            int suffix = prefabName.Length - 2;
            char variant = char.ToLowerInvariant(prefabName[prefabName.Length - 1]);
            if (prefabName[suffix] == '_' && variant >= 'b' && variant <= 'z')
                return prefabName.Substring(0, suffix);
            return prefabName;
        }

        static int AuthoredFloorCount(GameObject prefab, float height)
        {
            string name = prefab != null ? prefab.name : string.Empty;
            for (int i = 1; i < name.Length; i++)
            {
                if (char.ToLowerInvariant(name[i]) != 'f' ||
                    !char.IsDigit(name[i - 1]))
                    continue;

                int firstDigit = i - 1;
                while (firstDigit > 0 && char.IsDigit(name[firstDigit - 1]))
                    firstDigit--;
                if (int.TryParse(name.Substring(firstDigit, i - firstDigit), out int floors) &&
                    floors > 0 && floors <= 100)
                    return floors;
            }

            return Mathf.Max(1, Mathf.RoundToInt(height / FL));
        }

        GameObject SelectBuildingPrefab(
            GameObject[] candidates,
            BuildingData building,
            out Bounds selectedBounds,
            out float selectedYaw)
        {
            selectedBounds = default;
            selectedYaw = 0f;
            if (candidates == null || candidates.Length == 0)
                return null;

            var families = new Dictionary<string, BuildingCandidate>(StringComparer.Ordinal);
            var familyOrder = new List<string>();
            float targetWidth = building.rect.w;
            float targetDepth = building.rect.d;
            bool fixedFrontage = building.storefrontSide >= 0;
            float frontageYaw = fixedFrontage ? SideYaw[building.storefrontSide] : 0f;

            for (int i = 0; i < candidates.Length; i++)
            {
                GameObject candidate = candidates[i];
                if (candidate == null)
                    continue;

                Bounds bounds = GetPrefabLocalBounds(candidate);
                Vector3 authoredScale = candidate.transform.localScale;
                float width = bounds.size.x * Mathf.Abs(authoredScale.x);
                float depth = bounds.size.z * Mathf.Abs(authoredScale.z);
                float height = bounds.size.y * Mathf.Abs(authoredScale.y);
                if (width <= 0.01f || depth <= 0.01f || height <= 0.01f)
                    continue;

                float[] rotations = fixedFrontage
                    ? new[] { frontageYaw }
                    : new[] { 0f, 90f };
                float bestScore = float.PositiveInfinity;
                float bestYaw = 0f;

                for (int r = 0; r < rotations.Length; r++)
                {
                    float yaw = rotations[r];
                    bool swaps = Mathf.RoundToInt(Mathf.Repeat(yaw, 180f) / 90f) == 1;
                    float placedWidth = swaps ? depth : width;
                    float placedDepth = swaps ? width : depth;

                    // Authored dimensions are inviolable: an asset that does not fit
                    // the parcel is rejected, never squeezed or stretched to fit.
                    if (placedWidth > targetWidth + 0.05f ||
                        placedDepth > targetDepth + 0.05f)
                        continue;

                    int floorEstimate = AuthoredFloorCount(candidate, height);
                    float floorError = Mathf.Abs(floorEstimate - Mathf.Max(1, building.floors));
                    float lotArea = Mathf.Max(0.01f, targetWidth * targetDepth);
                    float usedArea = placedWidth * placedDepth;
                    float aspectError = Mathf.Abs(
                        Mathf.Log((placedWidth / placedDepth) /
                                  Mathf.Max(0.001f, targetWidth / targetDepth)));
                    // Footprint coverage is the primary visual criterion. Floor labels are
                    // approximate and must not force a tiny pencil tower into every lot.
                    float score = floorError * 4f +
                                  (1f - usedArea / lotArea) * 24f +
                                  aspectError * 2.5f;

                    if (score < bestScore)
                    {
                        bestScore = score;
                        bestYaw = yaw;
                    }
                }

                if (float.IsPositiveInfinity(bestScore))
                    continue;

                string family = BuildingFamily(candidate.name);
                if (!families.ContainsKey(family))
                    familyOrder.Add(family);
                if (!families.TryGetValue(family, out BuildingCandidate existing) ||
                    bestScore < existing.score)
                {
                    families[family] = new BuildingCandidate
                    {
                        prefab = candidate,
                        bounds = bounds,
                        yaw = bestYaw,
                        score = bestScore,
                        family = family
                    };
                }
            }

            if (familyOrder.Count == 0)
                return null;

            float minimumScore = float.PositiveInfinity;
            for (int i = 0; i < familyOrder.Count; i++)
                minimumScore = Mathf.Min(minimumScore, families[familyOrder[i]].score);

            var bestFamilies = new List<BuildingCandidate>();
            for (int i = 0; i < familyOrder.Count; i++)
            {
                BuildingCandidate item = families[familyOrder[i]];
                // Keep several near-best authored families eligible. Selecting only the
                // exact minimum made entire neighborhoods repeat one model family.
                if (item.score <= minimumScore + 18f)
                    bestFamilies.Add(item);
            }

            int seed = Mathf.Abs(building.assetVariantIndex == int.MinValue
                ? 0
                : building.assetVariantIndex);
            BuildingCandidate selected = bestFamilies[seed % bestFamilies.Count];

            // A/B/C files are colour variants of one authored building family.
            // They do not increase that family's selection weight, but remain
            // available for visual variety after the family has been selected.
            var variants = new List<GameObject>();
            for (int i = 0; i < candidates.Length; i++)
            {
                GameObject variant = candidates[i];
                if (variant != null &&
                    string.Equals(BuildingFamily(variant.name), selected.family, StringComparison.Ordinal))
                    variants.Add(variant);
            }

            GameObject selectedPrefab = variants.Count > 0
                ? variants[seed % variants.Count]
                : selected.prefab;
            selectedBounds = GetPrefabLocalBounds(selectedPrefab);
            selectedYaw = selected.yaw;
            return selectedPrefab;
        }

        void BuildBuilding(BuildingData building)
        {
            Vector2 center = building.rect.Center;
            bool storefront = building.shop;
            GameObject[] candidates = cfg.BuildingCandidatesFor(
                building.district,
                building.tall,
                building.house,
                storefront);

            GameObject prefab = SelectBuildingPrefab(
                candidates, building, out Bounds bounds, out float yaw);
            if (prefab == null)
            {
                WarnMissingPrefab(
                    "building_fit_" + building.district + "_" + building.floors,
                    "No authored building model fits parcel " +
                    building.rect.w.ToString("0.0") + " x " +
                    building.rect.d.ToString("0.0") + " m at " +
                    building.floors + " floors in " + building.district +
                    ". The building was omitted instead of rescaled.");
                return;
            }

            Vector3 scale = prefab.transform.localScale;
            Quaternion rotation = Quaternion.Euler(0f, yaw, 0f);
            // JapaneseTown GLBs author their root at the plot's ground-level
            // front-left origin; their 0.3 m foundation intentionally extends below it.
            // Other packs keep the safe bounds-min alignment until their pivots are audited.
            float authoredOriginY = prefab.name.StartsWith("tb_", StringComparison.Ordinal)
                ? 0f
                : bounds.min.y;
            Vector3 modelGroundCenter = new Vector3(
                bounds.center.x,
                authoredOriginY,
                bounds.center.z);
            Vector3 worldGroundCenter = new Vector3(center.x, building.baseY, center.y);
            Vector3 position = worldGroundCenter -
                               rotation * Vector3.Scale(modelGroundCenter, scale);

            Spawn(prefab, position, yaw, scale, root);

            // Collision uses the model's imported bounds at its authored scale.
            bool swapsAxes = Mathf.RoundToInt(Mathf.Repeat(yaw, 180f) / 90f) == 1;
            float modelWidth = swapsAxes
                ? bounds.size.z * Mathf.Abs(scale.z)
                : bounds.size.x * Mathf.Abs(scale.x);
            float modelDepth = swapsAxes
                ? bounds.size.x * Mathf.Abs(scale.x)
                : bounds.size.z * Mathf.Abs(scale.z);
            float collisionHeight = bounds.size.y * Mathf.Abs(scale.y);
            buildingCollider.Box(
                center.x,
                building.baseY + collisionHeight * 0.5f,
                center.y,
                modelWidth,
                collisionHeight,
                modelDepth);
        }

        void BuildTree(TreeData tree)
        {
            GameObject treePrefab = cfg.TreePrefabFor(tree.district, tree.species, tree.variantIdx);
            if (treePrefab == null)
            {
                WarnMissingPrefab(
                    "tree",
                    "No imported tree models are assigned. Run Neon City > Configure Source Art.");
                return;
            }

            Spawn(
                treePrefab,
                tree.pos,
                tree.yaw,
                Vector3.one * tree.scale,
                root);
        }

        void BuildProp(PropData prop)
        {
            int kindIndex = (int)prop.kind;
            GameObject prefab = cfg.PropPrefabFor(prop.district, kindIndex, prop.variantIdx);

            if (prefab == null)
            {
                WarnMissingPrefab(
                    "prop_" + prop.kind,
                    "No source model exists for " + prop.kind +
                    "; this decorative prop is omitted instead of replaced with box geometry.");
                return;
            }

            Vector3 scale = prefab.transform.localScale;
            if (prop.kind == PropKind.Container &&
                prop.size.x > 0.001f && prop.size.z > 0.001f)
            {
                Bounds bounds = GetPrefabLocalBounds(prefab);
                float horizontalScale = Mathf.Min(
                    prop.size.x / bounds.size.x,
                    prop.size.z / bounds.size.z);
                if (!float.IsNaN(horizontalScale) && !float.IsInfinity(horizontalScale) &&
                    horizontalScale > 0.0001f)
                    scale = Vector3.one * horizontalScale;
            }

            Spawn(prefab, prop.pos, prop.yaw, scale, root);
        }
    }
}