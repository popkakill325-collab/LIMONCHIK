using System.Collections.Generic;
using UnityEngine;

namespace NeonCity
{
    /// <summary>
    /// Applies a deterministic Kenney Prototype Textures variant to procedural
    /// materials. The textures are optional and can be installed from the source ZIP
    /// with Neon City > Import Kenney Prototype Textures.
    /// </summary>
    public static class NeonCityPrototypeTextures
    {
        static readonly string[] Colors = { "Dark", "Green", "Light", "Orange", "Purple", "Red" };
        static readonly Dictionary<string, Texture2D> Cache = new Dictionary<string, Texture2D>();
        static readonly HashSet<string> Missing = new HashSet<string>();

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

        static Texture2D Load(string color, int pattern)
        {
            string key = color + "/" + pattern;
            if (Cache.TryGetValue(key, out Texture2D cached))
                return cached;

            string resourcePath = "NeonCity/PrototypeTextures/" + color + "/texture_" +
                                  pattern.ToString("00");
            Texture2D texture = Resources.Load<Texture2D>(resourcePath);
            Cache[key] = texture;

            if (texture == null && Missing.Add(key))
                Debug.LogWarning("NeonCity prototype texture is missing: Resources/" + resourcePath);

            return texture;
        }

        public static void Apply(Material material, string materialKey)
        {
            if (material == null || string.IsNullOrEmpty(materialKey))
                return;

            uint hash = Hash(materialKey);
            string color = Colors[hash % (uint)Colors.Length];
            int pattern = (int)((hash >> 8) % 13u) + 1;
            Texture2D texture = Load(color, pattern);
            if (texture == null)
                return;

            if (material.HasProperty("_BaseMap"))
                material.SetTexture("_BaseMap", texture);
            if (material.HasProperty("_MainTex"))
                material.SetTexture("_MainTex", texture);

            material.enableInstancing = true;
        }
    }
}