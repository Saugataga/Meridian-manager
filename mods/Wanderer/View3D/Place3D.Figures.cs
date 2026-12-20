using Cultivation.Sim.Worlds;
using Godot;
using Meridian;
using Wanderer.Core;
using Wanderer.View;

namespace Wanderer.View3D;

// The people and beasts of a place, life size. Everyone is drawn by a handful of MultiMeshes, one per part that
// takes a colour of its own (robe, trim, skin, hair, ...): the parts are built white (their shading baked in grey)
// and each person's colours ride on the instance colour, so a crowd of eighty is a dozen draws.
internal sealed partial class Place3D
{
    private enum Part { Robe, Trim, Skin, Hair, Fixed, LongHair, Ball, Limb, Cone, Wing, Glow, Mark, Ring, Count }

    private sealed partial class Crowd
    {
        private readonly MultiMeshInstance3D[] nodes = new MultiMeshInstance3D[(int)Part.Count];
        private readonly MultiMesh[] mms = new MultiMesh[(int)Part.Count];
        private readonly int[] used = new int[(int)Part.Count];
        private Dictionary<object, float> yaws = new(ReferenceEqualityComparer.Instance);
        private Dictionary<object, float> next = new(ReferenceEqualityComparer.Instance);

        public Crowd(Node3D root, ShaderMaterial lit)
        {
            Mesh3D[] meshes = PartMeshes();
            for (int i = 0; i < (int)Part.Count; i++)
            {
                var mm = new MultiMesh { TransformFormat = MultiMesh.TransformFormatEnum.Transform3D, UseColors = true, Mesh = meshes[i].ToMesh() };
                mm.InstanceCount = 64;
                mm.VisibleInstanceCount = 0;
                mms[i] = mm;
                bool shade = (Part)i is not (Part.Mark or Part.Ring or Part.Glow);
                nodes[i] = new MultiMeshInstance3D { Multimesh = mm, MaterialOverride = lit, Name = "Crowd" + (Part)i, CastShadow = shade ? GeometryInstance3D.ShadowCastingSetting.On : GeometryInstance3D.ShadowCastingSetting.Off };
                root.AddChild(nodes[i]);
            }
        }

        private void Add(Part p, Transform3D xf, Color c)
        {
            int i = (int)p;
            MultiMesh mm = mms[i];
            if (used[i] >= mm.InstanceCount)
            {
                // Grow (setting the count clears the buffer; the frame's instances so far are put back).
                var keep = new (Transform3D, Color)[used[i]];
                for (int k = 0; k < used[i]; k++)
                    keep[k] = (mm.GetInstanceTransform(k), mm.GetInstanceColor(k));
                mm.VisibleInstanceCount = -1;
                mm.InstanceCount = mm.InstanceCount * 2;
                for (int k = 0; k < keep.Length; k++)
                {
                    mm.SetInstanceTransform(k, keep[k].Item1);
                    mm.SetInstanceColor(k, keep[k].Item2);
                }
            }
            mm.SetInstanceTransform(used[i], xf);
            mm.SetInstanceColor(used[i], c);
            used[i]++;
        }

        public void Update(Place3D host, World world, float dt, float time)
        {
            Array.Clear(used);
            next.Clear();
            foreach (PlaceScene.Figure3D f in host.Scene.Figures3D(world))
            {
                // Facing: the way they step; standing, the way they last stepped (at first, half turned to their side).
                float want = f.Step != Vector2I.Zero ? MathF.Atan2(f.Step.X, f.Step.Y) : float.NaN;
                if (!yaws.TryGetValue(f.Key, out float y))
                    y = float.IsNaN(want) ? f.Face * 0.6f : want;
                if (!float.IsNaN(want))
                    y = Mathf.LerpAngle(y, want, 1f - MathF.Exp(-dt * 12f));
                next[f.Key] = y;

                Vector3 at = host.At(f.Pos, host.GroundY(f.Pos));
                float phase = time * 9f + f.Seed;
                float bob = f.Moving ? MathF.Abs(MathF.Sin(phase)) * 0.05f : 0f;
                if (f.Beast is { } b)
                    Beast(f.Key, at, y, b, f.Hunts, f.Moving, phase, time, f.Seed, dt); // Place3D.Beasts.cs
                else if (f.Look is { } look)
                {
                    float size = 0.95f + 0.08f * Mesh3D.Hash(f.Seed, 3);
                    var basis = new Basis(Vector3.Up, y).Scaled(Vector3.One * size);
                    if (f.Moving)
                        basis = new Basis(basis.Z.Normalized(), MathF.Sin(phase) * 0.03f) * basis;
                    var xf = new Transform3D(basis, at + new Vector3(0, bob, 0));
                    Person(xf, look);
                    if (f.Notable)
                        Add(Part.Mark, new Transform3D(new Basis(Vector3.Up, time * 1.5f), at + new Vector3(0, 2.15f * size + 0.06f * MathF.Sin(time * 2f + f.Seed), 0)), Palette.Gold);
                }
            }
            // The beasts slain here this month, on their backs where they fell (Place3D.Scars.cs).
            if (!host.Inside)
                foreach (var c in host.carcasses)
                    Carcass(c.At, c.Yaw, c.Spec, c.Seed);
            (yaws, next) = (next, yaws);
            EndBeasts();
            for (int i = 0; i < (int)Part.Count; i++)
                mms[i].VisibleInstanceCount = used[i];
        }

        private void Person(Transform3D xf, MapIcons.Look look)
        {
            Add(Part.Robe, xf, look.Robe);
            Add(Part.Trim, xf, look.Trim);
            Add(Part.Skin, xf, look.Skin ?? Palette.Hex(0xe8c8a8));
            Add(Part.Hair, xf, look.Hair ?? Palette.Hex(0x1e1612));
            Add(Part.Fixed, xf, Colors.White);
            if (look.Female)
                Add(Part.LongHair, xf, look.Hair ?? Palette.Hex(0x1e1612));
        }
    }

    // --- The parts --------------------------------------------------------------------------------

    private static readonly Color Shade = new(0.82f, 0.82f, 0.82f);

    /// <summary>The parts of a person (life size, 1.75 m, facing +z) and of a beast, white with their shading in grey.</summary>
    private static Mesh3D[] PartMeshes()
    {
        var m = new Mesh3D[(int)Part.Count];
        for (int i = 0; i < m.Length; i++)
            m[i] = new Mesh3D();
        Color w = Colors.White;
        Mesh3D robe = m[(int)Part.Robe], trim = m[(int)Part.Trim], skin = m[(int)Part.Skin], hair = m[(int)Part.Hair], fix = m[(int)Part.Fixed], longHair = m[(int)Part.LongHair];
        trim.Prism(new Vector3(0, 0, 0), 0.31f, 0.30f, 0.07f, 8, w, cap: false);
        robe.Prism(new Vector3(0, 0.07f, 0), 0.30f, 0.19f, 0.88f, 8, w, cap: false);
        trim.Prism(new Vector3(0, 0.88f, 0), 0.205f, 0.205f, 0.09f, 8, w, cap: false);
        robe.Prism(new Vector3(0, 0.95f, 0), 0.19f, 0.215f, 0.42f, 8, w);
        trim.Prism(new Vector3(0, 1.33f, 0.01f), 0.13f, 0.09f, 0.07f, 8, w);
        for (int sd = -1; sd <= 1; sd += 2)
        {
            robe.Prism(new Vector3(sd * 0.27f, 0.72f, 0.02f), 0.12f, 0.075f, 0.64f, 6, Shade);
            skin.Blob(new Vector3(sd * 0.27f, 0.70f, 0.05f), new Vector3(0.045f, 0.05f, 0.045f), w, 7, 0.05f);
            fix.Box(new Vector3(sd * 0.08f, 0f, 0.14f), new Vector3(0.09f, 0.06f, 0.16f), Palette.Hex(0x2a2018));
        }
        skin.Prism(new Vector3(0, 1.38f, 0), 0.05f, 0.05f, 0.08f, 5, w);
        skin.Blob(new Vector3(0, 1.55f, 0.01f), new Vector3(0.105f, 0.125f, 0.11f), w, 3, 0.04f);
        hair.Blob(new Vector3(0, 1.6f, -0.02f), new Vector3(0.115f, 0.1f, 0.12f), w, 4, 0.05f, flatBottom: 1.56f);
        hair.Blob(new Vector3(0, 1.72f, -0.03f), new Vector3(0.05f, 0.05f, 0.05f), w, 5, 0.05f);
        fix.Box(new Vector3(0, 1.725f, -0.03f), new Vector3(0.18f, 0.016f, 0.016f), Palette.Gold);
        longHair.Box(new Vector3(0, 0.98f, -0.1f), new Vector3(0.17f, 0.6f, 0.05f), w);

        // The beasts' parts (Place3D.Beasts.cs): unit shapes, each placed, sized and coloured by its instance.
        m[(int)Part.Ball].Blob(Vector3.Zero, Vector3.One, w, 21, 0.06f);
        m[(int)Part.Limb].Prism(Vector3.Zero, 1f, 0.82f, 1f, 6, w);
        m[(int)Part.Cone].Cone(Vector3.Zero, 1f, 1f, 6, w, bottom: true);
        m[(int)Part.Glow].Blob(Vector3.Zero, Vector3.One, w, 22, 0.1f, glow: 1f);
        WingMesh(m[(int)Part.Wing]);

        // The gold mark over someone of note, and the red ring under a beast that hunts.
        Mesh3D mark = m[(int)Part.Mark];
        Vector3 top = new(0, 0.14f, 0), bot = new(0, -0.14f, 0);
        for (int i = 0; i < 4; i++)
        {
            float a0 = Mathf.Tau * i / 4, a1 = Mathf.Tau * (i + 1) / 4;
            Vector3 p0 = new(MathF.Cos(a0) * 0.08f, 0, MathF.Sin(a0) * 0.08f), p1 = new(MathF.Cos(a1) * 0.08f, 0, MathF.Sin(a1) * 0.08f);
            mark.TriFacing(p0, p1, top, (p0 + p1) / 2 + new Vector3(0, 0.05f, 0), w, glow: 1f);
            mark.TriFacing(p0, p1, bot, (p0 + p1) / 2 - new Vector3(0, 0.05f, 0), Shade, glow: 1f);
        }
        Mesh3D ring = m[(int)Part.Ring];
        for (int i = 0; i < 20; i++)
        {
            float a0 = Mathf.Tau * i / 20, a1 = Mathf.Tau * (i + 1) / 20;
            Vector3 p0 = new(MathF.Cos(a0) * 0.9f, 0, MathF.Sin(a0) * 0.9f), p1 = new(MathF.Cos(a1) * 0.9f, 0, MathF.Sin(a1) * 0.9f);
            ring.QuadFacing(p0, p1, p1 * 0.8f, p0 * 0.8f, Vector3.Up, w, glow: 0.8f);
        }
        return m;
    }

    /// <summary>You, in your own colours (as on the 3D map), life size and facing +z.</summary>
    private static Mesh3D PlayerMesh(World world)
    {
        var player = world.Player ?? Game.World?.Player;
        var look = player != null ? MapIcons.LookOf(player) : new MapIcons.Look(false, Palette.Hex(0x6a3a2a), Palette.Gold);
        Color skin = look.Skin ?? Palette.Hex(0xe8c8a8), hair = look.Hair ?? Palette.Hex(0x1e1612);
        Color robe = look.Robe, trim = look.Trim, dark = look.Robe.Darkened(0.18f);
        var m = new Mesh3D();
        m.Prism(new Vector3(0, 0, 0), 0.31f, 0.30f, 0.07f, 8, trim, cap: false);
        m.Prism(new Vector3(0, 0.07f, 0), 0.30f, 0.19f, 0.88f, 8, robe, cap: false);
        m.Prism(new Vector3(0, 0.88f, 0), 0.205f, 0.205f, 0.09f, 8, trim, cap: false);
        m.Prism(new Vector3(0, 0.95f, 0), 0.19f, 0.215f, 0.42f, 8, robe);
        m.Prism(new Vector3(0, 1.33f, 0.01f), 0.13f, 0.09f, 0.07f, 8, trim);
        for (int sd = -1; sd <= 1; sd += 2)
        {
            m.Prism(new Vector3(sd * 0.27f, 0.72f, 0.02f), 0.12f, 0.075f, 0.64f, 6, dark);
            m.Blob(new Vector3(sd * 0.27f, 0.70f, 0.05f), new Vector3(0.045f, 0.05f, 0.045f), skin, 7, 0.05f);
            m.Box(new Vector3(sd * 0.08f, 0f, 0.14f), new Vector3(0.09f, 0.06f, 0.16f), Palette.Hex(0x2a2018));
        }
        m.Prism(new Vector3(0, 1.38f, 0), 0.05f, 0.05f, 0.08f, 5, skin);
        m.Blob(new Vector3(0, 1.55f, 0.01f), new Vector3(0.105f, 0.125f, 0.11f), skin, 3, 0.04f);
        m.Blob(new Vector3(0, 1.6f, -0.02f), new Vector3(0.115f, 0.1f, 0.12f), hair, 4, 0.05f, flatBottom: 1.56f);
        m.Blob(new Vector3(0, 1.72f, -0.03f), new Vector3(0.05f, 0.05f, 0.05f), hair, 5, 0.05f);
        m.Box(new Vector3(0, 1.725f, -0.03f), new Vector3(0.18f, 0.016f, 0.016f), Palette.Gold);
        if (look.Female)
            m.Box(new Vector3(0, 0.98f, -0.1f), new Vector3(0.17f, 0.6f, 0.05f), hair);
        return m;
    }

    /// <summary>The "!" over you when a beast is upon you: a red bar and dot on a parchment card, facing every way.</summary>
    private static Mesh3D AlertMesh()
    {
        var m = new Mesh3D();
        Color red = Palette.Hex(0xb0302a);
        m.Box(new Vector3(0, 2.05f, 0), new Vector3(0.36f, 0.62f, 0.36f), Palette.Parchment, glow: 0.4f);
        foreach (Vector3 n in new[] { Vector3.Back, Vector3.Forward, Vector3.Left, Vector3.Right })
        {
            Vector3 c = new Vector3(0, 2.36f, 0) + n * 0.19f;
            Vector3 side = n.Cross(Vector3.Up) * 0.05f;
            m.QuadFacing(c + side + new Vector3(0, 0.22f, 0), c - side + new Vector3(0, 0.22f, 0), c - side - new Vector3(0, 0.05f, 0), c + side - new Vector3(0, 0.05f, 0), n, red, glow: 1f);
            m.QuadFacing(c + side - new Vector3(0, 0.12f, 0), c - side - new Vector3(0, 0.12f, 0), c - side - new Vector3(0, 0.22f, 0), c + side - new Vector3(0, 0.22f, 0), n, red, glow: 1f);
        }
        return m;
    }
}
