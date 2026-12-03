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

        public bool Contains(int chunkX, int chunkZ)
        {
            return chunkX >= minChunkX && chunkX <= maxChunkX &&
                   chunkZ >= minChunkZ && chunkZ <= maxChunkZ;
        }

        public bool TryGetAddress(int chunkX, int chunkZ, out string address)
        {
            Vector2Int coordinate = new Vector2Int(chunkX, chunkZ);
            if (chunks != null)
            {
                for (int i = 0; i < chunks.Length; i++)
                {
                    BakedChunkEntry entry = chunks[i];
                    if (entry != null && entry.coordinate == coordinate &&
                        !string.IsNullOrWhiteSpace(entry.address))
                    {
                        address = entry.address;
                        return true;
                    }
                }
            }

            address = null;
            return false;
        }
    }
}