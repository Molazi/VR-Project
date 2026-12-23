using System;
using UnityEngine;

public class TerrainAction : IUndoableAction
{
    private readonly WaterSystem waterSystem;
    private WaterSnapshot waterBefore, waterAfter;

    private Terrain terrain;
    private RectInt heightBounds, alphaBounds;
    private float[,] beforeHeights, afterHeights;
    private float[,,] beforeAlphas, afterAlphas;
    private bool hasChanges;
    private TerrainSnapshot mergedSnapshot;

    public TerrainAction(WaterSystem waterSystem = null)
    {
        this.waterSystem = waterSystem;
    }

    public bool HasChanges => hasChanges || mergedSnapshot != null;

    // Один растущий буфер на сессию: before фиксируется при первом касании
    // каждой области, after перезаписывается инкрементально.
    // Чтений за штрих — 2 (регион штриха до и после), Complete не читает ничего.
    public void Record(Terrain terrain, Vector3 worldPos, float brushSize, Action action)
    {
        if (terrain == null || action == null) return;
        TerrainData data = terrain.terrainData;

        RectInt hb = GetHeightBounds(terrain, worldPos, brushSize);
        RectInt ab = GetAlphaBounds(terrain, worldPos, brushSize);
        if (hb.width <= 0 || hb.height <= 0 || ab.width <= 0 || ab.height <= 0) return;

        if (waterSystem != null && waterBefore == null)
        {
            waterSystem.FlushPending();
            waterBefore = waterSystem.CaptureSnapshot();
        }

        float[,] bh = data.GetHeights(hb.x, hb.y, hb.width, hb.height);
        float[,,] ba = data.GetAlphamaps(ab.x, ab.y, ab.width, ab.height);

        action();

        float[,] ah = data.GetHeights(hb.x, hb.y, hb.width, hb.height);
        float[,,] aa = data.GetAlphamaps(ab.x, ab.y, ab.width, ab.height);

        if (AreEqual(bh, ah) && AreEqual(ba, aa)) return;

        this.terrain = terrain;
        hasChanges = true;

        EnsureBuffers(hb, ab, bh, ba);
        CopyInto(afterHeights, heightBounds, ah, hb);
        CopyInto(afterAlphas, alphaBounds, aa, ab);
    }

    void EnsureBuffers(RectInt hb, RectInt ab, float[,] bh, float[,,] ba)
    {
        if (beforeHeights == null)
        {
            heightBounds = hb;
            alphaBounds = ab;
            beforeHeights = bh;
            afterHeights = (float[,])bh.Clone();
            beforeAlphas = ba;
            afterAlphas = (float[,,])ba.Clone();
            return;
        }

        RectInt newH = Union(heightBounds, hb);
        if (newH.width != heightBounds.width || newH.height != heightBounds.height)
            ExpandHeights(newH, hb, bh);

        RectInt newA = Union(alphaBounds, ab);
        if (newA.width != alphaBounds.width || newA.height != alphaBounds.height)
            ExpandAlphas(newA, ab, ba);
    }

    // Новые области: внутри штриха берём его before-снимок,
    // вне штриха — текущие значения (они ещё не менялись ни разу).
    void ExpandHeights(RectInt newB, RectInt strokeB, float[,] strokeBefore)
    {
        RectInt oldB = heightBounds;
        var nb = new float[newB.height, newB.width];
        var na = new float[newB.height, newB.width];
        CopyInto(nb, newB, beforeHeights, oldB);
        CopyInto(na, newB, afterHeights, oldB);

        int yLo = Mathf.Max(newB.yMin, oldB.yMin);
        int yHi = Mathf.Min(newB.yMax, oldB.yMax);
        int midH = Mathf.Max(0, yHi - yLo);

        FillHeights(nb, na, newB, new RectInt(newB.x, newB.y, newB.width, oldB.yMin - newB.yMin), strokeB, strokeBefore);
        FillHeights(nb, na, newB, new RectInt(newB.x, yHi, newB.width, newB.yMax - yHi), strokeB, strokeBefore);
        FillHeights(nb, na, newB, new RectInt(newB.x, yLo, oldB.xMin - newB.x, midH), strokeB, strokeBefore);
        FillHeights(nb, na, newB, new RectInt(oldB.xMax, yLo, newB.xMax - oldB.xMax, midH), strokeB, strokeBefore);

        beforeHeights = nb;
        afterHeights = na;
        heightBounds = newB;
    }

    void FillHeights(float[,] db, float[,] da, RectInt dstB, RectInt r, RectInt strokeB, float[,] strokeBefore)
    {
        if (r.width <= 0 || r.height <= 0) return;
        TerrainData data = terrain.terrainData;
        float[,] cur = data.GetHeights(r.x, r.y, r.width, r.height);

        for (int y = 0; y < r.height; y++)
        {
            int gy = r.y + y;
            bool rowInStroke = gy >= strokeB.yMin && gy < strokeB.yMax;
            for (int x = 0; x < r.width; x++)
            {
                int gx = r.x + x;
                float v = (rowInStroke && gx >= strokeB.xMin && gx < strokeB.xMax)
                    ? strokeBefore[gy - strokeB.y, gx - strokeB.x]
                    : cur[y, x];
                db[gy - dstB.y, gx - dstB.x] = v;
                da[gy - dstB.y, gx - dstB.x] = v;
            }
        }
    }

    void ExpandAlphas(RectInt newB, RectInt strokeB, float[,,] strokeBefore)
    {
        RectInt oldB = alphaBounds;
        int layers = beforeAlphas.GetLength(2);
        var nb = new float[newB.height, newB.width, layers];
        var na = new float[newB.height, newB.width, layers];
        CopyInto(nb, newB, beforeAlphas, oldB);
        CopyInto(na, newB, afterAlphas, oldB);

        int yLo = Mathf.Max(newB.yMin, oldB.yMin);
        int yHi = Mathf.Min(newB.yMax, oldB.yMax);
        int midH = Mathf.Max(0, yHi - yLo);

        FillAlphas(nb, na, newB, new RectInt(newB.x, newB.y, newB.width, oldB.yMin - newB.yMin), strokeB, strokeBefore);
        FillAlphas(nb, na, newB, new RectInt(newB.x, yHi, newB.width, newB.yMax - yHi), strokeB, strokeBefore);
        FillAlphas(nb, na, newB, new RectInt(newB.x, yLo, oldB.xMin - newB.x, midH), strokeB, strokeBefore);
        FillAlphas(nb, na, newB, new RectInt(oldB.xMax, yLo, newB.xMax - oldB.xMax, midH), strokeB, strokeBefore);

        beforeAlphas = nb;
        afterAlphas = na;
        alphaBounds = newB;
    }

    void FillAlphas(float[,,] db, float[,,] da, RectInt dstB, RectInt r, RectInt strokeB, float[,,] strokeBefore)
    {
        if (r.width <= 0 || r.height <= 0) return;
        TerrainData data = terrain.terrainData;
        int layers = db.GetLength(2);
        float[,,] cur = data.GetAlphamaps(r.x, r.y, r.width, r.height);

        for (int y = 0; y < r.height; y++)
        {
            int gy = r.y + y;
            bool rowInStroke = gy >= strokeB.yMin && gy < strokeB.yMax;
            for (int x = 0; x < r.width; x++)
            {
                int gx = r.x + x;
                bool fromStroke = rowInStroke && gx >= strokeB.xMin && gx < strokeB.xMax;
                int dy = gy - dstB.y, dx = gx - dstB.x;
                for (int l = 0; l < layers; l++)
                {
                    float v = fromStroke ? strokeBefore[gy - strokeB.y, gx - strokeB.x, l] : cur[y, x, l];
                    db[dy, dx, l] = v;
                    da[dy, dx, l] = v;
                }
            }
        }
    }

    public void Complete()
    {
        if (waterSystem != null && waterBefore != null && waterAfter == null)
        {
            waterSystem.FlushPending();
            waterAfter = waterSystem.CaptureSnapshot();
        }

        if (!hasChanges || beforeHeights == null) return;

        mergedSnapshot = new TerrainSnapshot(terrain, heightBounds, beforeHeights, afterHeights,
            alphaBounds, beforeAlphas, afterAlphas);
        hasChanges = false;
    }

    public void Undo()
    {
        if (mergedSnapshot != null) mergedSnapshot.RestoreBefore();
        if (waterSystem != null && waterBefore != null) waterSystem.RestoreSnapshot(waterBefore);
    }

    public void Redo()
    {
        if (mergedSnapshot != null) mergedSnapshot.RestoreAfter();
        if (waterSystem != null && waterAfter != null) waterSystem.RestoreSnapshot(waterAfter);
    }

    static RectInt GetHeightBounds(Terrain terrain, Vector3 worldPos, float brushSize)
    {
        TerrainData data = terrain.terrainData;
        Vector3 localPos = worldPos - terrain.transform.position;
        int res = data.heightmapResolution;
        int cx = Mathf.RoundToInt(localPos.x / data.size.x * (res - 1));
        int cy = Mathf.RoundToInt(localPos.z / data.size.z * (res - 1));
        int radius = Mathf.Clamp(Mathf.CeilToInt(brushSize / data.size.x * (res - 1)), 1, Mathf.Max(1, res / 2));
        int x0 = Mathf.Max(0, cx - radius), x1 = Mathf.Min(res - 1, cx + radius);
        int y0 = Mathf.Max(0, cy - radius), y1 = Mathf.Min(res - 1, cy + radius);
        return new RectInt(x0, y0, x1 - x0 + 1, y1 - y0 + 1);
    }

    static RectInt GetAlphaBounds(Terrain terrain, Vector3 worldPos, float brushSize)
    {
        TerrainData data = terrain.terrainData;
        Vector3 localPos = worldPos - terrain.transform.position;
        int width = data.alphamapWidth, height = data.alphamapHeight;
        int cx = Mathf.RoundToInt(localPos.x / data.size.x * (width - 1));
        int cy = Mathf.RoundToInt(localPos.z / data.size.z * (height - 1));
        int radius = Mathf.Clamp(Mathf.CeilToInt(brushSize / data.size.x * width), 1, Mathf.Max(1, width / 2));
        int x0 = Mathf.Max(0, cx - radius), x1 = Mathf.Min(width - 1, cx + radius);
        int y0 = Mathf.Max(0, cy - radius), y1 = Mathf.Min(height - 1, cy + radius);
        return new RectInt(x0, y0, x1 - x0 + 1, y1 - y0 + 1);
    }

    static RectInt Union(RectInt a, RectInt b)
    {
        int xMin = Mathf.Min(a.xMin, b.xMin), yMin = Mathf.Min(a.yMin, b.yMin);
        int xMax = Mathf.Max(a.xMax, b.xMax), yMax = Mathf.Max(a.yMax, b.yMax);
        return new RectInt(xMin, yMin, xMax - xMin, yMax - yMin);
    }

    static void CopyInto(float[,] dst, RectInt dstB, float[,] src, RectInt srcB)
    {
        int ox = srcB.xMin - dstB.xMin, oy = srcB.yMin - dstB.yMin;
        for (int y = 0; y < srcB.height; y++)
            for (int x = 0; x < srcB.width; x++)
                dst[oy + y, ox + x] = src[y, x];
    }

    static void CopyInto(float[,,] dst, RectInt dstB, float[,,] src, RectInt srcB)
    {
        int ox = srcB.xMin - dstB.xMin, oy = srcB.yMin - dstB.yMin;
        int layers = src.GetLength(2);
        for (int y = 0; y < srcB.height; y++)
            for (int x = 0; x < srcB.width; x++)
                for (int l = 0; l < layers; l++)
                    dst[oy + y, ox + x, l] = src[y, x, l];
    }

    static bool AreEqual(float[,] a, float[,] b)
    {
        int h = a.GetLength(0), w = a.GetLength(1);
        for (int y = 0; y < h; y++)
            for (int x = 0; x < w; x++)
                if (a[y, x] != b[y, x]) return false;
        return true;
    }

    static bool AreEqual(float[,,] a, float[,,] b)
    {
        int h = a.GetLength(0), w = a.GetLength(1), l = a.GetLength(2);
        for (int y = 0; y < h; y++)
            for (int x = 0; x < w; x++)
                for (int k = 0; k < l; k++)
                    if (a[y, x, k] != b[y, x, k]) return false;
        return true;
    }

    private class TerrainSnapshot
    {
        public Terrain Terrain { get; }
        public RectInt HeightBounds { get; }
        public float[,] BeforeHeights { get; }
        public RectInt AlphaBounds { get; }
        public float[,,] BeforeAlphas { get; }
        private readonly float[,] afterHeights;
        private readonly float[,,] afterAlphas;

        public TerrainSnapshot(Terrain terrain, RectInt heightBounds, float[,] beforeHeights, float[,] afterHeights,
            RectInt alphaBounds, float[,,] beforeAlphas, float[,,] afterAlphas)
        {
            Terrain = terrain; HeightBounds = heightBounds; BeforeHeights = beforeHeights;
            this.afterHeights = afterHeights; AlphaBounds = alphaBounds; BeforeAlphas = beforeAlphas;
            this.afterAlphas = afterAlphas;
        }

        public void RestoreBefore() => Restore(BeforeHeights, BeforeAlphas);
        public void RestoreAfter() => Restore(afterHeights, afterAlphas);

        private void Restore(float[,] heights, float[,,] alphas)
        {
            TerrainData data = Terrain.terrainData;
            data.SetHeights(HeightBounds.x, HeightBounds.y, heights);
            data.SetAlphamaps(AlphaBounds.x, AlphaBounds.y, alphas);
            data.SyncHeightmap();
        }
    }
}