using Cultivation.Sim.Worlds;
using Godot;
using Wanderer.Core;
using Wanderer.View;

namespace Wanderer.View3D;

// The ground remembers a fight (PlaceScene.Scars.cs): grass trampled flat and scuffed, turf torn up with clods thrown
// aside and a claw's furrows, blood splashed and flung, and a slain beast on its back in its blood where it fell.
// The marks are flat patches laid over the ground (each corner on the ground's own height), one mesh rebuilt when the
// marks change; they fade into the ground as the month goes on, as the 2D scene fades them. The beast is drawn by the
// crowd (Place3D.Beasts.cs), so it costs no draw of its own.
internal sealed partial class Place3D
{
    private MeshInstance3D? scarNode;
    private int scarStamp = int.MinValue;
    private readonly List<(Vector3 At, float Yaw, Beasts.Spec Spec, int Seed)> carcasses = new();

    private void UpdateScars(World world)
    {
        var list = Scene.Scars3D(world);
        int stamp = list.Count;
        foreach (var s in list)
            stamp = HashCode.Combine(stamp, s.At, s.Seed, (int)(s.Fresh * 10f));
        if (stamp == scarStamp)
            return;
        scarStamp = stamp;
        scarNode?.QueueFree();
        scarNode = null;
        carcasses.Clear();
        if (list.Count == 0)
            return;
        var m = new Mesh3D();
        foreach (var (at, kind, seed, fresh, spec, face) in list)
        {
            if (!InN(at.X, at.Y))
                continue;
            Color ground = GroundColor(at.X, at.Y);
            switch (kind)
            {
                case PlaceScene.Scar3D.Trampled:
                    Trampled(m, at, seed, fresh, ground);
                    break;
                case PlaceScene.Scar3D.Torn:
                    Trampled(m, at, seed, fresh, ground);
                    Torn(m, at, seed, fresh, ground);
                    break;
                case PlaceScene.Scar3D.Blood:
                    Blood(m, at, seed, fresh, ground);
                    break;
                case PlaceScene.Scar3D.Carcass:
                {
                    var r = new Random(seed);
                    Vector3 c = Sq(at, 0.5f, 0.55f);
                    Splat(m, c, 0.95f, 0.5f, (float)r.NextDouble() * Mathf.Tau, ground.Lerp(Palette.Hex(0x6a1410), 0.75f * fresh), seed, 0.25f, 0.035f);
                    // Facing as it stood (the 2D scene's left or right), turned over.
                    carcasses.Add((new Vector3(c.X, GroundY(new Vector2(at.X, at.Y)), c.Z), face >= 0 ? Mathf.Pi / 2 : -Mathf.Pi / 2, spec ?? Beasts.Wolf, seed));
                    break;
                }
            }
        }
        if (m.Triangles == 0)
            return;
        scarNode = new MeshInstance3D { Mesh = m.ToMesh(), MaterialOverride = lit, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off, Name = "Scars" };
        town.AddChild(scarNode);
    }

    /// <summary>A point of a square, by fractions of it from its north-west corner (as the 2D scene places its marks).</summary>
    private Vector3 Sq(Vector2I at, float fx, float fy) => new((at.X + fx) * Tile, 0f, (at.Y + fy) * Tile);

    /// <summary>A point on the ground, lifted a little over it.</summary>
    private Vector3 OnGround(float x, float z, float lift) => new(x, GroundH(x, z) + lift, z);

    /// <summary>A ragged flat patch on the ground: <paramref name="rx"/>×<paramref name="rz"/> metres, turned, its rim jagged by <paramref name="rag"/>.</summary>
    private void Splat(Mesh3D m, Vector3 c, float rx, float rz, float rot, Color col, int seed, float rag, float lift)
    {
        const int Sides = 10;
        Vector3 mid = OnGround(c.X, c.Z, lift);
        Vector3 Rim(int k)
        {
            float a = Mathf.Tau * k / Sides;
            float j = 1f + rag * (Mesh3D.Hash(seed, k % Sides) * 2f - 1f);
            var v = new Vector2(MathF.Cos(a) * rx * j, MathF.Sin(a) * rz * j).Rotated(rot);
            return OnGround(c.X + v.X, c.Z + v.Y, lift);
        }
        for (int k = 0; k < Sides; k++)
            m.TriFacing(mid, Rim(k), Rim(k + 1), Vector3.Up, col);
    }

    /// <summary>A thin strip on the ground from <paramref name="a"/> to <paramref name="b"/> (a pressed blade, a furrow).</summary>
    private void Strip(Mesh3D m, Vector3 a, Vector3 b, float width, Color col, float lift)
    {
        Vector3 d = b - a;
        var side = new Vector3(-d.Z, 0, d.X).Normalized() * (width / 2f);
        m.QuadFacing(OnGround(a.X + side.X, a.Z + side.Z, lift), OnGround(b.X + side.X, b.Z + side.Z, lift),
            OnGround(b.X - side.X, b.Z - side.Z, lift), OnGround(a.X - side.X, a.Z - side.Z, lift), Vector3.Up, col);
    }

    private float Fr(Random r) => (float)r.NextDouble();

    /// <summary>Grass pressed flat, all one way, and scuffed earth showing through.</summary>
    private void Trampled(Mesh3D m, Vector2I at, int seed, float a, Color ground)
    {
        var r = new Random(seed);
        float j = Fr(r);
        Color flat = Scene.FloorTone3D(j).Lerp(Palette.Hex(0xa89a5a), 0.35f).Darkened(0.12f);
        Vector3 c = Sq(at, 0.35f + 0.3f * Fr(r), 0.4f + 0.3f * Fr(r));
        float rad = Tile * (0.32f + 0.12f * Fr(r));
        Splat(m, c, rad, rad * 0.75f, Fr(r) * Mathf.Tau, ground.Lerp(Scene.DirtTone3D(j), 0.5f * a), seed, 0.22f, 0.025f);
        float lean = (Fr(r) - 0.5f) * 1.6f;
        var dir = new Vector3(MathF.Cos(lean), 0, MathF.Sin(lean)) * Tile * 0.26f;
        for (int k = 0; k < 6; k++)
        {
            Vector3 b = Sq(at, 0.1f + 0.8f * Fr(r), 0.15f + 0.75f * Fr(r));
            Strip(m, b, b + dir, 0.06f, ground.Lerp(flat, 0.85f * a), 0.035f);
        }
    }

    /// <summary>Turf torn up: raw earth, clods thrown aside, and a claw's furrows.</summary>
    private void Torn(Mesh3D m, Vector2I at, int seed, float a, Color ground)
    {
        var r = new Random(seed ^ 0x5bd1e995);
        Color earth = Scene.DirtTone3D(0.3f).Darkened(0.3f);
        Vector3 c = Sq(at, 0.3f + 0.4f * Fr(r), 0.35f + 0.35f * Fr(r));
        Splat(m, c, Tile * 0.26f, Tile * 0.16f, Fr(r) * 0.6f, ground.Lerp(earth, 0.9f * a), seed + 3, 0.35f, 0.045f);
        for (int k = 0; k < 3; k++)
        {
            Vector3 cl = c + new Vector3(Tile * (Fr(r) - 0.5f) * 0.8f, 0, Tile * (Fr(r) - 0.5f) * 0.5f);
            float s = 0.07f + 0.04f * Fr(r);
            m.Blob(OnGround(cl.X, cl.Z, s * 0.4f), new Vector3(s, s * 0.7f, s), ground.Lerp(earth.Darkened(0.2f), a), seed + k, 0.3f);
        }
        for (int k = 0; k < 3; k++)
        {
            Vector3 f0 = c + new Vector3(Tile * (-0.12f + 0.1f * k), 0, -Tile * 0.1f);
            Strip(m, f0, f0 + new Vector3(Tile * 0.1f, 0, Tile * 0.22f), 0.05f, ground.Lerp(earth.Darkened(0.45f), 0.9f * a), 0.055f);
        }
    }

    /// <summary>Blood on the ground: a splash, and drops flung from it.</summary>
    private void Blood(Mesh3D m, Vector2I at, int seed, float a, Color ground)
    {
        var r = new Random(seed ^ 0x2545f491);
        Color blood = Palette.Hex(0x7a1a14).Lerp(Palette.Hex(0x9a2a1e), Fr(r));
        Vector3 c = Sq(at, 0.3f + 0.4f * Fr(r), 0.35f + 0.4f * Fr(r));
        float rad = Tile * (0.1f + 0.06f * Fr(r));
        Splat(m, c, rad, rad * 0.7f, Fr(r) * Mathf.Tau, ground.Lerp(blood, 0.85f * a), seed, 0.3f, 0.05f);
        float ang = Fr(r) * Mathf.Tau;
        for (int k = 0; k < 5; k++)
        {
            float d = Tile * (0.14f + 0.08f * k);
            float aa = ang + (Fr(r) - 0.5f) * 0.7f;
            Vector3 p = c + new Vector3(MathF.Cos(aa), 0, MathF.Sin(aa)) * d;
            float s = Tile * (0.045f - 0.006f * k);
            Splat(m, p, s, s, 0f, ground.Lerp(blood, 0.8f * a), seed + k * 7, 0.2f, 0.05f);
        }
    }
}
