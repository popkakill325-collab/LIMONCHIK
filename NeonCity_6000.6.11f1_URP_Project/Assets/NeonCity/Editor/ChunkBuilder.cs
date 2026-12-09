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
    /// Превращает данные чанка в меши и инстансы префабов.
    /// При пустых слотах WorldConfig строит законченный low-poly вариант города.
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
        static readonly ProfilerMarker AddBuildingWindowsMarker =
            new ProfilerMarker("GBC.ChunkBuilder.AddBuildingWindows");
        static readonly ProfilerMarker BuildPrefabBatchesMarker =
            new ProfilerMarker("GBC.ChunkBuilder.BuildPrefabBatches");
        static readonly ProfilerMarker BuildHlodMarker =
            new ProfilerMarker("GBC.ChunkBuilder.BuildHlod");

        readonly WorldConfig cfg;
        Dictionary<string, Layer> layers;
        Dictionary<string, Layer> lodLayers;
        Dictionary<Material, Dictionary<Vector2Int, List<PrefabBatchPart>>> prefabBatches;
        static readonly Dictionary<GameObject, PrefabBatchTemplate> SharedPrefabBatchTemplates =
            new Dictionary<GameObject, PrefabBatchTemplate>();
        Transform root;
        Transform lodRoot;
        MeshBuilder buildingCollider;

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

        Layer H(string key, Func<Material> material)
        {
            if (!lodLayers.TryGetValue(key, out var layer))
            {
                layer = new Layer
                {
                    mb = new MeshBuilder { UvScale = cfg.uvScale },
                    mat = material()
                };
                lodLayers[key] = layer;
            }
            return layer;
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
            lodLayers = new Dictionary<string, Layer>();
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
            Surf(SurfaceKind.Terrain).mb.Grid(Ground, x0, z0, x1, z1, 4f, 0f);
            yield return null;

            // 2. Дороги и разметка.
            foreach (var road in data.roads)
            {
                BuildRoad(road);
                yield return null;
            }

            // 3. Тротуары кварталов и поверхности участков.
            foreach (var block in data.blocks)
            {
                Surf(block.forest ? SurfaceKind.Forest : SurfaceKind.Sidewalk, block.district)
                    .mb.Grid(Ground, block.rect.x, block.rect.z, block.rect.Right, block.rect.Top, 4f, 0.02f);
            }
            yield return null;

            foreach (var lot in data.lots)
            {
                int surface = LotSurface(lot.type);
                if (surface >= 0)
                {
                    Surf((SurfaceKind)surface, lot.district).mb.Grid(
                        Ground, lot.rect.x, lot.rect.z, lot.rect.Right, lot.rect.Top, 4f, 0.03f);
                }

                if (lot.type == LotType.Parking)
                    BuildParkingMarkings(lot.rect);
            }
            yield return null;

            // 4. Здания. В fallback-режиме фасады получают окна и кровельный кант.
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
            using (BuildHlodMarker.Auto())
                BuildHlod(view);

            layers = null;
            lodLayers = null;
            prefabBatches = null;
            lodRoot = null;
            buildingCollider = null;
        }

        void BuildHlod(ChunkView view)
        {
            if (lodLayers == null || lodLayers.Count == 0)
                return;

            lodRoot = new GameObject("LOD1_HLOD").transform;
            lodRoot.SetParent(root, false);

            var simplifiedRenderers = new List<Renderer>(lodLayers.Count);
            foreach (var pair in lodLayers)
            {
                if (pair.Value.mb.VertexCount == 0) continue;

                Mesh mesh = pair.Value.mb.ToMesh("hlod_" + pair.Key);
                view.meshes.Add(mesh);

                GameObject go = new GameObject(pair.Key);
                go.transform.SetParent(lodRoot, false);
                go.isStatic = true;
                go.AddComponent<MeshFilter>().sharedMesh = mesh;
                MeshRenderer meshRenderer = go.AddComponent<MeshRenderer>();
                simplifiedRenderers.Add(meshRenderer);
                meshRenderer.sharedMaterial = pair.Value.mat;
            }

            if (simplifiedRenderers.Count == 0)
                return;

            Renderer[] allRenderers = root.GetComponentsInChildren<Renderer>(true);
            var detailedRenderers = new List<Renderer>(allRenderers.Length);
            for (int i = 0; i < allRenderers.Length; i++)
            {
                Renderer renderer = allRenderers[i];
                if (renderer == null || renderer.transform.IsChildOf(lodRoot))
                    continue;

                // Ground, road, sidewalk, lot and marking layers are part of the
                // persistent city base. They must remain visible while buildings,
                // trees and street props switch to their distant HLOD representation.
                string layerName = renderer.gameObject.name;
                if (layerName.StartsWith("surf_", StringComparison.Ordinal) ||
                    layerName.StartsWith("road_", StringComparison.Ordinal))
                    continue;

                detailedRenderers.Add(renderer);
            }

            LODGroup group = root.gameObject.AddComponent<LODGroup>();
            group.SetLODs(new[]
            {
                new LOD(0.28f, detailedRenderers.ToArray()),
                new LOD(0.055f, simplifiedRenderers.ToArray()),
                new LOD(0.008f, Array.Empty<Renderer>())
            });
            group.fadeMode = LODFadeMode.None;
            group.animateCrossFading = false;
            group.RecalculateBounds();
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

        void BuildParkingMarkings(RectF lot)
        {
            MeshBuilder markings = Surf(SurfaceKind.MarkingWhite).mb;
            const float lineWidth = 0.12f;
            const float groundOffset = 0.055f;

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
                road.Grid(Ground, p0, roadLine.from, p1, roadLine.to, 2f, 0.01f);
            else
                road.Grid(Ground, roadLine.from, p0, roadLine.to, p1, 2f, 0.011f);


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
                                acrossEnd, stripeCenter + 0.14f, 0.05f);
                        else
                            Flat(markings, stripeCenter - 0.14f, acrossStart,
                                stripeCenter + 0.14f, acrossEnd, 0.05f);
                    }

                    // Stop bar sits one car-length before the zebra crossing.
                    float stopLine = center + side * 2.1f;
                    if (roadLine.alongZ)
                        Flat(markings, acrossStart, stopLine - 0.12f,
                            acrossEnd, stopLine + 0.12f, 0.05f);
                    else
                        Flat(markings, stopLine - 0.12f, acrossStart,
                            stopLine + 0.12f, acrossEnd, 0.05f);
                }
            }
        }

        static void Line(MeshBuilder mb, RoadLine road, float offset, float width, float start, float length)
        {
            if (road.alongZ)
                Flat(mb, road.pos + offset, start, road.pos + offset + width, start + length, 0.024f);
            else
                Flat(mb, start, road.pos + offset, start + length, road.pos + offset + width, 0.024f);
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
                            Object.DestroyImmediate(mesh);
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

        bool HasStorefrontPrefab(BuildingData building)
        {
            return building.storefrontSide >= 0 &&
                   cfg.StorefrontPrefabFor(building.district, building.storefrontType) != null;
        }

        void BuildBuilding(BuildingData building)
        {
            Vector2 center = building.rect.Center;

            // One simplified combined collision mesh per chunk; rendering meshes stay separate.
            buildingCollider.Box(
                center.x,
                building.baseY - 0.6f,
                center.y,
                building.rect.w,
                building.height + 0.6f,
                building.rect.d);

            // Coarse city silhouette is built independently from near-field geometry.
            H("buildings_" + building.district,
                () => cfg.Building(building.tall, 0, building.district)).mb.Box(
                    center.x,
                    building.baseY + building.height * 0.5f,
                    center.y,
                    building.rect.w,
                    building.height,
                    building.rect.d);

            if (building.house)
            {
                GameObject housePrefab = cfg.HousePrefabFor(building.district, building.colorIdx);
                if (housePrefab != null)
                {
                    Spawn(
                        housePrefab,
                        new Vector3(center.x, building.baseY, center.y),
                        90f * (building.colorIdx % 4),
                        housePrefab.transform.localScale,
                        root);
                    return;
                }
            }

            if (!building.house)
            {
                ModularBuilding module = cfg.ModularBuildingFor(
                    building.district, building.tall, building.colorIdx);
                if (module != null && module.middle != null)
                {
                    // Resolve the storefront prefab once for this building. The config
                    // lookup is invariant across floors and is also used by the fallback.
                    bool hasStorefrontPrefab = HasStorefrontPrefab(building);

                    for (int floor = 0; floor < building.floors; floor++)
                    {
                        float y = building.baseY + floor * FL;

                        if (floor == 0 && hasStorefrontPrefab)
                        {
                            bool alongX = building.storefrontSide < 2;
                            Spawn(
                                cfg.StorefrontPrefabFor(building.district, building.storefrontType),
                                new Vector3(center.x, y, center.y),
                                SideYaw[building.storefrontSide],
                                new Vector3(
                                    alongX ? building.rect.w : building.rect.d,
                                    FL,
                                    alongX ? building.rect.d : building.rect.w),
                                root);
                        }
                        else
                        {
                            GameObject floorPrefab = floor == 0 && module.ground != null
                                ? module.ground
                                : module.middle;

                            Spawn(
                                floorPrefab,
                                new Vector3(center.x, y, center.y),
                                0f,
                                new Vector3(building.rect.w, FL, building.rect.d),
                                root);
                        }
                    }

                    if (module.roof != null)
                    {
                        Spawn(
                            module.roof,
                            new Vector3(center.x, building.baseY + building.height, center.y),
                            0f,
                            new Vector3(building.rect.w, 0.2f, building.rect.d),
                            root);
                    }

                    if (building.storefrontSide >= 0 && !hasStorefrontPrefab)
                        StorefrontFallback(building);

                    return;
                }
            }

            // Процедурный low-poly fallback: корпус, фасадное остекление и кровельный кант.
            string key = "b_" + building.district + "_" +
                         (building.tall ? "T" : "L") + building.colorIdx;
            Layer body = L(
                key,
                () => cfg.Building(building.tall, building.colorIdx, building.district));
            body.mb.Box(
                center.x,
                building.baseY - 0.6f,
                center.y,
                building.rect.w,
                building.height + 0.6f,
                building.rect.d);

            using (AddBuildingWindowsMarker.Auto())
                AddBuildingWindows(building);
            AddRoofEdge(building);
            AddDistrictRoofDetails(building);

            if (building.house)
            {
                L("roof", () => cfg.HouseRoof()).mb.Pyramid(
                    center.x,
                    building.baseY + building.height,
                    center.y,
                    building.rect.w + 0.4f,
                    building.rect.d + 0.4f,
                    1.8f);
            }

            if (building.storefrontSide >= 0)
                StorefrontFallback(building);
        }

        void AddBuildingWindows(BuildingData building)
        {
            MeshBuilder windows = L(
                "building_windows",
                () => cfg.Flat("building_windows", "#263e56")).mb;

            float windowSpacing;
            float windowHeight;
            float windowWidthLimit;

            switch (building.district)
            {
                case DistrictType.Downtown:
                    windowSpacing = 2.1f;
                    windowHeight = 1.45f;
                    windowWidthLimit = 1.18f;
                    break;
                case DistrictType.Commercial:
                    windowSpacing = 2.8f;
                    windowHeight = 1.12f;
                    windowWidthLimit = 1.24f;
                    break;
                case DistrictType.Industrial:
                    windowSpacing = 4.2f;
                    windowHeight = .86f;
                    windowWidthLimit = .92f;
                    break;
                case DistrictType.Suburban:
                    windowSpacing = 3.1f;
                    windowHeight = .82f;
                    windowWidthLimit = .94f;
                    break;
                default:
                    windowSpacing = 2.5f;
                    windowHeight = .76f;
                    windowWidthLimit = .98f;
                    break;
            }

            int countX = Mathf.Clamp(Mathf.FloorToInt(building.rect.w / windowSpacing), 1, 12);
            int countZ = Mathf.Clamp(Mathf.FloorToInt(building.rect.d / windowSpacing), 1, 12);
            float stepX = building.rect.w / (countX + 1f);
            float stepZ = building.rect.d / (countZ + 1f);
            float widthX = Mathf.Min(windowWidthLimit, stepX * .46f);
            float widthZ = Mathf.Min(windowWidthLimit, stepZ * .46f);

            int floors = Mathf.Max(1, building.floors);
            for (int floor = 0; floor < floors; floor++)
            {
                float y = building.baseY + floor * FL + 0.62f;
                if (y + windowHeight > building.baseY + building.height - 0.16f) continue;

                bool skipFront = floor == 0 && building.storefrontSide == 0;
                bool skipBack = floor == 0 && building.storefrontSide == 1;
                bool skipLeft = floor == 0 && building.storefrontSide == 2;
                bool skipRight = floor == 0 && building.storefrontSide == 3;

                for (int i = 1; i <= countX; i++)
                {
                    float x = building.rect.x + i * stepX;

                    if (!skipFront)
                        WindowOnZ(windows, x, y, building.rect.z - 0.007f, widthX, windowHeight, Vector3.back);
                    if (!skipBack)
                        WindowOnZ(windows, x, y, building.rect.Top + 0.007f, widthX, windowHeight, Vector3.forward);
                }

                for (int i = 1; i <= countZ; i++)
                {
                    float z = building.rect.z + i * stepZ;

                    if (!skipLeft)
                        WindowOnX(windows, building.rect.x - 0.007f, y, z, widthZ, windowHeight, Vector3.left);
                    if (!skipRight)
                        WindowOnX(windows, building.rect.Right + 0.007f, y, z, widthZ, windowHeight, Vector3.right);
                }
            }
        }

        static void WindowOnZ(
            MeshBuilder mb, float x, float y, float z, float width, float height, Vector3 normal)
        {
            float half = width * .5f;
            Vector3 a = new Vector3(x - half, y, z);
            Vector3 b = new Vector3(x + half, y, z);
            Vector3 c = new Vector3(x + half, y + height, z);
            Vector3 d = new Vector3(x - half, y + height, z);
            mb.Quad(a, b, c, d, normal);
        }

        static void WindowOnX(
            MeshBuilder mb, float x, float y, float z, float width, float height, Vector3 normal)
        {
            float half = width * .5f;
            Vector3 a = new Vector3(x, y, z - half);
            Vector3 b = new Vector3(x, y, z + half);
            Vector3 c = new Vector3(x, y + height, z + half);
            Vector3 d = new Vector3(x, y + height, z - half);
            mb.Quad(a, b, c, d, normal);
        }

        void AddRoofEdge(BuildingData building)
        {
            if (building.house) return;

            MeshBuilder edge = L(
                "roof_edge",
                () => cfg.Flat("roof_edge", "#c5c7d2")).mb;

            Vector2 center = building.rect.Center;
            float y = building.baseY + building.height - 0.28f;

            edge.Box(center.x, y, building.rect.z + 0.1f, building.rect.w + 0.2f, 0.28f, 0.2f);
            edge.Box(center.x, y, building.rect.Top - 0.1f, building.rect.w + 0.2f, 0.28f, 0.2f);
            edge.Box(building.rect.x + 0.1f, y, center.y, 0.2f, 0.28f, building.rect.d);
            edge.Box(building.rect.Right - 0.1f, y, center.y, 0.2f, 0.28f, building.rect.d);
        }

        void AddDistrictRoofDetails(BuildingData building)
        {
            if (building.house || building.rect.w < 7f || building.rect.d < 7f)
                return;

            Vector2 center = building.rect.Center;
            float roofY = building.baseY + building.height;
            MeshBuilder detail;

            switch (building.district)
            {
                case DistrictType.Downtown:
                    if (!building.tall) return;
                    detail = L(
                        "roof_downtown",
                        () => cfg.Flat("roof_downtown", "#45566b")).mb;

                    float coreWidth = Mathf.Min(3.4f, building.rect.w * .28f);
                    float coreDepth = Mathf.Min(3.4f, building.rect.d * .28f);
                    detail.Box(center.x, roofY + .55f, center.y,
                        coreWidth, 1.1f, coreDepth);
                    detail.Box(center.x, roofY + 1.45f, center.y,
                        .22f, .8f, .22f);
                    detail.Box(center.x - coreWidth * .28f, roofY + .32f, center.y + coreDepth * .28f,
                        .48f, .64f, .48f);
                    detail.Box(center.x + coreWidth * .28f, roofY + .32f, center.y - coreDepth * .28f,
                        .48f, .64f, .48f);
                    break;

                case DistrictType.Commercial:
                    detail = L(
                        "roof_commercial",
                        () => cfg.Flat("roof_commercial", "#71878a")).mb;
                    float unitWidth = Mathf.Min(1.35f, building.rect.w * .22f);
                    float unitDepth = Mathf.Min(1.2f, building.rect.d * .22f);
                    float unitOffsetX = Mathf.Min(building.rect.w * .22f, 2.8f);
                    float unitOffsetZ = Mathf.Min(building.rect.d * .2f, 2.4f);
                    detail.Box(center.x - unitOffsetX, roofY + .4f, center.y,
                        unitWidth, .8f, unitDepth);
                    detail.Box(center.x + unitOffsetX, roofY + .4f, center.y,
                        unitWidth, .8f, unitDepth);
                    break;

                case DistrictType.Industrial:
                    detail = L(
                        "roof_industrial",
                        () => cfg.Flat("roof_industrial", "#747c7c")).mb;
                    int vents = Mathf.Clamp(Mathf.FloorToInt(building.rect.w / 6f), 2, 5);
                    float ventStep = building.rect.w / (vents + 1f);
                    for (int i = 1; i <= vents; i++)
                    {
                        float x = building.rect.x + ventStep * i;
                        detail.Box(x, roofY + .48f, center.y,
                            .8f, .96f, .8f);
                        detail.Box(x, roofY + 1f, center.y,
                            1.05f, .12f, 1.05f);
                    }
                    break;

                case DistrictType.Residential:
                    if (building.tall) return;
                    detail = L(
                        "roof_residential",
                        () => cfg.Flat("roof_residential", "#8d8278")).mb;
                    float skylightWidth = Mathf.Min(1.4f, building.rect.w * .2f);
                    float skylightDepth = Mathf.Min(1.2f, building.rect.d * .2f);
                    detail.Box(center.x - building.rect.w * .18f, roofY + .18f, center.y,
                        skylightWidth, .36f, skylightDepth);
                    detail.Box(center.x + building.rect.w * .18f, roofY + .18f, center.y,
                        skylightWidth, .36f, skylightDepth);
                    break;
            }
        }

        void StorefrontFallback(BuildingData building)
        {
            bool alongX = building.storefrontSide < 2;
            Vector2 center = building.rect.Center;
            float px = center.x;
            float pz = center.y;

            switch (building.storefrontSide)
            {
                case 0: pz = building.rect.z - 0.05f; break;
                case 1: pz = building.rect.Top + 0.05f; break;
                case 2: px = building.rect.x - 0.05f; break;
                default: px = building.rect.Right + 0.05f; break;
            }

            float length = alongX ? building.rect.w : building.rect.d;
            MeshBuilder glass = L("glass", () => cfg.StoreGlass()).mb;
            MeshBuilder sign = L(
                "sign" + building.storefrontType,
                () => cfg.StoreSign(building.storefrontType)).mb;
            MeshBuilder frame = L(
                "store_frame",
                () => cfg.Flat("store_frame", "#303c4d")).mb;
            MeshBuilder door = L(
                "store_door",
                () => cfg.Flat("store_door", "#253b50")).mb;
            MeshBuilder awning = L(
                "store_awning",
                () => cfg.StoreSign(building.storefrontType)).mb;

            glass.Box(
                px, building.baseY + 0.24f, pz,
                alongX ? length : 0.1f,
                FL - 0.72f,
                alongX ? 0.1f : length);

            sign.Box(
                px, building.baseY + FL - 0.48f, pz,
                alongX ? length : 0.16f,
                0.48f,
                alongX ? 0.16f : length);

            // The dark door sits over the glass plane; narrow mullions divide the
            // remaining window bays into readable storefront modules.
            float outward = building.storefrontSide == 0 || building.storefrontSide == 2 ? -1f : 1f;
            float faceX = px + (alongX ? 0f : outward * 0.11f);
            float faceZ = pz + (alongX ? outward * 0.11f : 0f);
            const float doorWidth = 1.12f;
            const float doorHeight = 1.92f;
            const float doorY = 0.18f + doorHeight * 0.5f;

            door.Box(
                faceX,
                building.baseY + doorY,
                faceZ,
                alongX ? doorWidth : 0.12f,
                doorHeight,
                alongX ? 0.12f : doorWidth);

            // Door jambs, head and base frame.
            if (alongX)
            {
                frame.Box(faceX - doorWidth * 0.5f - 0.07f, building.baseY + doorY,
                    faceZ, 0.12f, doorHeight + 0.18f, 0.2f);
                frame.Box(faceX + doorWidth * 0.5f + 0.07f, building.baseY + doorY,
                    faceZ, 0.12f, doorHeight + 0.18f, 0.2f);
                frame.Box(faceX, building.baseY + doorHeight + 0.22f,
                    faceZ, doorWidth + 0.25f, 0.12f, 0.2f);
                frame.Box(faceX, building.baseY + 0.12f,
                    faceZ, doorWidth + 0.25f, 0.12f, 0.2f);
            }
            else
            {
                frame.Box(faceX, building.baseY + doorY,
                    faceZ - doorWidth * 0.5f - 0.07f, 0.2f, doorHeight + 0.18f, 0.12f);
                frame.Box(faceX, building.baseY + doorY,
                    faceZ + doorWidth * 0.5f + 0.07f, 0.2f, doorHeight + 0.18f, 0.12f);
                frame.Box(faceX, building.baseY + doorHeight + 0.22f,
                    faceZ, 0.2f, 0.12f, doorWidth + 0.25f);
                frame.Box(faceX, building.baseY + 0.12f,
                    faceZ, 0.2f, 0.12f, doorWidth + 0.25f);
            }

            // Slim vertical mullions create separate window bays on both sides.
            int bays = Mathf.Clamp(Mathf.FloorToInt(length / 2.8f), 2, 8);
            for (int i = 1; i < bays; i++)
            {
                float along = -length * 0.5f + length * i / bays;
                if (Mathf.Abs(along) < doorWidth * 0.75f)
                    continue;

                if (alongX)
                    frame.Box(px + along, building.baseY + 1.55f, faceZ,
                        0.075f, 2.55f, 0.18f);
                else
                    frame.Box(faceX, building.baseY + 1.55f, pz + along,
                        0.18f, 2.55f, 0.075f);
            }

            // A shallow projecting canopy adds depth and protects the entrance.
            float canopyX = px + (alongX ? 0f : outward * 0.52f);
            float canopyZ = pz + (alongX ? outward * 0.52f : 0f);
            awning.Box(
                canopyX,
                building.baseY + FL - 0.96f,
                canopyZ,
                alongX ? length + 0.48f : 0.92f,
                0.18f,
                alongX ? 0.92f : length + 0.48f);

            float handleX = faceX + (alongX ? doorWidth * 0.32f : outward * 0.1f);
            float handleZ = faceZ + (alongX ? outward * 0.1f : -doorWidth * 0.32f);
            frame.Box(handleX, building.baseY + 1.02f, handleZ,
                alongX ? 0.055f : 0.12f, 0.24f, alongX ? 0.12f : 0.055f);
        }

        // ---------------------------------------------------------------- trees

        static readonly string[] CrownHex =
        {
            "#2a8a44", "#1f6b3a", "#7cbf4a", "#d9822b"
        };

        static readonly string[] GreenBeltCrownHex =
        {
            "#26763d", "#1f6537", "#70a848", "#c18a43"
        };

        static readonly string[] IndustrialCrownHex =
        {
            "#657b53", "#526d4b", "#81905b", "#9d8b5a"
        };

        static readonly string[] UrbanCrownHex =
        {
            "#376f42", "#2e633d", "#5f8c4a", "#ad8548"
        };

        static string TreeCrownColor(DistrictType district, int species)
        {
            string[] palette;
            switch (district)
            {
                case DistrictType.GreenBelt:
                    palette = GreenBeltCrownHex;
                    break;
                case DistrictType.Industrial:
                    palette = IndustrialCrownHex;
                    break;
                case DistrictType.Downtown:
                case DistrictType.Commercial:
                    palette = UrbanCrownHex;
                    break;
                default:
                    palette = CrownHex;
                    break;
            }

            return palette[Mathf.Abs(species) % palette.Length];
        }

        void BuildTrafficLight(PropData prop, Func<string, string, MeshBuilder> materialBuilder)
        {
            Vector3 p = prop.pos;
            Vector3 forward = Quaternion.Euler(0f, prop.yaw, 0f) * Vector3.forward;
            Vector3 head = p + Vector3.up * 2.48f + forward * 0.12f;
            Vector3 lens = head + forward * 0.19f;

            MeshBuilder metal = materialBuilder("traffic_signal_metal", "#343b45");
            MeshBuilder trim = materialBuilder("traffic_signal_trim", "#59616b");
            // Colored lenses read as tinted glass; no signal is permanently illuminated.
            MeshBuilder red = materialBuilder("traffic_signal_red", "#87383a");
            MeshBuilder amber = materialBuilder("traffic_signal_amber", "#987535");
            MeshBuilder green = materialBuilder("traffic_signal_green", "#356b4a");

            metal.Box(p.x, p.y, p.z, .16f, 3.65f, .16f, prop.yaw);
            metal.Box(p.x, p.y, p.z, .34f, .16f, .34f, prop.yaw);

            // A compact three-aspect head faces approaching traffic.
            metal.Box(head.x, head.y, head.z, .46f, 1.22f, .34f, prop.yaw);
            trim.Box(head.x, head.y + 1.18f, head.z, .54f, .08f, .4f, prop.yaw);

            red.Box(lens.x, head.y + .91f, lens.z, .22f, .18f, .07f, prop.yaw);
            amber.Box(lens.x, head.y + .56f, lens.z, .22f, .18f, .07f, prop.yaw);
            green.Box(lens.x, head.y + .21f, lens.z, .22f, .18f, .07f, prop.yaw);

            // Small hoods keep the signal lenses readable under bright daylight.
            Vector3 hoodPosition = lens + forward * .035f;
            trim.Box(hoodPosition.x, head.y + 1.02f, hoodPosition.z,
                .28f, .07f, .13f, prop.yaw);
            trim.Box(hoodPosition.x, head.y + .67f, hoodPosition.z,
                .28f, .07f, .13f, prop.yaw);
            trim.Box(hoodPosition.x, head.y + .32f, hoodPosition.z,
                .28f, .07f, .13f, prop.yaw);
        }

        void BuildTree(TreeData tree)
        {
            float scale = tree.scale;
            string crownColor = TreeCrownColor(tree.district, tree.species);
            string distantTreeKey = "hlod_trees_" + tree.district;
            H("trees_" + tree.district,
                () => cfg.Flat(distantTreeKey, crownColor)).mb.Box(
                    tree.pos.x,
                    tree.pos.y + 2.0f * scale,
                    tree.pos.z,
                    2.3f * scale,
                    3.8f * scale,
                    2.3f * scale);

            GameObject treePrefab = cfg.TreePrefabFor(tree.district, tree.species);
            if (treePrefab != null)
            {
                Spawn(treePrefab, tree.pos, tree.yaw, Vector3.one * scale, root);
                return;
            }

            MeshBuilder trunk = L("trunk", () => cfg.Flat("trunk", "#6a4a2a")).mb;
            string crownKey = "crown_" + tree.district + "_" + tree.species;
            MeshBuilder crown = L(
                crownKey,
                () => cfg.Flat(crownKey, crownColor)).mb;

            Vector3 position = tree.pos;
            trunk.Box(position.x, position.y, position.z, 0.64f * scale, 1.6f * scale, 0.64f * scale, tree.yaw);

            switch (tree.species)
            {
                case 1:
                    crown.Box(position.x, position.y + 1f * scale, position.z, 2.4f * scale, 1.8f * scale, 2.4f * scale, tree.yaw);
                    crown.Box(position.x, position.y + 2.6f * scale, position.z, 1.44f * scale, 2.4f * scale, 1.44f * scale, tree.yaw);
                    break;
                case 2:
                    crown.Box(position.x, position.y + 1.8f * scale, position.z, 1.8f * scale, 1.6f * scale, 1.8f * scale, tree.yaw);
                    crown.Box(position.x, position.y + 3.2f * scale, position.z, 1.04f * scale, 1f * scale, 1.04f * scale, tree.yaw);
                    break;
                default:
                    crown.Box(position.x, position.y + 1.4f * scale, position.z, 2.6f * scale, 1.6f * scale, 2.6f * scale, tree.yaw);
                    crown.Box(position.x, position.y + 2.8f * scale, position.z, 1.6f * scale, 1.4f * scale, 1.6f * scale, tree.yaw);
                    break;
            }
        }

        // ---------------------------------------------------------------- props

        static readonly string[] CarHex =
        {
            "#c0392b", "#2e6fb7", "#d9d9e0", "#2a9d8f", "#d98a2b"
        };

        void BuildLamp(PropData prop)
        {
            Vector3 position = prop.pos;
            Quaternion rotation = Quaternion.Euler(0f, prop.yaw, 0f);
            Vector3 forward = rotation * Vector3.forward;
            Vector3 right = rotation * Vector3.right;

            MeshBuilder Pole(string key, string color) =>
                L("lamp_" + key, () => cfg.Flat("lamp_" + key, color)).mb;
            MeshBuilder Light(string key, string color) =>
                L("lamp_" + key, () => cfg.Flat("lamp_" + key, color)).mb;

            switch (prop.district)
            {
                case DistrictType.Downtown:
                case DistrictType.Commercial:
                {
                    MeshBuilder pole = Pole("urban_pole", "#3b4658");
                    MeshBuilder arm = Pole("urban_arm", "#4a5668");
                    MeshBuilder light = Light("urban_led", "#f7e8b3");

                    pole.Box(position.x, position.y, position.z, .14f, 4.25f, .14f, prop.yaw);
                    Vector3 head = position + forward * .78f + Vector3.up * 4.12f;
                    arm.Box(position.x, position.y + 3.95f, position.z,
                        .12f, .12f, 1.55f, prop.yaw);
                    light.Box(head.x, head.y, head.z, .64f, .12f, .36f, prop.yaw);
                    light.Box(head.x, head.y - .1f, head.z,
                        .46f, .08f, .24f, prop.yaw);
                    break;
                }

                case DistrictType.Industrial:
                {
                    MeshBuilder pole = Pole("industrial_pole", "#68727b");
                    MeshBuilder arm = Pole("industrial_arm", "#59636d");
                    MeshBuilder light = Light("industrial_flood", "#f3d987");
                    MeshBuilder safety = Pole("industrial_safety", "#d5a23f");

                    pole.Box(position.x, position.y, position.z, .2f, 5.25f, .2f, prop.yaw);
                    arm.Box(position.x, position.y + 5.0f, position.z,
                        2.5f, .16f, .16f, prop.yaw);
                    Vector3 left = position - right * .78f + Vector3.up * 5.0f;
                    Vector3 rightHead = position + right * .78f + Vector3.up * 5.0f;
                    light.Box(left.x, left.y, left.z, .7f, .26f, .5f, prop.yaw);
                    light.Box(rightHead.x, rightHead.y, rightHead.z, .7f, .26f, .5f, prop.yaw);
                    safety.Box(position.x, position.y + .5f, position.z,
                        .205f, .42f, .205f, prop.yaw);
                    break;
                }

                default:
                {
                    bool greenBelt = prop.district == DistrictType.GreenBelt;
                    string poleColor = greenBelt || prop.district == DistrictType.Suburban
                        ? "#665747" : "#4d5364";
                    MeshBuilder pole = Pole("classic_pole_" + prop.district, poleColor);
                    MeshBuilder head = Light(
                        "classic_head_" + prop.district,
                        greenBelt ? "#f5e4ad" : "#ffe9b7");

                    float height = greenBelt || prop.district == DistrictType.Suburban ? 3.25f : 3.5f;
                    pole.Box(position.x, position.y, position.z,
                        .16f, height, .16f, prop.yaw);
                    Vector3 lampPosition = position + forward * .34f + Vector3.up * (height - .12f);
                    pole.Box(position.x, position.y + height - .35f, position.z,
                        .12f, .12f, .78f, prop.yaw);
                    head.Box(lampPosition.x, lampPosition.y, lampPosition.z,
                        .52f, .42f, .52f, prop.yaw);
                    head.Pyramid(lampPosition.x, lampPosition.y + .36f, lampPosition.z,
                        .56f, .56f, .22f, prop.yaw);
                    break;
                }
            }
        }

        void BuildPhoneBooth(PropData prop)
        {
            Vector3 p = prop.pos;
            float yaw = prop.yaw;
            const float halfW = .42f;
            const float halfD = .36f;
            const float height = 2.08f;

            MeshBuilder frame = L(
                "phone_booth_frame",
                () => cfg.Flat("phone_booth_frame", "#2f6398")).mb;
            MeshBuilder glass = L(
                "phone_booth_glass",
                () => cfg.Flat("phone_booth_glass", "#83c6da")).mb;
            MeshBuilder roof = L(
                "phone_booth_roof",
                () => cfg.Flat("phone_booth_roof", "#dce5ed")).mb;
            MeshBuilder interior = L(
                "phone_booth_interior",
                () => cfg.Flat("phone_booth_interior", "#27384a")).mb;

            // Four structural corner posts and a reinforced roof frame.
            foreach (float x in new[] { -halfW, halfW })
            {
                foreach (float z in new[] { -halfD, halfD })
                    frame.Box(p.x + x, p.y, p.z + z, .085f, height, .085f, yaw);
            }

            // Transparent rear and side panels leave the entrance readable.
            glass.Box(p.x, p.y + .2f, p.z + halfD,
                halfW * 2f - .16f, 1.68f, .035f, yaw);
            foreach (float side in new[] { -1f, 1f })
            {
                glass.Box(p.x + side * (halfW - .02f), p.y + .2f, p.z,
                    .035f, 1.68f, halfD * 2f - .12f, yaw);
            }

            // Split front glazing around the hinged door.
            glass.Box(p.x - .245f, p.y + .2f, p.z - halfD,
                .27f, 1.68f, .035f, yaw);
            glass.Box(p.x + .245f, p.y + .2f, p.z - halfD,
                .27f, 1.68f, .035f, yaw);
            frame.Box(p.x, p.y + 1.02f, p.z - halfD,
                .055f, 1.72f, .07f, yaw);
            frame.Box(p.x, p.y + .2f, p.z - halfD,
                .48f, .055f, .08f, yaw);
            frame.Box(p.x, p.y + 1.88f, p.z - halfD,
                .82f, .09f, .08f, yaw);

            roof.Box(p.x, p.y + height, p.z, 1.02f, .16f, .92f, yaw);
            roof.Box(p.x, p.y + height + .12f, p.z, .72f, .1f, .78f, yaw);

            // Internal phone panel, keypad and handset.
            interior.Box(p.x + .25f, p.y + 1.08f, p.z + .16f,
                .12f, .82f, .12f, yaw);
            interior.Box(p.x + .25f, p.y + 1.48f, p.z + .095f,
                .16f, .2f, .055f, yaw);
            frame.Box(p.x + .25f, p.y + .98f, p.z + .08f,
                .12f, .16f, .06f, yaw);
        }

        void BuildProp(PropData prop)
        {
            int kindIndex = (int)prop.kind;

            if (prop.kind == PropKind.Fountain)
            {
                float width = Mathf.Max(3.8f, prop.size.x);
                float depth = Mathf.Max(3.8f, prop.size.z);
                MeshBuilder distantFountain = H(
                    "plaza_fountains",
                    () => cfg.Flat("hlod_plaza_fountains", "#8795a3")).mb;
                distantFountain.Box(
                    prop.pos.x, prop.pos.y + .32f, prop.pos.z,
                    width, .64f, depth);
                distantFountain.Box(
                    prop.pos.x, prop.pos.y + 1.15f, prop.pos.z,
                    1.1f, 1.1f, 1.1f);
            }
            else if (prop.kind == PropKind.TrafficLight)
            {
                MeshBuilder distantSignal = H(
                    "street_traffic_lights",
                    () => cfg.Flat("hlod_street_traffic_lights", "#414953")).mb;
                distantSignal.Box(prop.pos.x, prop.pos.y, prop.pos.z,
                    .12f, 3.6f, .12f, prop.yaw);
                distantSignal.Box(prop.pos.x, prop.pos.y + 2.55f, prop.pos.z,
                    .42f, 1.05f, .3f, prop.yaw);
            }

            GameObject propPrefab = cfg.PropPrefabFor(prop.district, kindIndex);
            if (propPrefab != null)
            {
                Spawn(propPrefab, prop.pos, prop.yaw, propPrefab.transform.localScale, root);
                return;
            }

            Vector3 p = prop.pos;
            MeshBuilder M(string key, string hex) => L(key, () => cfg.Flat(key, hex)).mb;

            switch (prop.kind)
            {
                case PropKind.Lamp:
                    BuildLamp(prop);
                    break;

                case PropKind.Hydrant:
                    M("p_red", "#d63a3a").Box(p.x, p.y, p.z, 0.32f, 0.7f, 0.32f, prop.yaw);
                    break;

                case PropKind.Mailbox:
                    M("p_blue", "#2a9de0").Box(p.x, p.y, p.z, 0.4f, 0.64f, 0.4f, prop.yaw);
                    break;

                case PropKind.PhoneBox:
                    BuildPhoneBooth(prop);
                    break;

                case PropKind.Bench:
                    M("p_wood", "#8a5a2a").Box(p.x, p.y + 0.2f, p.z, 1.2f, 0.24f, 0.48f, prop.yaw);
                    M("p_dark", "#555a7a").Box(p.x, p.y, p.z, 1.04f, 0.2f, 0.32f, prop.yaw);
                    break;

                case PropKind.Bin:
                    M("p_green", "#3a8a5a").Box(p.x, p.y, p.z, 0.52f, 0.8f, 0.52f, prop.yaw);
                    break;

                case PropKind.BusStop:
                    {
                        MeshBuilder dark = M("p_dark", "#4a4f66");
                        MeshBuilder blue = M("p_blue", "#2a9de0");
                        MeshBuilder glass = M("p_glass", "#9fd8f0");

                        blue.Box(p.x + 1.4f, p.y + 1.6f, p.z, 3f, 0.16f, 1f);
                        dark.Box(p.x, p.y, p.z - 0.4f, 0.16f, 1.6f, 0.16f);
                        dark.Box(p.x + 2.8f, p.y, p.z - 0.4f, 0.16f, 1.6f, 0.16f);
                        glass.Box(p.x + 1.4f, p.y + 0.2f, p.z + 0.44f, 2.8f, 1.36f, 0.08f);
                        M("p_wood", "#8a5a2a").Box(p.x + 1.4f, p.y, p.z + 0.1f, 1.6f, 0.24f, 0.32f);
                        break;
                    }

                case PropKind.ParkedCar:
                    {
                        string color = CarHex[Mathf.Abs(prop.colorIdx) % CarHex.Length];
                        M("car" + prop.colorIdx, color).Box(p.x, p.y, p.z, 1.8f, 0.64f, 3.2f, prop.yaw);
                        M("p_glass", "#9fd8f0").Box(p.x, p.y + 0.64f, p.z - 0.1f, 1.5f, 0.44f, 1.6f, prop.yaw);
                        break;
                    }

                case PropKind.Container:
                    M("cont" + prop.colorIdx, CarHex[Mathf.Abs(prop.colorIdx) % CarHex.Length])
                        .Box(p.x, p.y, p.z, 5.6f, 1.6f, 2.2f, prop.yaw);
                    break;

                case PropKind.Planter:
                    M("p_stone", "#7b8098").Box(p.x, p.y, p.z, 4.8f, 0.6f, 4.8f);
                    M("p_green", "#3e9a4c").Box(p.x, p.y + 0.6f, p.z, 4f, 0.12f, 4f);
                    break;
                case PropKind.TrafficLight:
                    BuildTrafficLight(prop, M);
                    break;

                case PropKind.Fountain:
                    {
                        float width = Mathf.Max(3.8f, prop.size.x);
                        float depth = Mathf.Max(3.8f, prop.size.z);
                        float halfW = width * .5f;
                        float halfD = depth * .5f;
                        MeshBuilder stone = M("fountain_stone", "#8a929f");
                        MeshBuilder trim = M("fountain_trim", "#c2c6cc");
                        MeshBuilder water = M("fountain_water", "#4f9fb9");

                        // Four raised stone walls create an open basin.
                        stone.Box(p.x, p.y, p.z - halfD + .22f, width, .62f, .44f);
                        stone.Box(p.x, p.y, p.z + halfD - .22f, width, .62f, .44f);
                        stone.Box(p.x - halfW + .22f, p.y, p.z, .44f, .62f, depth - .88f);
                        stone.Box(p.x + halfW - .22f, p.y, p.z, .44f, .62f, depth - .88f);

                        // Water remains below the rim; the stepped centre gives the fountain a clear silhouette.
                        water.Box(p.x, p.y + .43f, p.z, width - .9f, .08f, depth - .9f);
                        trim.Box(p.x, p.y + .6f, p.z - halfD + .22f, width, .14f, .5f);
                        trim.Box(p.x, p.y + .6f, p.z + halfD - .22f, width, .14f, .5f);
                        trim.Box(p.x - halfW + .22f, p.y + .6f, p.z, .5f, .14f, depth - .9f);
                        trim.Box(p.x + halfW - .22f, p.y + .6f, p.z, .5f, .14f, depth - .9f);

                        stone.Box(p.x, p.y + .62f, p.z, 1.25f, .82f, 1.25f);
                        trim.Box(p.x, p.y + 1.42f, p.z, 1.65f, .18f, 1.65f);
                        stone.Pyramid(p.x, p.y + 1.58f, p.z, 1.22f, 1.22f, .9f);
                        water.Box(p.x, p.y + 2.42f, p.z, .36f, .08f, .36f);
                        break;
                    }

            }
        }
    }
}