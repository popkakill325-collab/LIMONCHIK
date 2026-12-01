using System;
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics;
using UnityEngine;
using static NeonCity.WorldMath;
using Debug = UnityEngine.Debug;
using Random = UnityEngine.Random;

namespace NeonCity
{
    /// <summary>
    /// Подгружает чанки вокруг target (игрок/камера) и выгружает дальние.
    /// Постройка идёт порциями по config.chunkBudgetMs мс на кадр, по одному чанку за раз — без просадок FPS.
    /// </summary>
    public class ChunkStreamer : MonoBehaviour
    {
        public WorldConfig config;
        public Transform target;
        [Tooltip("Построить чанки вокруг старта сразу, до первого кадра (на загрузке)")] public bool preloadAtStart = true;

        public event Action<ChunkView> ChunkLoaded;
        public event Action<ChunkView> ChunkUnloaded;

        readonly Dictionary<Vector2Int, ChunkView> chunks = new Dictionary<Vector2Int, ChunkView>();
        ChunkBuilder builder;
        bool busy;

        public IReadOnlyDictionary<Vector2Int, ChunkView> Chunks => chunks;

        void Awake()
        {
            if (config == null) { Debug.LogError("ChunkStreamer: назначьте WorldConfig"); enabled = false; return; }
            NoiseUtil.Seed = config.seed != 0 ? config.seed : Random.Range(1, 65000);
            builder = new ChunkBuilder(config);
        }

        void Start()
        {
            if (!preloadAtStart || target == null) return;
            var c = ChunkAt(target.position);
            for (int dx = -config.loadRadius; dx <= config.loadRadius; dx++)
                for (int dz = -config.loadRadius; dz <= config.loadRadius; dz++)
                    BuildNow(new Vector2Int(c.x + dx, c.y + dz));
        }

        static Vector2Int ChunkAt(Vector3 p) => new Vector2Int(Mathf.FloorToInt(p.x / CH), Mathf.FloorToInt(p.z / CH));

        void Update()
        {
            if (target == null) return;
            var c = ChunkAt(target.position);

            // выгрузка: не больше одного чанка за кадр
            foreach (var kv in chunks)
                if (Mathf.Abs(kv.Key.x - c.x) > config.unloadRadius || Mathf.Abs(kv.Key.y - c.y) > config.unloadRadius)
                {
                    ChunkUnloaded?.Invoke(kv.Value);
                    Destroy(kv.Value.gameObject);
                    chunks.Remove(kv.Key);
                    break;
                }

            if (busy) return;
            // ближайший недостающий чанк
            Vector2Int best = default; int bestD = int.MaxValue;
            for (int dx = -config.loadRadius; dx <= config.loadRadius; dx++)
                for (int dz = -config.loadRadius; dz <= config.loadRadius; dz++)
                {
                    var k = new Vector2Int(c.x + dx, c.y + dz);
                    int dd = dx * dx + dz * dz;
                    if (!chunks.ContainsKey(k) && dd < bestD) { bestD = dd; best = k; }
                }
            if (bestD != int.MaxValue) StartCoroutine(LoadRoutine(best));
        }

        IEnumerator LoadRoutine(Vector2Int c)
        {
            busy = true;
            var data = new ChunkData(c.x, c.y);
            var sw = Stopwatch.StartNew();

            var gen = new ChunkGenerator(data).Run();
            while (gen.MoveNext())
                if (sw.Elapsed.TotalMilliseconds >= config.chunkBudgetMs) { yield return null; sw.Restart(); }

            var go = NewChunkObject(c);
            var view = go.AddComponent<ChunkView>();
            var b = builder.Build(data, view);
            while (b.MoveNext())
                if (sw.Elapsed.TotalMilliseconds >= config.chunkBudgetMs) { yield return null; sw.Restart(); }

            chunks[c] = view;
            ChunkLoaded?.Invoke(view);
            busy = false;
        }

        void BuildNow(Vector2Int c)
        {
            if (chunks.ContainsKey(c)) return;
            var data = new ChunkData(c.x, c.y);
            var gen = new ChunkGenerator(data).Run();
            while (gen.MoveNext()) { }
            var go = NewChunkObject(c);
            var view = go.AddComponent<ChunkView>();
            var b = builder.Build(data, view);
            while (b.MoveNext()) { }
            chunks[c] = view;
            ChunkLoaded?.Invoke(view);
        }

        GameObject NewChunkObject(Vector2Int c)
        {
            var go = new GameObject($"Chunk {c.x},{c.y}");
            go.transform.SetParent(transform, false);
            return go;
        }

        /// <summary>Высота земли в точке мира — удобно для спавна машин и игрока.</summary>
        public static float GroundHeight(float x, float z) => Ground(x, z);
    }
}
