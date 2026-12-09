using UnityEngine;

public class PlacementAction : IUndoableAction
{
    private readonly GameObject prefab;
    private readonly Vector3 position;
    private readonly Quaternion rotation;
    private readonly Vector3 scale;
    private readonly PlaceableObject source;

    private GameObject instance;

    public PlacementAction(GameObject prefab, GameObject instance, PlaceableObject source)
    {
        this.prefab = prefab;
        this.instance = instance;

        position = instance.transform.position;
        rotation = instance.transform.rotation;
        scale = instance.transform.localScale;
        this.source = source;
    }

    public void Undo()
    {
        if (instance == null)
            return;

        Object.Destroy(instance);
        instance = null;
    }

    public void Redo()
    {
        if (prefab == null || instance != null)
            return;

        instance = Object.Instantiate(prefab, position, rotation);
        instance.SetActive(true);
        instance.transform.localScale = scale;
        PlacedObject.Mark(instance, source);
    }
}
