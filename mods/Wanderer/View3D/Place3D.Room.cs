using Godot;
using Wanderer.Core;
using RT = Wanderer.View.PlaceScene.RoomTile3D;
using RK = Wanderer.View.PlaceScene.Room3D;

namespace Wanderer.View3D;

// Inside a building: the room the scene has you in (an inn, a shop, the hall, the pagoda's chamber, your abode),
// built from its plan at RoomTile metres a square, with the place outside put away. The walls on the camera's side
// drop to a low stub, a cutaway like a doll's house, so the room is always seen into.
internal sealed partial class Place3D
{
    private const float RoomWallH = 2.8f;

    private float[] roomHgt = Array.Empty<float>();
    private int[] roomGroupOf = Array.Empty<int>();
    private readonly List<(MeshInstance3D Node, Vector3 Out, Vector3 Mid)> roomWalls = new();
    private int rw, rh;

    private float RoomHeightAt(Vector2I p)
    {
        if (p.X < 0 || p.Y < 0 || p.X >= rw || p.Y >= rh)
            return 0f;
        int i = p.Y * rw + p.X, g = roomGroupOf[i];
        return g >= 0 && g < roomWalls.Count ? roomHgt[i] * roomWalls[g].Node.Scale.Y : roomHgt[i];
    }

    private Node3D BuildRoom()
    {
        var node = new Node3D { Name = "Room" };
        rw = Scene.RoomW3D;
        rh = Scene.RoomH3D;
        roomHgt = new float[rw * rh];
        roomGroupOf = new int[rw * rh];
        Array.Fill(roomGroupOf, -1);
        roomWalls.Clear();
        RK kind = Scene.RoomKind3D;
        bool den = Scene.RoomDen3D;
        float s = RoomTile;
        Vector2I door = Scene.RoomDoor3D;
        Vector3 C(int x, int y) => new((x + 0.5f) * s, 0, (y + 0.5f) * s);

        // The floor, and the dark round it; daylight on the step outside the door.
        var floor = new Mesh3D();
        Color boards = den ? Palette.Hex(0x5a4a3a) : kind switch
        {
            RK.Hall => Palette.Hex(0x7a7266),
            RK.Pagoda => Palette.Hex(0x7a5a3a),
            RK.Abode => Palette.Hex(0x9a8a70),
            _ => Palette.Hex(0x8a6a48),
        };
        for (int y = 0; y < rh; y++)
            for (int x = 0; x < rw; x++)
            {
                RT t = Scene.RoomTileAt3D(x, y);
                float j = Mesh3D.Hash(x * 7 + 1, y * 13 + 3);
                Color c = t == RT.Rug ? Palette.Hex(0x8a2a22).Lerp(Palette.Hex(0x962f26), j) : t == RT.Door ? Palette.Hex(0xa49c88) : boards.Lerp(boards.Darkened(0.08f), j);
                Vector3 p = new(x * s, 0, y * s);
                floor.QuadFacing(p, p + new Vector3(s, 0, 0), p + new Vector3(s, 0, s), p + new Vector3(0, 0, s), Vector3.Up, c);
            }
        float far = 40f, ww = rw * s, hh = rh * s;
        Color dark = Palette.Hex(0x221d17);
        floor.QuadFacing(new Vector3(-far, -0.03f, -far), new Vector3(ww + far, -0.03f, -far), new Vector3(ww + far, -0.03f, 0), new Vector3(-far, -0.03f, 0), Vector3.Up, dark);
        floor.QuadFacing(new Vector3(-far, -0.03f, hh), new Vector3(ww + far, -0.03f, hh), new Vector3(ww + far, -0.03f, hh + far), new Vector3(-far, -0.03f, hh + far), Vector3.Up, dark);
        floor.QuadFacing(new Vector3(-far, -0.03f, 0), new Vector3(0, -0.03f, 0), new Vector3(0, -0.03f, hh), new Vector3(-far, -0.03f, hh), Vector3.Up, dark);
        floor.QuadFacing(new Vector3(ww, -0.03f, 0), new Vector3(ww + far, -0.03f, 0), new Vector3(ww + far, -0.03f, hh), new Vector3(ww, -0.03f, hh), Vector3.Up, dark);
        Vector3 step = C(door.X, door.Y) + new Vector3(0, 0.005f, s);
        floor.QuadFacing(step + new Vector3(-s, 0, -s / 2), step + new Vector3(s, 0, -s / 2), step + new Vector3(s * 1.6f, 0, s * 2.5f), step + new Vector3(-s * 1.6f, 0, s * 2.5f), Vector3.Up, Palette.Hex(0xc8b890), glow: 0.35f);
        // The way out: a gold arrow on the door's square, pointing out.
        Vector3 dc = C(door.X, door.Y) + new Vector3(0, 0.12f, 0);
        floor.TriFacing(dc + new Vector3(0, 0, 0.55f), dc + new Vector3(-0.35f, 0, -0.1f), dc + new Vector3(0.35f, 0, -0.1f), Vector3.Up, Palette.Gold, glow: 1f);
        node.AddChild(new MeshInstance3D { Mesh = floor.ToMesh(), MaterialOverride = lit, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off, Name = "Floor" });

        // The walls: north, south, west, east as their own pieces (to drop the near ones), and the inner walls low.
        var walls = new Mesh3D[5];
        for (int k = 0; k < 5; k++)
            walls[k] = new Mesh3D();
        Color plaster = den ? Scene.CliffTone3D : kind == RK.Hall ? Palette.Hex(0xd8cbb0) : Palette.Hex(0xe4dccb);
        Color timber = den ? Scene.CliffTone3D.Darkened(0.2f) : Kit3D.Timber;
        for (int y = 0; y < rh; y++)
            for (int x = 0; x < rw; x++)
            {
                RT t = Scene.RoomTileAt3D(x, y);
                int i = y * rw + x;
                if (t == RT.Door)
                {
                    // The doorway: posts and a lintel, in the south wall.
                    Vector3 c = C(x, y);
                    foreach (float sx in new[] { -s / 2 + 0.08f, s / 2 - 0.08f })
                        walls[1].Box(c + new Vector3(sx, 0, 0), new Vector3(0.16f, 2.3f, s * 0.6f), Palette.Hex(0x5a2a1a));
                    walls[1].Box(c + new Vector3(0, 2.3f, 0), new Vector3(s, RoomWallH - 2.3f, s), plaster, 0, timber);
                    roomGroupOf[i] = 1;
                    continue;
                }
                if (t != RT.Wall)
                {
                    roomHgt[i] = Furnish(walls[4], t, C(x, y), x, y, kind);
                    continue;
                }
                int g = y == 0 ? 0 : y == rh - 1 ? 1 : x == 0 ? 2 : x == rw - 1 ? 3 : 4;
                float h = g == 4 ? 1.4f : RoomWallH;
                Mesh3D m = walls[g];
                Vector3 at = C(x, y);
                if (den)
                {
                    m.Box(at, new Vector3(s + 0.02f, h, s + 0.02f), plaster.Lerp(plaster.Darkened(0.12f), Mesh3D.Hash(x, y)), Mesh3D.Hash(y, x) * 0.1f, plaster.Lightened(0.1f));
                    m.Blob(at + new Vector3(0, h, 0), new Vector3(s * 0.5f, 0.3f, s * 0.5f), plaster.Lightened(0.05f), x * 11 + y, 0.3f, flatBottom: -0.4f);
                }
                else
                {
                    m.Box(at, new Vector3(s + 0.01f, h, s + 0.01f), plaster, 0, timber);
                    m.Box(at, new Vector3(s + 0.03f, 0.22f, s + 0.03f), timber);
                    m.Box(at + new Vector3(0, h - 0.18f, 0), new Vector3(s + 0.03f, 0.18f, s + 0.03f), timber);
                    // Windows along the back wall, warm at night.
                    if (g == 0 && x % 3 == 1 && x > 0 && x < rw - 1)
                        m.Box(at + new Vector3(0, 1.2f, s / 2 + 0.01f), new Vector3(0.8f, 0.8f, 0.06f), Palette.Hex(0xe8dcc0).Lerp(Palette.Hex(0xffe8b0), 0.3f), glow: 0.8f);
                }
                roomHgt[i] = h;
                roomGroupOf[i] = g;
            }
        Vector3[] outs = { Vector3.Forward, Vector3.Back, Vector3.Left, Vector3.Right };
        Vector3[] mids = { new(ww / 2, 0, 0), new(ww / 2, 0, hh), new(0, 0, hh / 2), new(ww, 0, hh / 2) };
        for (int k = 0; k < 5; k++)
        {
            var mi = new MeshInstance3D { Mesh = walls[k].ToMesh(), MaterialOverride = k == 4 ? flora : lit, Name = k == 4 ? "Furnishings" : "Wall" + k };
            node.AddChild(mi);
            if (k < 4)
                roomWalls.Add((mi, outs[k], mids[k]));
        }
        // The inner walls (an abode's) share the furnishings' piece; they are low already.
        for (int i = 0; i < roomGroupOf.Length; i++)
            if (roomGroupOf[i] == 4)
                roomGroupOf[i] = -1;
        return node;
    }

    /// <summary>Each frame inside: the walls between the camera and the room drop to a stub.</summary>
    private void RoomFrame(Camera3D cam, float time)
    {
        if (!GodotObject.IsInstanceValid(cam))
            return;
        Vector3 eye = Root.IsInsideTree() ? Root.ToLocal(cam.GlobalPosition) : cam.Position;
        foreach (var (node, out_, mid) in roomWalls)
        {
            bool near = (eye - mid).Dot(out_) > 0.5f;
            float want = near ? 0.12f : 1f;
            Vector3 sc = node.Scale;
            sc.Y = Mathf.Lerp(sc.Y, want, 0.2f);
            node.Scale = sc;
        }
    }

    /// <summary>A thing of the room on its square (life size); returns how high it stands.</summary>
    private float Furnish(Mesh3D m, RT t, Vector3 c, int x, int y, RK kind)
    {
        float s = RoomTile;
        Color wood = Palette.Hex(0x6a4a30), woodLight = Palette.Hex(0x7a5a3a), darkWood = Palette.Hex(0x4a3222);
        uint seed = (uint)(x * 73856093 ^ y * 19349663);
        switch (t)
        {
            case RT.Counter:
                m.Box(c, new Vector3(s + 0.01f, 1.0f, s * 0.6f), wood, 0, woodLight);
                m.Box(c + new Vector3(0, 1.0f, 0), new Vector3(s + 0.05f, 0.06f, s * 0.66f), darkWood);
                return 1.06f;
            case RT.Shelf:
            {
                m.Box(c + new Vector3(0, 0, -0.38f), new Vector3(s * 0.95f, 2.1f, 0.5f), Palette.Hex(0x5a3e28));
                for (int k = 0; k < 3; k++)
                {
                    float sy = 0.45f + k * 0.55f;
                    m.Box(c + new Vector3(0, sy, -0.1f), new Vector3(s * 0.9f, 0.05f, 0.08f), darkWood);
                    for (int q = 0; q < 3; q++)
                    {
                        Color jar = ((seed >> (k * 3 + q)) % 3) switch { 0 => Palette.Hex(0x9a7a4a), 1 => Palette.Hex(0x4a6a5a), _ => Palette.Hex(0xb8a070) };
                        m.Prism(c + new Vector3(-0.45f + q * 0.45f, sy + 0.05f, -0.25f), 0.1f, 0.08f, 0.26f, 6, jar);
                    }
                }
                return 2.1f;
            }
            case RT.Bed:
                m.Box(c, new Vector3(s * 0.9f, 0.45f, s * 0.95f), Palette.Hex(0x5a3e28));
                m.Box(c + new Vector3(0, 0.45f, 0), new Vector3(s * 0.8f, 0.14f, s * 0.86f), Palette.Hex(0xe8dcc0));
                m.Box(c + new Vector3(0, 0.59f, 0.15f), new Vector3(s * 0.82f, 0.06f, s * 0.56f), Palette.Hex(0x8a3a2c));
                m.Box(c + new Vector3(0, 0.59f, -0.45f), new Vector3(0.5f, 0.1f, 0.25f), Palette.Hex(0xf0e8d8));
                return 0.65f;
            case RT.Table:
                m.Box(c + new Vector3(0, 0.7f, 0), new Vector3(1.1f, 0.07f, 1.1f), wood, 0, woodLight);
                foreach (var (lx, lz) in new[] { (-0.45f, -0.45f), (0.45f, -0.45f), (0.45f, 0.45f), (-0.45f, 0.45f) })
                    m.Prism(c + new Vector3(lx, 0, lz), 0.04f, 0.04f, 0.7f, 4, darkWood);
                m.Blob(c + new Vector3(0, 0.84f, 0), new Vector3(0.1f, 0.08f, 0.1f), Palette.Hex(0x4a6a6a), x + y * 5);
                m.Prism(c + new Vector3(0.22f, 0.77f, 0.15f), 0.04f, 0.035f, 0.06f, 6, Palette.Hex(0xe8e0d0));
                return 0.85f;
            case RT.Desk:
                m.Box(c + new Vector3(0, 0.72f, 0), new Vector3(1.3f, 0.07f, 0.7f), Palette.Hex(0x3a2418), 0, Palette.Hex(0x4a3020));
                foreach (float lx in new[] { -0.58f, 0.58f })
                    m.Box(c + new Vector3(lx, 0, 0), new Vector3(0.1f, 0.72f, 0.6f), Palette.Hex(0x3a2418));
                m.Box(c + new Vector3(-0.2f, 0.79f, 0), new Vector3(0.4f, 0.03f, 0.26f), Palette.Hex(0xe8dcc0));
                m.Box(c + new Vector3(0.35f, 0.79f, 0.05f), new Vector3(0.18f, 0.12f, 0.18f), Palette.Gold);
                return 0.85f;
            case RT.Mat:
                m.Prism(c, 0.5f, 0.46f, 0.12f, 8, Palette.Hex(0xa83a2c));
                m.Prism(c + new Vector3(0, 0.12f, 0), 0.32f, 0.3f, 0.02f, 8, Palette.Gold);
                return 0.15f;
            case RT.Altar:
                m.Box(c + new Vector3(0, 0, -0.1f), new Vector3(1.2f, 0.95f, 0.7f), Palette.Hex(0x5a2a1a), 0, Palette.Hex(0x6a3020));
                m.Prism(c + new Vector3(0, 0.95f, -0.1f), 0.16f, 0.2f, 0.18f, 8, Palette.Hex(0x8a6a30));
                for (int k = -1; k <= 1; k++)
                    m.Box(c + new Vector3(k * 0.06f, 1.13f, -0.1f), new Vector3(0.015f, 0.3f, 0.015f), Palette.Hex(0xd84a2a), glow: 1f);
                return 1.1f;
            case RT.Dais:
                m.Box(c, new Vector3(s + 0.01f, 0.4f, s + 0.01f), Palette.Hex(0x6a3a2a), 0, Palette.Hex(0x8a2a22));
                return 0.4f;
            case RT.Seat:
                m.Box(c, new Vector3(s + 0.01f, 0.4f, s + 0.01f), Palette.Hex(0x6a3a2a), 0, Palette.Hex(0x8a2a22));
                m.Box(c + new Vector3(0, 0.4f, 0), new Vector3(0.95f, 0.5f, 0.8f), Palette.Hex(0x9a2a22));
                m.Box(c + new Vector3(0, 0.4f, -0.36f), new Vector3(0.95f, 1.3f, 0.14f), Palette.Hex(0x9a2a22).Darkened(0.15f));
                m.Box(c + new Vector3(0, 1.7f, -0.36f), new Vector3(1.05f, 0.1f, 0.18f), Palette.Gold);
                return 1.8f;
            case RT.Pillar:
                m.Box(c, new Vector3(0.7f, 0.2f, 0.7f), Kit3D.Stone);
                m.Prism(c + new Vector3(0, 0.2f, 0), 0.26f, 0.24f, RoomWallH - 0.2f, 8, Kit3D.Lacquer);
                return RoomWallH;
            case RT.Plant:
                m.Prism(c, 0.22f, 0.28f, 0.45f, 8, Palette.Hex(0x8a5a3a));
                m.Blob(c + new Vector3(0, 0.8f, 0), new Vector3(0.38f, 0.4f, 0.38f), Palette.Hex(0x3e6a34), x * 3 + y, 0.25f, sway: 0.15f);
                return 1.15f;
            case RT.Chest:
                m.Box(c, new Vector3(0.95f, 0.6f, 0.6f), Palette.Hex(0x6a4a2a), 0, Palette.Hex(0x7a5632));
                m.Box(c + new Vector3(0, 0.25f, 0), new Vector3(0.98f, 0.08f, 0.63f), Palette.Gold);
                return 0.6f;
            case RT.Soil:
                m.Box(c, new Vector3(s * 0.92f, 0.18f, s * 0.92f), Palette.Hex(0x4a3a26), 0, Palette.Hex(0x3e3020));
                for (int k = 0; k < 6; k++)
                    m.Cone(c + new Vector3(-0.45f + (k % 3) * 0.45f, 0.18f, -0.3f + (k / 3) * 0.6f), 0.07f, 0.28f, 4, Palette.Hex(0x6aa040), sway: 0.3f);
                return 0.2f;
            case RT.Cauldron:
                foreach (var (lx, lz) in new[] { (-0.3f, -0.2f), (0.3f, -0.2f), (0f, 0.35f) })
                    m.Prism(c + new Vector3(lx, 0, lz), 0.05f, 0.05f, 0.3f, 4, Palette.Hex(0x5a4a2a));
                m.Prism(c + new Vector3(0, 0.25f, 0), 0.45f, 0.55f, 0.65f, 8, Palette.Hex(0x8a6a30), cap: false);
                m.Prism(c + new Vector3(0, 0.82f, 0), 0.5f, 0.5f, 0.04f, 8, Palette.Hex(0xe08a3a), glow: 0.8f);
                return 0.9f;
            case RT.Furnace:
                m.Box(c, new Vector3(1.1f, 1.4f, 1.0f), Palette.Hex(0x5a4a44), 0, Palette.Hex(0x4a3a36));
                m.QuadFacing(c + new Vector3(-0.3f, 0.2f, 0.51f), c + new Vector3(0.3f, 0.2f, 0.51f), c + new Vector3(0.3f, 0.7f, 0.51f), c + new Vector3(-0.3f, 0.7f, 0.51f), Vector3.Back, Palette.Hex(0xff8a3a), glow: 1f);
                m.Prism(c + new Vector3(0.3f, 1.4f, -0.25f), 0.14f, 0.12f, 0.9f, 6, Palette.Hex(0x4a3a36));
                return 1.4f;
            case RT.Anvil:
                m.Box(c, new Vector3(0.4f, 0.5f, 0.4f), Palette.Hex(0x3a3a3e));
                m.Box(c + new Vector3(0, 0.5f, 0), new Vector3(0.85f, 0.2f, 0.35f), Palette.Hex(0x4a4a50));
                return 0.7f;
            case RT.Puppet:
                m.Prism(c, 0.18f, 0.14f, 1.1f, 6, Palette.Hex(0x8a6a48));
                m.Blob(c + new Vector3(0, 1.3f, 0), new Vector3(0.15f, 0.17f, 0.15f), Palette.Hex(0x9a7a58), x + y);
                foreach (float sx in new[] { -0.25f, 0.25f })
                    m.Prism(c + new Vector3(sx, 0.55f, 0), 0.05f, 0.05f, 0.55f, 4, Palette.Hex(0x7a5a38));
                return 1.5f;
            case RT.Bench:
                m.Box(c, new Vector3(s * 0.95f, 0.45f, 0.5f), wood, 0, woodLight);
                return 0.45f;
            case RT.Disk:
                m.Prism(c, 0.7f, 0.7f, 0.04f, 12, Palette.Hex(0x3a3a5a), glow: 0.3f);
                m.Prism(c + new Vector3(0, 0.04f, 0), 0.5f, 0.5f, 0.015f, 12, Palette.Hex(0x9ac8ff), glow: 1f);
                return 0.05f;
            case RT.Dummy:
                m.Prism(c, 0.08f, 0.08f, 1.5f, 5, darkWood);
                m.Box(c + new Vector3(0, 1.1f, 0), new Vector3(0.9f, 0.08f, 0.08f), darkWood);
                m.Blob(c + new Vector3(0, 1.2f, 0), new Vector3(0.22f, 0.32f, 0.2f), Palette.Hex(0xb89a62), x * 5 + y);
                return 1.6f;
            case RT.Rack:
                m.Box(c + new Vector3(0, 0, -0.3f), new Vector3(1.2f, 0.1f, 0.3f), darkWood);
                foreach (float sx in new[] { -0.55f, 0.55f })
                    m.Box(c + new Vector3(sx, 0, -0.3f), new Vector3(0.08f, 1.5f, 0.12f), darkWood);
                m.Box(c + new Vector3(0, 1.3f, -0.3f), new Vector3(1.2f, 0.08f, 0.12f), darkWood);
                for (int k = 0; k < 4; k++)
                    m.Box(c + new Vector3(-0.36f + k * 0.24f, 0.1f, -0.22f), new Vector3(0.04f, 1.25f, 0.04f), Palette.Hex(0xb8c0c8));
                return 1.5f;
            case RT.Spring:
                m.Prism(c, 0.7f, 0.68f, 0.12f, 10, Kit3D.Stone, cap: false);
                m.Prism(c, 0.62f, 0.62f, 0.06f, 10, Palette.Hex(0x6ad0e0), glow: 0.7f);
                return 0.1f;
            case RT.Hollow:
                m.Prism(c, 0.62f, 0.6f, 0.02f, 10, Palette.Hex(0x1a1410));
                return 0f;
            case RT.Hoard:
                for (int k = 0; k < 5; k++)
                    m.Blob(c + new Vector3(-0.3f + (k % 3) * 0.3f, 0.12f + (k / 3) * 0.15f, -0.15f + (k % 2) * 0.3f), new Vector3(0.2f, 0.14f, 0.2f), Palette.Gold.Lerp(Palette.Hex(0xe8c860), (k % 2) * 0.5f), x * 9 + y + k, 0.2f, glow: 0.25f);
                return 0.45f;
        }
        return 0f;
    }
}
