using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Каталог размещаемых объектов. Создаётся через Create → VR Tools → Placement Catalog.
/// Заполняется префабами моделей (гора, утёс, скалы, камни и т.д.).
/// </summary>
[CreateAssetMenu(fileName = "PlacementCatalog", menuName = "VR Tools/Placement Catalog")]
public class PlacementCatalog : ScriptableObject
{
    public List<PlaceableObject> objects = new();

    /// <summary>Вернуть элемент по индексу или null, если индекс некорректен.</summary>
    public PlaceableObject Get(int index)
    {
        if (index >= 0 && index < objects.Count) return objects[index];
        return null;
    }
}