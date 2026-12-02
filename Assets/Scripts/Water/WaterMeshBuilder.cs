using System.Collections.Generic;
using UnityEngine;

public static class WaterMeshBuilder
{
    static readonly int[] poly = new int[8];

    public static void Build(WaterBody b, float level, Vector3 tPos, float stepX, float stepZ)
    {
        // 1. Маска воды на уровне buildLevel (BFS от seed)
        System.Array.Clear(b.meshWet, 0, b.meshWet.Length);
        int seedIdx = b.LocalIndex(b.seed);
        int head = 0, tail = 0;
        if (b.heights[seedIdx] < level) { b.queue[tail++] = seedIdx; b.meshWet[seedIdx] = 1; }
        while (head < tail)
        {
            int idx = b.queue[head++];
            int x = idx % b.W, z = idx / b.W;
            if (x > 0) { int n = idx - 1; if (b.meshWet[n] == 0 && b.heights[n] < level) { b.meshWet[n] = 1; b.queue[tail++] = n; } }
            if (x < b.W - 1) { int n = idx + 1; if (b.meshWet[n] == 0 && b.heights[n] < level) { b.meshWet[n] = 1; b.queue[tail++] = n; } }
            if (z > 0) { int n = idx - b.W; if (b.meshWet[n] == 0 && b.heights[n] < level) { b.meshWet[n] = 1; b.queue[tail++] = n; } }
            if (z < b.H - 1) { int n = idx + b.W; if (b.meshWet[n] == 0 && b.heights[n] < level) { b.meshWet[n] = 1; b.queue[tail++] = n; } }
        }

        b.verts.Clear(); b.tris.Clear(); b.normals.Clear(); b.vertMap.Clear();
        float oy = level - tPos.y;

        // 2. Marching squares по клеткам
        for (int z = 0; z < b.H - 1; z++)
        {
            for (int x = 0; x < b.W - 1; x++)
            {
                int i0 = z * b.W + x, i1 = i0 + 1, i3 = i0 + b.W, i2 = i3 + 1;
                bool w0 = b.meshWet[i0] != 0, w1 = b.meshWet[i1] != 0;
                bool w2 = b.meshWet[i2] != 0, w3 = b.meshWet[i3] != 0;
                int m = (w0 ? 1 : 0) | (w1 ? 2 : 0) | (w2 ? 4 : 0) | (w3 ? 8 : 0);
                if (m == 0) continue;

                if (m == 15)
                {
                    int a = NodeVert(b, i0, x, z, oy, stepX, stepZ);
                    int c = NodeVert(b, i1, x + 1, z, oy, stepX, stepZ);
                    int d = NodeVert(b, i2, x + 1, z + 1, oy, stepX, stepZ);
                    int e = NodeVert(b, i3, x, z + 1, oy, stepX, stepZ);
                    b.tris.Add(a); b.tris.Add(d); b.tris.Add(c);
                    b.tris.Add(a); b.tris.Add(e); b.tris.Add(d);
                    continue;
                }

                float h0 = b.heights[i0], h1 = b.heights[i1], h2 = b.heights[i2], h3 = b.heights[i3];
                int count = 0;
                // Обход c0 -> c1 -> c2 -> c3, вставляем мокрые углы и точки пересечения рёбер
                if (w0) poly[count++] = NodeVert(b, i0, x, z, oy, stepX, stepZ);
                if (w0 != w1) poly[count++] = EdgeVert(b, i0 * 3L + 1, x + (level - h0) / (h1 - h0), z, oy, stepX, stepZ);
                if (w1) poly[count++] = NodeVert(b, i1, x + 1, z, oy, stepX, stepZ);
                if (w1 != w2) poly[count++] = EdgeVert(b, i1 * 3L + 2, x + 1, z + (level - h1) / (h2 - h1), oy, stepX, stepZ);
                if (w2) poly[count++] = NodeVert(b, i2, x + 1, z + 1, oy, stepX, stepZ);
                if (w2 != w3) poly[count++] = EdgeVert(b, i3 * 3L + 1, x + (level - h3) / (h2 - h3), z + 1, oy, stepX, stepZ);
                if (w3) poly[count++] = NodeVert(b, i3, x, z + 1, oy, stepX, stepZ);
                if (w3 != w0) poly[count++] = EdgeVert(b, i0 * 3L + 2, x, z + (level - h0) / (h3 - h0), oy, stepX, stepZ);

                // Веер с обратной намоткой -> нормаль +Y
                for (int i = 1; i < count - 1; i++)
                {
                    b.tris.Add(poly[0]); b.tris.Add(poly[i + 1]); b.tris.Add(poly[i]);
                }
            }
        }

        b.mesh.Clear();
        b.mesh.indexFormat = UnityEngine.Rendering.IndexFormat.UInt32;
        if (b.verts.Count > 0)
        {
            b.mesh.SetVertices(b.verts);
            b.mesh.SetNormals(b.normals);
            b.mesh.SetTriangles(b.tris, 0);
        }
        b.mesh.RecalculateBounds();
    }

    static int NodeVert(WaterBody b, int idx, float gx, float gz, float oy, float sx, float sz)
    {
        long key = idx * 3L;
        if (b.vertMap.TryGetValue(key, out int vi)) return vi;
        vi = b.verts.Count;
        b.vertMap[key] = vi;
        b.verts.Add(new Vector3((b.bounds.x + gx) * sx, oy, (b.bounds.y + gz) * sz));
        b.normals.Add(Vector3.up);
        return vi;
    }

    static int EdgeVert(WaterBody b, long key, float gx, float gz, float oy, float sx, float sz)
    {
        if (b.vertMap.TryGetValue(key, out int vi)) return vi;
        vi = b.verts.Count;
        b.vertMap[key] = vi;
        b.verts.Add(new Vector3((b.bounds.x + gx) * sx, oy, (b.bounds.y + gz) * sz));
        b.normals.Add(Vector3.up);
        return vi;
    }
}