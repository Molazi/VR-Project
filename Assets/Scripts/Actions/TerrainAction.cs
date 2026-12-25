using System;
using UnityEngine;

public class TerrainAction : IUndoableAction
{
    private readonly WaterSystem _waterSystem;
    private WaterSnapshot _waterBefore;
    private WaterSnapshot _waterAfter;
    private Terrain _terrain;
    private RectInt _heightBounds;
    private RectInt _alphaBounds;
    private float[,] _beforeHeights;
    private float[,] _afterHeights;
    private float[,,] _beforeAlphas;
    private float[,,] _afterAlphas;
    private bool _hasChanges;
    private TerrainSnapshot _mergedSnapshot;

    public TerrainAction(WaterSystem waterSystem = null)
    {
        _waterSystem = waterSystem;
    }

    public bool HasChanges => _hasChanges || _mergedSnapshot != null;

    // --- Запись штриха ---

    // Один растущий буфер на сессию: before фиксируется при первом касании
    // каждой области, after перезаписывается инкрементально.
    // Чтений за штрих — 2 (регион штриха до и после), Complete не читает ничего.
    public void Record(Terrain terrain, Vector3 worldPos, float brushSize, Action action)
    {
        if (terrain == null || action == null) return;
        TerrainData terrainData = terrain.terrainData;
        RectInt heightBounds = GetHeightBounds(terrain, worldPos, brushSize);
        RectInt alphaBounds = GetAlphaBounds(terrain, worldPos, brushSize);

        if (heightBounds.width <= 0 || heightBounds.height <= 0 || alphaBounds.width <= 0 || alphaBounds.height <= 0)
        {
            return;
        }

        if (_waterSystem != null && _waterBefore == null)
        {
            _waterSystem.FlushPending();
            _waterBefore = _waterSystem.CaptureSnapshot();
        }

        float[,] beforeHeights = terrainData.GetHeights(heightBounds.x, heightBounds.y,
            heightBounds.width, heightBounds.height);
        float[,,] beforeAlphas = terrainData.GetAlphamaps(alphaBounds.x, alphaBounds.y,
            alphaBounds.width, alphaBounds.height);

        action();

        float[,] afterHeights = terrainData.GetHeights(heightBounds.x, heightBounds.y,
            heightBounds.width, heightBounds.height);
        float[,,] afterAlphas = terrainData.GetAlphamaps(alphaBounds.x, alphaBounds.y,
            alphaBounds.width, alphaBounds.height);

        if (AreEqual(beforeHeights, afterHeights) && AreEqual(beforeAlphas, afterAlphas)) return;

        _terrain = terrain;
        _hasChanges = true;
        EnsureBuffers(heightBounds, alphaBounds, beforeHeights, beforeAlphas);
        CopyInto(_afterHeights, _heightBounds, afterHeights, heightBounds);
        CopyInto(_afterAlphas, _alphaBounds, afterAlphas, alphaBounds);
    }

    // --- Рост буферов ---

    private void EnsureBuffers(RectInt heightBounds, RectInt alphaBounds,
        float[,] beforeHeights, float[,,] beforeAlphas)
    {
        if (_beforeHeights == null)
        {
            _heightBounds = heightBounds;
            _alphaBounds = alphaBounds;
            _beforeHeights = beforeHeights;
            _afterHeights = (float[,])beforeHeights.Clone();
            _beforeAlphas = beforeAlphas;
            _afterAlphas = (float[,,])beforeAlphas.Clone();
            return;
        }

        RectInt newHeightBounds = Union(_heightBounds, heightBounds);

        if (newHeightBounds.width != _heightBounds.width || newHeightBounds.height != _heightBounds.height)
        {
            ExpandHeights(newHeightBounds, heightBounds, beforeHeights);
        }

        RectInt newAlphaBounds = Union(_alphaBounds, alphaBounds);

        if (newAlphaBounds.width != _alphaBounds.width || newAlphaBounds.height != _alphaBounds.height)
        {
            ExpandAlphas(newAlphaBounds, alphaBounds, beforeAlphas);
        }
    }

    // Новые области: внутри штриха берём его before-снимок,
    // вне штриха — текущие значения (они ещё не менялись ни разу).
    private void ExpandHeights(RectInt newBounds, RectInt strokeBounds, float[,] strokeBefore)
    {
        RectInt oldBounds = _heightBounds;
        var newBefore = new float[newBounds.height, newBounds.width];
        var newAfter = new float[newBounds.height, newBounds.width];
        CopyInto(newBefore, newBounds, _beforeHeights, oldBounds);
        CopyInto(newAfter, newBounds, _afterHeights, oldBounds);

        int overlapYMin = Mathf.Max(newBounds.yMin, oldBounds.yMin);
        int overlapYMax = Mathf.Min(newBounds.yMax, oldBounds.yMax);
        int overlapHeight = Mathf.Max(0, overlapYMax - overlapYMin);

        // Четыре полосы вокруг прежней области: снизу, сверху, слева и справа.
        FillHeights(newBefore, newAfter, newBounds,
            new RectInt(newBounds.x, newBounds.y, newBounds.width, oldBounds.yMin - newBounds.yMin),
            strokeBounds, strokeBefore);
        FillHeights(newBefore, newAfter, newBounds,
            new RectInt(newBounds.x, overlapYMax, newBounds.width, newBounds.yMax - overlapYMax),
            strokeBounds, strokeBefore);
        FillHeights(newBefore, newAfter, newBounds,
            new RectInt(newBounds.x, overlapYMin, oldBounds.xMin - newBounds.x, overlapHeight),
            strokeBounds, strokeBefore);
        FillHeights(newBefore, newAfter, newBounds,
            new RectInt(oldBounds.xMax, overlapYMin, newBounds.xMax - oldBounds.xMax, overlapHeight),
            strokeBounds, strokeBefore);

        _beforeHeights = newBefore;
        _afterHeights = newAfter;
        _heightBounds = newBounds;
    }

    private void FillHeights(float[,] destinationBefore, float[,] destinationAfter, RectInt destinationBounds,
        RectInt region, RectInt strokeBounds, float[,] strokeBefore)
    {
        if (region.width <= 0 || region.height <= 0) return;
        TerrainData terrainData = _terrain.terrainData;
        float[,] current = terrainData.GetHeights(region.x, region.y, region.width, region.height);

        for (int y = 0; y < region.height; y++)
        {
            int globalY = region.y + y;
            bool isRowInStroke = globalY >= strokeBounds.yMin && globalY < strokeBounds.yMax;

            for (int x = 0; x < region.width; x++)
            {
                int globalX = region.x + x;
                float value = (isRowInStroke && globalX >= strokeBounds.xMin && globalX < strokeBounds.xMax)
                    ? strokeBefore[globalY - strokeBounds.y, globalX - strokeBounds.x]
                    : current[y, x];
                destinationBefore[globalY - destinationBounds.y, globalX - destinationBounds.x] = value;
                destinationAfter[globalY - destinationBounds.y, globalX - destinationBounds.x] = value;
            }
        }
    }

    private void ExpandAlphas(RectInt newBounds, RectInt strokeBounds, float[,,] strokeBefore)
    {
        RectInt oldBounds = _alphaBounds;
        int layers = _beforeAlphas.GetLength(2);
        var newBefore = new float[newBounds.height, newBounds.width, layers];
        var newAfter = new float[newBounds.height, newBounds.width, layers];
        CopyInto(newBefore, newBounds, _beforeAlphas, oldBounds);
        CopyInto(newAfter, newBounds, _afterAlphas, oldBounds);

        int overlapYMin = Mathf.Max(newBounds.yMin, oldBounds.yMin);
        int overlapYMax = Mathf.Min(newBounds.yMax, oldBounds.yMax);
        int overlapHeight = Mathf.Max(0, overlapYMax - overlapYMin);

        FillAlphas(newBefore, newAfter, newBounds,
            new RectInt(newBounds.x, newBounds.y, newBounds.width, oldBounds.yMin - newBounds.yMin),
            strokeBounds, strokeBefore);
        FillAlphas(newBefore, newAfter, newBounds,
            new RectInt(newBounds.x, overlapYMax, newBounds.width, newBounds.yMax - overlapYMax),
            strokeBounds, strokeBefore);
        FillAlphas(newBefore, newAfter, newBounds,
            new RectInt(newBounds.x, overlapYMin, oldBounds.xMin - newBounds.x, overlapHeight),
            strokeBounds, strokeBefore);
        FillAlphas(newBefore, newAfter, newBounds,
            new RectInt(oldBounds.xMax, overlapYMin, newBounds.xMax - oldBounds.xMax, overlapHeight),
            strokeBounds, strokeBefore);

        _beforeAlphas = newBefore;
        _afterAlphas = newAfter;
        _alphaBounds = newBounds;
    }

    private void FillAlphas(float[,,] destinationBefore, float[,,] destinationAfter, RectInt destinationBounds,
        RectInt region, RectInt strokeBounds, float[,,] strokeBefore)
    {
        if (region.width <= 0 || region.height <= 0) return;
        TerrainData terrainData = _terrain.terrainData;
        int layers = destinationBefore.GetLength(2);
        float[,,] current = terrainData.GetAlphamaps(region.x, region.y, region.width, region.height);

        for (int y = 0; y < region.height; y++)
        {
            int globalY = region.y + y;
            bool isRowInStroke = globalY >= strokeBounds.yMin && globalY < strokeBounds.yMax;

            for (int x = 0; x < region.width; x++)
            {
                int globalX = region.x + x;
                bool isFromStroke = isRowInStroke && globalX >= strokeBounds.xMin && globalX < strokeBounds.xMax;
                int destinationY = globalY - destinationBounds.y;
                int destinationX = globalX - destinationBounds.x;

                for (int layer = 0; layer < layers; layer++)
                {
                    float value = isFromStroke
                        ? strokeBefore[globalY - strokeBounds.y, globalX - strokeBounds.x, layer]
                        : current[y, x, layer];
                    destinationBefore[destinationY, destinationX, layer] = value;
                    destinationAfter[destinationY, destinationX, layer] = value;
                }
            }
        }
    }

    // --- Фиксация и откат ---

    public void Complete()
    {
        if (_waterSystem != null && _waterBefore != null && _waterAfter == null)
        {
            _waterSystem.FlushPending();
            _waterAfter = _waterSystem.CaptureSnapshot();
        }

        if (!_hasChanges || _beforeHeights == null) return;

        _mergedSnapshot = new TerrainSnapshot(_terrain, _heightBounds, _beforeHeights, _afterHeights,
            _alphaBounds, _beforeAlphas, _afterAlphas);
        _hasChanges = false;
    }

    public void Undo()
    {
        if (_mergedSnapshot != null) _mergedSnapshot.RestoreBefore();
        if (_waterSystem != null && _waterBefore != null) _waterSystem.RestoreSnapshot(_waterBefore);
    }

    public void Redo()
    {
        if (_mergedSnapshot != null) _mergedSnapshot.RestoreAfter();
        if (_waterSystem != null && _waterAfter != null) _waterSystem.RestoreSnapshot(_waterAfter);
    }

    // --- Области кисти и служебные операции ---

    private static RectInt GetHeightBounds(Terrain terrain, Vector3 worldPos, float brushSize)
    {
        TerrainData terrainData = terrain.terrainData;
        Vector3 localPos = worldPos - terrain.transform.position;
        int resolution = terrainData.heightmapResolution;
        int centerX = Mathf.RoundToInt(localPos.x / terrainData.size.x * (resolution - 1));
        int centerY = Mathf.RoundToInt(localPos.z / terrainData.size.z * (resolution - 1));
        int radius = Mathf.Clamp(Mathf.CeilToInt(brushSize / terrainData.size.x * (resolution - 1)),
            1, Mathf.Max(1, resolution / 2));
        int xMin = Mathf.Max(0, centerX - radius);
        int xMax = Mathf.Min(resolution - 1, centerX + radius);
        int yMin = Mathf.Max(0, centerY - radius);
        int yMax = Mathf.Min(resolution - 1, centerY + radius);

        return new RectInt(xMin, yMin, xMax - xMin + 1, yMax - yMin + 1);
    }

    private static RectInt GetAlphaBounds(Terrain terrain, Vector3 worldPos, float brushSize)
    {
        TerrainData terrainData = terrain.terrainData;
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

        return new RectInt(xMin, yMin, xMax - xMin + 1, yMax - yMin + 1);
    }

    private static RectInt Union(RectInt first, RectInt second)
    {
        int xMin = Mathf.Min(first.xMin, second.xMin);
        int yMin = Mathf.Min(first.yMin, second.yMin);
        int xMax = Mathf.Max(first.xMax, second.xMax);
        int yMax = Mathf.Max(first.yMax, second.yMax);

        return new RectInt(xMin, yMin, xMax - xMin, yMax - yMin);
    }

    private static void CopyInto(float[,] destination, RectInt destinationBounds,
        float[,] source, RectInt sourceBounds)
    {
        int offsetX = sourceBounds.xMin - destinationBounds.xMin;
        int offsetY = sourceBounds.yMin - destinationBounds.yMin;

        for (int y = 0; y < sourceBounds.height; y++)
        {
            for (int x = 0; x < sourceBounds.width; x++)
            {
                destination[offsetY + y, offsetX + x] = source[y, x];
            }
        }
    }

    private static void CopyInto(float[,,] destination, RectInt destinationBounds,
        float[,,] source, RectInt sourceBounds)
    {
        int offsetX = sourceBounds.xMin - destinationBounds.xMin;
        int offsetY = sourceBounds.yMin - destinationBounds.yMin;
        int layers = source.GetLength(2);

        for (int y = 0; y < sourceBounds.height; y++)
        {
            for (int x = 0; x < sourceBounds.width; x++)
            {
                for (int layer = 0; layer < layers; layer++)
                {
                    destination[offsetY + y, offsetX + x, layer] = source[y, x, layer];
                }
            }
        }
    }

    private static bool AreEqual(float[,] first, float[,] second)
    {
        int height = first.GetLength(0);
        int width = first.GetLength(1);

        for (int y = 0; y < height; y++)
        {
            for (int x = 0; x < width; x++)
            {
                if (first[y, x] != second[y, x]) return false;
            }
        }

        return true;
    }

    private static bool AreEqual(float[,,] first, float[,,] second)
    {
        int height = first.GetLength(0);
        int width = first.GetLength(1);
        int layers = first.GetLength(2);

        for (int y = 0; y < height; y++)
        {
            for (int x = 0; x < width; x++)
            {
                for (int layer = 0; layer < layers; layer++)
                {
                    if (first[y, x, layer] != second[y, x, layer]) return false;
                }
            }
        }

        return true;
    }

    // --- Снимок области рельефа ---

    private class TerrainSnapshot
    {
        public Terrain Terrain { get; }
        public RectInt HeightBounds { get; }
        public float[,] BeforeHeights { get; }
        public RectInt AlphaBounds { get; }
        public float[,,] BeforeAlphas { get; }

        private readonly float[,] _afterHeights;
        private readonly float[,,] _afterAlphas;

        public TerrainSnapshot(Terrain terrain, RectInt heightBounds, float[,] beforeHeights, float[,] afterHeights,
            RectInt alphaBounds, float[,,] beforeAlphas, float[,,] afterAlphas)
        {
            Terrain = terrain;
            HeightBounds = heightBounds;
            BeforeHeights = beforeHeights;
            _afterHeights = afterHeights;
            AlphaBounds = alphaBounds;
            BeforeAlphas = beforeAlphas;
            _afterAlphas = afterAlphas;
        }

        public void RestoreBefore() => Restore(BeforeHeights, BeforeAlphas);

        public void RestoreAfter() => Restore(_afterHeights, _afterAlphas);

        private void Restore(float[,] heights, float[,,] alphas)
        {
            TerrainData terrainData = Terrain.terrainData;
            terrainData.SetHeights(HeightBounds.x, HeightBounds.y, heights);
            terrainData.SetAlphamaps(AlphaBounds.x, AlphaBounds.y, alphas);
            terrainData.SyncHeightmap();
        }
    }
}