using UnityEngine;

public enum NoiseType
{
    Perlin,
    Ridged,
    Billow,
    Dune,
    Terrace
}

public static class TerrainNoise
{
    public static float Sample(float worldX, float worldZ, TerrainMaterialProfile profile)
    {
        if (profile.noiseType == NoiseType.Dune) return SampleDune(worldX, worldZ, profile);
        float scaledX = worldX * profile.frequency * profile.noiseScale.x;
        float scaledZ = worldZ * profile.frequency * profile.noiseScale.y;
        int seedX = profile.seed * 13;
        int seedZ = profile.seed * 7;
        float sum = 0f;
        float amplitude = 1f;
        float normalization = 0f;
        float frequency = 1f;
        int octaves = Mathf.Max(1, profile.octaves);
        bool isRidgedBase = profile.noiseType == NoiseType.Ridged || profile.noiseType == NoiseType.Terrace;

        for (int i = 0; i < octaves; i++)
        {
            float noise = Mathf.PerlinNoise(scaledX * frequency + seedX, scaledZ * frequency + seedZ);

            if (isRidgedBase)
            {
                noise = 1f - Mathf.Abs(2f * noise - 1f);
                noise = Mathf.Pow(noise, Mathf.Max(0.1f, profile.sharpness));
            }
            else if (profile.noiseType == NoiseType.Billow)
            {
                noise = Mathf.Abs(2f * noise - 1f);
            }

            sum += noise * amplitude;
            normalization += amplitude;
            amplitude *= profile.gain;
            frequency *= profile.lacunarity;
        }

        // Нормированный результат в диапазоне 0..1.
        float value = normalization > 0f ? sum / normalization : 0.5f;

        if (profile.noiseType == NoiseType.Terrace)
        {
            int steps = Mathf.Max(2, profile.terraceSteps);
            float quantized = Mathf.Round(value * (steps - 1)) / (steps - 1);
            float microNoise = Mathf.PerlinNoise(scaledX * 4f + seedX, scaledZ * 4f + seedZ) - 0.5f;
            value = Mathf.Clamp01(quantized + microNoise * 0.05f);
        }

        return (value - 0.5f) * 2f;
    }

    // Простые волны-барханы, гребни вдоль оси Z
    private static float SampleDune(float worldX, float worldZ, TerrainMaterialProfile profile)
    {
        int seedX = profile.seed * 13;
        int seedZ = profile.seed * 7;
        float phase = worldX * profile.frequency * profile.noiseScale.x;
        float perturbation = (Mathf.PerlinNoise(worldX * 0.02f + seedX, worldZ * 0.02f + seedZ) - 0.5f) * 2.0f;
        float amplitudeModulation = 0.65f + 0.35f * Mathf.PerlinNoise(worldZ * 0.015f + seedZ, worldX * 0.015f + seedX);
        float value = 0.5f + 0.5f * Mathf.Sin(Mathf.PI * 2f * phase + perturbation);
        value = Mathf.Pow(value, 1.15f) * amplitudeModulation;

        return (value - 0.5f) * 2f;
    }
}