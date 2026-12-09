using UnityEngine;

public static class TerrainDeformer
{
    const int FalloffN = 256;
    static readonly float[] smoothLUT = BuildSmoothLUT();
    static readonly float[] linearLUT = BuildLinearLUT();
    static float[,] smoothScratch;

    static float[] BuildSmoothLUT()
    {
        var a = new float[FalloffN + 1];
        for (int i = 0; i <= FalloffN; i++) a[i] = Mathf.SmoothStep(0f, 1f, (float)i / FalloffN);
        return a;
    }
    static float[] BuildLinearLUT()
    {
        var a = new float[FalloffN + 1];
        for (int i = 0; i <= FalloffN; i++) a[i] = (float)i / FalloffN;
        return a;
    }
    static float Falloff(float[] lut, float d2, float r2)
    {
        if (d2 >= r2) return 0f;
        return lut[Mathf.Clamp(Mathf.RoundToInt((1f - d2 / r2) * FalloffN), 0, FalloffN)];
    }

    public static void Deform(
        Terrain terrain, Vector3 worldPos, float strength, float brushSize,
        float minTerrainHeight, float maxTerrainHeight, float smoothingStrength)
    {
        if (terrain == null) return;
        TerrainData data = terrain.terrainData;
        Vector3 localPos = worldPos - terrain.transform.position;
        int res = data.heightmapResolution;
        int cx = Mathf.RoundToInt(localPos.x / data.size.x * (res - 1));
        int cy = Mathf.RoundToInt(localPos.z / data.size.z * (res - 1));
        int radius = Mathf.Clamp(Mathf.CeilToInt(brushSize / data.size.x * (res - 1)), 1, res / 2);
        int x0 = Mathf.Max(0, cx - radius), x1 = Mathf.Min(res - 1, cx + radius);
        int y0 = Mathf.Max(0, cy - radius), y1 = Mathf.Min(res - 1, cy + radius);
        int w = x1 - x0 + 1, h = y1 - y0 + 1;
        if (w <= 0 || h <= 0) return;

        float[,] heights = data.GetHeights(x0, y0, w, h);
        float minHeight = Mathf.Clamp01(minTerrainHeight / data.size.y);
        float maxHeight = Mathf.Clamp01(maxTerrainHeight / data.size.y);
        float r2 = (float)radius * radius;

        for (int y = 0; y < h; y++)
        {
            int dy = y0 + y - cy;
            for (int x = 0; x < w; x++)
            {
                int dx = x0 + x - cx;
                float d2 = dx * dx + dy * dy;
                if (d2 > r2) continue;
                float influence = Falloff(smoothLUT, d2, r2);
                float cur = heights[y, x];
                if (strength < 0f && cur <= minHeight) continue;
                if (strength > 0f && cur >= maxHeight) continue;
                float nh = cur + strength * influence;
                nh = strength < 0f ? Mathf.Max(nh, minHeight) : Mathf.Min(nh, maxHeight);
                heights[y, x] = nh;
            }
        }

        if (smoothingStrength > 0f)
        {
            float cs = Mathf.Clamp01(smoothingStrength);
            int passCount = Mathf.CeilToInt(cs * 3f);
            if (smoothScratch == null || smoothScratch.GetLength(0) < h || smoothScratch.GetLength(1) < w)
                smoothScratch = new float[h, w];
            for (int pass = 0; pass < passCount; pass++)
            {
                for (int y = 0; y < h; y++)
                    for (int x = 0; x < w; x++)
                        smoothScratch[y, x] = heights[y, x];
                for (int y = 0; y < h; y++)
                {
                    int dy = y0 + y - cy;
                    for (int x = 0; x < w; x++)
                    {
                        int dx = x0 + x - cx;
                        float d2 = dx * dx + dy * dy;
                        if (d2 > r2) continue;
                        float influence = Falloff(smoothLUT, d2, r2);
                        float sum = 0f; int count = 0;
                        for (int oy = -1; oy <= 1; oy++)
                        {
                            int ny = y + oy;
                            if (ny < 0 || ny >= h) continue;
                            for (int ox = -1; ox <= 1; ox++)
                            {
                                int nx = x + ox;
                                if (nx < 0 || nx >= w) continue;
                                sum += heights[ny, nx]; count++;
                            }
                        }
                        float avg = sum / count;
                        float sh = Mathf.Lerp(heights[y, x], avg, cs * influence);
                        sh = strength > 0f ? Mathf.Min(sh, maxHeight) : Mathf.Max(sh, minHeight);
                        smoothScratch[y, x] = sh;
                    }
                }
                var tmp = heights; heights = smoothScratch; smoothScratch = tmp;
            }
        }

        data.SetHeights(x0, y0, heights);
        data.SyncHeightmap();
    }

    public static RectInt BlendLayerCapped(
        Terrain terrain, Vector3 worldPos, float radiusMeters,
        int layerIndex, float maxWeight, float blend)
    {
        if (terrain == null) return default;
        TerrainData data = terrain.terrainData;
        if (layerIndex < 0 || layerIndex >= data.alphamapLayers) return default;
        Vector3 localPos = worldPos - terrain.transform.position;
        int w = data.alphamapWidth, h = data.alphamapHeight;
        int cx = Mathf.RoundToInt(localPos.x / data.size.x * (w - 1));
        int cy = Mathf.RoundToInt(localPos.z / data.size.z * (h - 1));
        int radius = Mathf.Clamp(Mathf.CeilToInt(radiusMeters / data.size.x * w), 1, Mathf.Max(1, w / 2));
        int x0 = Mathf.Max(0, cx - radius), x1 = Mathf.Min(w - 1, cx + radius);
        int y0 = Mathf.Max(0, cy - radius), y1 = Mathf.Min(h - 1, cy + radius);
        int bw = x1 - x0 + 1, bh = y1 - y0 + 1;
        if (bw <= 0 || bh <= 0) return default;
        float cap = Mathf.Clamp01(maxWeight);
        float k = Mathf.Clamp01(blend);
        int layers = data.alphamapLayers;
        float r2 = (float)radius * radius;
        float[,,] a = data.GetAlphamaps(x0, y0, bw, bh);
        bool changed = false;
        for (int y = 0; y < bh; y++)
        {
            int dy = y0 + y - cy;
            for (int x = 0; x < bw; x++)
            {
                int dx = x0 + x - cx;
                float d2 = dx * dx + dy * dy;
                if (d2 > r2) continue;
                float influence = Falloff(smoothLUT, d2, r2);
                float target = influence * cap;
                float cur = a[y, x, layerIndex];
                if (target <= cur + 1e-4f) continue;
                float newSoil = Mathf.Lerp(cur, target, k);
                float sumOthers = 0f;
                for (int l = 0; l < layers; l++) if (l != layerIndex) sumOthers += a[y, x, l];
                a[y, x, layerIndex] = newSoil;
                float rest = Mathf.Max(0f, 1f - newSoil);
                if (sumOthers > 1e-5f)
                {
                    float scale = rest / sumOthers;
                    for (int l = 0; l < layers; l++) if (l != layerIndex) a[y, x, l] *= scale;
                }
                else
                {
                    for (int l = 0; l < layers; l++) if (l != layerIndex) a[y, x, l] = 0f;
                    a[y, x, layerIndex] = 1f;
                }
                changed = true;
            }
        }
        if (!changed) return default;
        data.SetAlphamaps(x0, y0, a);
        return new RectInt(x0, y0, bw, bh);
    }

    public static void PaintTexture(
        Terrain terrain, Vector3 worldPos, float brushSize, float strength, int layerIndex)
    {
        if (terrain == null) return;
        TerrainData data = terrain.terrainData;
        if (layerIndex < 0 || layerIndex >= data.alphamapLayers) return;
        Vector3 localPos = worldPos - terrain.transform.position;
        int w = data.alphamapWidth, h = data.alphamapHeight;
        int cx = Mathf.RoundToInt(localPos.x / data.size.x * (w - 1));
        int cy = Mathf.RoundToInt(localPos.z / data.size.z * (h - 1));
        int radius = Mathf.Clamp(Mathf.CeilToInt(brushSize / data.size.x * w), 1, Mathf.Max(1, w / 2));
        int x0 = Mathf.Max(0, cx - radius), x1 = Mathf.Min(w - 1, cx + radius);
        int y0 = Mathf.Max(0, cy - radius), y1 = Mathf.Min(h - 1, cy + radius);
        int bw = x1 - x0 + 1, bh = y1 - y0 + 1;
        if (bw <= 0 || bh <= 0) return;
        float r2 = (float)radius * radius;
        int layers = data.alphamapLayers;
        float[,,] alphamaps = data.GetAlphamaps(x0, y0, bw, bh);
        for (int y = 0; y < bh; y++)
        {
            int dy = y0 + y - cy;
            for (int x = 0; x < bw; x++)
            {
                int dx = x0 + x - cx;
                float d2 = dx * dx + dy * dy;
                if (d2 > r2) continue;
                float influence = Falloff(linearLUT, d2, r2);
                float add = influence * strength * 0.5f;
                float sum = 0f;
                for (int l = 0; l < layers; l++)
                {
                    float value = alphamaps[y, x, l];
                    value += (l == layerIndex) ? add : -add / (layers - 1);
                    value = Mathf.Clamp01(value);
                    alphamaps[y, x, l] = value;
                    sum += value;
                }
                if (sum > 0.0001f)
                    for (int l = 0; l < layers; l++) alphamaps[y, x, l] /= sum;
            }
        }
        data.SetAlphamaps(x0, y0, alphamaps);
    }
}