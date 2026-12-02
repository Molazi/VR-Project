using System.Collections.Generic;
using UnityEngine;

public class WaterBody
{
    public float volume;
    public Vector2Int seed;
    public RectInt bounds;
    public int W, H;
    public float[] heights;
    public byte[] visit, wet, meshWet;
    public int[] queue;
    public float[] bottleneck;
    public int[] parent;
    public List<int> wetList = new();
    public float targetLevel, displayLevel, builtLevel = float.NegativeInfinity;
    public float spillLevel = float.PositiveInfinity;
    public float capVolume = float.PositiveInfinity;
    public bool spillIsSaddle;
    public bool spillDirty = true;
    public bool dirty, terrainChanged, meshDirty = true, asleep, hasWet;
    public bool solved;
    public float lastRebuildTime = -1f;
    public GameObject go; public MeshFilter mf; public MeshRenderer mr; public Mesh mesh;
    public List<Vector3> verts = new(4096), normals = new(4096);
    public List<int> tris = new(8192);
    public Dictionary<long, int> vertMap = new(4096);

    public bool Contains(Vector2Int g) =>
        g.x >= bounds.x && g.x < bounds.xMax && g.y >= bounds.y && g.y < bounds.yMax;
    public int LocalIndex(Vector2Int g) => (g.y - bounds.y) * W + (g.x - bounds.x);
}

public class WaterSnapshot
{
    public readonly List<Vector2Int> seeds = new();
    public readonly List<float> volumes = new();
}

public class WaterSystem : MonoBehaviour
{
    [Header("Лимиты")]
    public int maxBodies = 30;
    public float totalVolumeBudget = 3000f;
    public float maxBodyRadiusMeters = 45f;
    public float pourAttachRadiusMeters = 5f;

    [Header("Динамика")]
    public float simulationInterval = 0.05f;
    public float levelLerpSpeed = 6f;
    public float meshRebuildInterval = 0.07f;
    public int maxMeshRebuildsPerFrame = 3;

    const float LevelEps = 0.0015f;
    const float CapEps = 0.015f;   // вода стоит на 1.5 см ниже точки перелива
    const int InitialRadiusNodes = 24;
    const int BoundsMargin = 8;

    Terrain terrain; TerrainData data; Material material; ActionHistory history;
    int res; float stepX, stepZ, cellArea; Vector3 tPos;
    readonly List<WaterBody> bodies = new();
    readonly IdxHeap spillHeap = new();
    float nextSimTime;
    WaterBody lastTouched;
    bool sessionActive; WaterSnapshot sessionBefore;

    public int BodyCount => bodies.Count;
    public float TotalVolume
    {
        get { float v = 0; for (int i = 0; i < bodies.Count; i++) v += bodies[i].volume; return v; }
    }

    public void Initialize(Terrain t, Material mat, ActionHistory hist)
    {
        terrain = t; data = t.terrainData; material = mat; history = hist;
        res = data.heightmapResolution;
        stepX = data.size.x / (res - 1);
        stepZ = data.size.z / (res - 1);
        cellArea = stepX * stepZ;
        tPos = terrain.transform.position;
    }

    void OnDestroy() { DestroyAllBodies(); }

    // ================= Public API =================

    public bool Pour(Vector3 worldPos, float volume)
    {
        if (terrain == null || volume <= 0f) return false;
        if (TotalVolume + volume > totalVolumeBudget) return false;
        Vector2Int node = WorldToNode(worldPos);

        WaterBody b = FindBodyAt(node);
        bool fromWet = b != null;
        if (b == null) b = FindNearestBody(node, pourAttachRadiusMeters);

        // Лужа полна: лить в неё нельзя. Если курсор был на сухой земле
        // (соседняя яма) — создаём отдельное тело вместо отказа.
        if (b != null && IsFull(b))
        {
            if (fromWet) return false;
            b = null;
        }
        if (b == null)
        {
            if (bodies.Count >= maxBodies) return false;
            b = CreateBody(node, InitialRadiusNodes);
        }
        if (IsFull(b)) return false;

        if (b.spillIsSaddle && b.capVolume < float.PositiveInfinity)
        {
            volume = Mathf.Min(volume, Mathf.Max(0f, b.capVolume - b.volume));
        }
        if (volume <= 0f) return false;

        b.volume += volume;
        b.dirty = true; b.asleep = false;
        lastTouched = b;
        return true;
    }

    bool IsFull(WaterBody b) =>
        b.solved && b.spillIsSaddle &&
        b.capVolume < float.PositiveInfinity &&
        b.volume >= b.capVolume - 1e-3f;

    public void NotifyTerrainChanged(RectInt r)
    {
        if (terrain == null || r.width <= 0 || r.height <= 0) return;
        for (int i = 0; i < bodies.Count; i++)
        {
            WaterBody b = bodies[i];
            if (b.bounds.xMax < r.x || r.xMax < b.bounds.x ||
                b.bounds.yMax < r.y || r.yMax < b.bounds.y) continue;
            RefreshHeights(b, r);
            b.dirty = true; b.terrainChanged = true; b.asleep = false;
            b.spillDirty = true;
        }
    }

    public void FlushPending() => ProcessDirty();

    public WaterSnapshot CaptureSnapshot()
    {
        ProcessDirty();
        var s = new WaterSnapshot();
        for (int i = 0; i < bodies.Count; i++)
            if (bodies[i].volume > 1e-4f) { s.seeds.Add(bodies[i].seed); s.volumes.Add(bodies[i].volume); }
        return s;
    }

    public void RestoreSnapshot(WaterSnapshot s)
    {
        DestroyAllBodies();
        if (s != null)
        {
            for (int i = 0; i < s.seeds.Count; i++)
            {
                WaterBody b = CreateBody(s.seeds[i], InitialRadiusNodes);
                b.volume = s.volumes[i];
                b.dirty = true;
            }
        }
        ProcessDirty();
        for (int i = 0; i < bodies.Count; i++)
        {
            WaterBody b = bodies[i];
            b.displayLevel = b.targetLevel;
            float seedH = HeightAt(b, b.seed);
            float lvl = Mathf.Max(b.targetLevel, seedH + 0.003f);
            WaterMeshBuilder.Build(b, lvl, tPos, stepX, stepZ);
            b.builtLevel = lvl; b.meshDirty = false; b.lastRebuildTime = Time.time;
            b.go.transform.localPosition = Vector3.zero;
            b.go.SetActive(b.mesh.vertexCount > 0);
            b.asleep = true;
        }
        lastTouched = bodies.Count > 0 ? bodies[bodies.Count - 1] : null;
    }

    public void BeginSession()
    {
        if (sessionActive) return;
        sessionBefore = CaptureSnapshot();
        sessionActive = true;
    }

    public void EndSession()
    {
        if (!sessionActive) return;
        sessionActive = false;
        WaterSnapshot after = CaptureSnapshot();
        if (!SnapshotsEqual(sessionBefore, after))
            history?.Add(new WaterAction(this, sessionBefore, after));
        sessionBefore = null;
    }

    public void ClearAll()
    {
        if (bodies.Count == 0) return;
        WaterSnapshot before = CaptureSnapshot();
        DestroyAllBodies();
        history?.Add(new WaterAction(this, before, CaptureSnapshot()));
    }

    public void RemoveLast()
    {
        if (bodies.Count == 0) return;
        WaterBody b = lastTouched != null && bodies.Contains(lastTouched)
            ? lastTouched : bodies[bodies.Count - 1];
        WaterSnapshot before = CaptureSnapshot();
        RemoveBody(b);
        history?.Add(new WaterAction(this, before, CaptureSnapshot()));
    }

    public void ClearAllImmediate()
    {
        DestroyAllBodies();
        sessionActive = false; sessionBefore = null;
    }

    // ================= Update =================

    void Update()
    {
        if (terrain == null) return;

        bool immediate = false;
        for (int i = 0; i < bodies.Count; i++)
            if (!bodies[i].solved) { immediate = true; break; }

        if (immediate || Time.time >= nextSimTime)
        {
            nextSimTime = Time.time + simulationInterval;
            ProcessDirty();
        }

        int rebuilds = 0;
        float k = 1f - Mathf.Exp(-levelLerpSpeed * Time.deltaTime);
        for (int i = 0; i < bodies.Count; i++)
        {
            WaterBody b = bodies[i];
            if (b.asleep) continue;
            if (!b.solved) { b.go.SetActive(false); continue; }

            if (Mathf.Abs(b.displayLevel - b.targetLevel) > 0.0005f)
                b.displayLevel = Mathf.Lerp(b.displayLevel, b.targetLevel, k);
            else b.displayLevel = b.targetLevel;

            bool need = b.meshDirty
                || b.builtLevel < b.displayLevel - 0.0001f
                || Mathf.Abs(b.builtLevel - b.targetLevel) > 0.004f;

            float cooldown = b == lastTouched ? meshRebuildInterval * 0.35f : meshRebuildInterval;
            if (need && rebuilds < maxMeshRebuildsPerFrame &&
                Time.time - b.lastRebuildTime >= cooldown)
            {
                float seedH = HeightAt(b, b.seed);
                float buildLevel = Mathf.Max(Mathf.Max(b.displayLevel, b.targetLevel), seedH + 0.003f);
                WaterMeshBuilder.Build(b, buildLevel, tPos, stepX, stepZ);
                b.builtLevel = buildLevel; b.meshDirty = false; b.lastRebuildTime = Time.time;
                rebuilds++;
            }

            if (b.builtLevel > -1e30f)
            {
                float offset = Mathf.Min(0f, b.displayLevel - b.builtLevel);
                b.go.transform.localPosition = new Vector3(0f, offset, 0f);
                b.go.SetActive(b.mesh.vertexCount > 0 || b.volume > 1e-4f);
            }
            else b.go.SetActive(false);

            if (!b.dirty && !b.meshDirty && b.displayLevel == b.targetLevel &&
                Mathf.Abs(b.builtLevel - b.targetLevel) < 0.0005f)
                b.asleep = true;
        }
    }

    // ================= Симуляция =================

    void ProcessDirty()
    {
        int guard = 0; bool any = true;
        while (any && guard++ < 64)
        {
            any = false;
            for (int i = bodies.Count - 1; i >= 0; i--)
            {
                WaterBody b = bodies[i];
                if (!b.dirty) continue;
                any = true;
                Recompute(b);
            }
        }
    }

    void Recompute(WaterBody b)
    {
        b.dirty = false; b.asleep = false;
        if (b.volume <= 1e-4f) { RemoveBody(b); return; }

        if (b.hasWet && b.wetList.Count > 0)
        {
            float best = float.PositiveInfinity; int bestIdx = b.wetList[0];
            for (int i = 0; i < b.wetList.Count; i++)
            {
                int idx = b.wetList[i];
                if (b.heights[idx] < best) { best = b.heights[idx]; bestIdx = idx; }
            }
            b.seed = new Vector2Int(b.bounds.x + bestIdx % b.W, b.bounds.y + bestIdx / b.W);
        }

        if (b.terrainChanged && b.hasWet && TrySplit(b)) return;
        b.terrainChanged = false;

        for (int attempt = 0; attempt < 4; attempt++)
        {
            if (!b.hasWet) DescendSeed(b);
            // Перелив пересчитывается не только по событиям, но и когда вода
            // подошла к старому потолку: после перехода через перемычку
            // бассейн стал больше, и старый потолок съел бы объём.
            if (b.spillDirty || b.targetLevel >= b.spillLevel - 0.05f) ComputeSpill(b);

            float lo = HeightAt(b, b.seed);
            float maxH = lo;
            for (int i = 0; i < b.heights.Length; i++)
                if (b.heights[i] > maxH) maxH = b.heights[i];
            float hi = maxH + 0.01f;
            bool edge;

            // Яма полна: уровень держим ниже перелива, ОБЪЁМ НЕ УНИЧТОЖАЕМ
            if (b.spillIsSaddle && b.spillLevel < float.PositiveInfinity)
            {
                float capLevel = b.spillLevel - CapEps;
                b.capVolume = EvalVolume(b, capLevel, false, out _);
                if (b.volume >= b.capVolume)
                {
                    EvalVolume(b, capLevel, true, out _);
                    FinishRecompute(b, capLevel);
                    return;
                }
            }
            else
            {
                b.capVolume = float.PositiveInfinity;
            }

            float vHi = EvalVolume(b, hi, false, out edge);
            if (vHi < b.volume)
            {
                if (CanGrow(b)) { Grow(b); b.spillDirty = true; continue; }
                float lvl = hi + (b.volume - vHi) / (b.W * b.H * cellArea);
                EvalVolume(b, lvl, true, out edge);
                FinishRecompute(b, lvl);
                return;
            }

            for (int it = 0; it < 24 && hi - lo > LevelEps; it++)
            {
                float mid = (lo + hi) * 0.5f;
                if (EvalVolume(b, mid, false, out edge) < b.volume) lo = mid; else hi = mid;
            }
            float level = hi;
            EvalVolume(b, level, true, out edge);

            if (edge && !b.spillIsSaddle && CanGrow(b))
            {
                Grow(b); b.spillDirty = true; continue;
            }
            if (edge && !b.spillIsSaddle && !CanGrow(b))
            {
                float capLevel = Mathf.Min(level, b.spillLevel - CapEps);
                b.capVolume = EvalVolume(b, capLevel, false, out _);
                EvalVolume(b, capLevel, true, out _);
                FinishRecompute(b, capLevel);
                return;
            }

            if (b.wetList.Count > 0)
            {
                int minx = int.MaxValue, maxx = int.MinValue, minz = int.MaxValue, maxz = int.MinValue;
                for (int i = 0; i < b.wetList.Count; i++)
                {
                    int idx = b.wetList[i]; int x = idx % b.W, z = idx / b.W;
                    if (x < minx) minx = x; if (x > maxx) maxx = x;
                    if (z < minz) minz = z; if (z > maxz) maxz = z;
                }
                int needR = Mathf.Max(
                    Mathf.Max(b.seed.x - (b.bounds.x + minx), (b.bounds.x + maxx) - b.seed.x),
                    Mathf.Max(b.seed.y - (b.bounds.y + minz), (b.bounds.y + maxz) - b.seed.y)) + BoundsMargin;
                if (needR * 2 + 1 < Mathf.Min(b.bounds.width, b.bounds.height) * 0.7f)
                {
                    SetBounds(b, b.seed, needR);
                    b.spillDirty = true;
                    EvalVolume(b, level, true, out edge);
                }
            }
            FinishRecompute(b, level);
            return;
        }
    }

    void ComputeSpill(WaterBody b)
    {
        b.spillDirty = false;
        b.spillLevel = float.PositiveInfinity;
        b.spillIsSaddle = false;
        int W = b.W, H = b.H, n = W * H;
        int seedIdx = b.LocalIndex(b.seed);
        for (int i = 0; i < n; i++) { b.bottleneck[i] = float.PositiveInfinity; b.parent[i] = -1; }
        System.Array.Clear(b.visit, 0, n);
        spillHeap.Clear();
        b.bottleneck[seedIdx] = b.heights[seedIdx];
        spillHeap.Push(seedIdx, b.heights[seedIdx]);

        int edgeIdx = -1; float S = 0f;
        while (spillHeap.TryPop(out int idx, out float bot))
        {
            if (b.visit[idx] != 0) continue;
            b.visit[idx] = 1;
            int x = idx % W, z = idx / W;
            if (x == 0 || x == W - 1 || z == 0 || z == H - 1) { edgeIdx = idx; S = bot; break; }
            for (int d = 0; d < 4; d++)
            {
                int nx = x + (d == 0 ? 1 : d == 1 ? -1 : 0);
                int nz = z + (d == 2 ? 1 : d == 3 ? -1 : 0);
                if (nx < 0 || nx >= W || nz < 0 || nz >= H) continue;
                int nidx = nz * W + nx;
                if (b.visit[nidx] != 0) continue;
                float nb = Mathf.Max(bot, b.heights[nidx]);
                if (nb < b.bottleneck[nidx])
                {
                    b.bottleneck[nidx] = nb;
                    b.parent[nidx] = idx;
                    spillHeap.Push(nidx, nb);
                }
            }
        }
        if (edgeIdx < 0) return;

        int maxNode = -1; float maxH = float.NegativeInfinity;
        for (int cur = edgeIdx; cur != -1; cur = b.parent[cur])
            if (b.heights[cur] > maxH) { maxH = b.heights[cur]; maxNode = cur; }
        int mx = maxNode % W, mz = maxNode / W;
        bool interior = mx != 0 && mx != W - 1 && mz != 0 && mz != H - 1;

        // Самая низкая точка границы окна
        float minEdge = float.PositiveInfinity;
        for (int x = 0; x < W; x++)
        {
            if (b.heights[x] < minEdge) minEdge = b.heights[x];
            if (b.heights[(H - 1) * W + x] < minEdge) minEdge = b.heights[(H - 1) * W + x];
        }
        for (int z = 0; z < H; z++)
        {
            if (b.heights[z * W] < minEdge) minEdge = b.heights[z * W];
            if (b.heights[z * W + W - 1] < minEdge) minEdge = b.heights[z * W + W - 1];
        }

        b.spillLevel = S;
        // Потолок действителен, только если окно целиком охватило кромку ямы
        b.spillIsSaddle = interior && S < minEdge - 1e-4f;
    }

    void FinishRecompute(WaterBody b, float level)
    {
        b.targetLevel = level;
        b.hasWet = b.wetList.Count > 0;
        b.meshDirty = true;
        if (!b.solved) { b.displayLevel = level; b.solved = true; }
        MergePass(b);
    }

    void DescendSeed(WaterBody b)
    {
        float maxH = float.NegativeInfinity;
        for (int i = 0; i < b.heights.Length; i++)
            if (b.heights[i] > maxH) maxH = b.heights[i];

        EvalVolume(b, maxH + 0.01f, false, out _);

        int seedIdx = b.LocalIndex(b.seed);
        float best = b.heights[seedIdx];
        int bestIdx = seedIdx;
        for (int i = 0; i < b.visit.Length; i++)
            if (b.visit[i] != 0 && b.heights[i] < best) { best = b.heights[i]; bestIdx = i; }

        b.seed = new Vector2Int(b.bounds.x + bestIdx % b.W, b.bounds.y + bestIdx / b.W);
    }

    float EvalVolume(WaterBody b, float level, bool writeMask, out bool edgeTouch)
    {
        edgeTouch = false;
        byte[] vis = writeMask ? b.wet : b.visit;
        System.Array.Clear(vis, 0, vis.Length);
        if (writeMask) b.wetList.Clear();
        int seedIdx = b.LocalIndex(b.seed);
        if (b.heights[seedIdx] >= level) return 0f;

        int head = 0, tail = 0;
        b.queue[tail++] = seedIdx; vis[seedIdx] = 1;
        float vol = 0f;
        int W = b.W, H = b.H;
        while (head < tail)
        {
            int idx = b.queue[head++];
            int x = idx % W, z = idx / W;
            vol += (level - b.heights[idx]) * cellArea;
            if (writeMask) b.wetList.Add(idx);
            if (x == 0 || x == W - 1 || z == 0 || z == H - 1) edgeTouch = true;
            if (x > 0) { int n = idx - 1; if (vis[n] == 0 && b.heights[n] < level) { vis[n] = 1; b.queue[tail++] = n; } }
            if (x < W - 1) { int n = idx + 1; if (vis[n] == 0 && b.heights[n] < level) { vis[n] = 1; b.queue[tail++] = n; } }
            if (z > 0) { int n = idx - W; if (vis[n] == 0 && b.heights[n] < level) { vis[n] = 1; b.queue[tail++] = n; } }
            if (z < H - 1) { int n = idx + W; if (vis[n] == 0 && b.heights[n] < level) { vis[n] = 1; b.queue[tail++] = n; } }
        }
        return vol;
    }

    // Есть ли водная связность между точкой и лужей (не через гребень)
    bool ConnectsToBody(WaterBody b, Vector2Int node)
    {
        if (!b.Contains(node)) return false;
        int nodeIdx = b.LocalIndex(node);
        float lvl = Mathf.Max(b.targetLevel, b.heights[nodeIdx]) + 0.05f;

        System.Array.Clear(b.visit, 0, b.visit.Length);
        int head = 0, tail = 0;
        b.queue[tail++] = nodeIdx; b.visit[nodeIdx] = 1;
        int W = b.W, H = b.H;
        while (head < tail)
        {
            int idx = b.queue[head++];
            if (b.wet[idx] != 0) return true;
            int x = idx % W, z = idx / W;
            if (x > 0) { int n = idx - 1; if (b.visit[n] == 0 && b.heights[n] < lvl) { b.visit[n] = 1; b.queue[tail++] = n; } }
            if (x < W - 1) { int n = idx + 1; if (b.visit[n] == 0 && b.heights[n] < lvl) { b.visit[n] = 1; b.queue[tail++] = n; } }
            if (z > 0) { int n = idx - W; if (b.visit[n] == 0 && b.heights[n] < lvl) { b.visit[n] = 1; b.queue[tail++] = n; } }
            if (z < H - 1) { int n = idx + W; if (b.visit[n] == 0 && b.heights[n] < lvl) { b.visit[n] = 1; b.queue[tail++] = n; } }
        }
        return false;
    }

    bool TrySplit(WaterBody b)
    {
        float oldLevel = b.targetLevel;
        var comps = new List<List<int>>();
        System.Array.Clear(b.visit, 0, b.visit.Length);
        for (int i = 0; i < b.wetList.Count; i++)
        {
            int idx = b.wetList[i];
            if (b.visit[idx] != 0 || b.heights[idx] >= oldLevel) continue;
            var comp = new List<int>();
            int head = 0, tail = 0;
            b.queue[tail++] = idx; b.visit[idx] = 1;
            while (head < tail)
            {
                int cur = b.queue[head++]; comp.Add(cur);
                int x = cur % b.W, z = cur / b.W;
                if (x > 0) { int n = cur - 1; if (b.visit[n] == 0 && b.wet[n] != 0 && b.heights[n] < oldLevel) { b.visit[n] = 1; b.queue[tail++] = n; } }
                if (x < b.W - 1) { int n = cur + 1; if (b.visit[n] == 0 && b.wet[n] != 0 && b.heights[n] < oldLevel) { b.visit[n] = 1; b.queue[tail++] = n; } }
                if (z > 0) { int n = cur - b.W; if (b.visit[n] == 0 && b.wet[n] != 0 && b.heights[n] < oldLevel) { b.visit[n] = 1; b.queue[tail++] = n; } }
                if (z < b.H - 1) { int n = cur + b.W; if (b.visit[n] == 0 && b.wet[n] != 0 && b.heights[n] < oldLevel) { b.visit[n] = 1; b.queue[tail++] = n; } }
            }
            comps.Add(comp);
        }
        if (comps.Count <= 1) return false;

        float totalCap = 0f;
        var caps = new float[comps.Count];
        for (int c = 0; c < comps.Count; c++)
        {
            for (int i = 0; i < comps[c].Count; i++)
                caps[c] += (oldLevel - b.heights[comps[c][i]]) * cellArea;
            totalCap += caps[c];
        }
        if (totalCap <= 1e-6f) return false;

        for (int c = 0; c < comps.Count; c++)
        {
            float share = b.volume * caps[c] / totalCap;
            if (share <= 1e-4f) continue;
            float best = float.PositiveInfinity; int bestIdx = comps[c][0];
            int minx = int.MaxValue, maxx = int.MinValue, minz = int.MaxValue, maxz = int.MinValue;
            for (int i = 0; i < comps[c].Count; i++)
            {
                int idx = comps[c][i]; int x = idx % b.W, z = idx / b.W;
                if (b.heights[idx] < best) { best = b.heights[idx]; bestIdx = idx; }
                if (x < minx) minx = x; if (x > maxx) maxx = x;
                if (z < minz) minz = z; if (z > maxz) maxz = z;
            }
            var seed = new Vector2Int(b.bounds.x + bestIdx % b.W, b.bounds.y + bestIdx / b.W);
            WaterBody nb = CreateBody(seed, InitialRadiusNodes);
            int r = Mathf.Max(maxx - minx, maxz - minz) / 2 + BoundsMargin;
            SetBounds(nb, seed, r);
            nb.volume = share;
            nb.displayLevel = oldLevel;
            nb.dirty = true;
        }
        RemoveBody(b);
        return true;
    }

    void MergePass(WaterBody b)
    {
        if (!b.hasWet) return;
        for (int i = bodies.Count - 1; i >= 0; i--)
        {
            WaterBody o = bodies[i];
            if (o == b || !o.hasWet) continue;
            if (b.bounds.xMax + 1 < o.bounds.x || o.bounds.xMax + 1 < b.bounds.x ||
                b.bounds.yMax + 1 < o.bounds.y || o.bounds.yMax + 1 < b.bounds.y) continue;
            if (!Touches(b, o)) continue;

            float maxDisplay = Mathf.Max(b.displayLevel, o.displayLevel);

            b.volume += o.volume;
            if (HeightAt(o, o.seed) < HeightAt(b, b.seed)) b.seed = o.seed;
            RemoveBody(o);
            if (!b.Contains(b.seed))
                SetBounds(b, b.seed, Mathf.Max(b.bounds.width, b.bounds.height) / 2 + BoundsMargin);

            b.displayLevel = maxDisplay;
            b.spillDirty = true;
            b.capVolume = float.PositiveInfinity;
            b.dirty = true; b.terrainChanged = false;
            lastTouched = b;
            return;
        }
    }

    bool Touches(WaterBody a, WaterBody o)
    {
        for (int i = 0; i < a.wetList.Count; i++)
        {
            int idx = a.wetList[i];
            int gx = a.bounds.x + idx % a.W, gz = a.bounds.y + idx / a.W;
            for (int dz = -1; dz <= 1; dz++)
                for (int dx = -1; dx <= 1; dx++)
                {
                    if (dx != 0 && dz != 0) continue;
                    var g = new Vector2Int(gx + dx, gz + dz);
                    if (o.Contains(g) && o.wet[o.LocalIndex(g)] != 0) return true;
                }
        }
        return false;
    }

    // ================= Инфраструктура =================

    Vector2Int WorldToNode(Vector3 w)
    {
        int x = Mathf.Clamp(Mathf.RoundToInt((w.x - tPos.x) / stepX), 0, res - 1);
        int z = Mathf.Clamp(Mathf.RoundToInt((w.z - tPos.z) / stepZ), 0, res - 1);
        return new Vector2Int(x, z);
    }

    WaterBody FindBodyAt(Vector2Int node)
    {
        for (int i = bodies.Count - 1; i >= 0; i--)
        {
            WaterBody b = bodies[i];
            if (!b.hasWet) { if (b.seed == node) return b; continue; }
            for (int dz = -2; dz <= 2; dz++)
                for (int dx = -2; dx <= 2; dx++)
                {
                    var g = new Vector2Int(node.x + dx, node.y + dz);
                    if (b.Contains(g) && b.wet[b.LocalIndex(g)] != 0) return b;
                }
        }
        return null;
    }

    WaterBody FindNearestBody(Vector2Int node, float radiusMeters)
    {
        WaterBody best = null;
        float bestDist = float.PositiveInfinity;
        int marginNodes = Mathf.CeilToInt(radiusMeters / Mathf.Min(stepX, stepZ));

        for (int i = 0; i < bodies.Count; i++)
        {
            WaterBody b = bodies[i];
            if (node.x < b.bounds.x - marginNodes || node.x >= b.bounds.xMax + marginNodes ||
                node.y < b.bounds.y - marginNodes || node.y >= b.bounds.yMax + marginNodes)
                continue;
            // Только если между курсором и лужей нет гребня
            if (!ConnectsToBody(b, node)) continue;

            float dx = (b.seed.x - node.x) * stepX;
            float dz = (b.seed.y - node.y) * stepZ;
            float dist = dx * dx + dz * dz;
            if (dist < bestDist)
            {
                bestDist = dist;
                best = b;
            }
        }
        return best;
    }

    WaterBody CreateBody(Vector2Int seed, int radius)
    {
        var b = new WaterBody { seed = seed };
        SetBounds(b, seed, radius);
        b.go = new GameObject("WaterBody");
        b.go.transform.SetParent(terrain.transform, false);
        b.go.transform.localPosition = Vector3.zero;
        b.mf = b.go.AddComponent<MeshFilter>();
        b.mr = b.go.AddComponent<MeshRenderer>();
        b.mr.sharedMaterial = material;
        b.mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        b.mr.receiveShadows = false;
        b.mesh = new Mesh { name = "Water", indexFormat = UnityEngine.Rendering.IndexFormat.UInt32 };
        b.mesh.MarkDynamic();
        b.mf.sharedMesh = b.mesh;
        b.targetLevel = b.displayLevel = HeightAt(b, seed);
        b.go.SetActive(false);
        bodies.Add(b);
        return b;
    }

    void SetBounds(WaterBody b, Vector2Int seed, int radius)
    {
        int maxR = Mathf.CeilToInt(maxBodyRadiusMeters / Mathf.Min(stepX, stepZ));
        radius = Mathf.Clamp(radius, 4, maxR);
        int x0 = Mathf.Max(0, seed.x - radius), x1 = Mathf.Min(res - 1, seed.x + radius);
        int z0 = Mathf.Max(0, seed.y - radius), z1 = Mathf.Min(res - 1, seed.y + radius);
        b.bounds = new RectInt(x0, z0, x1 - x0 + 1, z1 - z0 + 1);
        b.W = b.bounds.width; b.H = b.bounds.height;
        int n = b.W * b.H;
        b.heights = new float[n]; b.visit = new byte[n];
        b.wet = new byte[n]; b.meshWet = new byte[n]; b.queue = new int[n];
        b.bottleneck = new float[n]; b.parent = new int[n];
        b.hasWet = false; b.wetList.Clear();
        b.spillDirty = true;
        CacheHeights(b);
    }

    void CacheHeights(WaterBody b)
    {
        float[,] h = data.GetHeights(b.bounds.x, b.bounds.y, b.W, b.H);
        float sy = data.size.y, oy = tPos.y;
        for (int z = 0; z < b.H; z++)
            for (int x = 0; x < b.W; x++)
                b.heights[z * b.W + x] = h[z, x] * sy + oy;
    }

    void RefreshHeights(WaterBody b, RectInt r)
    {
        int x0 = Mathf.Max(b.bounds.x, r.x), x1 = Mathf.Min(b.bounds.xMax, r.xMax);
        int z0 = Mathf.Max(b.bounds.y, r.y), z1 = Mathf.Min(b.bounds.yMax, r.yMax);
        if (x1 <= x0 || z1 <= z0) return;
        float[,] h = data.GetHeights(x0, z0, x1 - x0, z1 - z0);
        float sy = data.size.y, oy = tPos.y;
        for (int z = z0; z < z1; z++)
            for (int x = x0; x < x1; x++)
                b.heights[(z - b.bounds.y) * b.W + (x - b.bounds.x)] = h[z - z0, x - x0] * sy + oy;
    }

    float HeightAt(WaterBody b, Vector2Int g) => b.heights[b.LocalIndex(g)];

    bool CanGrow(WaterBody b)
    {
        int maxR = Mathf.CeilToInt(maxBodyRadiusMeters / Mathf.Min(stepX, stepZ));
        if (Mathf.Max(b.bounds.width, b.bounds.height) / 2 >= maxR) return false;
        if (b.bounds.x == 0 && b.bounds.y == 0 && b.bounds.xMax == res && b.bounds.yMax == res) return false;
        return true;
    }

    void Grow(WaterBody b) => SetBounds(b, b.seed, Mathf.Max(b.bounds.width, b.bounds.height));

    void RemoveBody(WaterBody b)
    {
        bodies.Remove(b);
        if (lastTouched == b) lastTouched = null;
        if (b.mesh) Destroy(b.mesh);
        if (b.go) Destroy(b.go);
    }

    void DestroyAllBodies()
    {
        for (int i = bodies.Count - 1; i >= 0; i--) RemoveBody(bodies[i]);
        lastTouched = null;
    }

    static bool SnapshotsEqual(WaterSnapshot a, WaterSnapshot b)
    {
        if (a == null || b == null) return a == b;
        if (a.seeds.Count != b.seeds.Count) return false;
        for (int i = 0; i < a.seeds.Count; i++)
        {
            bool found = false;
            for (int j = 0; j < b.seeds.Count; j++)
                if (b.seeds[j] == a.seeds[i] && Mathf.Abs(b.volumes[j] - a.volumes[i]) < 1e-3f)
                { found = true; break; }
            if (!found) return false;
        }
        return true;
    }

    sealed class IdxHeap
    {
        int[] ids = new int[1024];
        float[] keys = new float[1024];
        int count;
        public void Clear() => count = 0;
        public void Push(int id, float key)
        {
            if (count == ids.Length)
            {
                System.Array.Resize(ref ids, ids.Length * 2);
                System.Array.Resize(ref keys, keys.Length * 2);
            }
            int i = count++;
            ids[i] = id; keys[i] = key;
            while (i > 0)
            {
                int p = (i - 1) >> 1;
                if (keys[p] <= keys[i]) break;
                (ids[p], ids[i]) = (ids[i], ids[p]);
                (keys[p], keys[i]) = (keys[i], keys[p]);
                i = p;
            }
        }
        public bool TryPop(out int id, out float key)
        {
            if (count == 0) { id = -1; key = 0; return false; }
            id = ids[0]; key = keys[0];
            count--;
            ids[0] = ids[count]; keys[0] = keys[count];
            int i = 0;
            while (true)
            {
                int l = i * 2 + 1, r = l + 1, m = i;
                if (l < count && keys[l] < keys[m]) m = l;
                if (r < count && keys[r] < keys[m]) m = r;
                if (m == i) break;
                (ids[m], ids[i]) = (ids[i], ids[m]);
                (keys[m], keys[i]) = (keys[i], keys[m]);
                i = m;
            }
            return true;
        }
    }
}