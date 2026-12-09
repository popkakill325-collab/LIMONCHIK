using System.Collections.Generic;
using UnityEngine;

namespace NeonCity
{
    /// <summary>Deterministic Kenney prototype pattern and palette assignment for procedural materials.</summary>
    public static class NeonCityPrototypeTextures
    {
        static readonly Color32[] Palette =
        {
            new Color32(56, 62, 70, 255),   // Dark
            new Color32(25, 190, 92, 255),  // Green
            new Color32(198, 204, 210, 255),// Light
            new Color32(255, 136, 0, 255),  // Orange
            new Color32(157, 50, 230, 255), // Purple
            new Color32(239, 24, 64, 255)   // Red
        };

        static readonly Dictionary<int, Texture2D> Cache = new Dictionary<int, Texture2D>();
        static readonly HashSet<int> Missing = new HashSet<int>();

        static uint Hash(string value)
        {
            unchecked
            {
                uint hash = 2166136261;
                for (int i = 0; i < value.Length; i++)
                {
                    hash ^= value[i];
                    hash *= 16777619;
                }
                return hash;
            }
        }

        public static void ClearCache()
        {
            Cache.Clear();
            Missing.Clear();
        }

        static Texture2D Load(int pattern)
        {
            if (Cache.TryGetValue(pattern, out Texture2D cached))
                return cached;

            string resourcePath = "NeonCity/PrototypeTextures/texture_" + pattern.ToString("00");
            Texture2D texture = Resources.Load<Texture2D>(resourcePath);
            Cache[pattern] = texture;

            if (texture == null && Missing.Add(pattern))
                Debug.LogWarning("NeonCity prototype texture is missing: Resources/" + resourcePath);

            return texture;
        }

        public static void Apply(Material material, string materialKey)
        {
            if (material == null || string.IsNullOrEmpty(materialKey))
                return;

            uint hash = Hash(materialKey);
            int paletteIndex = (int)(hash % (uint)Palette.Length);
            int pattern = (int)((hash >> 8) % 13u) + 1;
            Texture2D texture = Load(pattern);
            if (texture == null)
                return;

            if (material.HasProperty("_BaseMap"))
            {
                material.SetTexture("_BaseMap", texture);
                material.SetColor("_BaseColor", Palette[paletteIndex]);
            }
            if (material.HasProperty("_MainTex"))
            {
                material.SetTexture("_MainTex", texture);
                material.SetColor("_Color", Palette[paletteIndex]);
            }
        }
    }
}