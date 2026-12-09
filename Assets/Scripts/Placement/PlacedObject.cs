using UnityEngine;

/// <summary>
/// Компонент-маркер на экземпляре объекта, размещённом через каталог.
/// Хранит ссылку на исходный PlaceableObject для корректного Undo/Redo удаления.
/// </summary>
public class PlacedObject : MonoBehaviour
{
    public PlaceableObject source;

    public static PlacedObject Mark(GameObject instance, PlaceableObject source)
    {
        var placed = instance.GetComponent<PlacedObject>();
        if (placed == null) placed = instance.AddComponent<PlacedObject>();
        placed.source = source;
        foreach (var filter in instance.GetComponentsInChildren<MeshFilter>())
        {
            if (filter.sharedMesh == null || filter.GetComponent<Collider>() != null) continue;
            var collider = filter.gameObject.AddComponent<MeshCollider>();
            collider.sharedMesh = filter.sharedMesh;
        }
        return placed;
    }
}
