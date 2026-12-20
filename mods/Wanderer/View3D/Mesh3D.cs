using Godot;

namespace Wanderer.View3D;

/// <summary>
/// Flat-shaded low-poly geometry: every triangle has its own three vertices, one face normal and one colour.
/// UV carries two flags for the shared shader: X = how much it sways in the wind, Y = how much it glows at night.
/// Pure arrays, so it can be filled on any thread; <see cref="ToMesh"/> runs on the main thread.
/// </summary>
internal sealed class Mesh3D
{
    public readonly List<Vector3> V = new();
    public readonly List<Vector3> N = new();
    public readonly List<Color> C = new();
    public readonly List<Vector2> U = new();

    /// <summary>Shared-vertex meshes (smooth land) list their triangles here; flat meshes leave it empty.</summary>
    public readonly List<int> I = new();

    public int Triangles => I.Count > 0 ? I.Count / 3 : V.Count / 3;

    public void Tri(Vector3 a, Vector3 b, Vector3 c, Color col, float sway = 0f, float glow = 0f)
    {
        Vector3 n = (c - a).Cross(b - a);
        if (n.LengthSquared() < 1e-12f)
            return;
        n = n.Normalized();
        V.Add(a); V.Add(b); V.Add(c);
        N.Add(n); N.Add(n); N.Add(n);
        C.Add(col); C.Add(col); C.Add(col);
        var u = new Vector2(sway, glow);
        U.Add(u); U.Add(u); U.Add(u);
    }

    /// <summary>A triangle turned so its front looks along <paramref name="dir"/> (whatever order the corners came in).</summary>
    public void TriFacing(Vector3 a, Vector3 b, Vector3 c, Vector3 dir, Color col, float sway = 0f, float glow = 0f)
    {
        if ((c - a).Cross(b - a).Dot(dir) < 0)
            Tri(a, c, b, col, sway, glow);
        else
            Tri(a, b, c, col, sway, glow);
    }

    public void QuadFacing(Vector3 a, Vector3 b, Vector3 c, Vector3 d, Vector3 dir, Color col, float sway = 0f, float glow = 0f)
    {
        TriFacing(a, b, c, dir, col, sway, glow);
        TriFacing(a, c, d, dir, col, sway, glow);
    }

    /// <summary>A quad a-b-c-d, clockwise seen from its front (Godot's front faces wind clockwise).</summary>
    public void Quad(Vector3 a, Vector3 b, Vector3 c, Vector3 d, Color col, float sway = 0f, float glow = 0f)
    {
        Tri(a, b, c, col, sway, glow);
        Tri(a, c, d, col, sway, glow);
    }

    /// <summary>A box turned by <paramref name="rot"/> about the vertical, its base centred at <paramref name="at"/>.</summary>
    public void Box(Vector3 at, Vector3 size, Color col, float rot = 0f, Color? top = null, float glow = 0f)
    {
        Vector3 h = size / 2f;
        Vector3 P(float x, float y, float z) => at + new Vector3(x, y, z).Rotated(Vector3.Up, rot);
        Vector3 a = P(-h.X, 0, -h.Z), b = P(h.X, 0, -h.Z), c = P(h.X, 0, h.Z), d = P(-h.X, 0, h.Z);
        Vector3 e = P(-h.X, size.Y, -h.Z), f = P(h.X, size.Y, -h.Z), g = P(h.X, size.Y, h.Z), k = P(-h.X, size.Y, h.Z);
        Quad(e, f, g, k, top ?? col.Lightened(0.06f), 0, glow);
        Quad(k, g, c, d, col, 0, glow);
        Quad(f, e, a, b, col.Darkened(0.04f), 0, glow);
        Quad(g, f, b, c, col.Darkened(0.02f), 0, glow);
        Quad(e, k, d, a, col.Darkened(0.06f), 0, glow);
    }

    /// <summary>An upright prism of <paramref name="sides"/> sides, tapering from r0 at the foot to r1 at the top.</summary>
    public void Prism(Vector3 at, float r0, float r1, float h, int sides, Color col, float sway = 0f, float twist = 0f, bool cap = true, float glow = 0f)
    {
        for (int i = 0; i < sides; i++)
        {
            float a0 = twist + Mathf.Tau * i / sides, a1 = twist + Mathf.Tau * (i + 1) / sides;
            Vector3 p0 = at + new Vector3(MathF.Cos(a0) * r0, 0, MathF.Sin(a0) * r0);
            Vector3 p1 = at + new Vector3(MathF.Cos(a1) * r0, 0, MathF.Sin(a1) * r0);
            Vector3 q0 = at + new Vector3(MathF.Cos(a0) * r1, h, MathF.Sin(a0) * r1);
            Vector3 q1 = at + new Vector3(MathF.Cos(a1) * r1, h, MathF.Sin(a1) * r1);
            Quad(p0, p1, q1, q0, i % 2 == 0 ? col : col.Darkened(0.05f), sway, glow);
            if (cap && r1 > 0.001f)
                Tri(at + new Vector3(0, h, 0), q0, q1, col.Lightened(0.05f), sway, glow);
        }
    }

    /// <summary>A cone (or a pyramid of few sides) from a ring at <paramref name="at"/> up to an apex.</summary>
    public void Cone(Vector3 at, float r, float h, int sides, Color col, float sway = 0f, float twist = 0f, bool bottom = false)
    {
        Vector3 apex = at + new Vector3(0, h, 0);
        for (int i = 0; i < sides; i++)
        {
            float a0 = twist + Mathf.Tau * i / sides, a1 = twist + Mathf.Tau * (i + 1) / sides;
            Vector3 p0 = at + new Vector3(MathF.Cos(a0) * r, 0, MathF.Sin(a0) * r);
            Vector3 p1 = at + new Vector3(MathF.Cos(a1) * r, 0, MathF.Sin(a1) * r);
            Tri(p0, p1, apex, i % 2 == 0 ? col : col.Darkened(0.06f), sway);
            if (bottom)
                Tri(p1, p0, at, col.Darkened(0.2f), sway);
        }
    }

    private static readonly Vector3[] IcoV = BuildIco(out IcoF);
    private static readonly int[] IcoF;

    private static Vector3[] BuildIco(out int[] faces)
    {
        float t = (1f + MathF.Sqrt(5f)) / 2f;
        var v = new[]
        {
            new Vector3(-1, t, 0), new Vector3(1, t, 0), new Vector3(-1, -t, 0), new Vector3(1, -t, 0),
            new Vector3(0, -1, t), new Vector3(0, 1, t), new Vector3(0, -1, -t), new Vector3(0, 1, -t),
            new Vector3(t, 0, -1), new Vector3(t, 0, 1), new Vector3(-t, 0, -1), new Vector3(-t, 0, 1),
        };
        for (int i = 0; i < v.Length; i++)
            v[i] = v[i].Normalized();
        faces = new[]
        {
            0, 11, 5, 0, 5, 1, 0, 1, 7, 0, 7, 10, 0, 10, 11, 1, 5, 9, 5, 11, 4, 11, 10, 2, 10, 7, 6, 7, 1, 8,
            3, 9, 4, 3, 4, 2, 3, 2, 6, 3, 6, 8, 3, 8, 9, 4, 9, 5, 2, 4, 11, 6, 2, 10, 8, 6, 7, 9, 8, 1,
        };
        return v;
    }

    /// <summary>
    /// A lumpy low-poly ball: an icosahedron with each corner pushed in or out by <paramref name="jitter"/>, scaled by
    /// <paramref name="scale"/>. Canopies, rocks, bushes. Lit faces get <paramref name="col"/>, the underside darker.
    /// </summary>
    public void Blob(Vector3 at, Vector3 scale, Color col, int seed, float jitter = 0.25f, float sway = 0f, float glow = 0f, float flatBottom = -1f)
    {
        Span<Vector3> p = stackalloc Vector3[12];
        for (int i = 0; i < 12; i++)
        {
            float j = 1f + jitter * (Hash(seed, i) * 2f - 1f);
            Vector3 q = IcoV[i] * j;
            if (q.Y < flatBottom)
                q.Y = flatBottom;
            p[i] = at + q * scale;
        }
        for (int f = 0; f < IcoF.Length; f += 3)
        {
            Vector3 a = p[IcoF[f]], b = p[IcoF[f + 1]], c = p[IcoF[f + 2]];
            float up = ((a + b + c) / 3f - at).Y / Math.Max(0.001f, scale.Y);
            Color shade = up < -0.3f ? col.Darkened(0.18f) : up > 0.45f ? col.Lightened(0.07f) : col;
            // Godot's front faces wind clockwise seen from outside: make sure each face looks out.
            if ((c - a).Cross(b - a).Dot((a + b + c) / 3f - at) < 0)
                Tri(a, c, b, shade, sway, glow);
            else
                Tri(a, b, c, shade, sway, glow);
        }
    }

    public static float Hash(int a, int b)
    {
        uint h = (uint)a * 374761393u + (uint)b * 668265263u;
        h = (h ^ (h >> 13)) * 1274126177u;
        return ((h ^ (h >> 16)) & 0xFFFFFF) / (float)0x1000000;
    }

    public void Append(Mesh3D other, Transform3D xf)
    {
        Basis nb = xf.Basis.Inverse().Transposed();
        for (int i = 0; i < other.V.Count; i++)
        {
            V.Add(xf * other.V[i]);
            N.Add((nb * other.N[i]).Normalized());
            C.Add(other.C[i]);
            U.Add(other.U[i]);
        }
    }

    public ArrayMesh ToMesh(ArrayMesh? into = null)
    {
        var mesh = into ?? new ArrayMesh();
        if (V.Count == 0)
            return mesh;
        var arr = new Godot.Collections.Array();
        arr.Resize((int)Mesh.ArrayType.Max);
        arr[(int)Mesh.ArrayType.Vertex] = V.ToArray();
        arr[(int)Mesh.ArrayType.Normal] = N.ToArray();
        arr[(int)Mesh.ArrayType.Color] = C.ToArray();
        arr[(int)Mesh.ArrayType.TexUV] = U.ToArray();
        if (I.Count > 0)
            arr[(int)Mesh.ArrayType.Index] = I.ToArray();
        mesh.AddSurfaceFromArrays(Mesh.PrimitiveType.Triangles, arr);
        return mesh;
    }
}
