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
    /// Подгружает чанки вокруг target и выгружает дальние.
    /// Генерация и построение ограничены бюджетом кадра; незавершённая загрузка безопасно отменяется.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class ChunkStreamer : MonoBehaviour
    {
        public WorldConfig config;
        public Transform target;
        [Tooltip("Постепенно загрузить стартовую область после запуска, не блокируя главный поток.")]
        public bool preloadAtStart = true;

        public event Action<ChunkView> ChunkLoaded;
        public event Action<ChunkView> ChunkUnloaded;

        readonly Dictionary<Vector2Int, ChunkView> chunks = new Dictionary<Vector2Int, ChunkView>();
        ChunkBuilder builder;
        GameObject pendingChunkRoot;
        bool busy;
        bool preloading;
        int loadRadius;
        int unloadRadius;
        float budgetMs;

        public IReadOnlyDictionary<Vector2Int, ChunkView> Chunks => chunks;
        public int LoadedChunkCount => chunks.Count;
        public int ActiveSeed => NoiseUtil.Seed;

        void Awake()
        {
            if (config == null)
            {
                Debug.LogError("ChunkStreamer: назначьте WorldConfig.", this);
                enabled = false;
                return;
            }

            loadRadius = Mathf.Clamp(config.loadRadius, 1, 4);
            unloadRadius = Mathf.Clamp(config.unloadRadius, loadRadius + 1, 6);
            budgetMs = float.IsNaN(config.chunkBudgetMs) || float.IsInfinity(config.chunkBudgetMs)
                ? 2f
                : Mathf.Clamp(config.chunkBudgetMs, 0.1f, 10f);

            NoiseUtil.Seed = config.seed != 0 ? config.seed : Random.Range(1, int.MaxValue);
            builder = new ChunkBuilder(config);
        }

        void Start()
        {
            if (preloadAtStart && target != null)
            {
                preloading = true;
                StartCoroutine(PreloadRoutine());
            }
        }

        void Update()
        {
            if (target == null) return;

            Vector2Int center = ChunkAt(target.position);

            // Не изменяем Dictionary внутри foreach: удаление выполняется после выхода из перечислителя.
            bool hasUnload = false;
            Vector2Int unloadKey = default;
            ChunkView unloadView = null;

            foreach (var pair in chunks)
            {
                if (Mathf.Abs(pair.Key.x - center.x) > unloadRadius ||
                    Mathf.Abs(pair.Key.y - center.y) > unloadRadius)
                {
                    hasUnload = true;
                    unloadKey = pair.Key;
                    unloadView = pair.Value;
                    break;
                }
            }

            if (hasUnload)
            {
                chunks.Remove(unloadKey);
                RaiseUnloaded(unloadView);
                if (unloadView != null) Destroy(unloadView.gameObject);
            }

            if (busy || preloading) return;

            // Ближайший отсутствующий чанк в квадрате loadRadius.
            Vector2Int best = default;
            int bestDistance = int.MaxValue;

            for (int dx = -loadRadius; dx <= loadRadius; dx++)
            {
                for (int dz = -loadRadius; dz <= loadRadius; dz++)
                {
                    Vector2Int candidate = new Vector2Int(center.x + dx, center.y + dz);
                    int distance = dx * dx + dz * dz;

                    if (!chunks.ContainsKey(candidate) && distance < bestDistance)
                    {
                        bestDistance = distance;
                        best = candidate;
                    }
                }
            }

            if (bestDistance != int.MaxValue)
                StartCoroutine(LoadRoutine(best));
        }

        IEnumerator PreloadRoutine()
        {
            Vector2Int center = ChunkAt(target.position);

            // Загружаем от центра наружу. Каждый чанк проходит через тот же бюджетированный путь,
            // что и обычная потоковая подгрузка.
            for (int ring = 0; ring <= loadRadius; ring++)
            {
                for (int dx = -ring; dx <= ring; dx++)
                {
                    for (int dz = -ring; dz <= ring; dz++)
                    {
                        if (Mathf.Max(Mathf.Abs(dx), Mathf.Abs(dz)) != ring) continue;

                        Vector2Int coordinate = new Vector2Int(center.x + dx, center.y + dz);
                        if (chunks.ContainsKey(coordinate)) continue;

                        yield return StartCoroutine(LoadRoutine(coordinate));
                    }
                }
            }

            preloading = false;
        }

        IEnumerator LoadRoutine(Vector2Int coordinate)
        {
            busy = true;
            Exception failure = null;
            IEnumerator work = BuildChunkRoutine(coordinate);

            // Вызываем MoveNext отдельно, чтобы перехватить исключения из вложенного iterator.
            // Нельзя помещать yield return в try/catch в C# iterator, поэтому обработка разделена.
            while (true)
            {
                bool moved = false;
                object current = null;

                try
                {
                    moved = work.MoveNext();
                    if (moved) current = work.Current;
                }
                catch (Exception exception)
                {
                    failure = exception;
                }

                if (failure != null || !moved) break;
                yield return current;
            }

            if (pendingChunkRoot != null)
            {
                Destroy(pendingChunkRoot);
                pendingChunkRoot = null;
            }

            if (failure != null)
                Debug.LogException(failure, this);

            busy = false;
        }

        IEnumerator BuildChunkRoutine(Vector2Int coordinate)
        {
            var data = new ChunkData(coordinate.x, coordinate.y);
            var stopwatch = Stopwatch.StartNew();

            var generator = new ChunkGenerator(data).Run();
            while (generator.MoveNext())
            {
                if (!StillNeeded(coordinate)) yield break;

                if (stopwatch.Elapsed.TotalMilliseconds >= budgetMs)
                {
                    yield return null;
                    stopwatch.Restart();
                }
            }

            if (!StillNeeded(coordinate)) yield break;

            pendingChunkRoot = NewChunkObject(coordinate);
            ChunkView view = pendingChunkRoot.AddComponent<ChunkView>();

            IEnumerator build = builder.Build(data, view);
            while (build.MoveNext())
            {
                if (!StillNeeded(coordinate)) yield break;

                if (stopwatch.Elapsed.TotalMilliseconds >= budgetMs)
                {
                    yield return null;
                    stopwatch.Restart();
                }
            }

            if (!StillNeeded(coordinate)) yield break;

            chunks[coordinate] = view;
            pendingChunkRoot = null;
            RaiseLoaded(view);
        }

        bool StillNeeded(Vector2Int coordinate)
        {
            if (target == null) return false;

            Vector2Int center = ChunkAt(target.position);
            return Mathf.Abs(coordinate.x - center.x) <= unloadRadius &&
                   Mathf.Abs(coordinate.y - center.y) <= unloadRadius;
        }

        static Vector2Int ChunkAt(Vector3 position)
        {
            return new Vector2Int(
                Mathf.FloorToInt(position.x / CH),
                Mathf.FloorToInt(position.z / CH));
        }

        GameObject NewChunkObject(Vector2Int coordinate)
        {
            var go = new GameObject($"Chunk {coordinate.x},{coordinate.y}");
            go.transform.SetParent(transform, false);
            return go;
        }

        void RaiseLoaded(ChunkView view)
        {
            try { ChunkLoaded?.Invoke(view); }
            catch (Exception exception) { Debug.LogException(exception, this); }
        }

        void RaiseUnloaded(ChunkView view)
        {
            try { ChunkUnloaded?.Invoke(view); }
            catch (Exception exception) { Debug.LogException(exception, this); }
        }

        void OnDisable()
        {
            StopAllCoroutines();
            busy = false;
            preloading = false;

            // В случае отключения во время сборки корневой объект ещё не находится в словаре.
            if (pendingChunkRoot != null)
            {
                Destroy(pendingChunkRoot);
                pendingChunkRoot = null;
            }
        }

        void OnDestroy()
        {
            foreach (var pair in chunks)
            {
                RaiseUnloaded(pair.Value);
                if (pair.Value != null) Destroy(pair.Value.gameObject);
            }

            chunks.Clear();

            if (pendingChunkRoot != null)
            {
                Destroy(pendingChunkRoot);
                pendingChunkRoot = null;
            }
        }

        /// <summary>Высота земли в мировой точке — для спавна игрока и транспорта.</summary>
        public static float GroundHeight(float x, float z) => Ground(x, z);
    }
}