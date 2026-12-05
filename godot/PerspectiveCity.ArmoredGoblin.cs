using Godot;

namespace TermCity.GodotApp;

public partial class PerspectiveCity
{
    private static void DrawArmoredGoblinArmor(Action<Vector3, Vector3, int, float, Basis?> part,
        float strike, int tier)
    {
        const int iron = 0x586b71, edge = 0x82908c, leather = 0x443d32;
        float lean = -strike * .18f;
        var torso = new Basis(Vector3.Right, lean);
        void Torso(Vector3 offset, Vector3 size, int color) =>
            part(new Vector3(0, .65f, 0) + torso * offset, size, color, lean, null);
        void Head(Vector3 offset, Vector3 size, int color) => part(offset, size, color, 0, null);

        Torso(new(0, .035f, -.205f), new(.46f, .40f, .075f), iron);
        Torso(new(0, .035f, .245f), new(.44f, .39f, .065f), iron);
        Torso(new(0, -.19f, -.19f), new(.49f, .09f, .095f), iron);
        Torso(new(0, -.245f, 0), new(.52f, .065f, .43f), leather);
        Torso(new(0, .22f, -.20f), new(.43f, .045f, .085f), edge);
        Torso(new(0, -.19f, -.245f), new(.44f, .035f, .025f), edge);
        foreach (int side in new[] { -1, 1 })
        {
            Torso(new(side * .285f, .265f, 0), new(.20f, .105f, .34f), iron);
            Torso(new(side * .285f, .32f, -.015f), new(.17f, .025f, .30f), edge);
            Head(new(side * .235f, 1.08f, -.16f), new(.065f, .20f, .19f), iron);
        }
        Head(new(0, 1.27f, -.245f), new(.49f, .055f, .065f), edge);
        // Higher goblin tiers already emit this crown in both walking and climbing poses.
        if (tier <= 1) Head(new(0, 1.39f, 0), new(.56f, .15f, .52f), iron);
    }
}
