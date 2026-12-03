using System;
using System.Collections.Generic;
using UnityEngine;

namespace NeonCity
{
    /// <summary>
    /// Runtime handle for a baked chunk. Geometry and materials are persistent prefab assets;
    /// only the small road graph is retained as gameplay metadata.
    /// </summary>
    public sealed class ChunkView : MonoBehaviour
    {
        public int cx;
        public int cz;
        public RoadLine[] roadSegments = new RoadLine[0];
        public Vector3[] shopPoints = new Vector3[0];

        [NonSerialized] public ChunkData data;
        [NonSerialized] public readonly List<Mesh> meshes = new List<Mesh>();

        void OnDestroy()
        {
            // Baked prefabs have no transient meshes in this list. Legacy-built chunks can own them.
            foreach (Mesh mesh in meshes)
                if (mesh != null) Destroy(mesh);

            meshes.Clear();
        }
    }
}