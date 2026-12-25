using System;
using UnityEngine;

public class PlacementAction : IUndoableAction
{
    private readonly GameObject _prefab;
    private readonly Action<GameObject> _setup;
    private GameObject _instance;
    private readonly Vector3 _position;
    private readonly Quaternion _rotation;
    private readonly Vector3 _scale;

    public PlacementAction(GameObject prefab, GameObject instance, Action<GameObject> setup = null)
    {
        _prefab = prefab;
        _instance = instance;
        _setup = setup;
        _position = instance.transform.position;
        _rotation = instance.transform.rotation;
        _scale = instance.transform.localScale;
    }

    public void Undo()
    {
        if (_instance == null) return;
        UnityEngine.Object.Destroy(_instance);
        _instance = null;
    }

    public void Redo()
    {
        if (_prefab == null || _instance != null) return;
        _instance = UnityEngine.Object.Instantiate(_prefab, _position, _rotation);
        _instance.SetActive(true);
        _instance.transform.localScale = _scale;

        // Объект создан заново, поэтому внешнюю настройку нужно повторить.
        _setup?.Invoke(_instance);
    }
}