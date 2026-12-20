using Godot;
using Wanderer.Core;
using Wanderer.View;
using Plan = Wanderer.View.Beasts.Plan;

namespace Wanderer.View3D;

// The beasts of a place, each in its own body plan (Beasts.Spec: four-footed, serpent, scorpion, crane, bird, dragon,
// spider, insect, centipede, ape, ghost, turtle) with what its kind wears (antlers, horns, tusks, a nose horn, a mane
// or a ruff, plates, stripes, spots, a bushy tail, wings, a crown of leaves, a crag on a shell, a mantis's blades,
// embers and auras), sized and coloured by its spec, and moving as it goes: legs stride, a serpent and a centipede
// wave along their length, a dragon swims the air, wings beat, a ghost drifts. A beast is built each frame out of a
// handful of unit shapes (a ball, a limb, a cone, a wing, a glowing ball), each one an instance of the crowd's
// MultiMesh of that shape, coloured by its instance: every beast in the place together is five draws.
internal sealed partial class Place3D
{
    /// <summary>A wing, flat, reaching out along +x (0 to 1) with its chord along z, feathered at its trailing edge; both faces.</summary>
    private static void WingMesh(Mesh3D m)
    {
        Vector3[] rim =
        {
            new(0, 0, 0.32f), new(0.35f, 0, 0.42f), new(0.7f, 0, 0.34f), new(1f, 0, 0.12f), new(0.92f, 0, -0.06f),
            new(0.78f, 0, -0.2f), new(0.66f, 0, -0.12f), new(0.52f, 0, -0.32f), new(0.38f, 0, -0.22f), new(0.22f, 0, -0.38f), new(0f, 0, -0.28f),
        };
        Vector3 hub = new(0.05f, 0, 0);
        for (int i = 0; i < rim.Length - 1; i++)
        {
            Color c = i % 2 == 0 ? Colors.White : Shade;
            m.TriFacing(hub, rim[i], rim[i + 1], Vector3.Up, c);
            m.TriFacing(hub, rim[i], rim[i + 1], Vector3.Down, c.Darkened(0.15f));
        }
    }

    private static readonly Color Ivory = Palette.Hex(0xd8c8a0), Leaf = Palette.Hex(0x4f7a34), LeafB = Palette.Hex(0x6a9a3a), Ember = Palette.Hex(0xff7a30);

    private sealed partial class Crowd
    {
        private Transform3D broot;
        private Dictionary<object, float> lifts = new(ReferenceEqualityComparer.Instance), liftsNext = new(ReferenceEqualityComparer.Instance);

        // --- The shapes, in the beast's own frame (facing +z, feet at y 0) -----------------------------------

        private void P(Part p, Transform3D local, Color c) => Add(p, broot * local, c);

        private void Ball(Vector3 c, Vector3 r, Color col) => P(Part.Ball, new Transform3D(Basis.FromScale(r), c), col);

        private void Ball(Vector3 c, float r, Color col) => Ball(c, new Vector3(r, r, r), col);

        private void Glow(Vector3 c, float r, Color col) => P(Part.Glow, new Transform3D(Basis.FromScale(new Vector3(r, r, r)), c), col);

        /// <summary>An axis frame whose z runs along <paramref name="dir"/> (x level, y up of it); right-handed.</summary>
        private static (Vector3 X, Vector3 Y, Vector3 Z) Frame(Vector3 dir)
        {
            Vector3 z = dir.LengthSquared() > 1e-10f ? dir.Normalized() : Vector3.Back;
            Vector3 x = Vector3.Up.Cross(z);
            x = x.LengthSquared() < 1e-6f ? Vector3.Right : x.Normalized();
            return (x, z.Cross(x), z);
        }

        /// <summary>A ball stretched along a direction: <paramref name="along"/> its half length that way, <paramref name="across"/> its radius.</summary>
        private void BallAlong(Vector3 c, Vector3 dir, float across, float along, Color col, float tall = -1f)
        {
            var (x, y, z) = Frame(dir);
            P(Part.Ball, new Transform3D(new Basis(x * across, y * (tall > 0 ? tall : across), z * along), c), col);
        }

        /// <summary>A limb (a tapering prism) from <paramref name="a"/> to <paramref name="b"/>.</summary>
        private void Limb(Vector3 a, Vector3 b, float r, Color col) => Along(Part.Limb, a, b, r, col);

        /// <summary>A cone from its base at <paramref name="a"/> to its tip at <paramref name="b"/>.</summary>
        private void Cone(Vector3 a, Vector3 b, float r, Color col) => Along(Part.Cone, a, b, r, col);

        private void Along(Part p, Vector3 a, Vector3 b, float r, Color col)
        {
            Vector3 d = b - a;
            if (d.LengthSquared() < 1e-8f)
                return;
            var (x, y, _) = Frame(d);
            // Columns: across, along (the shape's own y), across; turned so the frame is not mirrored.
            P(p, new Transform3D(new Basis(x * r, d, -y * r), a), col);
        }

        /// <summary>A wing from its root, reaching out to one side (<paramref name="side"/> ±1), raised by <paramref name="flap"/> radians.</summary>
        private void Wing(Vector3 root, float side, float span, float chord, float flap, Color col, float sweep = 0f)
        {
            var outward = new Vector3(side * MathF.Cos(flap), MathF.Sin(flap), -sweep).Normalized();
            Vector3 fwd = Vector3.Back; // +z
            Vector3 up = fwd.Cross(outward).Normalized() * side;
            P(Part.Wing, new Transform3D(new Basis(outward * span, up, fwd * chord), root), col);
        }

        // --- The beasts --------------------------------------------------------------------------------

        private void EndBeasts()
        {
            (lifts, liftsNext) = (liftsNext, lifts);
            liftsNext.Clear();
        }

        /// <summary>A beast standing (or walking) at a point, turned to <paramref name="yaw"/>.</summary>
        private void Beast(object key, Vector3 at, float yaw, Beasts.Spec b, bool hunts, bool moving, float phase, float time, int seed, float dt)
        {
            float s = Math.Clamp(b.Size, 0.5f, 2.6f);
            // Birds take to the air as they go and settle when they stop.
            float lift = 0f;
            if (b.Plan == Plan.Bird)
            {
                lifts.TryGetValue(key, out lift);
                lift = Mathf.MoveToward(lift, moving ? 1f : 0f, dt * 1.6f);
                liftsNext[key] = lift;
            }
            broot = new Transform3D(new Basis(Vector3.Up, yaw), at);
            Body(b, s, moving, phase, time, seed, lift, false);
            if (hunts)
                Add(Part.Ring, new Transform3D(Basis.Identity.Scaled(Vector3.One * (1f + 0.08f * MathF.Sin(time * 4f)) * Math.Max(1f, s * Reach(b.Plan))), at + new Vector3(0, 0.04f, 0)), Palette.Hex(0xb0302a));
        }

        /// <summary>A beast slain, on its back where it fell, legs to the sky.</summary>
        private void Carcass(Vector3 at, float yaw, Beasts.Spec b, int seed)
        {
            float s = Math.Clamp(b.Size, 0.5f, 2.6f);
            float tall = Height(b.Plan) * s;
            broot = new Transform3D(new Basis(Vector3.Up, yaw) * new Basis(Vector3.Back, Mathf.Pi - 0.45f), at + new Vector3(0, tall * 0.62f, 0));
            Body(b with { Aura = null, Embers = false }, s, false, 0f, 0f, seed, 0f, true);
        }

        /// <summary>How far a plan reaches from its middle (for the hunting ring), in its own lengths.</summary>
        private static float Reach(Plan p) => p switch { Plan.Serpent or Plan.Centipede => 1.4f, Plan.Dragon => 2f, Plan.Spider or Plan.Scorpion => 1.1f, _ => 1f };

        /// <summary>About how high a plan stands, at size 1 (metres).</summary>
        private static float Height(Plan p) => p switch
        {
            Plan.Serpent or Plan.Centipede => 0.3f,
            Plan.Spider or Plan.Scorpion or Plan.Insect => 0.5f,
            Plan.Turtle => 0.55f,
            Plan.Bird => 0.45f,
            Plan.Crane => 1.4f,
            Plan.Ape or Plan.Ghost => 1.5f,
            Plan.Dragon => 1.2f,
            _ => 0.9f,
        };

        private void Body(Beasts.Spec b, float s, bool moving, float ph, float time, int seed, float lift, bool dead)
        {
            float top = b.Plan switch
            {
                Plan.Four => Four(b, 1.45f * s, moving, ph, time, seed, dead),
                Plan.Serpent => Serpent(b, 2.4f * s, moving, ph, time, seed),
                Plan.Dragon => Dragon(b, 3.2f * s, moving, ph, time, seed),
                Plan.Scorpion => Scorpion(b, 1.3f * s, moving, ph, time),
                Plan.Spider => Spider(b, 1.15f * s, moving, ph, time),
                Plan.Insect => Insect(b, 1.0f * s, moving, ph, time),
                Plan.Centipede => Centipede(b, 2.1f * s, moving, ph, time, seed),
                Plan.Crane => Crane(b, 1.4f * s, moving, ph, time, seed),
                Plan.Bird => Bird(b, 0.75f * s, moving, ph, time, seed, lift, dead),
                Plan.Ape => Ape(b, 1.5f * s, moving, ph, time, seed),
                Plan.Ghost => Ghost(b, 1.5f * s, time, seed),
                Plan.Turtle => Turtle(b, 1.3f * s, moving, ph, time),
                _ => Four(b, 1.45f * s, moving, ph, time, seed, dead),
            };
            // Embers off a hellhound or a demon, motes of its aura off a spirit beast.
            if (b.Embers)
                for (int i = 0; i < 3; i++)
                {
                    float u = (time * 0.7f + i / 3f) % 1f;
                    Glow(new Vector3(MathF.Sin(time * 2f + i * 2.1f) * 0.25f * s, top + u * 0.7f * s, (i - 1) * 0.3f * s), 0.035f * s * (1f - u) + 0.01f, Ember);
                }
            if (b.Aura is { } aura)
                for (int i = 0; i < 4; i++)
                {
                    float u = (time * 0.6f + i / 4f) % 1f;
                    Glow(new Vector3(MathF.Cos(i * 1.7f + time) * 0.45f * s, top * 0.6f + u * 0.9f * s, MathF.Sin(i * 1.7f + time) * 0.45f * s), 0.05f * s * (1f - u) + 0.01f, aura);
                }
        }

        // --- Four-footed: wolf, deer, boar, tiger, leopard, goat, hound, lion, fox, rhino, pangolin, qilin, cat, behemoth

        private float Four(Beasts.Spec b, float L, bool moving, float ph, float time, int seed, bool dead)
        {
            float legH = L * (0.12f + b.Leg * 0.9f);
            float bodyR = L * (0.06f + b.Body * 0.3f);
            float half = L * 0.36f;
            bool heavy = b.Body >= 0.36f;
            float wide = bodyR * (heavy ? 1.05f : 0.82f);
            float bodyY = legH + bodyR * 0.75f;
            float g = moving ? 1f : 0f;
            float breathe = 1f + 0.015f * MathF.Sin(time * 2.4f + seed);

            // Body: haunch, barrel, a deeper chest; the pale belly under it.
            Ball(new Vector3(0, bodyY, -half * 0.1f), new Vector3(wide, bodyR * breathe, half * 0.85f), b.Coat);
            Ball(new Vector3(0, bodyY + bodyR * 0.08f, half * 0.5f), new Vector3(wide * 1.04f, bodyR * 1.08f, half * 0.52f), b.Coat);
            Ball(new Vector3(0, bodyY - bodyR * 0.42f, half * 0.05f), new Vector3(wide * 0.78f, bodyR * 0.62f, half * 0.75f), b.Belly);

            // Legs: diagonal pairs together; a hind leg's hock bends back, a foreleg's knee forward.
            float lr = L * 0.042f * (heavy ? 1.5f : 1f);
            foreach (var (sx, sz, off) in new[] { (-1f, 1f, 0f), (1f, 1f, MathF.PI), (-1f, -1f, MathF.PI), (1f, -1f, 0f) })
            {
                var hip = new Vector3(sx * wide * 0.6f, bodyY - bodyR * 0.2f, sz * half * 0.72f);
                float swing = dead ? 0.25f * sz : MathF.Sin(ph + off) * 0.5f * g;
                float raise = dead ? 0f : MathF.Max(0f, MathF.Cos(ph + off)) * 0.22f * legH * g;
                float reach = hip.Y;
                var foot = new Vector3(sx * wide * 0.62f, raise, hip.Z + MathF.Sin(swing) * reach);
                var knee = (hip + foot) / 2f + new Vector3(0, 0, sz > 0 ? 0.06f * legH : -0.14f * legH);
                Limb(hip, knee, lr * 1.35f, b.Coat.Darkened(0.05f));
                Limb(knee, foot, lr, b.Coat.Darkened(0.1f));
                Ball(foot + new Vector3(0, lr * 0.6f, lr * 0.5f), new Vector3(lr * 1.2f, lr * 0.75f, lr * 1.5f), b.Dark);
            }

            // Neck and head; a grazing beast lowers its head when still.
            bool grazing = !moving && !dead && (b.Antlers || b.Horns) && MathF.Sin(time * 0.7f + seed) > 0.3f;
            float hr = L * 0.095f;
            var neckBase = new Vector3(0, bodyY + bodyR * 0.35f, half * 0.8f);
            Vector3 head = grazing
                ? new Vector3(0, legH * 0.3f + hr, half + L * 0.24f)
                : new Vector3(0, bodyY + bodyR + L * (b.Antlers ? 0.17f : 0.09f), half + L * 0.15f);
            Vector3 fwd = (grazing ? new Vector3(0, -0.75f, 0.65f) : new Vector3(0, -0.22f, 1f)).Normalized();
            Vector3 right = Vector3.Right, up = fwd.Cross(right).Normalized();
            Limb(neckBase, head, hr * 0.78f, b.Coat);
            Ball(head, new Vector3(hr * 0.82f, hr * 0.88f, hr), b.Coat);
            Vector3 snout = head + fwd * hr * 1.15f - up * hr * 0.15f;
            BallAlong(snout, fwd, hr * 0.48f, hr * 0.7f, b.Belly);
            Ball(snout + fwd * hr * 0.66f, hr * 0.2f, b.Dark);
            foreach (float sd in new[] { -1f, 1f })
            {
                Ball(head + right * sd * hr * 0.55f + up * hr * 0.25f + fwd * hr * 0.55f, hr * 0.12f, Palette.Hex(0x14100c));
                // Ears.
                Vector3 eb = head + right * sd * hr * 0.5f + up * hr * 0.62f - fwd * hr * 0.15f;
                float ear = Math.Clamp(b.Ears, 0.4f, 1.6f);
                Cone(eb, eb + (up * 1.0f + right * sd * 0.25f - fwd * 0.2f) * hr * 0.75f * ear, hr * 0.26f * MathF.Min(1.2f, ear), b.Coat.Darkened(0.08f));
                if (b.Antlers)
                {
                    Vector3 a0 = head + right * sd * hr * 0.32f + up * hr * 0.75f;
                    Vector3 a1 = a0 + (up * 1.3f + right * sd * 0.55f - fwd * 0.35f) * hr * 1.2f;
                    Vector3 a2 = a1 + (up * 1.1f + right * sd * 0.2f - fwd * 0.25f) * hr;
                    Limb(a0, a1, hr * 0.1f, Ivory);
                    Limb(a1, a2, hr * 0.08f, Ivory);
                    Limb(a1, a1 + (fwd * 0.7f + up * 0.6f) * hr * 0.8f, hr * 0.07f, Ivory);
                    Limb(a0 + (a1 - a0) * 0.45f, a0 + (a1 - a0) * 0.45f + (fwd * 0.6f + up * 0.5f + right * sd * 0.2f) * hr * 0.7f, hr * 0.07f, Ivory);
                }
                if (b.Horns)
                {
                    Vector3 h0 = head + right * sd * hr * 0.36f + up * hr * 0.6f;
                    Vector3 h1 = h0 + (up * 0.85f - fwd * 0.55f + right * sd * 0.25f) * hr;
                    Color hc = b.Dark.Lightened(0.3f);
                    Limb(h0, h1, hr * 0.17f, hc);
                    Cone(h1, h1 + (-fwd * 0.8f + up * 0.15f + right * sd * 0.2f) * hr, hr * 0.14f, hc);
                }
                if (b.Tusks)
                {
                    Vector3 t0 = snout + right * sd * hr * 0.3f - up * hr * 0.12f;
                    Cone(t0, t0 + (fwd * 0.45f + up * 0.6f + right * sd * 0.15f) * hr * (heavy ? 1.1f : 0.8f), hr * 0.1f, Ivory);
                }
            }
            if (b.NoseHorn)
            {
                Vector3 n0 = snout + up * hr * 0.3f;
                Cone(n0, n0 + (up * 1.0f + fwd * 0.35f) * hr * 1.2f, hr * 0.24f, Palette.Hex(0xcfc4a8));
            }
            if (b.Ruff)
                BallAlong(head - fwd * hr * 0.35f, fwd, hr * 1.45f, hr * 1.0f, b.Dark);
            if (b.Mane)
                for (int i = 0; i < 4; i++)
                {
                    float u = i / 3f;
                    Ball(neckBase.Lerp(head, u * 0.85f) + up * hr * 0.55f - fwd * hr * 0.1f, hr * (0.5f - 0.1f * u), b.Dark);
                }

            // Tail.
            float wag = MathF.Sin(time * (moving ? 6f : 2f) + seed) * 0.4f;
            var root = new Vector3(0, bodyY + bodyR * 0.35f, -half * 0.95f);
            Vector3 tdir = new Vector3(MathF.Sin(wag) * 0.5f, b.Bushy ? -0.35f : -0.55f, -1f).Normalized();
            if (b.Bushy)
                BallAlong(root + tdir * L * b.Tail * 0.5f, tdir, L * 0.065f, L * b.Tail * 0.5f, b.Coat.Darkened(0.06f));
            else if (b.Tail > 0.12f)
            {
                Vector3 tip = root + tdir * L * b.Tail * 0.6f + new Vector3(0, L * b.Tail * 0.25f, 0);
                Limb(root, tip, L * 0.022f, b.Coat);
                if (b.Stripes)
                    Ball(tip, L * 0.024f, b.Dark);
            }
            else
                Ball(root + new Vector3(0, 0, -L * 0.02f), L * 0.045f, b.Belly);

            // Marks: stripes ringing the body, spots on it, plates down the back.
            if (b.Stripes)
                for (int i = 0; i < 5; i++)
                {
                    float z = -half * 0.75f + i * half * 0.36f;
                    Ball(new Vector3(0, bodyY + bodyR * 0.12f, z), new Vector3(wide * 1.03f, bodyR * 0.96f, L * 0.016f), b.Dark);
                }
            if (b.Spots)
                for (int i = 0; i < 8; i++)
                {
                    float a = (i % 2 == 0 ? 1f : -1f) * (0.5f + 0.5f * Mesh3D.Hash(seed + i, 3));
                    float z = -half * 0.7f + i * half * 0.2f;
                    Ball(new Vector3(MathF.Sin(a) * wide * 0.97f, bodyY + MathF.Cos(a) * bodyR * 0.95f, z), L * 0.026f, b.Antlers ? b.Belly : b.Dark);
                }
            if (b.Plates)
                for (int i = 0; i < 5; i++)
                {
                    float z = -half * 0.65f + i * half * 0.32f;
                    var pb = new Vector3(0, bodyY + bodyR * 0.88f, z);
                    Cone(pb, pb + new Vector3(0, bodyR * 0.4f, -bodyR * 0.15f), bodyR * 0.24f, b.Dark);
                }
            if (b.Wings)
            {
                float flap = moving ? MathF.Sin(time * 7f) * 0.5f + 0.2f : 0.35f;
                foreach (float sd in new[] { -1f, 1f })
                    Wing(new Vector3(sd * wide * 0.7f, bodyY + bodyR * 0.6f, half * 0.35f), sd, L * 0.75f, L * 0.45f, flap, b.Coat.Darkened(0.1f), 0.3f);
            }
            return head.Y + hr;
        }

        // --- Serpent ---------------------------------------------------------------------------------------

        private float Serpent(Beasts.Spec b, float L, bool moving, float ph, float time, int seed)
        {
            const int Segs = 12;
            float r0 = L * 0.045f;
            float wp = moving ? ph * 0.8f : time * 1.1f + seed;
            float amp = moving ? 0.085f : 0.05f;
            var pts = new Vector3[Segs];
            for (int i = 0; i < Segs; i++)
            {
                float t = i / (Segs - 1f);
                float z = L * 0.42f - t * L;
                float x = MathF.Sin(t * 7f - wp) * L * amp * (0.35f + t);
                float r = r0 * (1f - 0.7f * t * t);
                pts[i] = new Vector3(x, r * 0.85f, z);
            }
            // The head reared a little off the ground.
            pts[0].Y += L * 0.09f;
            pts[1].Y += L * 0.035f;
            for (int i = 1; i < Segs; i++)
            {
                float t = i / (Segs - 1f);
                float r = r0 * (1f - 0.7f * t * t);
                Vector3 d = pts[i - 1] - pts[i];
                BallAlong((pts[i - 1] + pts[i]) / 2f, d, r, d.Length() * 0.62f, i % 3 == 1 ? b.Dark : b.Coat, r * 0.85f);
                if (i % 2 == 0)
                    BallAlong((pts[i - 1] + pts[i]) / 2f - new Vector3(0, r * 0.35f, 0), d, r * 0.8f, d.Length() * 0.5f, b.Belly, r * 0.5f);
            }
            Vector3 head = pts[0] + new Vector3(0, 0, r0 * 1.2f);
            Vector3 fwd = (pts[0] - pts[1]).Normalized();
            fwd = new Vector3(fwd.X, 0.1f, Math.Max(fwd.Z, 0.4f)).Normalized();
            BallAlong(head, fwd, r0 * 1.25f, r0 * 1.7f, b.Coat, r0 * 0.85f);
            foreach (float sd in new[] { -1f, 1f })
                Ball(head + new Vector3(sd * r0 * 0.8f, r0 * 0.45f, r0 * 0.5f), r0 * 0.22f, Palette.Hex(0xe8c040));
            if (MathF.Sin(time * 3f + seed) > 0.75f)
                Limb(head + fwd * r0 * 1.6f, head + fwd * r0 * 3.2f, r0 * 0.08f, Palette.Hex(0xb0302a));
            return head.Y + r0;
        }

        // --- Dragon ----------------------------------------------------------------------------------------

        private float Dragon(Beasts.Spec b, float L, bool moving, float ph, float time, int seed)
        {
            const int Segs = 14;
            float r0 = L * 0.05f;
            float wp = moving ? ph * 0.6f : time * 0.9f + seed;
            float fly = L * 0.16f + MathF.Sin(time * 1.3f + seed) * L * 0.02f;
            var pts = new Vector3[Segs];
            for (int i = 0; i < Segs; i++)
            {
                float t = i / (Segs - 1f);
                pts[i] = new Vector3(MathF.Sin(t * 5f - wp) * L * 0.05f, fly + MathF.Sin(t * 6f - wp * 1.3f) * L * 0.05f * t, L * 0.45f - t * L);
            }
            for (int i = 1; i < Segs; i++)
            {
                float t = i / (Segs - 1f);
                float r = r0 * (1.05f - 0.75f * t);
                Vector3 d = pts[i - 1] - pts[i], c = (pts[i - 1] + pts[i]) / 2f;
                BallAlong(c, d, r, d.Length() * 0.65f, b.Coat);
                BallAlong(c - new Vector3(0, r * 0.45f, 0), d, r * 0.8f, d.Length() * 0.55f, b.Belly, r * 0.5f);
                if (i % 2 == 1)
                    Cone(c + new Vector3(0, r * 0.8f, 0), c + new Vector3(0, r * 1.6f, -r * 0.5f), r * 0.32f, b.Dark);
            }
            // Four short legs reaching down, clawing the air as it swims.
            foreach (int seg in new[] { 3, 8 })
                foreach (float sd in new[] { -1f, 1f })
                {
                    Vector3 hip = pts[seg] + new Vector3(sd * r0 * 0.8f, -r0 * 0.3f, 0);
                    float sw = MathF.Sin(wp * 2f + seg + (sd > 0 ? MathF.PI : 0f)) * 0.4f;
                    Vector3 foot = hip + new Vector3(sd * r0 * 1.4f, -r0 * 2.2f, MathF.Sin(sw) * r0 * 2f);
                    Limb(hip, foot, r0 * 0.3f, b.Coat.Darkened(0.08f));
                    Cone(foot, foot + new Vector3(0, -r0 * 0.5f, r0 * 0.4f), r0 * 0.25f, Ivory);
                }
            // The head: long snout, whiskers, horns, a mane.
            Vector3 fwd = (pts[0] - pts[1]).Normalized();
            Vector3 head = pts[0] + fwd * r0 * 1.2f;
            Vector3 up = Vector3.Up;
            BallAlong(head, fwd, r0 * 1.15f, r0 * 1.4f, b.Coat, r0 * 1.0f);
            BallAlong(head + fwd * r0 * 1.5f - up * r0 * 0.15f, fwd, r0 * 0.7f, r0 * 1.0f, b.Belly, r0 * 0.55f);
            Vector3 side = up.Cross(fwd).Normalized();
            foreach (float sd in new[] { -1f, 1f })
            {
                Ball(head + side * sd * r0 * 0.7f + up * r0 * 0.4f + fwd * r0 * 0.5f, r0 * 0.18f, Palette.Hex(0xe8c040));
                Vector3 w0 = head + fwd * r0 * 2.2f + side * sd * r0 * 0.4f;
                Vector3 w1 = w0 + (side * sd * 1.5f - fwd * 0.6f) * r0 * 1.6f + new Vector3(0, MathF.Sin(time * 2f + sd) * r0 * 0.5f, 0);
                Limb(w0, w1, r0 * 0.06f, b.Belly);
                Limb(w1, w1 + (side * sd * 0.6f - fwd * 1.4f - up * 0.4f) * r0 * 1.4f, r0 * 0.05f, b.Belly);
                if (b.Horns)
                {
                    Vector3 h0 = head + side * sd * r0 * 0.5f + up * r0 * 0.7f;
                    Limb(h0, h0 + (up * 0.9f - fwd * 1.1f + side * sd * 0.3f) * r0 * 1.4f, r0 * 0.14f, Ivory);
                }
                Ball(head - fwd * r0 * 0.6f + up * r0 * 0.7f + side * sd * r0 * 0.3f, r0 * 0.55f, b.Dark);
            }
            if (b.Wings)
            {
                float flap = MathF.Sin(time * 3f) * 0.55f + 0.25f;
                foreach (float sd in new[] { -1f, 1f })
                    Wing(pts[3] + new Vector3(sd * r0 * 0.8f, r0 * 0.6f, 0), sd, L * 0.45f, L * 0.3f, flap, b.Coat.Darkened(0.12f), 0.3f);
            }
            return fly + r0 * 2f;
        }

        // --- Scorpion --------------------------------------------------------------------------------------

        private float Scorpion(Beasts.Spec b, float L, bool moving, float ph, float time)
        {
            float g = moving ? 1f : 0f;
            float y = L * 0.2f;
            BallAlong(new Vector3(0, y, L * 0.08f), Vector3.Back, L * 0.16f, L * 0.2f, b.Coat, L * 0.08f);
            for (int i = 0; i < 3; i++)
                BallAlong(new Vector3(0, y - i * L * 0.005f, -L * 0.12f - i * L * 0.09f), Vector3.Back, L * (0.14f - i * 0.015f), L * 0.06f, i % 2 == 0 ? b.Coat : b.Belly, L * 0.07f);
            // The tail, curled up and over, its sting poised.
            var tb = new Vector3(0, y, -L * 0.36f);
            float R = L * 0.24f, sway = MathF.Sin(time * 2f) * 0.12f;
            Vector3 prev = tb;
            for (int k = 1; k <= 6; k++)
            {
                float th = k / 6f * 3.4f + sway;
                var p = tb + new Vector3(0, R - R * MathF.Cos(th), -R * MathF.Sin(th));
                BallAlong((prev + p) / 2f, p - prev, L * (0.055f - k * 0.004f), (p - prev).Length() * 0.6f, k % 2 == 0 ? b.Coat : b.Belly);
                prev = p;
            }
            Cone(prev, prev + new Vector3(0, -L * 0.05f, L * 0.1f), L * 0.035f, b.Dark);
            // Pincers.
            foreach (float sd in new[] { -1f, 1f })
            {
                float snap = MathF.Max(0f, MathF.Sin(time * 3f + sd)) * 0.3f;
                Vector3 s0 = new(sd * L * 0.1f, y, L * 0.24f), s1 = new(sd * L * 0.24f, y + L * 0.03f, L * 0.36f), s2 = new(sd * L * 0.18f, y + L * 0.02f, L * 0.52f);
                Limb(s0, s1, L * 0.03f, b.Coat);
                Limb(s1, s2, L * 0.03f, b.Coat);
                BallAlong(s2, Vector3.Back, L * 0.06f, L * 0.09f, b.Coat.Darkened(0.05f), L * 0.045f);
                Cone(s2 + new Vector3(0, 0, L * 0.06f), s2 + new Vector3(-sd * L * 0.04f * (1f + snap), 0, L * 0.16f), L * 0.022f, b.Dark);
            }
            SpiderLegs(b, L, 0.12f, y, new[] { 0.14f, 0.04f, -0.06f, -0.16f }, 0.42f, 0.26f, ph, g, b.Coat.Darkened(0.12f));
            return y + R * 1.6f;
        }

        /// <summary>Four legs a side (spiders, scorpions), stepping in waves: hip, a high knee, a foot out on the ground.</summary>
        private void SpiderLegs(Beasts.Spec b, float L, float hipOut, float hipY, float[] zs, float reach, float kneeY, float ph, float g, Color col)
        {
            for (int i = 0; i < zs.Length; i++)
                foreach (float sd in new[] { -1f, 1f })
                {
                    float off = i * MathF.PI / 2f + (sd > 0 ? MathF.PI : 0f);
                    float sw = MathF.Sin(ph * 1.4f + off) * L * 0.07f * g;
                    float rise = MathF.Max(0f, MathF.Cos(ph * 1.4f + off)) * L * 0.05f * g;
                    float spread = (zs[i] - zs.Average()) * 1.6f;
                    var hip = new Vector3(sd * L * hipOut, hipY, L * zs[i]);
                    var knee = new Vector3(sd * L * (hipOut + reach * 0.45f), L * kneeY + rise, L * (zs[i] + spread * 0.4f) + sw * 0.5f);
                    var foot = new Vector3(sd * L * (hipOut + reach), rise * 0.5f, L * (zs[i] + spread) + sw);
                    Limb(hip, knee, L * 0.022f, col);
                    Limb(knee, foot, L * 0.017f, col);
                }
        }

        // --- Spider ----------------------------------------------------------------------------------------

        private float Spider(Beasts.Spec b, float L, bool moving, float ph, float time)
        {
            float g = moving ? 1f : 0f;
            float y = L * 0.28f + MathF.Abs(MathF.Sin(ph * 1.4f)) * L * 0.01f * g;
            Ball(new Vector3(0, y + L * 0.08f, -L * 0.24f), new Vector3(L * 0.23f, L * 0.2f, L * 0.28f), b.Coat);
            Ball(new Vector3(0, y + L * 0.2f, -L * 0.24f), new Vector3(L * 0.09f, L * 0.08f, L * 0.16f), b.Belly);
            Ball(new Vector3(0, y, L * 0.1f), new Vector3(L * 0.14f, L * 0.1f, L * 0.15f), b.Coat.Darkened(0.06f));
            for (int i = 0; i < 4; i++)
                Ball(new Vector3((i - 1.5f) * L * 0.035f, y + L * 0.06f, L * 0.23f), L * 0.018f, Palette.Hex(0xb02020));
            foreach (float sd in new[] { -1f, 1f })
                Cone(new Vector3(sd * L * 0.04f, y - L * 0.03f, L * 0.22f), new Vector3(sd * L * 0.02f, y - L * 0.12f, L * 0.26f), L * 0.025f, b.Dark);
            SpiderLegs(b, L, 0.1f, y, new[] { 0.2f, 0.12f, 0.04f, -0.05f }, 0.55f, 0.48f, ph, g, b.Dark);
            return y + L * 0.28f;
        }

        // --- Insect: mantis, cicada --------------------------------------------------------------------------

        private float Insect(Beasts.Spec b, float L, bool moving, float ph, float time)
        {
            float g = moving ? 1f : 0f;
            float y = L * 0.22f;
            BallAlong(new Vector3(0, y + L * 0.02f, -L * 0.2f), new Vector3(0, 0.12f, -1f), L * 0.09f, L * 0.26f, b.Coat);
            BallAlong(new Vector3(0, y, -L * 0.2f), new Vector3(0, 0.12f, -1f), L * 0.06f, L * 0.22f, b.Belly, L * 0.05f);
            Vector3 thorax = new(0, y + (b.Blades ? L * 0.1f : 0f), L * 0.08f);
            Limb(new Vector3(0, y, -L * 0.02f), thorax + new Vector3(0, L * 0.06f, L * 0.08f), L * 0.045f, b.Coat);
            Vector3 head = thorax + new Vector3(0, b.Blades ? L * 0.14f : L * 0.06f, L * 0.16f);
            Ball(head, new Vector3(L * 0.08f, L * 0.06f, L * 0.06f), b.Coat);
            foreach (float sd in new[] { -1f, 1f })
            {
                Ball(head + new Vector3(sd * L * 0.07f, L * 0.02f, 0), L * 0.035f, b.Dark);
                Vector3 an = head + new Vector3(sd * L * 0.03f, L * 0.05f, L * 0.03f);
                Limb(an, an + new Vector3(sd * L * 0.12f, L * 0.18f, L * 0.18f + MathF.Sin(time * 3f + sd) * L * 0.03f), L * 0.006f, b.Dark);
            }
            // Six legs; a mantis holds its first pair up, folded, its blades ready.
            float[] zs = b.Blades ? new[] { 0.02f, -0.12f } : new[] { 0.1f, 0.0f, -0.1f };
            for (int i = 0; i < zs.Length; i++)
                foreach (float sd in new[] { -1f, 1f })
                {
                    float off = i * 2.1f + (sd > 0 ? MathF.PI : 0f);
                    float sw = MathF.Sin(ph * 1.5f + off) * L * 0.06f * g;
                    var hip = new Vector3(sd * L * 0.04f, y, L * zs[i]);
                    var knee = new Vector3(sd * L * 0.2f, y + L * 0.12f, L * zs[i] + sw * 0.4f);
                    var foot = new Vector3(sd * L * 0.3f, 0, L * (zs[i] + (zs[i] - 0f) * 0.8f) + sw);
                    Limb(hip, knee, L * 0.014f, b.Coat.Darkened(0.1f));
                    Limb(knee, foot, L * 0.011f, b.Coat.Darkened(0.1f));
                }
            if (b.Blades)
                foreach (float sd in new[] { -1f, 1f })
                {
                    float strike = MathF.Max(0f, MathF.Sin(time * 1.3f + sd)) > 0.95f ? 0.4f : 0f;
                    Vector3 sh = thorax + new Vector3(sd * L * 0.05f, L * 0.08f, L * 0.08f);
                    Vector3 el = sh + new Vector3(sd * L * 0.04f, L * 0.06f, L * (0.16f + strike * 0.2f));
                    Vector3 tip = el + new Vector3(0, -L * 0.14f, -L * 0.04f + strike * L * 0.15f);
                    Limb(sh, el, L * 0.025f, b.Coat);
                    Limb(el, tip, L * 0.02f, b.Belly);
                }
            if (b.Wings)
                foreach (float sd in new[] { -1f, 1f })
                {
                    float flap = moving ? MathF.Sin(time * 38f) * 0.5f + 0.3f : -0.35f;
                    Wing(new Vector3(sd * L * 0.04f, y + L * 0.08f, L * 0.02f), sd, L * 0.42f, L * 0.18f, flap, new Color(b.Belly.Lightened(0.35f), 1f), 1.6f);
                }
            return head.Y + L * 0.05f;
        }

        // --- Centipede -------------------------------------------------------------------------------------

        private float Centipede(Beasts.Spec b, float L, bool moving, float ph, float time, int seed)
        {
            const int Segs = 14;
            float g = moving ? 1f : 0.25f;
            float wp = moving ? ph * 0.9f : time + seed;
            float r = L * 0.04f;
            var pts = new Vector3[Segs];
            for (int i = 0; i < Segs; i++)
            {
                float t = i / (Segs - 1f);
                pts[i] = new Vector3(MathF.Sin(t * 6f - wp) * L * 0.05f, r * 1.4f, L * 0.45f - t * L);
            }
            for (int i = 1; i < Segs; i++)
            {
                Vector3 d = pts[i - 1] - pts[i], c = (pts[i - 1] + pts[i]) / 2f;
                BallAlong(c, d, r * 1.25f, d.Length() * 0.6f, i % 2 == 0 ? b.Coat : b.Dark, r);
                Vector3 side = Vector3.Up.Cross(d).Normalized();
                foreach (float sd in new[] { -1f, 1f })
                {
                    float sw = MathF.Sin(wp * 3f + i * 0.9f + (sd > 0 ? MathF.PI : 0f)) * r * 1.2f * g;
                    Vector3 hip = c + side * sd * r;
                    Vector3 foot = c + side * sd * r * 3.2f + d.Normalized() * sw;
                    foot.Y = 0f;
                    Limb(hip, foot, r * 0.22f, b.Belly);
                }
            }
            Vector3 fwd = (pts[0] - pts[1]).Normalized();
            Vector3 head = pts[0] + fwd * r;
            BallAlong(head, fwd, r * 1.3f, r * 1.2f, b.Coat.Darkened(0.1f), r * 0.9f);
            Vector3 s2 = Vector3.Up.Cross(fwd).Normalized();
            foreach (float sd in new[] { -1f, 1f })
            {
                Cone(head + s2 * sd * r * 0.6f + fwd * r * 0.8f, head + s2 * sd * r * 0.2f + fwd * r * 2.2f, r * 0.25f, b.Belly);
                Limb(head + s2 * sd * r * 0.5f + Vector3.Up * r * 0.5f, head + (s2 * sd * 1.2f + fwd * 2.4f + Vector3.Up * 0.8f) * r * 2f, r * 0.08f, b.Dark);
            }
            return r * 2.5f;
        }

        // --- Crane -----------------------------------------------------------------------------------------

        private float Crane(Beasts.Spec b, float H, bool moving, float ph, float time, int seed)
        {
            float g = moving ? 1f : 0f;
            float bodyY = H * 0.62f;
            Ball(new Vector3(0, bodyY, 0), new Vector3(H * 0.13f, H * 0.12f, H * 0.22f), b.Coat);
            Ball(new Vector3(0, bodyY + H * 0.02f, -H * 0.2f), new Vector3(H * 0.1f, H * 0.07f, H * 0.12f), b.Dark);
            // Wings folded close, now and then half spread.
            float spread = MathF.Max(0f, MathF.Sin(time * 0.4f + seed)) > 0.97f ? 0.6f : 0f;
            foreach (float sd in new[] { -1f, 1f })
                Wing(new Vector3(sd * H * 0.08f, bodyY + H * 0.06f, H * 0.06f), sd, H * (0.25f + spread * 0.4f), H * 0.26f, -1.15f + spread * 1.4f, b.Coat, 1.4f - spread);
            // The neck in an S, the head, the long beak, the red crown.
            Vector3 n0 = new(0, bodyY + H * 0.06f, H * 0.17f), n1 = new(0, bodyY + H * 0.24f, H * 0.2f), n2 = new(0, bodyY + H * 0.38f, H * 0.26f);
            float bobb = moving ? MathF.Sin(ph) * H * 0.02f : 0f;
            n2.Z += bobb;
            Limb(n0, n1, H * 0.035f, b.Coat);
            Limb(n1, n2, H * 0.028f, b.Dark);
            Ball(n2, new Vector3(H * 0.04f, H * 0.04f, H * 0.055f), b.Coat);
            Ball(n2 + new Vector3(0, H * 0.035f, -H * 0.005f), H * 0.02f, Palette.Hex(0xc8302a));
            Cone(n2 + new Vector3(0, 0, H * 0.04f), n2 + new Vector3(0, -H * 0.02f, H * 0.17f), H * 0.014f, Palette.Hex(0x6a6a4a));
            // Long legs, stalking.
            foreach (float sd in new[] { -1f, 1f })
            {
                float off = sd > 0 ? 0f : MathF.PI;
                float sw = MathF.Sin(ph * 0.8f + off) * 0.45f * g;
                float raise = MathF.Max(0f, MathF.Cos(ph * 0.8f + off)) * H * 0.08f * g;
                var hip = new Vector3(sd * H * 0.05f, bodyY - H * 0.06f, 0);
                var foot = new Vector3(sd * H * 0.06f, raise, MathF.Sin(sw) * H * 0.4f);
                var knee = (hip + foot) / 2f + new Vector3(0, raise * 0.5f, -H * 0.05f);
                Limb(hip, knee, H * 0.012f, Palette.Hex(0x2a2a2a));
                Limb(knee, foot, H * 0.01f, Palette.Hex(0x2a2a2a));
                Cone(foot, foot + new Vector3(0, 0.005f, H * 0.07f), H * 0.012f, Palette.Hex(0x2a2a2a));
            }
            return n2.Y + H * 0.05f;
        }

        // --- Bird: crow, eagle, phoenix ---------------------------------------------------------------------

        private float Bird(Beasts.Spec b, float S, bool moving, float ph, float time, int seed, float lift, bool dead)
        {
            float fly = lift * (1.0f + 0.12f * MathF.Sin(time * 2.2f + seed));
            float hop = !moving && lift < 0.05f && !dead ? MathF.Max(0f, MathF.Sin(time * 3f + seed)) * 0.03f : 0f;
            float y = S * 0.32f + fly + hop;
            Ball(new Vector3(0, y, 0), new Vector3(S * 0.13f, S * 0.12f, S * 0.24f), b.Coat);
            Ball(new Vector3(0, y - S * 0.04f, S * 0.04f), new Vector3(S * 0.1f, S * 0.08f, S * 0.16f), b.Belly);
            Vector3 head = new(0, y + S * 0.12f - lift * S * 0.06f, S * 0.22f);
            Ball(head, S * 0.085f, b.Coat);
            Cone(head + new Vector3(0, -S * 0.01f, S * 0.07f), head + new Vector3(0, -S * 0.04f, S * 0.17f), S * 0.03f, Palette.Hex(0xd8a840));
            foreach (float sd in new[] { -1f, 1f })
                Ball(head + new Vector3(sd * S * 0.06f, S * 0.02f, S * 0.04f), S * 0.016f, Palette.Hex(0x14100c));
            // Wings: beating aloft, folded at rest.
            float flap = lift > 0.05f ? MathF.Sin(time * 11f + seed) * 0.75f * lift + (1f - lift) * -1.2f : -1.2f;
            float span = lift > 0.05f ? S * 0.7f : S * 0.32f;
            foreach (float sd in new[] { -1f, 1f })
                Wing(new Vector3(sd * S * 0.09f, y + S * 0.05f, S * 0.04f), sd, span, S * 0.3f, dead ? 0.1f : flap, b.Coat.Darkened(0.08f), lift > 0.05f ? 0.1f : 1.5f);
            // Tail, and a phoenix's long plumes.
            Ball(new Vector3(0, y + S * 0.02f, -S * 0.28f), new Vector3(S * 0.1f, S * 0.025f, S * 0.14f), b.Dark);
            if (b.Plumes)
                for (int i = 0; i < 3; i++)
                {
                    float sway = MathF.Sin(time * 2f + i) * S * 0.08f;
                    Vector3 p0 = new((i - 1) * S * 0.04f, y, -S * 0.3f), p1 = p0 + new Vector3((i - 1) * S * 0.1f + sway, -S * 0.08f, -S * 0.45f);
                    Limb(p0, p1, S * 0.02f, b.Belly);
                    Ball(p1, new Vector3(S * 0.04f, S * 0.015f, S * 0.07f), b.Coat);
                }
            if (lift < 0.5f)
                foreach (float sd in new[] { -1f, 1f })
                    Limb(new Vector3(sd * S * 0.05f, y - S * 0.1f, 0), new Vector3(sd * S * 0.05f, Math.Max(0f, fly + hop), S * 0.02f), S * 0.012f, Palette.Hex(0x4a3a20));
            return head.Y + S * 0.1f;
        }

        // --- Ape: ape, treant, demon -----------------------------------------------------------------------

        private float Ape(Beasts.Spec b, float H, bool moving, float ph, float time, int seed)
        {
            float g = moving ? 1f : 0f;
            float sway = MathF.Sin(ph) * 0.04f * g;
            float hipY = H * 0.46f;
            var chest = new Vector3(sway * H, H * 0.8f, H * 0.06f);
            Ball(new Vector3(0, hipY + H * 0.08f, -H * 0.06f), new Vector3(H * 0.17f, H * 0.14f, H * 0.14f), b.Coat);
            BallAlong(chest, new Vector3(0, 1f, 0.35f), H * 0.21f, H * 0.24f, b.Coat, H * 0.17f);
            Ball(chest + new Vector3(0, -H * 0.02f, H * 0.12f), new Vector3(H * 0.13f, H * 0.16f, H * 0.07f), b.Belly);
            var head = chest + new Vector3(0, H * 0.3f, H * 0.08f);
            Ball(head, new Vector3(H * 0.11f, H * 0.11f, H * 0.11f), b.Coat);
            Ball(head + new Vector3(0, -H * 0.02f, H * 0.08f), new Vector3(H * 0.07f, H * 0.06f, H * 0.05f), b.Belly);
            foreach (float sd in new[] { -1f, 1f })
                Ball(head + new Vector3(sd * H * 0.04f, H * 0.02f, H * 0.1f), H * 0.014f, b.Embers ? Ember : Palette.Hex(0x14100c));
            Ball(head + new Vector3(0, H * 0.045f, H * 0.08f), new Vector3(H * 0.08f, H * 0.018f, H * 0.03f), b.Dark);
            if (b.Horns)
                foreach (float sd in new[] { -1f, 1f })
                {
                    Vector3 h0 = head + new Vector3(sd * H * 0.07f, H * 0.07f, 0);
                    Cone(h0, h0 + new Vector3(sd * H * 0.06f, H * 0.14f, -H * 0.03f), H * 0.025f, b.Dark.Lightened(0.3f));
                }
            // Long arms swinging, knuckles to the ground as it goes; short legs.
            foreach (float sd in new[] { -1f, 1f })
            {
                float off = sd > 0 ? 0f : MathF.PI;
                float sw = MathF.Sin(ph + off) * 0.55f * g;
                var sh = chest + new Vector3(sd * H * 0.22f, H * 0.12f, 0);
                var hand = sh + new Vector3(sd * H * 0.06f, -H * 0.68f + (moving ? 0f : H * 0.1f), MathF.Sin(sw) * H * 0.35f + H * 0.08f);
                hand.Y = Math.Max(hand.Y, H * 0.02f);
                var elbow = (sh + hand) / 2f + new Vector3(sd * H * 0.05f, 0, -H * 0.05f);
                Limb(sh, elbow, H * 0.055f, b.Coat);
                Limb(elbow, hand, H * 0.045f, b.Coat.Darkened(0.06f));
                Ball(hand, H * 0.05f, b.Dark);
                float lsw = -MathF.Sin(ph + off) * 0.45f * g;
                var hip = new Vector3(sd * H * 0.1f, hipY, -H * 0.06f);
                var foot = new Vector3(sd * H * 0.12f, MathF.Max(0f, -MathF.Cos(ph + off)) * H * 0.05f * g, -H * 0.04f + MathF.Sin(lsw) * H * 0.3f);
                var knee = (hip + foot) / 2f + new Vector3(sd * H * 0.03f, 0, H * 0.06f);
                Limb(hip, knee, H * 0.06f, b.Coat);
                Limb(knee, foot, H * 0.05f, b.Coat.Darkened(0.06f));
                BallAlong(foot + new Vector3(0, H * 0.02f, H * 0.04f), Vector3.Back, H * 0.045f, H * 0.07f, b.Dark, H * 0.025f);
            }
            if (b.Leafy)
                for (int i = 0; i < 6; i++)
                {
                    float a = i * 1.05f + seed;
                    Vector3 p = head + new Vector3(MathF.Cos(a) * H * 0.16f, H * (0.06f + 0.07f * (i % 3)), MathF.Sin(a) * H * 0.12f - H * 0.04f);
                    Ball(p, H * (0.09f + 0.03f * (i % 2)), i % 2 == 0 ? Leaf : LeafB);
                    if (i < 2)
                        Ball(chest + new Vector3((i == 0 ? -1 : 1) * H * 0.24f, H * 0.16f, 0), H * 0.08f, LeafB);
                }
            return head.Y + H * 0.12f;
        }

        // --- Ghost -----------------------------------------------------------------------------------------

        private float Ghost(Beasts.Spec b, float H, float time, int seed)
        {
            float y = H * 0.25f + MathF.Sin(time * 1.5f + seed) * H * 0.06f;
            var body = new Vector3(0, y + H * 0.5f, 0);
            Glow(body, H * 0.2f, b.Coat);
            Glow(body + new Vector3(0, H * 0.2f, H * 0.02f), H * 0.15f, b.Belly);
            // A tail of wisps trailing and swaying.
            Vector3 prev = body;
            for (int k = 1; k <= 4; k++)
            {
                var p = body + new Vector3(MathF.Sin(time * 2f + k + seed) * H * 0.06f * k, -H * 0.13f * k, -H * 0.06f * k);
                Glow(p, H * (0.17f - k * 0.035f), b.Coat.Lerp(b.Belly, k * 0.2f));
                prev = p;
            }
            foreach (float sd in new[] { -1f, 1f })
            {
                Ball(body + new Vector3(sd * H * 0.06f, H * 0.24f, H * 0.12f), H * 0.025f, b.Dark);
                Vector3 arm = body + new Vector3(sd * H * 0.17f, H * 0.04f, 0);
                Limb(arm, arm + new Vector3(sd * H * 0.12f, -H * 0.18f + MathF.Sin(time * 1.7f + sd) * H * 0.04f, H * 0.12f), H * 0.04f, b.Coat);
            }
            _ = prev;
            return body.Y + H * 0.35f;
        }

        // --- Turtle ----------------------------------------------------------------------------------------

        private float Turtle(Beasts.Spec b, float L, bool moving, float ph, float time)
        {
            float g = moving ? 1f : 0f;
            float y = L * 0.12f;
            Ball(new Vector3(0, y + L * 0.12f, 0), new Vector3(L * 0.34f, L * 0.2f, L * 0.4f), b.Coat);
            Ball(new Vector3(0, y + L * 0.02f, 0), new Vector3(L * 0.33f, L * 0.06f, L * 0.39f), b.Belly);
            for (int i = 0; i < 5; i++)
            {
                float a = i * Mathf.Tau / 5f;
                var c = new Vector3(MathF.Cos(a) * L * 0.18f, y + L * 0.27f, MathF.Sin(a) * L * 0.22f);
                Ball(c, new Vector3(L * 0.09f, L * 0.035f, L * 0.09f), b.Dark);
            }
            Ball(new Vector3(0, y + L * 0.31f, 0), new Vector3(L * 0.1f, L * 0.04f, L * 0.1f), b.Dark);
            if (b.Peak)
                Cone(new Vector3(0, y + L * 0.3f, -L * 0.04f), new Vector3(L * 0.03f, y + L * 0.62f, -L * 0.06f), L * 0.13f, b.Dark.Lightened(0.25f));
            float reachOut = MathF.Sin(time * 0.6f) * L * 0.03f;
            Vector3 n0 = new(0, y + L * 0.08f, L * 0.36f), hd = new(0, y + L * 0.14f, L * 0.52f + reachOut);
            Limb(n0, hd, L * 0.055f, b.Belly.Darkened(0.15f));
            Ball(hd, new Vector3(L * 0.07f, L * 0.06f, L * 0.08f), b.Coat.Lightened(0.08f));
            foreach (float sd in new[] { -1f, 1f })
                Ball(hd + new Vector3(sd * L * 0.05f, L * 0.02f, L * 0.03f), L * 0.012f, Palette.Hex(0x14100c));
            foreach (var (sx, sz, off) in new[] { (-1f, 1f, 0f), (1f, 1f, MathF.PI), (-1f, -1f, MathF.PI), (1f, -1f, 0f) })
            {
                float sw = MathF.Sin(ph * 0.6f + off) * L * 0.06f * g;
                var hip = new Vector3(sx * L * 0.26f, y + L * 0.06f, sz * L * 0.24f);
                var foot = new Vector3(sx * L * 0.36f, 0, sz * L * 0.28f + sw);
                Limb(hip, foot, L * 0.06f, b.Belly.Darkened(0.15f));
                Ball(foot + new Vector3(0, L * 0.02f, 0), new Vector3(L * 0.06f, L * 0.03f, L * 0.07f), b.Belly.Darkened(0.2f));
            }
            Cone(new Vector3(0, y + L * 0.06f, -L * 0.38f), new Vector3(0, y + L * 0.03f, -L * 0.5f), L * 0.04f, b.Belly.Darkened(0.15f));
            return y + L * 0.35f;
        }
    }
}
