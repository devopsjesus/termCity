using System.Numerics;
using System.Runtime.InteropServices;
using TermCity.Core.Simulation;

namespace TermCity.Core.Rendering;

public readonly record struct FootpathReliefTriangle(Vector3 A, Vector3 B, Vector3 C, int Color);

public static class FootpathReliefMesh
{
    public static IReadOnlyList<FootpathReliefTriangle> Build(IReadOnlyList<FootpathReliefTriangle> source,
        Func<Vector2, float> boundaryDistance)
    {
        ArgumentNullException.ThrowIfNull(source);
        ArgumentNullException.ThrowIfNull(boundaryDistance);
        var lifts = new Dictionary<Vector3, float>();
        Span<Vector3> ring = stackalloc Vector3[7];
        int accepted = 0;
        foreach (var face in source)
        {
            float minimum = Math.Min(face.A.Y, Math.Min(face.B.Y, face.C.Y));
            float maximum = Math.Max(face.A.Y, Math.Max(face.B.Y, face.C.Y));
            if (maximum - minimum > TravelRoutes.MaximumFootpathStep) continue;
            accepted++;
            FillRing(face, ring);
            foreach (var point in ring)
            {
                float remaining = Math.Max(0, TravelRoutes.MaximumFootpathStep - (point.Y - minimum) - .00001f);
                ref float lift = ref CollectionsMarshal.GetValueRefOrAddDefault(lifts, point, out bool exists);
                if (!exists)
                {
                    float edge = boundaryDistance(new(point.X, point.Z));
                    if (!float.IsFinite(edge) || edge < 0)
                        throw new InvalidOperationException("Path boundary distance must be finite and non-negative.");
                    float t = Math.Clamp(edge / FootpathArtwork.ShoulderWidth, 0, 1);
                    lift = FootpathArtwork.ReliefHeight * t * t * (3 - 2 * t);
                }
                lift = Math.Min(lift, remaining);
            }
        }
        var faces = new FootpathReliefTriangle[checked(accepted * 6)];
        int next = 0;
        foreach (var face in source)
        {
            float minimum = Math.Min(face.A.Y, Math.Min(face.B.Y, face.C.Y));
            float maximum = Math.Max(face.A.Y, Math.Max(face.B.Y, face.C.Y));
            if (maximum - minimum > TravelRoutes.MaximumFootpathStep) continue;
            FillRing(face, ring);
            for (int i = 0; i < ring.Length; i++)
                ring[i] += Vector3.UnitY * (FootpathArtwork.SurfaceLift + lifts[ring[i]]);
            for (int i = 0; i < 6; i++)
                faces[next++] = new(ring[6], ring[i], ring[(i + 1) % 6], face.Color);
        }
        return faces;
    }

    private static void FillRing(FootpathReliefTriangle face, Span<Vector3> ring)
    {
        ring[0] = face.A;
        ring[1] = (face.A + face.B) / 2;
        ring[2] = face.B;
        ring[3] = (face.B + face.C) / 2;
        ring[4] = face.C;
        ring[5] = (face.C + face.A) / 2;
        ring[6] = (face.A + face.B + face.C) / 3;
    }
}
