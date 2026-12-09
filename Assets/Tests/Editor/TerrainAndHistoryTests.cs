using System;
using System.Reflection;
using NUnit.Framework;
using UnityEngine;

// Test assemblies cannot directly reference Unity's predefined Assembly-CSharp.
// Resolve the project's public types by name without changing its assembly layout.
public class TerrainAndHistoryTests
{
    private TerrainData data;
    private GameObject terrainObject;
    private Terrain terrain;
    private TerrainLayer firstLayer;
    private TerrainLayer secondLayer;
    private Type deformer;
    private Type terrainAction;
    private Type actionHistory;
    private static readonly Vector3 Centre = new Vector3(50, 50, 50);

    [SetUp]
    public void SetUp()
    {
        deformer = FindType("TerrainDeformer");
        terrainAction = FindType("TerrainAction");
        actionHistory = FindType("ActionHistory");
        data = new TerrainData { heightmapResolution = 33, alphamapResolution = 32, size = new Vector3(100, 100, 100) };
        var heights = new float[33, 33];
        for (int y = 0; y < 33; y++) for (int x = 0; x < 33; x++) heights[y, x] = 0.5f;
        data.SetHeights(0, 0, heights);
        firstLayer = new TerrainLayer();
        secondLayer = new TerrainLayer();
        data.terrainLayers = new[] { firstLayer, secondLayer };
        var alphas = new float[32, 32, 2];
        for (int y = 0; y < 32; y++) for (int x = 0; x < 32; x++) alphas[y, x, 0] = 1f;
        data.SetAlphamaps(0, 0, alphas);
        terrainObject = Terrain.CreateTerrainGameObject(data);
        terrain = terrainObject.GetComponent<Terrain>();
    }

    [TearDown]
    public void TearDown()
    {
        if (terrainObject) UnityEngine.Object.DestroyImmediate(terrainObject);
        if (data) UnityEngine.Object.DestroyImmediate(data);
        if (firstLayer) UnityEngine.Object.DestroyImmediate(firstLayer);
        if (secondLayer) UnityEngine.Object.DestroyImmediate(secondLayer);
    }

    [TestCase(-0.1f, 0.4f)]
    [TestCase(0.1f, 0.6f)]
    public void Deform_ChangesCentreButNotDistantTerrain(float strength, float expected)
    {
        Deform(strength, 10f, 10f, 90f);
        Assert.That(data.GetHeights(16, 16, 1, 1)[0, 0], Is.EqualTo(expected).Within(0.001f));
        Assert.That(data.GetHeights(0, 0, 1, 1)[0, 0], Is.EqualTo(0.5f).Within(0.001f));
    }

    [TestCase(-1f, 40f, 90f, 0.4f)]
    [TestCase(1f, 10f, 60f, 0.6f)]
    public void Deform_RespectsHeightLimits(float strength, float min, float max, float expected)
    {
        Deform(strength, 10f, min, max);
        Assert.That(data.GetHeights(16, 16, 1, 1)[0, 0], Is.EqualTo(expected).Within(0.001f));
    }

    [Test]
    public void Paint_ChangesSelectedLayerOnlyInBrushArea()
    {
        deformer.GetMethod("PaintTexture").Invoke(null, new object[] { terrain, Centre, 10f, 1f, 1 });
        Assert.That(data.GetAlphamaps(16, 16, 1, 1)[0, 0, 1], Is.GreaterThan(0f));
        Assert.That(data.GetAlphamaps(0, 0, 1, 1)[0, 0, 1], Is.EqualTo(0f).Within(0.001f));
    }

    [Test]
    public void History_UndoRedoRestoresTerrainAndNewActionClearsRedo()
    {
        object history = Activator.CreateInstance(actionHistory);
        object first = RecordChange(-0.1f);
        actionHistory.GetMethod("Add").Invoke(history, new[] { first });
        actionHistory.GetMethod("Undo").Invoke(history, null);
        Assert.That(data.GetHeights(16, 16, 1, 1)[0, 0], Is.EqualTo(0.5f).Within(0.001f));
        Assert.That((bool)actionHistory.GetProperty("CanRedo").GetValue(history), Is.True);
        actionHistory.GetMethod("Redo").Invoke(history, null);
        Assert.That(data.GetHeights(16, 16, 1, 1)[0, 0], Is.EqualTo(0.4f).Within(0.001f));
        actionHistory.GetMethod("Undo").Invoke(history, null);
        actionHistory.GetMethod("Add").Invoke(history, new[] { RecordChange(0.1f) });
        Assert.That((bool)actionHistory.GetProperty("CanRedo").GetValue(history), Is.False);
    }

    [Test]
    public void History_EmptyUndoRedoAndNoOpSnapshotAreSafe()
    {
        object history = Activator.CreateInstance(actionHistory);
        Assert.DoesNotThrow(() => actionHistory.GetMethod("Undo").Invoke(history, null));
        Assert.DoesNotThrow(() => actionHistory.GetMethod("Redo").Invoke(history, null));
        object action = Activator.CreateInstance(terrainAction);
        terrainAction.GetMethod("Record").Invoke(action, new object[] { terrain, Centre, 10f, (Action)(() => { }) });
        Assert.That((bool)terrainAction.GetProperty("HasChanges").GetValue(action), Is.False);
    }

    [Test]
    public void PlacedObject_MarkAddsRootMarkerAndMeshCollider()
    {
        Type placedType = FindType("PlacedObject");
        var sourcePrefab = GameObject.CreatePrimitive(PrimitiveType.Cube);
        UnityEngine.Object.DestroyImmediate(sourcePrefab.GetComponent<BoxCollider>());
        var instance = UnityEngine.Object.Instantiate(sourcePrefab);
        try
        {
            Type itemType = FindType("PlaceableObject");
            object source = Activator.CreateInstance(itemType);
            placedType.GetMethod("Mark").Invoke(null, new[] { instance, source });

            Assert.That(instance.GetComponent(placedType), Is.Not.Null);
            Assert.That(instance.GetComponent<MeshCollider>(), Is.Not.Null);
            Assert.That(instance.GetComponent(placedType).GetType().GetField("source").GetValue(instance.GetComponent(placedType)), Is.EqualTo(source));
        }
        finally
        {
            UnityEngine.Object.DestroyImmediate(instance);
            UnityEngine.Object.DestroyImmediate(sourcePrefab);
        }
    }

    private object RecordChange(float strength)
    {
        object action = Activator.CreateInstance(terrainAction);
        terrainAction.GetMethod("Record").Invoke(action, new object[] { terrain, Centre, 10f, (Action)(() => Deform(strength, 10f, 10f, 90f)) });
        terrainAction.GetMethod("Complete").Invoke(action, null);
        Assert.That((bool)terrainAction.GetProperty("HasChanges").GetValue(action), Is.True);
        return action;
    }

    private void Deform(float strength, float brushSize, float min, float max) =>
        deformer.GetMethod("Deform").Invoke(null, new object[] { terrain, Centre, strength, brushSize, min, max, 0f });

    private static Type FindType(string name) =>
        Type.GetType(name + ", Assembly-CSharp", true);
}
