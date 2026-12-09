using UnityEngine;

/// <summary>
/// Undo/Redo перемещения уже размещённого объекта.
/// </summary>
public class PlacementMoveAction : IUndoableAction
{
    private readonly GameObject instance;
    private readonly Vector3 oldPosition;
    private readonly Vector3 newPosition;

    public PlacementMoveAction(GameObject instance, Vector3 oldPosition, Vector3 newPosition)
    {
        this.instance = instance;
        this.oldPosition = oldPosition;
        this.newPosition = newPosition;
    }

    public void Undo()
    {
        if (instance == null) return;
        instance.transform.position = oldPosition;
    }

    public void Redo()
    {
        if (instance == null) return;
        instance.transform.position = newPosition;
    }
}
