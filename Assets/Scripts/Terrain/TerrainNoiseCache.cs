using System.Collections.Generic;
using UnityEngine;

// Кэш запечённого шума слоёв. Шум статичен (зависит только от мировой позиции
// и параметров профиля), поэтому печём его тайлами и сэмплируем билинейно.
public static class TerrainNoiseCache
{
    [Tooltip("Размер тайла в метрах")]
    public static float tileMeters = 16f;
    [Tooltip("Отсчётов на тайл (больше = точнее высокие частоты, дольше запекание)")]
    public static int tileSamples = 33;
    public static int maxTiles = 4096;

    static readonly Dictionary<long, float[]> tiles = new();
    static int sigTerrain, sigSizeX, sigSizeZ;
    static bool hasSig;

    public static void Clear() { tiles.Clear(); hasSig = false; }

    static void EnsureSignature(Terrain terrain)
    {
        int t = terrain.terrainData.GetHashCode();
        int sx = Mathf.RoundToInt(terrain.terrainData.size.x * 100f);
        int sz = Mathf.RoundToInt(terrain.terrainData.size.z * 100f);
        if (hasSig && sigTerrain == t && sigSizeX == sx && sigSizeZ == sz) return;
        tiles.Clear();
        sigTerrain = t; sigSizeX = sx; sigSizeZ = sz; hasSig = true;
    }

    public static float Sample(Terrain terrain, float wx, float wz, TerrainMaterialProfile profile, int layer)
    {
        EnsureSignature(terrain);
        Vector3 pos = terrain.transform.position;
        float lx = wx - pos.x, lz = wz - pos.z;
        int tx = Mathf.FloorToInt(lx / tileMeters);
        int tz = Mathf.FloorToInt(lz / tileMeters);
        long key = ((long)tx << 40) ^ ((long)(tz & 0xFFFFF) << 20) ^ (uint)(layer & 0xFFFFF);
        if (!tiles.TryGetValue(key, out float[] arr))
        {
            arr = Bake(terrain, profile, tx, tz);
            if (tiles.Count >= maxTiles) tiles.Clear();
            tiles[key] = arr;
        }
        int n = tileSamples;
        float step = tileMeters / (n - 1);
        float u = (lx - tx * tileMeters) / step + 1f;
        float v = (lz - tz * tileMeters) / step + 1f;
        int x0 = Mathf.Clamp(Mathf.FloorToInt(u), 0, n);
        int z0 = Mathf.Clamp(Mathf.FloorToInt(v), 0, n);
        int x1 = Mathf.Min(x0 + 1, n + 1);
        int z1 = Mathf.Min(z0 + 1, n + 1);
        float fx = Mathf.Clamp01(u - x0);
        float fz = Mathf.Clamp01(v - z0);
        int stride = n + 2;
        float a = arr[z0 * stride + x0], b = arr[z0 * stride + x1];
        float c = arr[z1 * stride + x0], d = arr[z1 * stride + x1];
        return Mathf.Lerp(Mathf.Lerp(a, b, fx), Mathf.Lerp(c, d, fx), fz);
    }

    static float[] Bake(Terrain terrain, TerrainMaterialProfile profile, int tx, int tz)
    {
        int n = tileSamples;
        int stride = n + 2;
        float[] arr = new float[stride * stride];
        float step = tileMeters / (n - 1);
        Vector3 pos = terrain.transform.position;
        float ox = pos.x + tx * tileMeters - step;
        float oz = pos.z + tz * tileMeters - step;
        for (int z = 0; z < stride; z++)
        {
            float wz = oz + z * step;
            for (int x = 0; x < stride; x++)
                arr[z * stride + x] = TerrainNoise.Sample(ox + x * step, wz, profile);
        }
        return arr;
    }
}