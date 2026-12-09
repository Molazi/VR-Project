using UnityEngine;

/// <summary>
/// Один элемент каталога размещаемых объектов.
/// Содержит префаб, имя для отображения, превью-текстуру и параметры размещения.
/// </summary>
[System.Serializable]
public class PlaceableObject
{
    [Header("Объект")]
    [Tooltip("Отображаемое имя в меню выбора.")]
    public string displayName = "Новый объект";

    [Tooltip("Префаб, который будет Instantiate при размещении.")]
    public GameObject prefab;

    [Tooltip("Превью для сетки объектов в UI. Если не задан, нарисуется заглушка.")]
    public Texture2D previewTexture;

    [Header("Размещение")]
    [Tooltip("Масштаб объекта при установке.")]
    public Vector3 scale = Vector3.one;

    [Tooltip("Насколько глубоко «утопить» объект в поверхность (по Y).")]
    public float sink = 1f;

    [Header("Категория")]
    [Tooltip("Категория для фильтрации в UI (например: Камень, Горы, Скалы).")]
    public string category = "Общее";
}