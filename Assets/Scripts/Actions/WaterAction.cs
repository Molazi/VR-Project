public class WaterAction : IUndoableAction
{
    private readonly WaterSystem _system;
    private readonly WaterSnapshot _before;
    private readonly WaterSnapshot _after;

    public WaterAction(WaterSystem system, WaterSnapshot before, WaterSnapshot after)
    {
        _system = system;
        _before = before;
        _after = after;
    }

    public void Undo() => _system.RestoreSnapshot(_before);

    public void Redo() => _system.RestoreSnapshot(_after);
}