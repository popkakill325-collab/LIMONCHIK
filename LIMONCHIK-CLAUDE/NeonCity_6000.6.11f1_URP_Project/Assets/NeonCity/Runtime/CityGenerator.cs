using System.Collections.Generic;
using UnityEngine;

namespace NeonCity
{
    public enum DistrictType { Downtown, Residential, Commercial, Industrial, GreenBelt, Suburban }

    [System.Serializable]
    public struct ShopPointData
    {
        public string shopId;
        public Vector3 position;
        public Vector3 approachDirection;
        public int storefrontType;
        public DistrictType district;
    }

    /// <summary>
    /// Простой город из коробок. Никаких запекания, Addressables и чанков:
    /// при старте сцены генерируется сетка дорог, кварталы и здания-кубы.
    /// Объект должен стоять в начале координат без поворота и масштаба.
    ///
    /// Сетка: дороги проходят по x = i * Pitch и z = j * Pitch, где i, j от -halfBlocks до +halfBlocks.
    /// Между дорогами лежат кварталы (2*halfBlocks x 2*halfBlocks штук).
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class CityGenerator : MonoBehaviour
    {
        [Header("Город из коробок")]
        public int seed = 314159;
        [Range(1, 10)] public int halfBlocks = 5;
        [Min(30f)] public float blockSize = 56f;
        [Min(8f)] public float roadWidth = 14f;
        public bool generateOnAwake = true;

        // ---------------------------------------------------------------- геометрия сетки
        public float Pitch => blockSize + roadWidth;
        public float HalfRoad => roadWidth * 0.5f;
        /// <summary>Расстояние от оси дороги до центра правой полосы.</summary>
        public float LaneOffset => roadWidth * 0.25f;
        public float RoadCoord(int index) => index * Pitch;
        /// <summary>Половина размера города (до края крайних дорог).</summary>
        public float Extent => halfBlocks * Pitch + HalfRoad;

        public bool IsGenerated { get; private set; }
        public IReadOnlyList<ShopPointData> Shops => shops;

        /// <summary>Точка старта игрока: правая полоса дороги x=0, между перекрёстками, лицом к +Z.</summary>
        public Vector3 PlayerSpawnPosition => new Vector3(LaneOffset, 0f, Pitch * 0.5f);
        public Quaternion PlayerSpawnRotation => Quaternion.identity;

        // ---------------------------------------------------------------- данные
        readonly List<ShopPointData> shops = new List<ShopPointData>();
        readonly Dictionary<int, Material> materials = new Dictionary<int, Material>();
        DistrictType[,] districts;
        Material baseMaterial;
        Transform root;

        static readonly string[] DowntownColors = { "#5a6b80", "#6d7f96", "#47586d", "#8596aa" };
        static readonly string[] CommercialColors = { "#4f8190", "#628f96", "#7d8a99", "#a08f7e" };
        static readonly string[] ResidentialColors = { "#a98f78", "#8d9aa3", "#b8a58b", "#8a9a86", "#a37d6b" };
        static readonly string[] SuburbanColors = { "#c2ad92", "#a8957c", "#cbb698", "#9aa085", "#b08670" };
        static readonly string[] IndustrialColors = { "#77766f", "#8a8174", "#6a7377", "#9b927c" };
        static readonly string[] SignColors =
        {
            "#d6282f", "#1e5aa8", "#e0302a", "#d94a8c", "#2a9a5a", "#d99a2b", "#e0742a", "#7a4a2a"
        };

        void Awake()
        {
            if (generateOnAwake && Application.isPlaying)
                Generate();
        }

        // ---------------------------------------------------------------- публичный API
        public Material GetMaterial(Color color)
        {
            Color32 c = color;
            int key = (c.r << 24) | (c.g << 16) | (c.b << 8) | c.a;
            if (materials.TryGetValue(key, out Material cached) && cached != null)
                return cached;

            Material m = new Material(GetBaseMaterial());
            m.name = "Box_" + ColorUtility.ToHtmlStringRGB(color);
            m.color = color;
            if (m.HasProperty("_BaseColor")) m.SetColor("_BaseColor", color);
            if (m.HasProperty("_Smoothness")) m.SetFloat("_Smoothness", 0.12f);
            if (m.HasProperty("_Metallic")) m.SetFloat("_Metallic", 0f);
            materials[key] = m;
            return m;
        }

        public bool TryGetDistrictAt(Vector3 worldPosition, out DistrictType district)
        {
            district = DistrictType.Residential;
            if (districts == null) return false;

            int bi = Mathf.FloorToInt(worldPosition.x / Pitch);
            int bj = Mathf.FloorToInt(worldPosition.z / Pitch);
            if (bi < -halfBlocks || bi >= halfBlocks || bj < -halfBlocks || bj >= halfBlocks)
                return false;

            district = districts[bi + halfBlocks, bj + halfBlocks];
            return true;
        }

        /// <summary>Ближайший магазин в радиусе maxDistance (по горизонтали).</summary>
        public bool TryGetNearestShop(
            Vector3 worldPosition,
            float maxDistance,
            out Vector3 shopWorldPosition,
            out Vector3 approachDirection,
            out string shopId,
            out int storefrontType,
            out DistrictType district)
        {
            shopWorldPosition = Vector3.zero;
            approachDirection = Vector3.forward;
            shopId = null;
            storefrontType = 0;
            district = DistrictType.Residential;

            float best = maxDistance * maxDistance;
            bool found = false;
            for (int i = 0; i < shops.Count; i++)
            {
                ShopPointData s = shops[i];
                float dx = s.position.x - worldPosition.x;
                float dz = s.position.z - worldPosition.z;
                float d2 = dx * dx + dz * dz;
                if (d2 > best) continue;

                best = d2;
                found = true;
                shopWorldPosition = s.position;
                approachDirection = s.approachDirection;
                shopId = s.shopId;
                storefrontType = s.storefrontType;
                district = s.district;
            }

            return found;
        }

        // ---------------------------------------------------------------- генерация
        [ContextMenu("Regenerate")]
        public void Generate()
        {
            Clear();
            transform.SetPositionAndRotation(Vector3.zero, Quaternion.identity);
            transform.localScale = Vector3.one;

            root = new GameObject("City (boxes)").transform;
            root.SetParent(transform, false);

            Transform groundRoot = Group("Ground");
            Transform roadRoot = Group("Roads");
            Transform plateRoot = Group("Blocks");
            Transform buildingRoot = Group("Buildings");

            int h = halfBlocks;
            float ext = Extent;
            float pitch = Pitch;

            Material groundMat = GetMaterial(Hex("#52605a"));
            Material roadMat = GetMaterial(Hex("#2c2e35"));
            Material lineMat = GetMaterial(Hex("#e6c04a"));
            Material plateMat = GetMaterial(Hex("#9a9da6"));
            Material parkMat = GetMaterial(Hex("#4f9a58"));
            Material trunkMat = GetMaterial(Hex("#5a3d28"));
            Material leafMat = GetMaterial(Hex("#2f7a3c"));

            // Земля: верх ровно на y = 0, один большой коллайдер.
            Box("Ground", groundRoot, new Vector3(0f, -1f, 0f),
                new Vector3(ext * 2f + 600f, 2f, ext * 2f + 600f), groundMat, true, false);

            // Дороги (только визуал; ездим по коллайдеру земли). Верх на 2 см выше земли.
            for (int i = -h; i <= h; i++)
            {
                float c = i * pitch;
                Box("RoadZ" + i, roadRoot, new Vector3(c, 0f, 0f),
                    new Vector3(roadWidth, 0.04f, ext * 2f), roadMat, false, false);
                Box("RoadX" + i, roadRoot, new Vector3(0f, 0f, c),
                    new Vector3(ext * 2f, 0.04f, roadWidth), roadMat, false, false);
            }

            // Осевая линия между перекрёстками.
            float legLength = blockSize - 4f;
            for (int i = -h; i <= h; i++)
            {
                for (int k = -h; k < h; k++)
                {
                    float mid = (k + 0.5f) * pitch;
                    Box("LineZ", roadRoot, new Vector3(i * pitch, 0.02f, mid),
                        new Vector3(0.3f, 0.02f, legLength), lineMat, false, false);
                    Box("LineX", roadRoot, new Vector3(mid, 0.02f, i * pitch),
                        new Vector3(legLength, 0.02f, 0.3f), lineMat, false, false);
                }
            }

            // Кварталы.
            districts = new DistrictType[h * 2, h * 2];
            shops.Clear();

            for (int bi = -h; bi < h; bi++)
            {
                for (int bj = -h; bj < h; bj++)
                {
                    System.Random rng = new System.Random(Hash(seed, bi, bj));
                    DistrictType district = PickDistrict(bi, bj, rng);
                    districts[bi + h, bj + h] = district;

                    Vector3 center = new Vector3((bi + 0.5f) * pitch, 0f, (bj + 0.5f) * pitch);
                    bool park = district == DistrictType.GreenBelt;

                    // Плита квартала = тротуар. Верх на 0.15 м.
                    Box("Block", plateRoot, center, new Vector3(blockSize, 0.3f, blockSize),
                        park ? parkMat : plateMat, true, false);

                    if (park)
                        BuildPark(buildingRoot, center, rng, trunkMat, leafMat);
                    else
                        BuildLots(buildingRoot, center, district, bi, bj, rng);
                }
            }

            // Объединяем статику, чтобы не было тысяч draw call-ов.
            StaticBatchingUtility.Combine(roadRoot.gameObject);
            StaticBatchingUtility.Combine(plateRoot.gameObject);
            StaticBatchingUtility.Combine(buildingRoot.gameObject);

            IsGenerated = true;
        }

        public void Clear()
        {
            IsGenerated = false;
            shops.Clear();
            districts = null;
            if (root != null)
            {
                if (Application.isPlaying) Destroy(root.gameObject);
                else DestroyImmediate(root.gameObject);
                root = null;
            }
        }

        DistrictType PickDistrict(int bi, int bj, System.Random rng)
        {
            float d = Mathf.Max(Mathf.Abs(bi + 0.5f), Mathf.Abs(bj + 0.5f));
            double roll = rng.NextDouble();

            if (d <= 1.5f) return DistrictType.Downtown;
            if (roll < 0.10) return DistrictType.GreenBelt;
            if (d > 2.5f && roll < 0.22) return DistrictType.Industrial;
            if (d <= 2.5f) return DistrictType.Commercial;
            if (d <= 3.5f) return DistrictType.Residential;
            return DistrictType.Suburban;
        }

        void BuildLots(Transform parent, Vector3 center, DistrictType district, int bi, int bj, System.Random rng)
        {
            const float margin = 3f;
            const float gap = 2f;
            float inner = blockSize - margin * 2f;
            float lot = (inner - gap) * 0.5f;
            float step = (lot + gap) * 0.5f;
            float plateTop = 0.15f;

            string[] palette = PaletteFor(district);

            for (int a = 0; a < 2; a++)
            {
                for (int b = 0; b < 2; b++)
                {
                    if (district != DistrictType.Downtown && rng.NextDouble() < 0.05)
                        continue;

                    Vector3 lotCenter = center + new Vector3((a == 0 ? -step : step), 0f, (b == 0 ? -step : step));
                    float fw = lot * Range(rng, 0.78f, 1f);
                    float fd = lot * Range(rng, 0.78f, 1f);
                    float height = HeightFor(district, rng);

                    bool shop = (district == DistrictType.Commercial || district == DistrictType.Downtown ||
                                 district == DistrictType.Residential) && rng.NextDouble() < 0.12;

                    if (shop)
                    {
                        fw = lot;
                        fd = lot;
                        height = 6f;
                    }
                    else if (district == DistrictType.Suburban)
                    {
                        fw = lot * Range(rng, 0.45f, 0.7f);
                        fd = lot * Range(rng, 0.45f, 0.7f);
                    }
                    else if (district == DistrictType.Industrial)
                    {
                        fw = lot;
                        fd = lot;
                    }

                    float ox = (lot - fw) * 0.5f * Range(rng, -1f, 1f);
                    float oz = (lot - fd) * 0.5f * Range(rng, -1f, 1f);

                    Color color = Hex(palette[rng.Next(palette.Length)]);
                    Vector3 pos = new Vector3(lotCenter.x + ox, plateTop + height * 0.5f, lotCenter.z + oz);
                    Box("Building", parent, pos, new Vector3(fw, height, fd), GetMaterial(color), true, true);

                    if (shop)
                        BuildShop(parent, center, lotCenter, lot, a, b, bi, bj, district, rng);
                }
            }
        }

        void BuildShop(Transform parent, Vector3 blockCenter, Vector3 lotCenter, float lot,
            int a, int b, int bi, int bj, DistrictType district, System.Random rng)
        {
            // Фасадом магазин смотрит наружу квартала, на ближайшую дорогу.
            bool alongX = rng.NextDouble() < 0.5;
            Vector3 normal = alongX
                ? new Vector3(a == 0 ? -1f : 1f, 0f, 0f)
                : new Vector3(0f, 0f, b == 0 ? -1f : 1f);

            int type = rng.Next(0, SignColors.Length);
            float signW = lot * 0.6f;
            Vector3 signSize = alongX ? new Vector3(0.3f, 1.4f, signW) : new Vector3(signW, 1.4f, 0.3f);
            Vector3 signPos = lotCenter + normal * (lot * 0.5f + 0.15f);
            signPos.y = 0.15f + 4.2f;
            Box("ShopSign", parent, signPos, signSize, GetMaterial(Hex(SignColors[type])), false, false);

            // Точка магазина: у края плиты (бордюра) напротив фасада.
            Vector3 point = lotCenter;
            point += normal * (blockSize * 0.5f - Vector3.Dot(lotCenter - blockCenter, normal));
            point.y = 0f;

            shops.Add(new ShopPointData
            {
                shopId = seed + ":" + bi + ":" + bj + ":" + a + b,
                position = point,
                approachDirection = -normal,
                storefrontType = type,
                district = district
            });
        }

        void BuildPark(Transform parent, Vector3 center, System.Random rng, Material trunkMat, Material leafMat)
        {
            int count = 8;
            for (int i = 0; i < count; i++)
            {
                float x = center.x + Range(rng, -blockSize * 0.4f, blockSize * 0.4f);
                float z = center.z + Range(rng, -blockSize * 0.4f, blockSize * 0.4f);
                float trunkH = Range(rng, 2.5f, 3.5f);
                float crown = Range(rng, 3.5f, 5f);

                Box("Trunk", parent, new Vector3(x, 0.15f + trunkH * 0.5f, z),
                    new Vector3(0.6f, trunkH, 0.6f), trunkMat, true, true);
                Box("Crown", parent, new Vector3(x, 0.15f + trunkH + crown * 0.5f, z),
                    new Vector3(crown, crown, crown), leafMat, false, true);
            }
        }

        string[] PaletteFor(DistrictType district)
        {
            switch (district)
            {
                case DistrictType.Downtown: return DowntownColors;
                case DistrictType.Commercial: return CommercialColors;
                case DistrictType.Industrial: return IndustrialColors;
                case DistrictType.Suburban: return SuburbanColors;
                default: return ResidentialColors;
            }
        }

        static float HeightFor(DistrictType district, System.Random rng)
        {
            switch (district)
            {
                case DistrictType.Downtown: return Range(rng, 30f, 90f);
                case DistrictType.Commercial: return Range(rng, 14f, 40f);
                case DistrictType.Industrial: return Range(rng, 6f, 12f);
                case DistrictType.Suburban: return Range(rng, 4f, 7f);
                default: return Range(rng, 8f, 22f);
            }
        }

        // ---------------------------------------------------------------- помощники
        Transform Group(string name)
        {
            Transform t = new GameObject(name).transform;
            t.SetParent(root, false);
            return t;
        }

        GameObject Box(string name, Transform parent, Vector3 center, Vector3 size,
            Material material, bool collider, bool castShadows)
        {
            GameObject go = GameObject.CreatePrimitive(PrimitiveType.Cube);
            go.name = name;
            Transform t = go.transform;
            t.SetParent(parent, false);
            t.localPosition = center;
            t.localScale = size;

            MeshRenderer r = go.GetComponent<MeshRenderer>();
            r.sharedMaterial = material;
            r.shadowCastingMode = castShadows
                ? UnityEngine.Rendering.ShadowCastingMode.On
                : UnityEngine.Rendering.ShadowCastingMode.Off;

            if (!collider)
            {
                Collider c = go.GetComponent<Collider>();
                if (c != null)
                {
                    if (Application.isPlaying) Destroy(c);
                    else DestroyImmediate(c);
                }
            }

            return go;
        }

        Material GetBaseMaterial()
        {
            if (baseMaterial != null) return baseMaterial;

            // Материал по умолчанию у примитива всегда подходит текущему рендер-пайплайну
            // и гарантированно попадает в билд (в отличие от Shader.Find).
            GameObject probe = GameObject.CreatePrimitive(PrimitiveType.Cube);
            baseMaterial = probe.GetComponent<MeshRenderer>().sharedMaterial;
            if (Application.isPlaying) Destroy(probe);
            else DestroyImmediate(probe);
            return baseMaterial;
        }

        static Color Hex(string hex)
        {
            return ColorUtility.TryParseHtmlString(hex, out Color c) ? c : Color.magenta;
        }

        static float Range(System.Random rng, float lo, float hi)
        {
            return lo + (float)rng.NextDouble() * (hi - lo);
        }

        static int Hash(int seed, int a, int b)
        {
            unchecked
            {
                int h = seed;
                h = h * 31 + a * 73856093;
                h = h * 31 + b * 19349663;
                return h;
            }
        }
    }
}
