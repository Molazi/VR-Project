public class WaterAction : IUndoableAction
{
    readonly WaterSystem system;
    readonly WaterSnapshot before, after;

    public WaterAction(WaterSystem system, WaterSnapshot before, WaterSnapshot after)
    {
        this.system = system;
        this.before = before;
        this.after = after;
    }

    public void Undo() => system.RestoreSnapshot(before);
    public void Redo() => system.RestoreSnapshot(after);
}