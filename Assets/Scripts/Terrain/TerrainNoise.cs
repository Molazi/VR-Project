using UnityEngine;

public enum NoiseType { Perlin, Ridged, Billow, Dune, Terrace }

public static class TerrainNoise
{
    public static float Sample(float worldX, float worldZ, TerrainMaterialProfile p)
    {
        if (p.noiseType == NoiseType.Dune)
            return SampleDune(worldX, worldZ, p);

        float fx = worldX * p.frequency * p.noiseScale.x;
        float fz = worldZ * p.frequency * p.noiseScale.y;
        int seedX = p.seed * 13, seedZ = p.seed * 7;

        float sum = 0f, amp = 1f, norm = 0f, freq = 1f;
        int octaves = Mathf.Max(1, p.octaves);
        bool ridgedBase = p.noiseType == NoiseType.Ridged || p.noiseType == NoiseType.Terrace;

        for (int i = 0; i < octaves; i++)
        {
            float n = Mathf.PerlinNoise(fx * freq + seedX, fz * freq + seedZ);
            if (ridgedBase)
            {
                n = 1f - Mathf.Abs(2f * n - 1f);
                n = Mathf.Pow(n, Mathf.Max(0.1f, p.sharpness));
            }
            else if (p.noiseType == NoiseType.Billow)
            {
                n = Mathf.Abs(2f * n - 1f);
            }
            sum += n * amp; norm += amp; amp *= p.gain; freq *= p.lacunarity;
        }
        float v = norm > 0f ? sum / norm : 0.5f; // 0..1

        if (p.noiseType == NoiseType.Terrace)
        {
            int steps = Mathf.Max(2, p.terraceSteps);
            float q = Mathf.Round(v * (steps - 1)) / (steps - 1);
            float micro = Mathf.PerlinNoise(fx * 4f + seedX, fz * 4f + seedZ) - 0.5f;
            v = Mathf.Clamp01(q + micro * 0.05f);
        }
        return (v - 0.5f) * 2f;
    }

    // Простые волны-барханы, гребни вдоль оси Z
    static float SampleDune(float worldX, float worldZ, TerrainMaterialProfile p)
    {
        int seedX = p.seed * 13, seedZ = p.seed * 7;
        float phase = worldX * p.frequency * p.noiseScale.x;
        float perturb = (Mathf.PerlinNoise(worldX * 0.02f + seedX, worldZ * 0.02f + seedZ) - 0.5f) * 2.0f;
        float ampMod = 0.65f + 0.35f * Mathf.PerlinNoise(worldZ * 0.015f + seedZ, worldX * 0.015f + seedX);
        float v = 0.5f + 0.5f * Mathf.Sin(Mathf.PI * 2f * phase + perturb);
        v = Mathf.Pow(v, 1.15f) * ampMod;
        return (v - 0.5f) * 2f;
    }
}