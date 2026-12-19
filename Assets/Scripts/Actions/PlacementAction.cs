using System;
using UnityEngine;

public class PlacementAction : IUndoableAction
{
    private readonly GameObject prefab;
    private readonly Vector3 position;
    private readonly Quaternion rotation;
    private readonly Vector3 scale;
    private readonly Action<GameObject> setup;
    private GameObject instance;

    public PlacementAction(GameObject prefab, GameObject instance, Action<GameObject> setup = null)
    {
        this.prefab = prefab;
        this.instance = instance;
        this.setup = setup;
        position = instance.transform.position;
        rotation = instance.transform.rotation;
        scale = instance.transform.localScale;
    }

    public void Undo()
    {
        if (instance == null) return;
        UnityEngine.Object.Destroy(instance);
        instance = null;
    }

    public void Redo()
    {
        if (prefab == null || instance != null) return;
        instance = UnityEngine.Object.Instantiate(prefab, position, rotation);
        instance.SetActive(true);
        instance.transform.localScale = scale;
        setup?.Invoke(instance);
    }
}