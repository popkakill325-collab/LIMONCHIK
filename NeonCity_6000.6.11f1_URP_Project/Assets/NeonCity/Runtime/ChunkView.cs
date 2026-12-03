using System.Collections.Generic;
using UnityEngine;

namespace NeonCity
{
    /// <summary>Висит на корне чанка. Хранит данные и владеет процедурными мешами — уничтожает их при выгрузке (без утечек).</summary>
    public class ChunkView : MonoBehaviour
    {
        public ChunkData data;
        public readonly List<Mesh> meshes = new List<Mesh>();

        void OnDestroy()
        {
            foreach (var m in meshes) if (m != null) Destroy(m);
            meshes.Clear();
        }
    }
}
