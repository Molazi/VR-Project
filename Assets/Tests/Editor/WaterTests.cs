using System;
using NUnit.Framework;
using UnityEngine;

public class WaterTests
{
    [Test]
    public void WaterState_ClonePreservesDataWithoutSharingMask()
    {
        Type type = Type.GetType("WaterState, Assembly-CSharp", true);
        bool[,] originalMask = { { true, false }, { false, true } };
        Vector3 center = new Vector3(3, 4, 5);
        object original = Activator.CreateInstance(type, center, 4f, originalMask, Vector3.zero, 1f, 2f);
        object clone = type.GetMethod("Clone").Invoke(original, null);
        var clonedMask = (bool[,])type.GetField("mask").GetValue(clone);
        originalMask[0, 0] = false;
        Assert.That(clonedMask[0, 0], Is.True);
        Assert.That(clonedMask[0, 1], Is.False);
        Assert.That(type.GetField("center").GetValue(clone), Is.EqualTo(center));
        Assert.That((float)type.GetField("cellSizeZ").GetValue(clone), Is.EqualTo(2f));
    }

    [Test]
    public void WaterGenerator_NullTerrainReturnsUnsuccessfulResult()
    {
        Type generator = Type.GetType("WaterGenerator, Assembly-CSharp", true);
        object result = generator.GetMethod("Generate").Invoke(null, new object[] { null, Vector3.zero, 1f, 3f });
        Assert.That((bool)result.GetType().GetField("success").GetValue(result), Is.False);
    }

    [Test]
    public void WaterMesh_NonemptyMaskCreatesMeshAndCollider()
    {
        Type type = Type.GetType("ProceduralWaterMesh, Assembly-CSharp", true);
        var water = new GameObject("Water test");
        Mesh mesh = null;
        try
        {
            Component component = water.AddComponent(type);
            type.GetMethod("BuildFromMask").Invoke(component, new object[] { new bool[,] { { true, true }, { true, true } }, Vector3.zero, 1f, 1f, 2f });
            mesh = water.GetComponent<MeshFilter>().sharedMesh;
            Assert.That(mesh, Is.Not.Null);
            Assert.That(mesh.vertexCount, Is.GreaterThan(0));
            Assert.That(mesh.triangles.Length, Is.GreaterThan(0));
            Assert.That(water.GetComponent<MeshCollider>().sharedMesh, Is.EqualTo(mesh));
        }
        finally
        {
            UnityEngine.Object.DestroyImmediate(water);
            if (mesh) UnityEngine.Object.DestroyImmediate(mesh);
        }
    }
}
