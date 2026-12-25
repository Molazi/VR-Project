using System.Collections.Generic;
using UnityEngine;

public class WaterBody
{
    public float volume;
    public Vector2Int seed;
    public RectInt bounds;
    public int W;
    public int H;
    public float[] heights;
    public byte[] visit;
    public byte[] wet;
    public byte[] meshWet;
    public int[] queue;
    public List<int> wetList = new();
    public float targetLevel;
    public float displayLevel;
    public float builtLevel = float.NegativeInfinity;
    public float spillLevel = float.PositiveInfinity;
    public float capVolume = float.PositiveInfinity;
    public bool spillIsSaddle;
    public bool spillDirty = true;
    public bool dirty;
    public bool terrainChanged;
    public bool meshDirty = true;
    public bool asleep;
    public bool hasWet;
    public bool solved;
    public float lastRebuildTime = -1f;
    public GameObject go;
    public MeshFilter mf;
    public MeshRenderer mr;
    public Mesh mesh;
    public List<Vector3> verts = new(4096);
    public List<Vector3> normals = new(4096);
    public List<int> tris = new(8192);
    public Dictionary<long, int> vertMap = new(4096);

    public bool Contains(Vector2Int node) =>
        node.x >= bounds.x && node.x < bounds.xMax && node.y >= bounds.y && node.y < bounds.yMax;

    public int LocalIndex(Vector2Int node) => (node.y - bounds.y) * W + (node.x - bounds.x);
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

    private const float LevelEps = 0.0015f;
    private const float CapEps = 0.015f;
    private const float SpillTolerance = 0.02f;
    private const int InitialRadiusNodes = 32;
    private const int BoundsMargin = 8;

    private Terrain _terrain;
    private TerrainData _terrainData;
    private Material _material;
    private ActionHistory _history;
    private int _resolution;
    private float _stepX;
    private float _stepZ;
    private float _cellArea;
    private Vector3 _terrainPosition;
    private readonly List<WaterBody> _bodies = new();
    private float _nextSimTime;
    private WaterBody _lastTouched;
    private bool _isSessionActive;
    private WaterSnapshot _sessionBefore;

    public int BodyCount => _bodies.Count;

    public float TotalVolume
    {
        get
        {
            float total = 0f;

            for (int i = 0; i < _bodies.Count; i++)
            {
                total += _bodies[i].volume;
            }

            return total;
        }
    }

    public void Initialize(Terrain terrain, Material material, ActionHistory history)
    {
        _terrain = terrain;
        _terrainData = terrain.terrainData;
        _material = material;
        _history = history;
        _resolution = _terrainData.heightmapResolution;
        _stepX = _terrainData.size.x / (_resolution - 1);
        _stepZ = _terrainData.size.z / (_resolution - 1);
        _cellArea = _stepX * _stepZ;
        _terrainPosition = _terrain.transform.position;
    }

    private void OnDestroy()
    {
        DestroyAllBodies();
    }

    // --- Публичный API ---

    public bool Pour(Vector3 worldPos, float volume)
    {
        if (_terrain == null || volume <= 0f) return false;
        if (TotalVolume + volume > totalVolumeBudget) return false;

        Vector2Int node = WorldToNode(worldPos);
        WaterBody body = FindBodyAt(node);
        bool isFromWet = body != null;

        if (body == null) body = FindNearestBody(node, pourAttachRadiusMeters);

        if (body != null && IsFull(body))
        {
            if (isFromWet) return false;
            body = null;
        }

        if (body == null)
        {
            if (_bodies.Count >= maxBodies) return false;
            body = CreateBody(node, InitialRadiusNodes);
        }

        if (IsFull(body)) return false;

        if (body.capVolume < float.PositiveInfinity)
        {
            volume = Mathf.Min(volume, Mathf.Max(0f, body.capVolume - body.volume));
        }

        if (volume <= 0f) return false;

        body.volume += volume;
        body.dirty = true;
        body.asleep = false;
        _lastTouched = body;

        return true;
    }

    private bool IsFull(WaterBody body) =>
        body.solved && body.capVolume < float.PositiveInfinity &&
        body.volume >= body.capVolume - 1e-3f;

    public void NotifyTerrainChanged(RectInt changedBounds)
    {
        if (_terrain == null || changedBounds.width <= 0 || changedBounds.height <= 0) return;

        for (int i = 0; i < _bodies.Count; i++)
        {
            WaterBody body = _bodies[i];

            if (body.bounds.xMax < changedBounds.x || changedBounds.xMax < body.bounds.x ||
                body.bounds.yMax < changedBounds.y || changedBounds.yMax < body.bounds.y)
            {
                continue;
            }

            RefreshHeights(body, changedBounds);
            body.dirty = true;
            body.terrainChanged = true;
            body.asleep = false;
            body.spillDirty = true;
        }
    }

    public void FlushPending() => ProcessDirty();

    public WaterSnapshot CaptureSnapshot()
    {
        ProcessDirty();

        var snapshot = new WaterSnapshot();

        for (int i = 0; i < _bodies.Count; i++)
        {
            if (_bodies[i].volume > 1e-4f)
            {
                snapshot.seeds.Add(_bodies[i].seed);
                snapshot.volumes.Add(_bodies[i].volume);
            }
        }

        return snapshot;
    }

    public void RestoreSnapshot(WaterSnapshot snapshot)
    {
        DestroyAllBodies();

        if (snapshot != null)
        {
            for (int i = 0; i < snapshot.seeds.Count; i++)
            {
                WaterBody body = CreateBody(snapshot.seeds[i], InitialRadiusNodes);
                body.volume = snapshot.volumes[i];
                body.dirty = true;
            }
        }

        ProcessDirty();

        for (int i = 0; i < _bodies.Count; i++)
        {
            WaterBody body = _bodies[i];
            body.displayLevel = body.targetLevel;
            float level = Mathf.Max(body.targetLevel, HeightAt(body, body.seed) + 0.003f);
            WaterMeshBuilder.Build(body, level, _terrainPosition, _stepX, _stepZ);
            body.builtLevel = level;
            body.meshDirty = false;
            body.lastRebuildTime = Time.time;
            body.go.transform.localPosition = Vector3.zero;
            body.go.SetActive(body.mesh.vertexCount > 0);
            body.asleep = true;
        }

        _lastTouched = _bodies.Count > 0 ? _bodies[_bodies.Count - 1] : null;
    }

    public void BeginSession()
    {
        if (_isSessionActive) return;
        _sessionBefore = CaptureSnapshot();
        _isSessionActive = true;
    }

    public void EndSession()
    {
        if (!_isSessionActive) return;
        _isSessionActive = false;
        WaterSnapshot after = CaptureSnapshot();

        if (!SnapshotsEqual(_sessionBefore, after))
        {
            _history?.Add(new WaterAction(this, _sessionBefore, after));
        }

        _sessionBefore = null;
    }

    public void ClearAll()
    {
        if (_bodies.Count == 0) return;
        WaterSnapshot before = CaptureSnapshot();
        DestroyAllBodies();
        _history?.Add(new WaterAction(this, before, CaptureSnapshot()));
    }

    public void RemoveLast()
    {
        if (_bodies.Count == 0) return;
        WaterBody body = _lastTouched != null && _bodies.Contains(_lastTouched)
            ? _lastTouched : _bodies[_bodies.Count - 1];
        WaterSnapshot before = CaptureSnapshot();
        RemoveBody(body);
        _history?.Add(new WaterAction(this, before, CaptureSnapshot()));
    }

    public void ClearAllImmediate()
    {
        DestroyAllBodies();
        _isSessionActive = false;
        _sessionBefore = null;
    }

    // --- Обновление кадра ---

    private void Update()
    {
        if (_terrain == null) return;
        bool isImmediate = false;

        for (int i = 0; i < _bodies.Count; i++)
        {
            if (!_bodies[i].solved)
            {
                isImmediate = true;
                break;
            }
        }

        if (isImmediate || Time.time >= _nextSimTime)
        {
            _nextSimTime = Time.time + simulationInterval;
            ProcessDirty();
        }

        int rebuilds = 0;
        float lerpFactor = 1f - Mathf.Exp(-levelLerpSpeed * Time.deltaTime);

        for (int i = 0; i < _bodies.Count; i++)
        {
            WaterBody body = _bodies[i];

            if (body.asleep) continue;

            if (!body.solved)
            {
                body.go.SetActive(false);
                continue;
            }

            if (Mathf.Abs(body.displayLevel - body.targetLevel) > 0.0005f)
            {
                body.displayLevel = Mathf.Lerp(body.displayLevel, body.targetLevel, lerpFactor);
            }
            else
            {
                body.displayLevel = body.targetLevel;
            }

            bool needsRebuild = body.meshDirty
                || body.builtLevel < body.displayLevel - 0.0001f
                || Mathf.Abs(body.builtLevel - body.targetLevel) > 0.004f;
            float cooldown = body == _lastTouched ? meshRebuildInterval * 0.35f : meshRebuildInterval;

            if (needsRebuild && rebuilds < maxMeshRebuildsPerFrame &&
                Time.time - body.lastRebuildTime >= cooldown)
            {
                float buildLevel = Mathf.Max(Mathf.Max(body.displayLevel, body.targetLevel),
                    HeightAt(body, body.seed) + 0.003f);
                WaterMeshBuilder.Build(body, buildLevel, _terrainPosition, _stepX, _stepZ);
                body.builtLevel = buildLevel;
                body.meshDirty = false;
                body.lastRebuildTime = Time.time;
                rebuilds++;
            }

            if (body.builtLevel > -1e30f)
            {
                float offset = Mathf.Min(0f, body.displayLevel - body.builtLevel);
                body.go.transform.localPosition = new Vector3(0f, offset, 0f);
                body.go.SetActive(body.mesh.vertexCount > 0 || body.volume > 1e-4f);
            }
            else
            {
                body.go.SetActive(false);
            }

            if (!body.dirty && !body.meshDirty && body.displayLevel == body.targetLevel &&
                Mathf.Abs(body.builtLevel - body.targetLevel) < 0.0005f)
            {
                body.asleep = true;
            }
        }
    }

    // --- Симуляция ---

    private void ProcessDirty()
    {
        int guard = 0;
        bool hasDirty = true;

        while (hasDirty && guard++ < 64)
        {
            hasDirty = false;

            for (int i = _bodies.Count - 1; i >= 0; i--)
            {
                WaterBody body = _bodies[i];

                if (!body.dirty) continue;

                hasDirty = true;
                Recompute(body);
            }
        }
    }

    private void Recompute(WaterBody body)
    {
        body.dirty = false;
        body.asleep = false;

        if (body.volume <= 1e-4f)
        {
            RemoveBody(body);

            return;
        }

        if (body.hasWet && body.wetList.Count > 0)
        {
            float bestHeight = float.PositiveInfinity;
            int bestIndex = body.wetList[0];

            for (int i = 0; i < body.wetList.Count; i++)
            {
                int index = body.wetList[i];

                if (body.heights[index] < bestHeight)
                {
                    bestHeight = body.heights[index];
                    bestIndex = index;
                }
            }

            body.seed = new Vector2Int(body.bounds.x + bestIndex % body.W, body.bounds.y + bestIndex / body.W);
        }
        else
        {
            DescendSeed(body);
        }

        if (body.terrainChanged && body.hasWet && TrySplit(body)) return;

        body.terrainChanged = false;

        for (int attempt = 0; attempt < 6; attempt++)
        {
            if (body.spillDirty)
            {
                body.spillDirty = false;

                // Истинная кромка: расширяем окно, пока уровень выхода растёт
                float escapeLevel = FindEscapeLevel(body);

                while (CanGrow(body))
                {
                    Grow(body);
                    body.spillDirty = false;
                    float nextEscapeLevel = FindEscapeLevel(body);

                    if (nextEscapeLevel <= escapeLevel + SpillTolerance)
                    {
                        escapeLevel = nextEscapeLevel;
                        break;
                    }

                    escapeLevel = nextEscapeLevel;
                }

                body.spillLevel = escapeLevel;
                body.spillIsSaddle = escapeLevel < float.PositiveInfinity;

                // Поджимаем окно под бассейн, СОХРАНЯЯ найденный предел
                if (body.spillIsSaddle)
                {
                    EvalVolume(body, escapeLevel - CapEps, false, out _);
                    int minX = int.MaxValue;
                    int maxX = int.MinValue;
                    int minZ = int.MaxValue;
                    int maxZ = int.MinValue;

                    for (int i = 0; i < body.visit.Length; i++)
                    {
                        if (body.visit[i] == 0) continue;

                        int x = i % body.W;
                        int z = i / body.W;

                        if (x < minX) minX = x;
                        if (x > maxX) maxX = x;
                        if (z < minZ) minZ = z;
                        if (z > maxZ) maxZ = z;
                    }

                    if (maxX >= minX && maxZ >= minZ)
                    {
                        int seedX = body.seed.x - body.bounds.x;
                        int seedZ = body.seed.y - body.bounds.y;
                        int needRadius = Mathf.Max(
                            Mathf.Max(seedX - minX, maxX - seedX),
                            Mathf.Max(seedZ - minZ, maxZ - seedZ)) + BoundsMargin;

                        if (needRadius * 2 + 1 < Mathf.Min(body.W, body.H) * 0.8f)
                        {
                            SetBounds(body, body.seed, needRadius);
                            body.spillDirty = false;
                            body.spillLevel = escapeLevel;
                            body.spillIsSaddle = true;
                        }
                    }
                }
            }

            if (body.spillIsSaddle)
            {
                body.capVolume = EvalVolume(body, body.spillLevel - CapEps, false, out _);

                if (body.volume > body.capVolume) body.volume = body.capVolume;
            }
            else
            {
                body.capVolume = float.PositiveInfinity;
            }

            float low = HeightAt(body, body.seed);
            float maxHeight = low;

            for (int i = 0; i < body.heights.Length; i++)
            {
                if (body.heights[i] > maxHeight) maxHeight = body.heights[i];
            }

            float high = maxHeight + 0.01f;
            bool isEdgeTouch;
            float volumeHigh = EvalVolume(body, high, false, out isEdgeTouch);

            if (volumeHigh < body.volume)
            {
                if (CanGrow(body))
                {
                    Grow(body);
                    continue;
                }

                float level = high + (body.volume - volumeHigh) / (body.W * body.H * _cellArea);
                EvalVolume(body, level, true, out isEdgeTouch);
                FinishRecompute(body, level);

                return;
            }

            for (int iteration = 0; iteration < 24 && high - low > LevelEps; iteration++)
            {
                float mid = (low + high) * 0.5f;

                if (EvalVolume(body, mid, false, out isEdgeTouch) < body.volume)
                {
                    low = mid;
                }
                else
                {
                    high = mid;
                }
            }

            float solvedLevel = high;
            EvalVolume(body, solvedLevel, true, out isEdgeTouch);

            if (isEdgeTouch && CanGrow(body))
            {
                Grow(body);
                continue;
            }

            FinishRecompute(body, solvedLevel);

            return;
        }
    }

    // Уровень, на котором вода от seed впервые доходит до края окна
    private float FindEscapeLevel(WaterBody body)
    {
        float low = HeightAt(body, body.seed);
        float high = low;

        for (int i = 0; i < body.heights.Length; i++)
        {
            if (body.heights[i] > high) high = body.heights[i];
        }

        high += 0.01f;
        EvalVolume(body, high, false, out bool isEdgeTouch);

        if (!isEdgeTouch) return float.PositiveInfinity;

        for (int iteration = 0; iteration < 22 && high - low > 0.002f; iteration++)
        {
            float mid = (low + high) * 0.5f;
            EvalVolume(body, mid, false, out isEdgeTouch);

            if (isEdgeTouch)
            {
                high = mid;
            }
            else
            {
                low = mid;
            }
        }

        return high;
    }

    private void FinishRecompute(WaterBody body, float level)
    {
        body.targetLevel = level;
        body.hasWet = body.wetList.Count > 0;
        body.meshDirty = true;

        if (!body.solved)
        {
            body.displayLevel = level;
            body.solved = true;
        }

        MergePass(body);
    }

    // Жадный спуск по склону: seed остаётся в СВОЕЙ впадине
    private void DescendSeed(WaterBody body)
    {
        int width = body.W;
        int height = body.H;
        int index = body.LocalIndex(body.seed);

        for (int guard = 0; guard < 8192; guard++)
        {
            int x = index % width;
            int z = index / width;
            int best = index;
            float bestHeight = body.heights[index];

            if (x > 0 && body.heights[index - 1] < bestHeight)
            {
                best = index - 1;
                bestHeight = body.heights[index - 1];
            }

            if (x < width - 1 && body.heights[index + 1] < bestHeight)
            {
                best = index + 1;
                bestHeight = body.heights[index + 1];
            }

            if (z > 0 && body.heights[index - width] < bestHeight)
            {
                best = index - width;
                bestHeight = body.heights[index - width];
            }

            if (z < height - 1 && body.heights[index + width] < bestHeight)
            {
                best = index + width;
                bestHeight = body.heights[index + width];
            }

            if (best == index) break;

            index = best;
        }

        body.seed = new Vector2Int(body.bounds.x + index % width, body.bounds.y + index / width);
    }

    private float EvalVolume(WaterBody body, float level, bool writeMask, out bool edgeTouch)
    {
        edgeTouch = false;
        byte[] visitMask = writeMask ? body.wet : body.visit;
        System.Array.Clear(visitMask, 0, visitMask.Length);

        if (writeMask) body.wetList.Clear();

        int seedIndex = body.LocalIndex(body.seed);

        if (body.heights[seedIndex] >= level) return 0f;

        int head = 0;
        int tail = 0;
        body.queue[tail++] = seedIndex;
        visitMask[seedIndex] = 1;
        float volume = 0f;
        int width = body.W;
        int height = body.H;

        while (head < tail)
        {
            int index = body.queue[head++];
            int x = index % width;
            int z = index / width;
            volume += (level - body.heights[index]) * _cellArea;

            if (writeMask) body.wetList.Add(index);

            if (x == 0 || x == width - 1 || z == 0 || z == height - 1) edgeTouch = true;

            if (x > 0)
            {
                int neighbor = index - 1;

                if (visitMask[neighbor] == 0 && body.heights[neighbor] < level)
                {
                    visitMask[neighbor] = 1;
                    body.queue[tail++] = neighbor;
                }
            }

            if (x < width - 1)
            {
                int neighbor = index + 1;

                if (visitMask[neighbor] == 0 && body.heights[neighbor] < level)
                {
                    visitMask[neighbor] = 1;
                    body.queue[tail++] = neighbor;
                }
            }

            if (z > 0)
            {
                int neighbor = index - width;

                if (visitMask[neighbor] == 0 && body.heights[neighbor] < level)
                {
                    visitMask[neighbor] = 1;
                    body.queue[tail++] = neighbor;
                }
            }

            if (z < height - 1)
            {
                int neighbor = index + width;

                if (visitMask[neighbor] == 0 && body.heights[neighbor] < level)
                {
                    visitMask[neighbor] = 1;
                    body.queue[tail++] = neighbor;
                }
            }
        }

        return volume;
    }

    private int TouchCount(WaterBody body, WaterBody other, int need = 3)
    {
        int count = 0;

        for (int i = 0; i < body.wetList.Count; i++)
        {
            int index = body.wetList[i];
            int globalX = body.bounds.x + index % body.W;
            int globalZ = body.bounds.y + index / body.W;

            for (int dz = -1; dz <= 1; dz++)
            {
                for (int dx = -1; dx <= 1; dx++)
                {
                    if (dx != 0 && dz != 0) continue;

                    var node = new Vector2Int(globalX + dx, globalZ + dz);

                    if (!other.Contains(node)) continue;

                    if (other.wet[other.LocalIndex(node)] != 0)
                    {
                        count++;

                        if (count >= need) return count;
                    }
                }
            }
        }

        return count;
    }

    private bool TrySplit(WaterBody body)
    {
        float oldLevel = body.targetLevel;
        var components = new List<List<int>>();
        System.Array.Clear(body.visit, 0, body.visit.Length);

        for (int i = 0; i < body.wetList.Count; i++)
        {
            int index = body.wetList[i];

            if (body.visit[index] != 0 || body.heights[index] >= oldLevel) continue;

            var component = new List<int>();
            int head = 0;
            int tail = 0;
            body.queue[tail++] = index;
            body.visit[index] = 1;

            while (head < tail)
            {
                int current = body.queue[head++];
                component.Add(current);
                int x = current % body.W;
                int z = current / body.W;

                if (x > 0)
                {
                    int neighbor = current - 1;

                    if (body.visit[neighbor] == 0 && body.wet[neighbor] != 0 && body.heights[neighbor] < oldLevel)
                    {
                        body.visit[neighbor] = 1;
                        body.queue[tail++] = neighbor;
                    }
                }

                if (x < body.W - 1)
                {
                    int neighbor = current + 1;

                    if (body.visit[neighbor] == 0 && body.wet[neighbor] != 0 && body.heights[neighbor] < oldLevel)
                    {
                        body.visit[neighbor] = 1;
                        body.queue[tail++] = neighbor;
                    }
                }

                if (z > 0)
                {
                    int neighbor = current - body.W;

                    if (body.visit[neighbor] == 0 && body.wet[neighbor] != 0 && body.heights[neighbor] < oldLevel)
                    {
                        body.visit[neighbor] = 1;
                        body.queue[tail++] = neighbor;
                    }
                }

                if (z < body.H - 1)
                {
                    int neighbor = current + body.W;

                    if (body.visit[neighbor] == 0 && body.wet[neighbor] != 0 && body.heights[neighbor] < oldLevel)
                    {
                        body.visit[neighbor] = 1;
                        body.queue[tail++] = neighbor;
                    }
                }
            }

            components.Add(component);
        }

        if (components.Count <= 1) return false;

        float totalCap = 0f;
        var caps = new float[components.Count];

        for (int componentIndex = 0; componentIndex < components.Count; componentIndex++)
        {
            for (int i = 0; i < components[componentIndex].Count; i++)
            {
                caps[componentIndex] += (oldLevel - body.heights[components[componentIndex][i]]) * _cellArea;
            }

            totalCap += caps[componentIndex];
        }

        if (totalCap <= 1e-6f) return false;

        for (int componentIndex = 0; componentIndex < components.Count; componentIndex++)
        {
            float share = body.volume * caps[componentIndex] / totalCap;

            if (share <= 1e-4f) continue;

            float bestHeight = float.PositiveInfinity;
            int bestIndex = components[componentIndex][0];
            int minX = int.MaxValue;
            int maxX = int.MinValue;
            int minZ = int.MaxValue;
            int maxZ = int.MinValue;

            for (int i = 0; i < components[componentIndex].Count; i++)
            {
                int index = components[componentIndex][i];
                int x = index % body.W;
                int z = index / body.W;

                if (body.heights[index] < bestHeight)
                {
                    bestHeight = body.heights[index];
                    bestIndex = index;
                }

                if (x < minX) minX = x;
                if (x > maxX) maxX = x;
                if (z < minZ) minZ = z;
                if (z > maxZ) maxZ = z;
            }

            var seed = new Vector2Int(body.bounds.x + bestIndex % body.W, body.bounds.y + bestIndex / body.W);
            WaterBody newBody = CreateBody(seed, InitialRadiusNodes);
            int radius = Mathf.Max(maxX - minX, maxZ - minZ) / 2 + BoundsMargin;
            SetBounds(newBody, seed, radius);
            newBody.volume = share;
            newBody.displayLevel = oldLevel;
            newBody.dirty = true;
        }

        RemoveBody(body);

        return true;
    }

    private void MergePass(WaterBody body)
    {
        if (!body.hasWet) return;

        for (int i = _bodies.Count - 1; i >= 0; i--)
        {
            WaterBody other = _bodies[i];

            if (other == body || !other.hasWet) continue;

            if (body.bounds.xMax + 1 < other.bounds.x || other.bounds.xMax + 1 < body.bounds.x ||
                body.bounds.yMax + 1 < other.bounds.y || other.bounds.yMax + 1 < body.bounds.y)
            {
                continue;
            }

            if (TouchCount(body, other) < 3) continue;

            RectInt union = new RectInt(
                Mathf.Min(body.bounds.x, other.bounds.x),
                Mathf.Min(body.bounds.y, other.bounds.y),
                Mathf.Max(body.bounds.xMax, other.bounds.xMax) - Mathf.Min(body.bounds.x, other.bounds.x),
                Mathf.Max(body.bounds.yMax, other.bounds.yMax) - Mathf.Min(body.bounds.y, other.bounds.y));
            float maxDisplay = Mathf.Max(body.displayLevel, other.displayLevel);
            body.volume += other.volume;

            if (HeightAt(other, other.seed) < HeightAt(body, body.seed)) body.seed = other.seed;

            RemoveBody(other);
            SetBoundsRect(body, union);
            body.displayLevel = maxDisplay;
            body.capVolume = float.PositiveInfinity;
            body.dirty = true;
            body.terrainChanged = false;
            _lastTouched = body;

            return;
        }
    }

    // --- Инфраструктура ---

    private Vector2Int WorldToNode(Vector3 worldPos)
    {
        int x = Mathf.Clamp(Mathf.RoundToInt((worldPos.x - _terrainPosition.x) / _stepX), 0, _resolution - 1);
        int z = Mathf.Clamp(Mathf.RoundToInt((worldPos.z - _terrainPosition.z) / _stepZ), 0, _resolution - 1);

        return new Vector2Int(x, z);
    }

    private WaterBody FindBodyAt(Vector2Int node)
    {
        for (int i = _bodies.Count - 1; i >= 0; i--)
        {
            WaterBody body = _bodies[i];

            if (!body.hasWet)
            {
                if (body.seed == node) return body;
                continue;
            }

            for (int dz = -2; dz <= 2; dz++)
            {
                for (int dx = -2; dx <= 2; dx++)
                {
                    var candidate = new Vector2Int(node.x + dx, node.y + dz);

                    if (body.Contains(candidate) && body.wet[body.LocalIndex(candidate)] != 0) return body;
                }
            }
        }

        return null;
    }

    private WaterBody FindNearestBody(Vector2Int node, float radiusMeters)
    {
        WaterBody best = null;
        float bestDistance = float.PositiveInfinity;
        int marginNodes = Mathf.CeilToInt(radiusMeters / Mathf.Min(_stepX, _stepZ));

        for (int i = 0; i < _bodies.Count; i++)
        {
            WaterBody body = _bodies[i];

            if (node.x < body.bounds.x - marginNodes || node.x >= body.bounds.xMax + marginNodes ||
                node.y < body.bounds.y - marginNodes || node.y >= body.bounds.yMax + marginNodes)
            {
                continue;
            }

            if (!ConnectsToBody(body, node)) continue;

            float dx = (body.seed.x - node.x) * _stepX;
            float dz = (body.seed.y - node.y) * _stepZ;
            float distance = dx * dx + dz * dz;

            if (distance < bestDistance)
            {
                bestDistance = distance;
                best = body;
            }
        }

        return best;
    }

    private bool ConnectsToBody(WaterBody body, Vector2Int node)
    {
        if (!body.Contains(node)) return false;
        int nodeIndex = body.LocalIndex(node);
        float level = Mathf.Max(body.targetLevel, body.heights[nodeIndex]) + 0.02f;
        System.Array.Clear(body.visit, 0, body.visit.Length);
        int head = 0;
        int tail = 0;
        body.queue[tail++] = nodeIndex;
        body.visit[nodeIndex] = 1;
        int width = body.W;
        int height = body.H;

        while (head < tail)
        {
            int index = body.queue[head++];

            if (body.wet[index] != 0) return true;

            int x = index % width;
            int z = index / width;

            if (x > 0)
            {
                int neighbor = index - 1;

                if (body.visit[neighbor] == 0 && body.heights[neighbor] < level)
                {
                    body.visit[neighbor] = 1;
                    body.queue[tail++] = neighbor;
                }
            }

            if (x < width - 1)
            {
                int neighbor = index + 1;

                if (body.visit[neighbor] == 0 && body.heights[neighbor] < level)
                {
                    body.visit[neighbor] = 1;
                    body.queue[tail++] = neighbor;
                }
            }

            if (z > 0)
            {
                int neighbor = index - width;

                if (body.visit[neighbor] == 0 && body.heights[neighbor] < level)
                {
                    body.visit[neighbor] = 1;
                    body.queue[tail++] = neighbor;
                }
            }

            if (z < height - 1)
            {
                int neighbor = index + width;

                if (body.visit[neighbor] == 0 && body.heights[neighbor] < level)
                {
                    body.visit[neighbor] = 1;
                    body.queue[tail++] = neighbor;
                }
            }
        }

        return false;
    }

    private WaterBody CreateBody(Vector2Int seed, int radius)
    {
        var body = new WaterBody { seed = seed };
        SetBounds(body, seed, radius);
        body.go = new GameObject("WaterBody");
        body.go.transform.SetParent(_terrain.transform, false);
        body.go.transform.localPosition = Vector3.zero;
        body.mf = body.go.AddComponent<MeshFilter>();
        body.mr = body.go.AddComponent<MeshRenderer>();
        body.mr.sharedMaterial = _material;
        body.mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        body.mr.receiveShadows = false;
        body.mesh = new Mesh { name = "Water", indexFormat = UnityEngine.Rendering.IndexFormat.UInt32 };
        body.mesh.MarkDynamic();
        body.mf.sharedMesh = body.mesh;
        body.targetLevel = body.displayLevel = HeightAt(body, seed);
        body.go.SetActive(false);
        _bodies.Add(body);

        return body;
    }

    private void SetBounds(WaterBody body, Vector2Int seed, int radius)
    {
        int maxRadius = Mathf.CeilToInt(maxBodyRadiusMeters / Mathf.Min(_stepX, _stepZ));
        radius = Mathf.Clamp(radius, 4, maxRadius);
        int xMin = Mathf.Max(0, seed.x - radius);
        int xMax = Mathf.Min(_resolution - 1, seed.x + radius);
        int zMin = Mathf.Max(0, seed.y - radius);
        int zMax = Mathf.Min(_resolution - 1, seed.y + radius);
        SetBoundsRect(body, new RectInt(xMin, zMin, xMax - xMin + 1, zMax - zMin + 1));
    }

    private void SetBoundsRect(WaterBody body, RectInt rect)
    {
        int maxWidth = Mathf.CeilToInt(maxBodyRadiusMeters / Mathf.Min(_stepX, _stepZ)) * 2 + 1;
        int xMin = Mathf.Max(0, rect.x);
        int zMin = Mathf.Max(0, rect.y);
        int xMax = Mathf.Min(_resolution - 1, rect.xMax - 1);
        int zMax = Mathf.Min(_resolution - 1, rect.yMax - 1);

        if (xMax - xMin + 1 > maxWidth)
        {
            xMin = Mathf.Clamp(body.seed.x - maxWidth / 2, 0, Mathf.Max(0, _resolution - maxWidth));
            xMax = Mathf.Min(_resolution - 1, xMin + maxWidth - 1);
        }

        if (zMax - zMin + 1 > maxWidth)
        {
            zMin = Mathf.Clamp(body.seed.y - maxWidth / 2, 0, Mathf.Max(0, _resolution - maxWidth));
            zMax = Mathf.Min(_resolution - 1, zMin + maxWidth - 1);
        }

        body.bounds = new RectInt(xMin, zMin, xMax - xMin + 1, zMax - zMin + 1);
        body.W = body.bounds.width;
        body.H = body.bounds.height;
        int nodeCount = body.W * body.H;
        body.heights = new float[nodeCount];
        body.visit = new byte[nodeCount];
        body.wet = new byte[nodeCount];
        body.meshWet = new byte[nodeCount];
        body.queue = new int[nodeCount];
        body.hasWet = false;
        body.wetList.Clear();
        body.spillDirty = true;
        CacheHeights(body);
    }

    private void CacheHeights(WaterBody body)
    {
        float[,] heights = _terrainData.GetHeights(body.bounds.x, body.bounds.y, body.W, body.H);
        float sizeY = _terrainData.size.y;
        float offsetY = _terrainPosition.y;

        for (int z = 0; z < body.H; z++)
        {
            for (int x = 0; x < body.W; x++)
            {
                body.heights[z * body.W + x] = heights[z, x] * sizeY + offsetY;
            }
        }
    }

    private void RefreshHeights(WaterBody body, RectInt changedBounds)
    {
        int xMin = Mathf.Max(body.bounds.x, changedBounds.x);
        int xMax = Mathf.Min(body.bounds.xMax, changedBounds.xMax);
        int zMin = Mathf.Max(body.bounds.y, changedBounds.y);
        int zMax = Mathf.Min(body.bounds.yMax, changedBounds.yMax);

        if (xMax <= xMin || zMax <= zMin) return;

        float[,] heights = _terrainData.GetHeights(xMin, zMin, xMax - xMin, zMax - zMin);
        float sizeY = _terrainData.size.y;
        float offsetY = _terrainPosition.y;

        for (int z = zMin; z < zMax; z++)
        {
            for (int x = xMin; x < xMax; x++)
            {
                body.heights[(z - body.bounds.y) * body.W + (x - body.bounds.x)] =
                    heights[z - zMin, x - xMin] * sizeY + offsetY;
            }
        }
    }

    private float HeightAt(WaterBody body, Vector2Int node) => body.heights[body.LocalIndex(node)];

    private bool CanGrow(WaterBody body)
    {
        int maxRadius = Mathf.CeilToInt(maxBodyRadiusMeters / Mathf.Min(_stepX, _stepZ));

        if (Mathf.Max(body.bounds.width, body.bounds.height) / 2 >= maxRadius) return false;

        if (body.bounds.x == 0 && body.bounds.y == 0 &&
            body.bounds.xMax == _resolution && body.bounds.yMax == _resolution)
        {
            return false;
        }

        return true;
    }

    private void Grow(WaterBody body) => SetBounds(body, body.seed, Mathf.Max(body.bounds.width, body.bounds.height));

    private void RemoveBody(WaterBody body)
    {
        _bodies.Remove(body);

        if (_lastTouched == body) _lastTouched = null;
        if (body.mesh) Destroy(body.mesh);
        if (body.go) Destroy(body.go);
    }

    private void DestroyAllBodies()
    {
        for (int i = _bodies.Count - 1; i >= 0; i--)
        {
            RemoveBody(_bodies[i]);
        }

        _lastTouched = null;
    }

    private static bool SnapshotsEqual(WaterSnapshot first, WaterSnapshot second)
    {
        if (first == null || second == null) return first == second;
        if (first.seeds.Count != second.seeds.Count) return false;

        for (int i = 0; i < first.seeds.Count; i++)
        {
            bool isFound = false;

            for (int j = 0; j < second.seeds.Count; j++)
            {
                if (second.seeds[j] == first.seeds[i] && Mathf.Abs(second.volumes[j] - first.volumes[i]) < 1e-3f)
                {
                    isFound = true;
                    break;
                }
            }

            if (!isFound) return false;
        }

        return true;
    }
}