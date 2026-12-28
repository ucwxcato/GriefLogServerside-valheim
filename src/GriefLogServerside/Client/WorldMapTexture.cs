using System.Collections.Generic;
using HarmonyLib;
using Unity.Collections;
using UnityEngine;

namespace GriefLogServerside.Client
{
    /// <summary>A calm, fog-free map made from the game's own map data. Made once per world.</summary>
    internal static class WorldMapTexture
    {
        private const float WaterLevel = 30f;
        private const float WorldRadius = 10500f;
        internal static readonly Color32 Outside = new Color32(16, 19, 23, 255);

        private static long _world;
        internal static Texture2D Texture { get; private set; }
        /// <summary>Width of the texture in meters. Its center is the world's center.</summary>
        internal static float Size { get; private set; } = 24576f;

        internal static void Prepare()
        {
            Minimap map = Minimap.instance;
            if (map == null || map.m_mapTexture == null || ZNet.instance == null) return;
            long world = ZNet.instance.GetWorldUID();
            if (Texture != null && _world == world) return;

            var heightTexture = (Texture2D)AccessTools.Field(typeof(Minimap), "m_heightTexture").GetValue(map);
            Color32[] biomes = map.m_mapTexture.GetPixels32();
            NativeArray<ushort> halfHeights = heightTexture.GetRawTextureData<ushort>();
            int size = map.m_textureSize;
            var heights = new float[size * size];
            for (int i = 0; i < heights.Length; i++) heights[i] = Mathf.HalfToFloat(halfHeights[i]);

            Set(Paint(biomes, heights, size, map.m_pixelSize, BiomeColors(map)), size, size * map.m_pixelSize);
            _world = world;
        }

        internal static void Set(Color32[] pixels, int size, float meters)
        {
            if (Texture != null) Object.Destroy(Texture);
            Texture = new Texture2D(size, size, TextureFormat.RGBA32, true) { wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Trilinear };
            Texture.SetPixels32(pixels);
            Texture.Apply(true, true);
            Size = meters;
        }

        private static Dictionary<int, Color> BiomeColors(Minimap map)
        {
            return new Dictionary<int, Color>
            {
                [Key(map.m_meadowsColor)] = Rgb(0x6E8455),
                [Key(map.m_blackforestColor)] = Rgb(0x46604A),
                [Key(map.m_swampColor)] = Rgb(0x6B5D4C),
                [Key(map.m_heathColor)] = Rgb(0xA59A5E),
                [Key((Color)AccessTools.Field(typeof(Minimap), "m_mistlandsColor").GetValue(map))] = Rgb(0x55505F),
                [Key(map.m_ashlandsColor)] = Rgb(0x7A4840),
                // Mountain and Deep North share white.
                [Key(map.m_mountainColor)] = Rgb(0xB4BCC4),
                [Key(map.m_deepnorthColor)] = Rgb(0xB4BCC4)
            };
        }

        private static Color32[] Paint(Color32[] biomes, float[] heights, int size, float meters, Dictionary<int, Color> colors)
        {
            var result = new Color32[biomes.Length];
            Color deep = Rgb(0x1C2A37), shallow = Rgb(0x33495A), fallback = Rgb(0x77776F);
            float half = size / 2f, limit = WorldRadius / meters;
            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    int i = y * size + x;
                    float dx = x + 0.5f - half, dy = y + 0.5f - half;
                    if (dx * dx + dy * dy > limit * limit) { result[i] = Outside; continue; }

                    float h = heights[i];
                    if (h < WaterLevel)
                    {
                        result[i] = Color.Lerp(shallow, deep, (WaterLevel - h) / 25f);
                        continue;
                    }
                    if (!colors.TryGetValue(Key(biomes[i]), out Color c)) c = fallback;
                    // Light from the north-west.
                    float slope = h - heights[Mathf.Min(size - 1, y + 1) * size + Mathf.Max(0, x - 1)];
                    c *= Mathf.Clamp(0.92f + slope / meters * 0.45f, 0.6f, 1.2f);
                    c.a = 1f;
                    result[i] = c;
                }
            }
            return result;
        }

        private static int Key(Color32 c) => (c.r << 16) | (c.g << 8) | c.b;

        private static Color Rgb(int rgb) => new Color32((byte)(rgb >> 16), (byte)(rgb >> 8), (byte)rgb, 255);
    }
}
