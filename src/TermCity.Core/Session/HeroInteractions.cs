using TermCity.Core.Rendering;
using TermCity.Core.Simulation;

namespace TermCity.Core.Session;

public sealed partial class GameSession
{
    public EntranceInteraction? HeroEntrancePrompt(float yaw, float pitch) =>
        HeroControlled && !ClockSuspended && !Game.Paused && Prompt is null
            ? Game.AimedHeroEntrance(yaw, pitch) : null;

    public ActionResult InteractHeroEntrance(float yaw, float pitch)
    {
        SynchronizeSimulation();
        var result = HeroControlled && !ClockSuspended && Prompt is null
            ? Game.InteractHeroEntrance(yaw, pitch)
            : ActionResult.Fail("Door interaction is unavailable while paused or in a dialog.");
        SetMessage(result.Message, result.Success ? MessageKind.Success : MessageKind.Warning);
        if (result.Success) HeroGeometryChanged?.Invoke();
        return result;
    }
}
