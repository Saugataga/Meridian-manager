using Godot;
using Wanderer.Core;

namespace Wanderer.View3D;

/// <summary>
/// A cultivator at life size (1.75 m), feet at the origin, facing +z: a jointed low-poly figure in layered robes (a
/// white inner robe under an outer robe crossed left over right, wide trailing sleeves, a skirt split at the sides over
/// trousers and cloth boots), a broad sash with hanging ends and a jade pendant, a pouch, a sword on the back, and a
/// real head and hair (a topknot in a guan, or a woman's half-up hair falling down her back). It walks with knees and
/// elbows bending, hips swaying and the chest turning against them, sleeves and sash lagging; breathes and shifts its
/// weight standing; and rides a glowing sword, robes streaming, when it flies.
/// The pieces are built in <c>Figure3D.Parts.cs</c>; the pose is worked out by <see cref="Pose"/>, apart from the nodes.
/// </summary>
internal sealed partial class Figure3D
{
    public readonly Node3D Root = new();
    private readonly MeshInstance3D[] joints = new MeshInstance3D[(int)J.Count];
    private readonly Vector3[] rest;
    private readonly Pose pose = new();

    public Figure3D(View.MapIcons.Look look, Material mat)
    {
        Mesh3D[] parts = Build(look, out rest, out float scale);
        for (int i = 0; i < joints.Length; i++)
        {
            var node = new MeshInstance3D { Mesh = parts[i].ToMesh(), MaterialOverride = mat, Position = rest[i] };
            joints[i] = node;
            (Parent[i] < 0 ? Root : joints[Parent[i]]).AddChild(node);
        }
        joints[(int)J.Pelvis].Scale = new Vector3(scale, scale, scale);
        Animate(0f, false, false, 0f);
    }

    /// <summary>Each frame: the stride's phase (one step per unit), whether walking, whether on a flying sword.</summary>
    public void Animate(float phase, bool moving, bool flying, float dt)
    {
        pose.Step(phase, moving, flying, dt);
        for (int i = 0; i < joints.Length; i++)
        {
            joints[i].Rotation = pose.Rot[i];
            joints[i].Position = rest[i] + pose.Off[i];
        }
        var sword = joints[(int)J.Sword];
        sword.Visible = pose.SwordShow > 0.02f;
        float s = Math.Max(0.02f, pose.SwordShow);
        sword.Scale = new Vector3(s, s, s);
    }

    /// <summary>
    /// The pose, joint by joint (rotations as Node3D.Rotation, offsets from rest), blended between standing, walking and
    /// flying. Pure arithmetic, so it can be stepped without the engine.
    /// </summary>
    internal sealed class Pose
    {
        public readonly Vector3[] Rot = new Vector3[(int)J.Count];
        public readonly Vector3[] Off = new Vector3[(int)J.Count];
        public float SwordShow;
        public float Time;
        private float walk, fly, sleeveL, sleeveR, sash;

        private const float Stride = 0.42f; // how far a thigh swings, radians

        public void Step(float phase, bool moving, bool flying, float dt)
        {
            dt = Math.Clamp(dt, 0f, 0.1f);
            Time += dt;
            float kw = 1f - MathF.Exp(-dt * 7f), kf = 1f - MathF.Exp(-dt * 3.5f);
            walk += ((moving && !flying ? 1f : 0f) - walk) * kw;
            fly += ((flying ? 1f : 0f) - fly) * kf;
            float w = walk, f = fly, st = (1f - w) * (1f - f), t = Time;
            float ph = phase * MathF.PI, s = MathF.Sin(ph), c = MathF.Cos(ph);
            float breath = MathF.Sin(t * 1.6f), ws = MathF.Sin(t * 0.37f) * st; // breathing; the weight shifting from foot to foot
            Array.Clear(Rot);
            Array.Clear(Off);
            ref Vector3 R(J j) => ref Rot[(int)j];

            // Pelvis: turning with the forward leg, rocking, dropping as the legs spread (so the feet stay on the ground,
            // under the bob the map gives), over the standing leg when still; down a little and leaning on the sword.
            float legOut = Stride * MathF.Abs(s);
            R(J.Pelvis) = new Vector3(0.03f * w + 0.05f * f, -0.12f * s * w, 0.035f * c * w + 0.04f * ws);
            Off[(int)J.Pelvis] = new Vector3(0.02f * ws, -(0.82f * (1f - MathF.Cos(legOut)) + 0.065f * MathF.Abs(s)) * w - 0.04f * f, 0);

            // Legs: the knee folds as the leg leaves the ground and swings through, the standing leg's stays nearly
            // straight; the feet kept level.
            float kc = MathF.Cos(ph + 0.5f);
            float kneeL = 0.07f + 0.62f * MathF.Pow(MathF.Max(0f, kc), 1.5f), kneeR = 0.07f + 0.62f * MathF.Pow(MathF.Max(0f, -kc), 1.5f);
            float hipZ = -R(J.Pelvis).Z - 0.022f * ws;
            R(J.ThighL) = new Vector3(-Stride * s * w - 0.2f * f, 0, hipZ + 0.03f * (1f - f) - 0.06f * f);
            R(J.ThighR) = new Vector3(Stride * s * w + 0.16f * f, 0, hipZ - 0.03f * (1f - f) + 0.06f * f);
            R(J.ShinL) = new Vector3(kneeL * w + 0.04f * st + 0.14f * MathF.Max(0f, -ws) + 0.3f * f, 0, 0);
            R(J.ShinR) = new Vector3(kneeR * w + 0.04f * st + 0.14f * MathF.Max(0f, ws) + 0.36f * f, 0, 0);
            R(J.FootL) = new Vector3(-(R(J.Pelvis).X + R(J.ThighL).X + R(J.ShinL).X), 0, -R(J.ThighL).Z - R(J.Pelvis).Z);
            R(J.FootR) = new Vector3(-(R(J.Pelvis).X + R(J.ThighR).X + R(J.ShinR).X), 0, -R(J.ThighR).Z - R(J.Pelvis).Z);

            // Chest turning against the hips, leaning into the walk or the flight, rising and falling with the breath.
            R(J.Chest) = new Vector3(0.05f * w + 0.1f * f + 0.015f * breath * st, 0.2f * s * w, -0.8f * R(J.Pelvis).Z);
            Off[(int)J.Chest] = new Vector3(0, 0.004f * breath * (1f - w), 0);
            // The head steady on the way, looking about when still.
            float look = MathF.Sin(t * 0.23f) * MathF.Sin(t * 0.11f + 1f);
            R(J.Head) = new Vector3(-0.6f * (R(J.Pelvis).X + R(J.Chest).X) + 0.03f * MathF.Sin(t * 0.5f) * st, -0.08f * s * w + 0.35f * look * st, -0.5f * R(J.Chest).Z);

            // Arms swing against the legs, elbows bending more as they come forward. Flying: hands clasped behind the
            // back, as a master rides his sword.
            float lift = 0.015f * breath * st, g = 1f - f;
            R(J.ArmL) = new Vector3(0.38f * s * w + 0.02f * breath * st + 0.5f * f, 0, (0.09f + 0.03f * w + lift) * g + 0.12f * f);
            R(J.ArmR) = new Vector3(-0.38f * s * w + 0.02f * breath * st + 0.5f * f, 0, -(0.09f + 0.03f * w + lift) * g - 0.12f * f);
            R(J.ForeL) = new Vector3(-(0.12f + 0.28f * MathF.Max(0f, -s)) * w - 0.12f * st + 0.3f * f, 0, -1.3f * f);
            R(J.ForeR) = new Vector3(-(0.12f + 0.28f * MathF.Max(0f, s)) * w - 0.12f * st + 0.3f * f, 0, 1.3f * f);

            // The sleeves' hanging folds follow the arm only part way and late; streaming back in flight.
            float body = R(J.Pelvis).X + R(J.Chest).X;
            float kl = 1f - MathF.Exp(-dt * 6f);
            float armL = body + R(J.ArmL).X + R(J.ForeL).X, armR = body + R(J.ArmR).X + R(J.ForeR).X;
            float flutter = 0.06f * MathF.Sin(t * 8f) * f;
            sleeveL += (0.35f * armL + 0.12f * w + 1.15f * f + flutter - sleeveL) * kl;
            sleeveR += (0.35f * armR + 0.12f * w + 1.15f * f - flutter - sleeveR) * kl;
            R(J.SleeveL) = new Vector3(sleeveL - armL, 0, -0.6f * R(J.ArmL).Z * g - (R(J.ArmL).Z + R(J.ForeL).Z) * f);
            R(J.SleeveR) = new Vector3(sleeveR - armR, 0, -0.6f * R(J.ArmR).Z * g - (R(J.ArmR).Z + R(J.ForeR).Z) * f);

            // The skirt: the front pushed on by the leading knee, the back trailing; in flight the wind presses the front
            // to the legs and streams the back out behind.
            R(J.SkirtF) = new Vector3(-0.75f * legOut * w - 0.2f * f + 0.03f * MathF.Sin(t * 7f) * f + 0.012f * MathF.Sin(t * 1.3f) * st, 0, 0);
            R(J.SkirtB) = new Vector3(0.55f * legOut * w + 0.04f * w + 0.5f * f + 0.07f * MathF.Sin(t * 8f + 1f) * f + 0.012f * MathF.Sin(t * 1.3f + 2f) * st, 0, 0);

            // The sash ends hang over the front of the skirt and ride on it, swinging a beat late; in flight they flutter
            // against it.
            sash += (0.1f * w + 0.07f * MathF.Sin(2f * ph) * w - 0.07f * (0.5f + 0.5f * MathF.Sin(t * 9f)) * f - sash) * (1f - MathF.Exp(-dt * 5f));
            R(J.Sash) = new Vector3(-0.12f + sash + R(J.SkirtF).X, 0, 0.06f * c * w + 0.02f * MathF.Sin(t * 1.1f) * st + 0.08f * MathF.Sin(t * 6f) * f);

            // The flying sword grows out of nothing under the feet and rocks a little as it rides.
            SwordShow = f * f * (3f - 2f * f);
            R(J.Sword) = new Vector3(0.02f * MathF.Sin(t * 1.1f) * f, 0, 0.03f * MathF.Sin(t * 1.4f) * f);
        }
    }
}
