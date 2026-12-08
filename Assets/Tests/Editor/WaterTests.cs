using System;
using NUnit.Framework;
using UnityEngine;

public class WaterTests
{
    [Test]
    public void WaterBody_ContainsUsesExclusiveUpperBounds()
    {
        Type type = Type.GetType("WaterBody, Assembly-CSharp", true);
        object body = Activator.CreateInstance(type);
        type.GetField("bounds").SetValue(body, new RectInt(10, 20, 4, 3));
        type.GetField("W").SetValue(body, 4);
        var contains = type.GetMethod("Contains");
        Assert.That((bool)contains.Invoke(body, new object[] { new Vector2Int(10, 20) }), Is.True);
        Assert.That((bool)contains.Invoke(body, new object[] { new Vector2Int(13, 22) }), Is.True);
        Assert.That((bool)contains.Invoke(body, new object[] { new Vector2Int(14, 22) }), Is.False);
        Assert.That((bool)contains.Invoke(body, new object[] { new Vector2Int(13, 23) }), Is.False);
        Assert.That((int)type.GetMethod("LocalIndex").Invoke(body, new object[] { new Vector2Int(13, 22) }), Is.EqualTo(11));
    }

    [Test]
    public void Pour_WithoutTerrainRejectsVolumeAndLeavesSystemEmpty()
    {
        Type type = Type.GetType("WaterSystem, Assembly-CSharp", true);
        var go = new GameObject("Water test");
        try
        {
            Component system = go.AddComponent(type);
            Assert.That((bool)type.GetMethod("Pour").Invoke(system, new object[] { Vector3.zero, 1f }), Is.False);
            Assert.That((int)type.GetProperty("BodyCount").GetValue(system), Is.Zero);
            Assert.That((float)type.GetProperty("TotalVolume").GetValue(system), Is.Zero);
        }
        finally { UnityEngine.Object.DestroyImmediate(go); }
    }

    [TestCase(0f)]
    [TestCase(-1f)]
    public void Pour_NonPositiveVolumeDoesNotCreateWater(float volume)
    {
        Type type = Type.GetType("WaterSystem, Assembly-CSharp", true);
        var terrainData = new TerrainData { heightmapResolution = 33, size = new Vector3(100, 100, 100) };
        var terrainObject = Terrain.CreateTerrainGameObject(terrainData);
        var go = new GameObject("Water test");
        try
        {
            Component system = go.AddComponent(type);
            type.GetMethod("Initialize").Invoke(system, new object[] { terrainObject.GetComponent<Terrain>(), null, null });
            Assert.That((bool)type.GetMethod("Pour").Invoke(system, new object[] { new Vector3(50, 0, 50), volume }), Is.False);
            Assert.That((int)type.GetProperty("BodyCount").GetValue(system), Is.Zero);
        }
        finally
        {
            UnityEngine.Object.DestroyImmediate(go);
            UnityEngine.Object.DestroyImmediate(terrainObject);
            UnityEngine.Object.DestroyImmediate(terrainData);
        }
    }
}
