using System.Collections.Generic;
using UnityEngine;

public static class TerrainMaterialShaper
{
    const int MaxLayers = 16;
    const float WeightEps = 0.002f;
    static readonly float[] shape = new float[MaxLayers];
    static readonly float[] wOld = new float[MaxLayers];
    static readonly float[] wNew = new float[MaxLayers];

    public static RectInt ApplyMaterialShape(
        Terrain terrain, RectInt alphaBounds,
        float[,,] oldAlphas, float[,,] newAlphas,
        IReadOnlyList<TerrainMaterialProfile> profiles,
        float intensity, float sharpness, float blend)
    {
        if (terrain == null || oldAlphas == null || newAlphas == null || profiles == null) return default;
        TerrainData data = terrain.terrainData;
        Vector3 pos = terrain.transform.position;
        int hmRes = data.heightmapResolution;
        int amW = data.alphamapWidth, amH = data.alphamapHeight;
        int profileCount = Mathf.Min(Mathf.Min(data.alphamapLayers, profiles.Count), MaxLayers);
        if (profileCount == 0) return default;

        float wx0 = pos.x + (float)alphaBounds.xMin / (amW - 1) * data.size.x;
        float wx1 = pos.x + (float)(alphaBounds.xMax - 1) / (amW - 1) * data.size.x;
        float wz0 = pos.z + (float)alphaBounds.yMin / (amH - 1) * data.size.z;
        float wz1 = pos.z + (float)(alphaBounds.yMax - 1) / (amH - 1) * data.size.z;
        int hx0 = Mathf.Clamp(Mathf.FloorToInt((wx0 - pos.x) / data.size.x * (hmRes - 1)), 0, hmRes - 1);
        int hx1 = Mathf.Clamp(Mathf.CeilToInt((wx1 - pos.x) / data.size.x * (hmRes - 1)), 0, hmRes - 1);
        int hz0 = Mathf.Clamp(Mathf.FloorToInt((wz0 - pos.z) / data.size.z * (hmRes - 1)), 0, hmRes - 1);
        int hz1 = Mathf.Clamp(Mathf.CeilToInt((wz1 - pos.z) / data.size.z * (hmRes - 1)), 0, hmRes - 1);
        int hw = hx1 - hx0 + 1, hh = hz1 - hz0 + 1;
        if (hw <= 0 || hh <= 0) return default;

        float[,] heights = data.GetHeights(hx0, hz0, hw, hh);
        float invSizeY = 1f / data.size.y;
        float k = Mathf.Clamp01(blend);
        int sharp = Mathf.Clamp(Mathf.RoundToInt(sharpness), 1, 8);
        bool changed = false;

        for (int y = 0; y < hh; y++)
        {
            int hz = hz0 + y;
            float wz = pos.z + (float)hz / (hmRes - 1) * data.size.z;
            float amZ = (wz - pos.z) / data.size.z * (amH - 1);
            for (int x = 0; x < hw; x++)
            {
                int hx = hx0 + x;
                float wx = pos.x + (float)hx / (hmRes - 1) * data.size.x;
                float amX = (wx - pos.x) / data.size.x * (amW - 1);

                float normO = 0f, normN = 0f, dispO = 0f, dispN = 0f;
                for (int l = 0; l < profileCount; l++)
                {
                    float wo = SampleBilinear(oldAlphas, alphaBounds, amX, amZ, l);
                    float wn = SampleBilinear(newAlphas, alphaBounds, amX, amZ, l);
                    if (wo < WeightEps && wn < WeightEps) continue; // слой не участвует

                    float so = FastPow(wo, sharp);
                    float sn = FastPow(wn, sharp);
                    normO += so; normN += sn;
                    float band = profiles[l].heightBias +
                                 profiles[l].amplitude * TerrainNoiseCache.Sample(terrain, wx, wz, profiles[l], l);
                    dispO += so * band;
                    dispN += sn * band;
                }
                if (normO < 1e-6f && normN < 1e-6f) continue;

                float dOld = normO > 1e-6f ? intensity * dispO / normO : 0f;
                float dNew = normN > 1e-6f ? intensity * dispN / normN : 0f;
                float h = heights[y, x];
                float target = h + (dNew - dOld) * invSizeY;
                float nh = Mathf.Clamp01(Mathf.Lerp(h, target, k));
                if (Mathf.Abs(nh - h) > 1e-7f) { heights[y, x] = nh; changed = true; }
            }
        }

        if (changed)
        {
            data.SetHeights(hx0, hz0, heights);
            data.SyncHeightmap();
            return new RectInt(hx0, hz0, hw, hh);
        }
        return default;
    }

    static float FastPow(float v, int p)
    {
        float r = v;
        for (int i = 1; i < p; i++) r *= v;
        return r;
    }

    static float SampleBilinear(float[,,] alphas, RectInt bounds, float amX, float amZ, int layer)
    {
        float lx = amX - bounds.xMin;
        float lz = amZ - bounds.yMin;
        int x0 = Mathf.FloorToInt(lx);
        int z0 = Mathf.FloorToInt(lz);
        int x1 = x0 + 1;
        int z1 = z0 + 1;
        float fx = lx - x0;
        float fz = lz - z0;
        x0 = Mathf.Clamp(x0, 0, bounds.width - 1);
        x1 = Mathf.Clamp(x1, 0, bounds.width - 1);
        z0 = Mathf.Clamp(z0, 0, bounds.height - 1);
        z1 = Mathf.Clamp(z1, 0, bounds.height - 1);
        float w00 = alphas[z0, x0, layer];
        float w10 = alphas[z0, x1, layer];
        float w01 = alphas[z1, x0, layer];
        float w11 = alphas[z1, x1, layer];
        return Mathf.Lerp(Mathf.Lerp(w00, w10, fx), Mathf.Lerp(w01, w11, fx), fz);
    }
}