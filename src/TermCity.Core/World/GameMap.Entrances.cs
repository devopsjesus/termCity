namespace TermCity.Core.World;

public sealed partial class GameMap
{
    // Two bits per physical doorway: absent preserves the original artwork/access rules.
    internal readonly Dictionary<int, int> DoorStates = [];
    public int DoorState(int owner) => DoorStates.GetValueOrDefault(owner);

    public bool DoorOpen(int owner, int door, bool originalOpen) =>
        ((DoorState(owner) >> (door * 2)) & 3) switch
        {
            0 => originalOpen, 1 => false, 2 => true,
            _ => throw new InvalidOperationException("Invalid physical doorway state."),
        };

    public bool DoorExplicitlyClosed(int owner, int door) =>
        ((DoorState(owner) >> (door * 2)) & 3) == 1;

    internal void SetDoorOpen(int owner, int door, bool open)
    {
        if (door is < 0 or > 1 || !BuildingFootprints.ContainsKey(owner))
            throw new ArgumentException("A physical doorway needs its existing building owner.");
        int shift = door * 2;
        DoorStates[owner] = (DoorState(owner) & ~(3 << shift)) | ((open ? 2 : 1) << shift);
        InvalidateTravel();
    }
}
