using System.Collections.Generic;
using UnityEngine;

// Точный кэш шума по узлам heightmap. Значение считается один раз на (узел, слой)
// и переиспользуется. Никакой интерполяции — результат идентичен прямому вызову.
public static class TerrainNoiseCache
{
    const int ChunkBits = 6;
    const int ChunkSize = 1 << ChunkBits;
    const int ChunkMask = ChunkSize - 1;

    [Tooltip("Потолок числа чанков в памяти (2048 ≈ 32 МБ)")]
    public static int maxChunks = 2048;

    static readonly Dictionary<long, float[]> chunks = new();
    static TerrainData cachedData;
    static int cachedRes;
    static Vector3 cachedPos;
    static float invStepX, invStepZ;

    public static void Clear()
    {
        chunks.Clear();
        cachedData = null;
    }

    static void EnsureTerrain(Terrain t)
    {
        TerrainData d = t.terrainData;
        if (cachedData == d && cachedRes == d.heightmapResolution) return;
        chunks.Clear();
        cachedData = d;
        cachedRes = d.heightmapResolution;
        cachedPos = t.transform.position;
        invStepX = (cachedRes - 1) / d.size.x;
        invStepZ = (cachedRes - 1) / d.size.z;
    }

    public static float Sample(Terrain terrain, float wx, float wz, TerrainMaterialProfile profile, int layer)
    {
        EnsureTerrain(terrain);

        int hx = Mathf.RoundToInt((wx - cachedPos.x) * invStepX);
        int hz = Mathf.RoundToInt((wz - cachedPos.z) * invStepZ);
        int cx = hx >> ChunkBits, cz = hz >> ChunkBits;
        long key = ((long)(cx & 0xFFFFF) << 40) ^ ((long)(cz & 0xFFFFF) << 20) ^ (uint)(layer & 0xFFFFF);

        if (!chunks.TryGetValue(key, out float[] arr))
        {
            if (chunks.Count >= maxChunks) chunks.Clear();
            arr = new float[ChunkSize * ChunkSize];
            for (int i = 0; i < arr.Length; i++) arr[i] = float.NaN;
            chunks[key] = arr;
        }

        int li = (hz & ChunkMask) * ChunkSize + (hx & ChunkMask);
        float v = arr[li];
        if (float.IsNaN(v))
        {
            v = TerrainNoise.Sample(wx, wz, profile);
            arr[li] = v;
        }
        return v;
    }
}