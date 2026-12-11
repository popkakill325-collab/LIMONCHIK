using System;
using System.Collections.Generic;
using UnityEngine;

namespace NeonCity
{
    [System.Serializable]
    public sealed class BakedChunkEntry
    {
        public Vector2Int coordinate;
        public string address;
        public string contentHash;
    }

    [CreateAssetMenu(menuName = "Neon City/Baked City Manifest", fileName = "CityManifest")]
    public sealed class BakedCityManifest : ScriptableObject
    {
        public string buildId;
        public int seed;
        public int minChunkX;
        public int maxChunkX;
        public int minChunkZ;
        public int maxChunkZ;
        public BakedChunkEntry[] chunks = new BakedChunkEntry[0];

        [NonSerialized] Dictionary<Vector2Int, BakedChunkEntry> entryLookup;

        void OnEnable()
        {
            entryLookup = null;
        }

        void OnValidate()
        {
            // The manifest is edited as a serialized array in the Inspector.
            // Rebuild lazily after validation so the runtime index never goes stale.
            entryLookup = null;
        }

        void EnsureAddressLookup()
        {
            if (entryLookup != null)
                return;

            int capacity = chunks != null ? chunks.Length : 0;
            var lookup = new Dictionary<Vector2Int, BakedChunkEntry>(capacity);

            if (chunks != null)
            {
                for (int i = 0; i < chunks.Length; i++)
                {
                    BakedChunkEntry entry = chunks[i];
                    if (entry == null || string.IsNullOrWhiteSpace(entry.address) || string.IsNullOrWhiteSpace(entry.contentHash))
                        continue;

                    // Preserve the original array lookup behavior: the first valid
                    // entry for a coordinate wins if a malformed manifest has duplicates.
                    if (!lookup.ContainsKey(entry.coordinate))
                        lookup.Add(entry.coordinate, entry);
                }
            }

            entryLookup = lookup;
        }

        /// <summary>Checks serialized manifest data before the runtime streamer starts loading content.</summary>
        public bool TryValidate(out string error)
        {
            if (maxChunkX < minChunkX || maxChunkZ < minChunkZ)
            {
                error = "Chunk bounds are inverted.";
                return false;
            }

            if (chunks == null || chunks.Length == 0)
            {
                error = "The manifest contains no chunk entries.";
                return false;
            }

            long width = (long)maxChunkX - minChunkX + 1L;
            long depth = (long)maxChunkZ - minChunkZ + 1L;
            if (width <= 0L || depth <= 0L ||
                width > 4096L || depth > 4096L || width > 4096L / depth)
            {
                error = "The manifest region exceeds the supported 4096-chunk limit.";
                return false;
            }

            long expectedChunkCount = width * depth;

            if (chunks.Length != expectedChunkCount)
            {
                error = "The manifest region requires " + expectedChunkCount +
                        " chunk entries, but contains " + chunks.Length + ".";
                return false;
            }

            var coordinates = new HashSet<Vector2Int>();
            var addresses = new HashSet<string>(StringComparer.Ordinal);

            for (int i = 0; i < chunks.Length; i++)
            {
                BakedChunkEntry entry = chunks[i];
                if (entry == null)
                {
                    error = "Chunk entry " + i + " is null.";
                    return false;
                }

                if (string.IsNullOrWhiteSpace(entry.address))
                {
                    error = "Chunk entry " + i + " has an empty Addressables address.";
                    return false;
                }

                if (string.IsNullOrWhiteSpace(entry.contentHash))
                {
                    error = "Chunk entry " + i + " has no content hash.";
                    return false;
                }

                Vector2Int coordinate = entry.coordinate;
                if (coordinate.x < minChunkX || coordinate.x > maxChunkX ||
                    coordinate.y < minChunkZ || coordinate.y > maxChunkZ)
                {
                    error = "Chunk " + coordinate + " is outside the manifest bounds.";
                    return false;
                }

                if (!coordinates.Add(coordinate))
                {
                    error = "Duplicate chunk coordinate: " + coordinate + ".";
                    return false;
                }

                if (!addresses.Add(entry.address))
                {
                    error = "Duplicate Addressables address: " + entry.address + ".";
                    return false;
                }
            }

            for (long x = minChunkX; x <= maxChunkX; x++)
            {
                for (long z = minChunkZ; z <= maxChunkZ; z++)
                {
                    if (!coordinates.Contains(new Vector2Int((int)x, (int)z)))
                    {
                        error = "The manifest is missing chunk (" + x + ", " + z + ").";
                        return false;
                    }
                }
            }

            error = null;
            return true;
        }

        /// <summary>
        /// Verifies that this manifest describes exactly the configured world region and seed.
        /// Editor, runtime and CI must share this contract.
        /// </summary>
        public bool MatchesConfig(WorldConfig config, out string error)
        {
            if (config == null)
            {
                error = "WorldConfig is null.";
                return false;
            }

            if (!TryValidate(out error))
                return false;

            if (!config.TryGetBakeChunkCount(out int expectedChunkCount, out error))
                return false;

            if (seed != config.seed)
            {
                error = "Manifest seed does not match WorldConfig seed.";
                return false;
            }

            if (minChunkX != config.minChunkX || maxChunkX != config.maxChunkX ||
                minChunkZ != config.minChunkZ || maxChunkZ != config.maxChunkZ)
            {
                error = "Manifest bounds do not match the configured bake region.";
                return false;
            }

            if (chunks.Length != expectedChunkCount)
            {
                error = "Manifest chunk count does not match the configured bake region.";
                return false;
            }

            error = null;
            return true;
        }

        public bool Contains(int chunkX, int chunkZ)
        {
            return chunkX >= minChunkX && chunkX <= maxChunkX &&
                   chunkZ >= minChunkZ && chunkZ <= maxChunkZ;
        }

        public bool TryGetChunk(int chunkX, int chunkZ, out BakedChunkEntry entry)
        {
            EnsureAddressLookup();
            return entryLookup.TryGetValue(new Vector2Int(chunkX, chunkZ), out entry);
        }

        public bool TryGetAddress(int chunkX, int chunkZ, out string address)
        {
            if (TryGetChunk(chunkX, chunkZ, out BakedChunkEntry entry))
            {
                address = entry.address;
                return true;
            }

            address = null;
            return false;
        }
    }
}