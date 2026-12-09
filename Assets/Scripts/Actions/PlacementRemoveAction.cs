using UnityEngine;

/// <summary>
/// Undo/Redo удаления уже размещённого объекта.
/// </summary>
public class PlacementRemoveAction : IUndoableAction
{
    private readonly GameObject prefab;
    private readonly Vector3 position;
    private readonly Quaternion rotation;
    private readonly Vector3 scale;
    private readonly PlaceableObject source;

    private GameObject instance;

    public PlacementRemoveAction(GameObject instance)
    {
        this.instance = instance;
        if (instance != null)
        {
            var placed = instance.GetComponent<PlacedObject>();
            prefab = placed != null && placed.source != null ? placed.source.prefab : null;
            position = instance.transform.position;
            rotation = instance.transform.rotation;
            scale = instance.transform.localScale;
            source = placed != null ? placed.source : null;
        }
    }

    public void Undo()
    {
        if (prefab == null || instance != null) return;
        instance = Object.Instantiate(prefab, position, rotation);
        instance.SetActive(true);
        instance.transform.localScale = scale;
        PlacedObject.Mark(instance, source);
    }

    public void Redo()
    {
        if (instance == null) return;
        Object.Destroy(instance);
        instance = null;
    }
}
