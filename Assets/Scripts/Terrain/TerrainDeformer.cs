using UnityEngine;

public static class TerrainDeformer
{
    private static float[,] _smoothScratch;

    // SetHeightsDelayLOD пишет высоты без немедленной перестройки LOD — её делает один SyncHeightmap.
    // Связка SetHeights + SyncHeightmap делала эту работу дважды.
    // syncHeightmap: false позволяет вызывающему коду объединить несколько правок в одну синхронизацию.
    public static void Deform(
        Terrain terrain, Vector3 worldPos, float strength, float brushSize,
        float minTerrainHeight, float maxTerrainHeight, float smoothingStrength,
        bool syncHeightmap = true)
    {
        if (terrain == null) return;
        TerrainData terrainData = terrain.terrainData;
        Vector3 localPos = worldPos - terrain.transform.position;
        int resolution = terrainData.heightmapResolution;
        int centerX = Mathf.RoundToInt(localPos.x / terrainData.size.x * (resolution - 1));
        int centerY = Mathf.RoundToInt(localPos.z / terrainData.size.z * (resolution - 1));
        int radius = Mathf.Clamp(Mathf.CeilToInt(brushSize / terrainData.size.x * (resolution - 1)),
            1, resolution / 2);
        int xMin = Mathf.Max(0, centerX - radius);
        int xMax = Mathf.Min(resolution - 1, centerX + radius);
        int yMin = Mathf.Max(0, centerY - radius);
        int yMax = Mathf.Min(resolution - 1, centerY + radius);
        int width = xMax - xMin + 1;
        int height = yMax - yMin + 1;

        if (width <= 0 || height <= 0) return;

        float[,] heights = terrainData.GetHeights(xMin, yMin, width, height);
        float minHeight = Mathf.Clamp01(minTerrainHeight / terrainData.size.y);
        float maxHeight = Mathf.Clamp01(maxTerrainHeight / terrainData.size.y);
        float radiusSquared = (float)radius * radius;
        float inverseRadius = 1f / radius;

        for (int y = 0; y < height; y++)
        {
            int offsetY = yMin + y - centerY;

            for (int x = 0; x < width; x++)
            {
                int offsetX = xMin + x - centerX;
                float distanceSquared = offsetX * offsetX + offsetY * offsetY;

                if (distanceSquared > radiusSquared) continue;

                float influence = Mathf.SmoothStep(0f, 1f, 1f - Mathf.Sqrt(distanceSquared) * inverseRadius);
                float current = heights[y, x];

                if (strength < 0f && current <= minHeight) continue;
                if (strength > 0f && current >= maxHeight) continue;

                float newHeight = current + strength * influence;
                newHeight = strength < 0f ? Mathf.Max(newHeight, minHeight) : Mathf.Min(newHeight, maxHeight);
                heights[y, x] = newHeight;
            }
        }

        if (smoothingStrength > 0f)
        {
            float smoothingFactor = Mathf.Clamp01(smoothingStrength);
            int passCount = Mathf.CeilToInt(smoothingFactor * 3f);

            // Размеры строго совпадают: после обмена массивов SetHeights
            // должен получить регион ровно width×height.
            if (_smoothScratch == null || _smoothScratch.GetLength(0) != height || _smoothScratch.GetLength(1) != width)
            {
                _smoothScratch = new float[height, width];
            }

            for (int pass = 0; pass < passCount; pass++)
            {
                for (int y = 0; y < height; y++)
                {
                    for (int x = 0; x < width; x++)
                    {
                        _smoothScratch[y, x] = heights[y, x];
                    }
                }

                for (int y = 0; y < height; y++)
                {
                    int offsetY = yMin + y - centerY;

                    for (int x = 0; x < width; x++)
                    {
                        int offsetX = xMin + x - centerX;
                        float distanceSquared = offsetX * offsetX + offsetY * offsetY;

                        if (distanceSquared > radiusSquared) continue;

                        float influence = Mathf.SmoothStep(0f, 1f, 1f - Mathf.Sqrt(distanceSquared) * inverseRadius);
                        float sum = 0f;
                        int count = 0;

                        for (int neighborOffsetY = -1; neighborOffsetY <= 1; neighborOffsetY++)
                        {
                            int neighborY = y + neighborOffsetY;

                            if (neighborY < 0 || neighborY >= height) continue;

                            for (int neighborOffsetX = -1; neighborOffsetX <= 1; neighborOffsetX++)
                            {
                                int neighborX = x + neighborOffsetX;

                                if (neighborX < 0 || neighborX >= width) continue;

                                sum += heights[neighborY, neighborX];
                                count++;
                            }
                        }

                        float average = sum / count;
                        float smoothedHeight = Mathf.Lerp(heights[y, x], average, smoothingFactor * influence);
                        smoothedHeight = strength > 0f
                            ? Mathf.Min(smoothedHeight, maxHeight)
                            : Mathf.Max(smoothedHeight, minHeight);
                        _smoothScratch[y, x] = smoothedHeight;
                    }
                }

                var temporary = heights;
                heights = _smoothScratch;
                _smoothScratch = temporary;
            }
        }

        terrainData.SetHeightsDelayLOD(xMin, yMin, heights);

        if (syncHeightmap)
        {
            terrainData.SyncHeightmap();
        }
    }

    /// <summary>
    /// Не понижает уже существующую долю и не накапливает сверх потолка.
    /// Возвращает затронутый rect альфамап (для шейпера) или default.
    /// Если передан alphamaps, он читается и правится на месте — вызывающий код
    /// экономит одно нативное чтение и получает результат прямо в этом массиве.
    /// Массив обязан соответствовать области, которую строит этот метод по worldPos и radiusMeters.
    /// </summary>
    public static RectInt BlendLayerCapped(
        Terrain terrain, Vector3 worldPos, float radiusMeters,
        int layerIndex, float maxWeight, float blend, float[,,] alphamaps = null)
    {
        if (terrain == null) return default;
        TerrainData terrainData = terrain.terrainData;

        if (layerIndex < 0 || layerIndex >= terrainData.alphamapLayers) return default;

        Vector3 localPos = worldPos - terrain.transform.position;
        int width = terrainData.alphamapWidth;
        int height = terrainData.alphamapHeight;
        int centerX = Mathf.RoundToInt(localPos.x / terrainData.size.x * (width - 1));
        int centerY = Mathf.RoundToInt(localPos.z / terrainData.size.z * (height - 1));
        int radius = Mathf.Clamp(Mathf.CeilToInt(radiusMeters / terrainData.size.x * width), 1, Mathf.Max(1, width / 2));
        int xMin = Mathf.Max(0, centerX - radius);
        int xMax = Mathf.Min(width - 1, centerX + radius);
        int yMin = Mathf.Max(0, centerY - radius);
        int yMax = Mathf.Min(height - 1, centerY + radius);
        int boundsWidth = xMax - xMin + 1;
        int boundsHeight = yMax - yMin + 1;

        if (boundsWidth <= 0 || boundsHeight <= 0) return default;

        float weightCap = Mathf.Clamp01(maxWeight);
        float blendFactor = Mathf.Clamp01(blend);
        int layers = terrainData.alphamapLayers;
        float radiusSquared = (float)radius * radius;
        float inverseRadius = 1f / radius;

        // Чужой или несовпавший по размеру массив не используем — читаем сами.
        if (alphamaps == null || alphamaps.GetLength(0) != boundsHeight ||
            alphamaps.GetLength(1) != boundsWidth || alphamaps.GetLength(2) != layers)
        {
            alphamaps = terrainData.GetAlphamaps(xMin, yMin, boundsWidth, boundsHeight);
        }

        bool isChanged = false;

        for (int y = 0; y < boundsHeight; y++)
        {
            int offsetY = yMin + y - centerY;

            for (int x = 0; x < boundsWidth; x++)
            {
                int offsetX = xMin + x - centerX;
                float distanceSquared = offsetX * offsetX + offsetY * offsetY;

                if (distanceSquared > radiusSquared) continue;

                float influence = Mathf.SmoothStep(0f, 1f, 1f - Mathf.Sqrt(distanceSquared) * inverseRadius);
                float target = influence * weightCap;
                float current = alphamaps[y, x, layerIndex];

                if (target <= current + 1e-4f) continue;

                float newSoil = Mathf.Lerp(current, target, blendFactor);
                float sumOthers = 0f;

                for (int layer = 0; layer < layers; layer++)
                {
                    if (layer != layerIndex) sumOthers += alphamaps[y, x, layer];
                }

                alphamaps[y, x, layerIndex] = newSoil;
                float remainingWeight = Mathf.Max(0f, 1f - newSoil);

                if (sumOthers > 1e-5f)
                {
                    float scale = remainingWeight / sumOthers;

                    for (int layer = 0; layer < layers; layer++)
                    {
                        if (layer != layerIndex) alphamaps[y, x, layer] *= scale;
                    }
                }
                else
                {
                    for (int layer = 0; layer < layers; layer++)
                    {
                        if (layer != layerIndex) alphamaps[y, x, layer] = 0f;
                    }

                    alphamaps[y, x, layerIndex] = 1f;
                }

                isChanged = true;
            }
        }

        if (!isChanged) return default;

        terrainData.SetAlphamaps(xMin, yMin, alphamaps);

        return new RectInt(xMin, yMin, boundsWidth, boundsHeight);
    }

    /// <summary>
    /// Если передан alphamaps, он читается и правится на месте — вызывающий код
    /// экономит одно нативное чтение и получает результат прямо в этом массиве.
    /// Массив обязан соответствовать области, которую строит этот метод по worldPos и brushSize.
    /// </summary>
    public static void PaintTexture(
        Terrain terrain, Vector3 worldPos, float brushSize, float strength, int layerIndex,
        float[,,] alphamaps = null)
    {
        if (terrain == null) return;
        TerrainData terrainData = terrain.terrainData;

        if (layerIndex < 0 || layerIndex >= terrainData.alphamapLayers) return;

        // Защита от деления на ноль.
        if (terrainData.alphamapLayers < 2) return;

        Vector3 localPos = worldPos - terrain.transform.position;
        int width = terrainData.alphamapWidth;
        int height = terrainData.alphamapHeight;
        int centerX = Mathf.RoundToInt(localPos.x / terrainData.size.x * (width - 1));
        int centerY = Mathf.RoundToInt(localPos.z / terrainData.size.z * (height - 1));
        int radius = Mathf.Clamp(Mathf.CeilToInt(brushSize / terrainData.size.x * width), 1, Mathf.Max(1, width / 2));
        int xMin = Mathf.Max(0, centerX - radius);
        int xMax = Mathf.Min(width - 1, centerX + radius);
        int yMin = Mathf.Max(0, centerY - radius);
        int yMax = Mathf.Min(height - 1, centerY + radius);
        int boundsWidth = xMax - xMin + 1;
        int boundsHeight = yMax - yMin + 1;

        if (boundsWidth <= 0 || boundsHeight <= 0) return;

        int layers = terrainData.alphamapLayers;
        float inverseRadius = 1f / radius;
        float inverseOthers = 1f / (layers - 1);

        if (alphamaps == null || alphamaps.GetLength(0) != boundsHeight ||
            alphamaps.GetLength(1) != boundsWidth || alphamaps.GetLength(2) != layers)
        {
            alphamaps = terrainData.GetAlphamaps(xMin, yMin, boundsWidth, boundsHeight);
        }

        for (int y = 0; y < boundsHeight; y++)
        {
            int offsetY = yMin + y - centerY;

            for (int x = 0; x < boundsWidth; x++)
            {
                int offsetX = xMin + x - centerX;
                float influence = Mathf.Clamp01(
                    1f - Mathf.Sqrt(offsetX * offsetX + offsetY * offsetY) * inverseRadius);
                float addedWeight = influence * strength * 0.5f;
                float sum = 0f;

                for (int layer = 0; layer < layers; layer++)
                {
                    float value = alphamaps[y, x, layer];
                    value += (layer == layerIndex) ? addedWeight : -addedWeight * inverseOthers;
                    value = Mathf.Clamp01(value);
                    alphamaps[y, x, layer] = value;
                    sum += value;
                }

                if (sum > 0.0001f)
                {
                    for (int layer = 0; layer < layers; layer++)
                    {
                        alphamaps[y, x, layer] /= sum;
                    }
                }
            }
        }

        terrainData.SetAlphamaps(xMin, yMin, alphamaps);
    }
}