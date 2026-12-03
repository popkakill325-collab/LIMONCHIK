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

        [NonSerialized] Dictionary<Vector2Int, string> addressLookup;

        void OnEnable()
        {
            addressLookup = null;
        }

        void OnValidate()
        {
            // The manifest is edited as a serialized array in the Inspector.
            // Rebuild lazily after validation so the runtime index never goes stale.
            addressLookup = null;
        }

        void EnsureAddressLookup()
        {
            if (addressLookup != null)
                return;

            int capacity = chunks != null ? chunks.Length : 0;
            var lookup = new Dictionary<Vector2Int, string>(capacity);

            if (chunks != null)
            {
                for (int i = 0; i < chunks.Length; i++)
                {
                    BakedChunkEntry entry = chunks[i];
                    if (entry == null || string.IsNullOrWhiteSpace(entry.address))
                        continue;

                    // Preserve the original array lookup behavior: the first valid
                    // entry for a coordinate wins if a malformed manifest has duplicates.
                    if (!lookup.ContainsKey(entry.coordinate))
                        lookup.Add(entry.coordinate, entry.address);
                }
            }

            addressLookup = lookup;
        }

        public bool Contains(int chunkX, int chunkZ)
        {
            return chunkX >= minChunkX && chunkX <= maxChunkX &&
                   chunkZ >= minChunkZ && chunkZ <= maxChunkZ;
        }

        public bool TryGetAddress(int chunkX, int chunkZ, out string address)
        {
            EnsureAddressLookup();
            return addressLookup.TryGetValue(new Vector2Int(chunkX, chunkZ), out address);
        }
    }
}