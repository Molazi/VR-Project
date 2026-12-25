using System.Collections.Generic;
using UnityEngine;

public static class TerrainMaterialShaper
{
    private const int MaxLayers = 32;
    private const float WeightEps = 0.002f;
    private const float DeltaEps = 1e-6f;

    private static readonly int[] _activeLayers = new int[MaxLayers];
    private static readonly TerrainMaterialProfile[] _activeProfiles = new TerrainMaterialProfile[MaxLayers];
    private static readonly float[] _oldWeights = new float[MaxLayers];
    private static readonly float[] _newWeights = new float[MaxLayers];

    // Координаты и индексы билинейной выборки зависят только от столбца/строки,
    // а не от пикселя и слоя — считаем их один раз на вызов вместо раза на слой.
    private static float[] _columnWorldX = new float[64];
    private static int[] _columnXMin = new int[64];
    private static int[] _columnXMax = new int[64];
    private static float[] _columnFractionX = new float[64];

    /// <summary>
    /// Ведёт высоту к цели: база + форма(веса). oldAlphas — до покраски, newAlphas — после.
    /// blend — доля приближения за один вызов.
    /// syncHeightmap: false — вызывающий код сам сделает один SyncHeightmap на кадр.
    /// </summary>
    public static RectInt ApplyMaterialShape(
        Terrain terrain, RectInt alphaBounds,
        float[,,] oldAlphas, float[,,] newAlphas,
        IReadOnlyList<TerrainMaterialProfile> profiles,
        float intensity, float sharpness, float blend, bool syncHeightmap = true)
    {
        if (terrain == null || oldAlphas == null || newAlphas == null || profiles == null) return default;
        TerrainData terrainData = terrain.terrainData;
        Vector3 terrainPosition = terrain.transform.position;
        int heightmapResolution = terrainData.heightmapResolution;
        int alphamapWidth = terrainData.alphamapWidth;
        int alphamapHeight = terrainData.alphamapHeight;
        int profileCount = Mathf.Min(Mathf.Min(terrainData.alphamapLayers, profiles.Count), MaxLayers);

        if (profileCount == 0) return default;

        // Предфильтр: слои, у которых есть вес хоть где-то в регионе.
        // При 10 слоях внутренний цикл идёт по 2–3 активным, а не по всем.
        int alphaHeight = oldAlphas.GetLength(0);
        int alphaWidth = oldAlphas.GetLength(1);
        int activeCount = 0;

        for (int layer = 0; layer < profileCount; layer++)
        {
            bool hasWeight = false;

            for (int y = 0; y < alphaHeight && !hasWeight; y++)
            {
                for (int x = 0; x < alphaWidth; x++)
                {
                    if (newAlphas[y, x, layer] > WeightEps || oldAlphas[y, x, layer] > WeightEps)
                    {
                        hasWeight = true;
                        break;
                    }
                }
            }

            if (hasWeight)
            {
                _activeLayers[activeCount] = layer;
                _activeProfiles[activeCount] = profiles[layer];
                activeCount++;
            }
        }

        if (activeCount == 0) return default;

        float worldXMin = terrainPosition.x + (float)alphaBounds.xMin / (alphamapWidth - 1) * terrainData.size.x;
        float worldXMax = terrainPosition.x + (float)(alphaBounds.xMax - 1) / (alphamapWidth - 1) * terrainData.size.x;
        float worldZMin = terrainPosition.z + (float)alphaBounds.yMin / (alphamapHeight - 1) * terrainData.size.z;
        float worldZMax = terrainPosition.z + (float)(alphaBounds.yMax - 1) / (alphamapHeight - 1) * terrainData.size.z;
        int heightXMin = Mathf.Clamp(
            Mathf.FloorToInt((worldXMin - terrainPosition.x) / terrainData.size.x * (heightmapResolution - 1)),
            0, heightmapResolution - 1);
        int heightXMax = Mathf.Clamp(
            Mathf.CeilToInt((worldXMax - terrainPosition.x) / terrainData.size.x * (heightmapResolution - 1)),
            0, heightmapResolution - 1);
        int heightZMin = Mathf.Clamp(
            Mathf.FloorToInt((worldZMin - terrainPosition.z) / terrainData.size.z * (heightmapResolution - 1)),
            0, heightmapResolution - 1);
        int heightZMax = Mathf.Clamp(
            Mathf.CeilToInt((worldZMax - terrainPosition.z) / terrainData.size.z * (heightmapResolution - 1)),
            0, heightmapResolution - 1);
        int regionWidth = heightXMax - heightXMin + 1;
        int regionHeight = heightZMax - heightZMin + 1;

        if (regionWidth <= 0 || regionHeight <= 0) return default;

        float[,] heights = terrainData.GetHeights(heightXMin, heightZMin, regionWidth, regionHeight);
        float inverseSizeY = 1f / terrainData.size.y;
        float blendFactor = Mathf.Clamp01(blend);
        float sharpnessValue = Mathf.Max(1f, sharpness);
        int sharpnessInteger = Mathf.Clamp(Mathf.RoundToInt(sharpnessValue), 1, 8);
        bool isIntegerSharpness = Mathf.Abs(sharpnessValue - sharpnessInteger) < 0.001f;
        bool isChanged = false;
        PrepareColumns(regionWidth, heightXMin, heightmapResolution, alphamapWidth, terrainPosition.x,
            terrainData.size.x, alphaBounds);

        for (int y = 0; y < regionHeight; y++)
        {
            int heightZ = heightZMin + y;
            float worldZ = terrainPosition.z + (float)heightZ / (heightmapResolution - 1) * terrainData.size.z;
            float alphamapZ = (worldZ - terrainPosition.z) / terrainData.size.z * (alphamapHeight - 1);
            float localZ = alphamapZ - alphaBounds.yMin;
            int zMin = Mathf.FloorToInt(localZ);
            int zMax = zMin + 1;
            float fractionZ = localZ - zMin;
            zMin = Mathf.Clamp(zMin, 0, alphaBounds.height - 1);
            zMax = Mathf.Clamp(zMax, 0, alphaBounds.height - 1);

            for (int x = 0; x < regionWidth; x++)
            {
                float worldX = _columnWorldX[x];
                int xMin = _columnXMin[x];
                int xMax = _columnXMax[x];
                float fractionX = _columnFractionX[x];

                // Веса и проверка: изменились ли они вообще.
                // Если нет — newHeightOffset == oldHeightOffset, высота не меняется, шум не нужен.
                bool hasWeightChange = false;

                for (int activeIndex = 0; activeIndex < activeCount; activeIndex++)
                {
                    int layer = _activeLayers[activeIndex];
                    float oldWeight = SampleBilinear(oldAlphas, xMin, xMax, zMin, zMax, fractionX, fractionZ, layer);
                    float newWeight = SampleBilinear(newAlphas, xMin, xMax, zMin, zMax, fractionX, fractionZ, layer);
                    _oldWeights[activeIndex] = oldWeight;
                    _newWeights[activeIndex] = newWeight;

                    if (Mathf.Abs(newWeight - oldWeight) > DeltaEps) hasWeightChange = true;
                }

                if (!hasWeightChange) continue;

                float oldNorm = 0f;
                float newNorm = 0f;
                float oldDisplacement = 0f;
                float newDisplacement = 0f;

                for (int activeIndex = 0; activeIndex < activeCount; activeIndex++)
                {
                    float oldWeight = _oldWeights[activeIndex];
                    float newWeight = _newWeights[activeIndex];

                    if (oldWeight < WeightEps && newWeight < WeightEps) continue;

                    int layer = _activeLayers[activeIndex];
                    TerrainMaterialProfile profile = _activeProfiles[activeIndex];
                    float oldSharp = isIntegerSharpness
                        ? FastPow(oldWeight, sharpnessInteger)
                        : Mathf.Pow(oldWeight, sharpnessValue);
                    float newSharp = isIntegerSharpness
                        ? FastPow(newWeight, sharpnessInteger)
                        : Mathf.Pow(newWeight, sharpnessValue);
                    oldNorm += oldSharp;
                    newNorm += newSharp;

                    float band = profile.heightBias +
                        profile.amplitude * TerrainNoiseCache.Sample(terrain, worldX, worldZ, profile, layer);
                    oldDisplacement += oldSharp * band;
                    newDisplacement += newSharp * band;
                }

                if (oldNorm < 1e-6f && newNorm < 1e-6f) continue;

                float oldHeightOffset = oldNorm > 1e-6f ? intensity * oldDisplacement / oldNorm : 0f;
                float newHeightOffset = newNorm > 1e-6f ? intensity * newDisplacement / newNorm : 0f;
                float currentHeight = heights[y, x];
                float target = currentHeight + (newHeightOffset - oldHeightOffset) * inverseSizeY;
                float newHeight = Mathf.Clamp01(Mathf.Lerp(currentHeight, target, blendFactor));

                if (Mathf.Abs(newHeight - currentHeight) > 1e-7f)
                {
                    heights[y, x] = newHeight;
                    isChanged = true;
                }
            }
        }

        if (isChanged)
        {
            terrainData.SetHeightsDelayLOD(heightXMin, heightZMin, heights);

            if (syncHeightmap)
            {
                terrainData.SyncHeightmap();
            }

            return new RectInt(heightXMin, heightZMin, regionWidth, regionHeight);
        }

        return default;
    }

    private static void PrepareColumns(int regionWidth, int heightXMin, int heightmapResolution,
        int alphamapWidth, float positionX, float sizeX, RectInt alphaBounds)
    {
        if (_columnWorldX.Length < regionWidth)
        {
            int capacity = Mathf.Max(regionWidth, _columnWorldX.Length * 2);
            _columnWorldX = new float[capacity];
            _columnXMin = new int[capacity];
            _columnXMax = new int[capacity];
            _columnFractionX = new float[capacity];
        }

        for (int x = 0; x < regionWidth; x++)
        {
            int heightX = heightXMin + x;
            float worldX = positionX + (float)heightX / (heightmapResolution - 1) * sizeX;
            float alphamapX = (worldX - positionX) / sizeX * (alphamapWidth - 1);
            float localX = alphamapX - alphaBounds.xMin;
            int xMin = Mathf.FloorToInt(localX);
            int xMax = xMin + 1;
            _columnWorldX[x] = worldX;
            _columnFractionX[x] = localX - xMin;
            _columnXMin[x] = Mathf.Clamp(xMin, 0, alphaBounds.width - 1);
            _columnXMax[x] = Mathf.Clamp(xMax, 0, alphaBounds.width - 1);
        }
    }

    private static float FastPow(float value, int power)
    {
        float result = value;

        for (int i = 1; i < power; i++)
        {
            result *= value;
        }

        return result;
    }

    private static float SampleBilinear(float[,,] alphas, int xMin, int xMax, int zMin, int zMax,
        float fractionX, float fractionZ, int layer)
    {
        float weight00 = alphas[zMin, xMin, layer];
        float weight10 = alphas[zMin, xMax, layer];
        float weight01 = alphas[zMax, xMin, layer];
        float weight11 = alphas[zMax, xMax, layer];

        return Mathf.Lerp(Mathf.Lerp(weight00, weight10, fractionX), Mathf.Lerp(weight01, weight11, fractionX), fractionZ);
    }
}