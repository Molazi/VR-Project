using System.Collections.Generic;
using UnityEngine;

// Точный кэш шума по узлам heightmap: значение считается один раз на (узел, слой)
// и переиспользуется. Без интерполяции — результат идентичен прямому вызову.
public static class TerrainNoiseCache
{
    private const int ChunkBits = 6;
    private const int ChunkSize = 1 << ChunkBits;
    private const int ChunkMask = ChunkSize - 1;

    [Tooltip("Потолок числа чанков в памяти (2048 ≈ 32 МБ)")]
    public static int maxChunks = 2048;

    private static readonly Dictionary<long, float[]> _chunks = new();
    private static TerrainData _cachedData;
    private static int _cachedResolution;
    private static Vector3 _cachedPosition;
    private static float _inverseStepX;
    private static float _inverseStepZ;

    public static void Clear()
    {
        _chunks.Clear();
        _cachedData = null;
    }

    private static void EnsureTerrain(Terrain terrain)
    {
        TerrainData terrainData = terrain.terrainData;

        if (_cachedData == terrainData && _cachedResolution == terrainData.heightmapResolution) return;

        _chunks.Clear();
        _cachedData = terrainData;
        _cachedResolution = terrainData.heightmapResolution;
        _cachedPosition = terrain.transform.position;
        _inverseStepX = (_cachedResolution - 1) / terrainData.size.x;
        _inverseStepZ = (_cachedResolution - 1) / terrainData.size.z;
    }

    public static float Sample(Terrain terrain, float worldX, float worldZ,
        TerrainMaterialProfile profile, int layer)
    {
        EnsureTerrain(terrain);

        int heightX = Mathf.RoundToInt((worldX - _cachedPosition.x) * _inverseStepX);
        int heightZ = Mathf.RoundToInt((worldZ - _cachedPosition.z) * _inverseStepZ);
        int chunkX = heightX >> ChunkBits;
        int chunkZ = heightZ >> ChunkBits;
        long key = ((long)(chunkX & 0xFFFFF) << 40) ^ ((long)(chunkZ & 0xFFFFF) << 20) ^ (uint)(layer & 0xFFFFF);

        if (!_chunks.TryGetValue(key, out float[] chunk))
        {
            if (_chunks.Count >= maxChunks) _chunks.Clear();

            chunk = new float[ChunkSize * ChunkSize];

            for (int i = 0; i < chunk.Length; i++)
            {
                chunk[i] = float.NaN;
            }

            _chunks[key] = chunk;
        }

        int localIndex = (heightZ & ChunkMask) * ChunkSize + (heightX & ChunkMask);
        float value = chunk[localIndex];

        if (float.IsNaN(value))
        {
            value = TerrainNoise.Sample(worldX, worldZ, profile);
            chunk[localIndex] = value;
        }

        return value;
    }
}