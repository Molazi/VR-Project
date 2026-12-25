using System.Collections.Generic;
using UnityEngine;

public static class WaterMeshBuilder
{
    private static readonly int[] _polygon = new int[8];

    public static void Build(WaterBody body, float level, Vector3 terrainPosition, float stepX, float stepZ)
    {
        // 1. Маска воды на уровне buildLevel (BFS от seed)
        System.Array.Clear(body.meshWet, 0, body.meshWet.Length);

        int seedIndex = body.LocalIndex(body.seed);
        int head = 0;
        int tail = 0;

        if (body.heights[seedIndex] < level)
        {
            body.queue[tail++] = seedIndex;
            body.meshWet[seedIndex] = 1;
        }

        while (head < tail)
        {
            int index = body.queue[head++];
            int x = index % body.W;
            int z = index / body.W;

            if (x > 0)
            {
                int neighbor = index - 1;

                if (body.meshWet[neighbor] == 0 && body.heights[neighbor] < level)
                {
                    body.meshWet[neighbor] = 1;
                    body.queue[tail++] = neighbor;
                }
            }

            if (x < body.W - 1)
            {
                int neighbor = index + 1;

                if (body.meshWet[neighbor] == 0 && body.heights[neighbor] < level)
                {
                    body.meshWet[neighbor] = 1;
                    body.queue[tail++] = neighbor;
                }
            }

            if (z > 0)
            {
                int neighbor = index - body.W;

                if (body.meshWet[neighbor] == 0 && body.heights[neighbor] < level)
                {
                    body.meshWet[neighbor] = 1;
                    body.queue[tail++] = neighbor;
                }
            }

            if (z < body.H - 1)
            {
                int neighbor = index + body.W;

                if (body.meshWet[neighbor] == 0 && body.heights[neighbor] < level)
                {
                    body.meshWet[neighbor] = 1;
                    body.queue[tail++] = neighbor;
                }
            }
        }

        body.verts.Clear();
        body.tris.Clear();
        body.normals.Clear();
        body.vertMap.Clear();

        float offsetY = level - terrainPosition.y;

        // 2. Marching squares по клеткам
        for (int z = 0; z < body.H - 1; z++)
        {
            for (int x = 0; x < body.W - 1; x++)
            {
                int corner0 = z * body.W + x;
                int corner1 = corner0 + 1;
                int corner3 = corner0 + body.W;
                int corner2 = corner3 + 1;
                bool isWet0 = body.meshWet[corner0] != 0;
                bool isWet1 = body.meshWet[corner1] != 0;
                bool isWet2 = body.meshWet[corner2] != 0;
                bool isWet3 = body.meshWet[corner3] != 0;
                int mask = (isWet0 ? 1 : 0) | (isWet1 ? 2 : 0) | (isWet2 ? 4 : 0) | (isWet3 ? 8 : 0);

                if (mask == 0) continue;

                if (mask == 15)
                {
                    int vertex0 = NodeVert(body, corner0, x, z, offsetY, stepX, stepZ);
                    int vertex1 = NodeVert(body, corner1, x + 1, z, offsetY, stepX, stepZ);
                    int vertex2 = NodeVert(body, corner2, x + 1, z + 1, offsetY, stepX, stepZ);
                    int vertex3 = NodeVert(body, corner3, x, z + 1, offsetY, stepX, stepZ);
                    body.tris.Add(vertex0);
                    body.tris.Add(vertex2);
                    body.tris.Add(vertex1);
                    body.tris.Add(vertex0);
                    body.tris.Add(vertex3);
                    body.tris.Add(vertex2);
                    continue;
                }

                float height0 = body.heights[corner0];
                float height1 = body.heights[corner1];
                float height2 = body.heights[corner2];
                float height3 = body.heights[corner3];
                int count = 0;

                // Обход c0 -> c1 -> c2 -> c3, вставляем мокрые углы и точки пересечения рёбер
                if (isWet0)
                {
                    _polygon[count++] = NodeVert(body, corner0, x, z, offsetY, stepX, stepZ);
                }

                if (isWet0 != isWet1)
                {
                    _polygon[count++] = EdgeVert(body, corner0 * 3L + 1,
                        x + (level - height0) / (height1 - height0), z, offsetY, stepX, stepZ);
                }

                if (isWet1)
                {
                    _polygon[count++] = NodeVert(body, corner1, x + 1, z, offsetY, stepX, stepZ);
                }

                if (isWet1 != isWet2)
                {
                    _polygon[count++] = EdgeVert(body, corner1 * 3L + 2,
                        x + 1, z + (level - height1) / (height2 - height1), offsetY, stepX, stepZ);
                }

                if (isWet2)
                {
                    _polygon[count++] = NodeVert(body, corner2, x + 1, z + 1, offsetY, stepX, stepZ);
                }

                if (isWet2 != isWet3)
                {
                    _polygon[count++] = EdgeVert(body, corner3 * 3L + 1,
                        x + (level - height3) / (height2 - height3), z + 1, offsetY, stepX, stepZ);
                }

                if (isWet3)
                {
                    _polygon[count++] = NodeVert(body, corner3, x, z + 1, offsetY, stepX, stepZ);
                }

                if (isWet3 != isWet0)
                {
                    _polygon[count++] = EdgeVert(body, corner0 * 3L + 2,
                        x, z + (level - height0) / (height3 - height0), offsetY, stepX, stepZ);
                }

                // Веер с обратной намоткой -> нормаль +Y
                for (int i = 1; i < count - 1; i++)
                {
                    body.tris.Add(_polygon[0]);
                    body.tris.Add(_polygon[i + 1]);
                    body.tris.Add(_polygon[i]);
                }
            }
        }

        body.mesh.Clear();
        body.mesh.indexFormat = UnityEngine.Rendering.IndexFormat.UInt32;

        if (body.verts.Count > 0)
        {
            body.mesh.SetVertices(body.verts);
            body.mesh.SetNormals(body.normals);
            body.mesh.SetTriangles(body.tris, 0);
        }

        body.mesh.RecalculateBounds();
    }

    private static int NodeVert(WaterBody body, int index, float gridX, float gridZ,
        float offsetY, float stepX, float stepZ)
    {
        long key = index * 3L;

        if (body.vertMap.TryGetValue(key, out int vertexIndex)) return vertexIndex;

        vertexIndex = body.verts.Count;
        body.vertMap[key] = vertexIndex;
        body.verts.Add(new Vector3((body.bounds.x + gridX) * stepX, offsetY, (body.bounds.y + gridZ) * stepZ));
        body.normals.Add(Vector3.up);

        return vertexIndex;
    }

    private static int EdgeVert(WaterBody body, long key, float gridX, float gridZ,
        float offsetY, float stepX, float stepZ)
    {
        if (body.vertMap.TryGetValue(key, out int vertexIndex)) return vertexIndex;

        vertexIndex = body.verts.Count;
        body.vertMap[key] = vertexIndex;
        body.verts.Add(new Vector3((body.bounds.x + gridX) * stepX, offsetY, (body.bounds.y + gridZ) * stepZ));
        body.normals.Add(Vector3.up);

        return vertexIndex;
    }
}