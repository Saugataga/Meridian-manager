using Cultivation.Sim.Characters;
using Cultivation.Sim.Systems;
using Cultivation.Sim.Worlds;
using Godot;
using Wanderer.Core;
using LocationTab = SandboxCultivation.Ui.Tabs.LocationTab;

namespace Wanderer.View;

// Your abode in the place (the game's Abode at this location, when it is yours to walk: yours, or your family's or
// master's, as CultivationSystem.CanUseAbode allows). Outside it is a walled courtyard house on the ground of the
// place, or for a den a mound of rock with a hollow in it. Inside, its hall and each room it has built
// (AbodeRooms.Rooms) are laid side by side, each furnished as what it is for; walking into a room is the game's own
// step into it (AbodeRooms.Step: free), and E at a room's furniture opens the room's panel where the game keeps it,
// on the Location tab. A den is one hollow, everything in it at hand, as the game has it.
internal sealed partial class PlaceScene
{
    private Building? abodeAt;

    /// <summary>The game's abode at this place, if it is yours to walk.</summary>
    private Abode? AbodeOf(World world)
    {
        if (world.Player is not { } player || world.Abodes.Count == 0 || !world.Abodes.TryGetValue(Loc.Id, out Abode? abode))
            return null;
        return CultivationSystem.CanUseAbode(world, player, abode) ? abode : null;
    }

    /// <summary>Raises the abode on the place's ground, when there is one of yours here (a hook of Build).</summary>
    private void RaiseAbode(World world, int[] danger)
    {
        if (AbodeOf(world) is { } abode)
            abodeAt = PlaceAbode(abode.Den, danger); // PlaceScene.Layout.cs
    }

    /// <summary>The abode's gate in front of you.</summary>
    private (string Text, Action Do)? AbodeDoor(World world, Character player, Building b)
    {
        if (AbodeOf(world) is not { } abode)
            return ("The gate  [E]", () => Say("The gate is shut, and it is not yours to open."));
        return ($"{abode.Name}  [E]", () => EnterRoom(world, player, b));
    }

    // --- Its rooms -------------------------------------------------------------------------------------------

    private const int CellW = 5, CellH = 4;

    /// <summary>Which room goes nearest the hall: the storehouse and the garden first, seclusion deepest in.</summary>
    private static readonly AbodeRoom[] RoomOrder =
    {
        AbodeRoom.Treasury, AbodeRoom.Garden, AbodeRoom.PillRoom, AbodeRoom.Forge, AbodeRoom.TalismanStudy,
        AbodeRoom.PuppetWorkshop, AbodeRoom.FormationRoom, AbodeRoom.TrainingGround, AbodeRoom.SeclusionRoom,
    };

    /// <summary>
    /// The inside of the abode: three rooms across, as many rows as it needs, the hall in the middle of the front
    /// row with the gate in it, and doorways between every room and its neighbours. A room the abode has not built
    /// is not there; a cell left over is part of the hall. A den is one hollow.
    /// </summary>
    private RoomPlan PlanAbode(World world, Building b, Abode abode)
    {
        var r = new RoomPlan { Of = b, Kind = RKind.Abode, Abode = abode, Den = abode.Den, Name = abode.Name };
        if (abode.Den)
        {
            r.RW = 11;
            r.RH = 8;
            r.Tiles = new RT[r.RW * r.RH];
            r.Zone = new int[r.RW * r.RH];
            for (int y = 0; y < r.RH; y++)
                for (int x = 0; x < r.RW; x++)
                {
                    bool edge = x == 0 || y == 0 || x == r.RW - 1 || y == r.RH - 1;
                    r.Tiles[y * r.RW + x] = edge ? RT.Wall : RT.Floor;
                    r.Zone[y * r.RW + x] = edge ? -1 : (int)AbodeRoom.Hall;
                }
            r.Door = new Vector2I(r.RW / 2, r.RH - 1);
            void Put(int x, int y, RT t) => r.Tiles[y * r.RW + x] = t;
            Put(r.Door.X, r.Door.Y, RT.Door);
            Put(2, 1, RT.Spring);
            Put(8, 1, RT.Hollow);
            Put(5, 2, RT.Mat);
            Put(9, 5, RT.Hoard);
            Put(1, 5, RT.Pillar);
            Put(7, 4, RT.Pillar);
            return r;
        }

        var have = AbodeRooms.Rooms(abode).Select(i => i.Room).ToHashSet();
        var rooms = RoomOrder.Where(have.Contains).ToList();
        int rows = Math.Max(2, (rooms.Count + 3) / 3); // the hall's cell and the rooms, three a row
        int w = 1 + 3 * (CellW + 1), h = 1 + rows * (CellH + 1);
        r.RW = w;
        r.RH = h;
        r.Tiles = new RT[w * h];
        r.Zone = new int[w * h];
        Array.Fill(r.Tiles, RT.Wall);
        Array.Fill(r.Zone, -1);
        var hall = (C: 1, R: rows - 1);
        var cells = new List<(int C, int R)>();
        for (int row = 0; row < rows; row++)
            for (int col = 0; col < 3; col++)
                if ((col, row) != hall)
                    cells.Add((col, row));
        cells = cells.OrderBy(c => Math.Abs(c.C - hall.C) + (hall.R - c.R)).ThenByDescending(c => c.R).ThenBy(c => c.C).ToList();
        var plan = new List<(int C, int R, AbodeRoom Room, bool Spare)> { (hall.C, hall.R, AbodeRoom.Hall, false) };
        for (int k = 0; k < cells.Count; k++)
            plan.Add(k < rooms.Count ? (cells[k].C, cells[k].R, rooms[k], false) : (cells[k].C, cells[k].R, AbodeRoom.Hall, true));

        foreach (var (col, row, room, _) in plan)
        {
            int x0 = 1 + col * (CellW + 1), y0 = 1 + row * (CellH + 1);
            for (int y = y0; y < y0 + CellH; y++)
                for (int x = x0; x < x0 + CellW; x++)
                {
                    r.Tiles[y * w + x] = RT.Floor;
                    r.Zone[y * w + x] = (int)room;
                }
            // Doorways: to the room on the right, and to the one below.
            if (col < 2)
                r.Tiles[(y0 + 2) * w + x0 + CellW] = RT.Floor;
            if (row < rows - 1)
                r.Tiles[(y0 + CellH) * w + x0 + 2] = RT.Floor;
        }
        r.Door = new Vector2I(1 + hall.C * (CellW + 1) + 2, h - 1);
        r.Tiles[r.Door.Y * w + r.Door.X] = RT.Door;
        foreach (var (col, row, room, spare) in plan)
            Furnish(r, abode, 1 + col * (CellW + 1), 1 + row * (CellH + 1), room, spare);
        return r;
    }

    /// <summary>
    /// A room's things. They stand along its back wall and in its front corners, clear of the middle of its back
    /// wall and of the squares beside its doorways, so every room can be walked through.
    /// </summary>
    private static void Furnish(RoomPlan r, Abode abode, int x0, int y0, AbodeRoom room, bool spare)
    {
        void Put(int dx, int dy, RT t) => r.Tiles[(y0 + dy) * r.RW + x0 + dx] = t;
        if (spare)
        {
            Put(0, 0, RT.Plant);
            Put(4, 0, RT.Plant);
            Put(4, 3, RT.Plant);
            return;
        }
        switch (room)
        {
            case AbodeRoom.Hall:
                Put(0, 0, RT.Plant);
                Put(1, 0, RT.Seat);
                Put(3, 0, RT.Altar);
                Put(4, 0, RT.Plant);
                for (int y = 0; y < CellH; y++)
                    Put(2, y, RT.Rug);
                Put(0, 3, RT.Plant);
                Put(4, 3, RT.Plant);
                break;
            case AbodeRoom.Garden:
            {
                // Two plots a level, as the game's herb fields are.
                var beds = new[] { (0, 0), (1, 0), (3, 0), (4, 0), (0, 3), (4, 3), (1, 3), (3, 3) };
                int plots = Math.Clamp(2 * abode.Level(AbodeFacility.HerbGarden), 2, beds.Length);
                for (int k = 0; k < plots; k++)
                    Put(beds[k].Item1, beds[k].Item2, RT.Soil);
                break;
            }
            case AbodeRoom.PillRoom:
                Put(0, 0, RT.Shelf);
                Put(1, 0, RT.Cauldron);
                Put(3, 0, RT.Bench);
                Put(4, 0, RT.Shelf);
                Put(4, 3, RT.Plant);
                break;
            case AbodeRoom.Forge:
                Put(0, 0, RT.Rack);
                Put(1, 0, RT.Furnace);
                Put(3, 0, RT.Anvil);
                Put(4, 0, RT.Chest);
                break;
            case AbodeRoom.TalismanStudy:
                Put(0, 0, RT.Shelf);
                Put(1, 0, RT.Desk);
                Put(3, 0, RT.Desk);
                Put(4, 0, RT.Plant);
                break;
            case AbodeRoom.PuppetWorkshop:
                Put(0, 0, RT.Shelf);
                Put(1, 0, RT.Bench);
                Put(3, 0, RT.Puppet);
                Put(4, 0, RT.Puppet);
                Put(0, 3, RT.Chest);
                break;
            case AbodeRoom.FormationRoom:
                Put(0, 0, RT.Shelf);
                Put(1, 0, RT.Disk);
                Put(3, 0, RT.Disk);
                Put(4, 0, RT.Shelf);
                break;
            case AbodeRoom.TrainingGround:
                Put(0, 0, RT.Rack);
                Put(1, 0, RT.Dummy);
                Put(3, 0, RT.Dummy);
                Put(4, 0, RT.Rack);
                break;
            case AbodeRoom.SeclusionRoom:
                Put(0, 0, RT.Plant);
                Put(1, 0, RT.Mat);
                Put(3, 0, RT.Altar);
                break;
            case AbodeRoom.Treasury:
                Put(0, 0, RT.Chest);
                Put(1, 0, RT.Chest);
                Put(3, 0, RT.Chest);
                Put(4, 0, RT.Shelf);
                Put(0, 3, RT.Hoard);
                break;
        }
    }

    private static int ZoneAt(RoomPlan r, Vector2I p) =>
        p.X < 0 || p.Y < 0 || p.X >= r.RW || p.Y >= r.RH || r.Zone.Length == 0 ? -1 : r.Zone[p.Y * r.RW + p.X];

    // --- Walking about it ------------------------------------------------------------------------------------

    /// <summary>
    /// You have walked onto a square of the abode: into another of its rooms, the game's own step into it
    /// (AbodeRooms.Step, which costs nothing), and what it says on the line at the foot.
    /// </summary>
    private void AbodeWalked(World world, Character player, RoomPlan r)
    {
        int z = ZoneAt(r, r.Me);
        if (z < 0 || z == r.ZoneNow)
            return;
        r.ZoneNow = z;
        var room = (AbodeRoom)z;
        if (AbodeRooms.In(world, player) == room)
            return; // the game has you in it already
        Say(AbodeRooms.Step(world, player, room));
    }

    /// <summary>What is in front of you in the abode: any of its things opens its room on the Location tab.</summary>
    private (string Text, Action Do)? AbodeAhead(World world, Character player, RoomPlan r, Vector2I at)
    {
        RT t = TileOf(r, at);
        if (t == RT.Door)
            return ("Go out  [E]", () => ExitRoom());
        if (AbodeThingWord(r, at) is not { } thing)
            return null;
        var room = r.Den ? AbodeRoom.Hall : (AbodeRoom)Math.Max(0, ZoneAt(r, at));
        return ($"{thing}  [E]", () => OpenAbodeRoom(world, player, r, room));
    }

    /// <summary>A room of the abode, where the game keeps it: the Location tab's Home, with you stepped into it.</summary>
    private void OpenAbodeRoom(World world, Character player, RoomPlan r, AbodeRoom room)
    {
        if (Busy(world) || GameMap.ScreenOf(view) is not { } screen)
            return;
        if (!r.Den && AbodeRooms.In(world, player) != room)
        {
            string said = AbodeRooms.Step(world, player, room);
            if (AbodeRooms.In(world, player) != room)
            {
                Say(said);
                return;
            }
        }
        LocationTab? tab = null;
        try
        {
            tab = screen.Tab<LocationTab>();
        }
        catch
        {
            // no Location tab by that road: the walker's way of finding it
        }
        if (tab == null)
        {
            Walker.ShowPlaceTab(view);
            return;
        }
        tab.DevSection("Home"); // only sets the Location tab's section to its own "Home", where the abode's rooms are
        screen.ShowTab(tab);
    }

    private string AbodeLine(World world, Character player, RoomPlan r)
    {
        string name = r.Abode?.Name ?? "The abode";
        if (r.Den)
            return $"{name}, {Loc.Name}: one hollow, everything in it at hand. E at anything opens it. The way out is behind you.";
        var info = AbodeRooms.Of((AbodeRoom)Math.Max(0, r.ZoneNow));
        string does = info.Does.Length == 0 ? "" : " Here: " + info.Does + ".";
        return $"{info.Name}, {name}.{does} E at its things opens the room.";
    }

    /// <summary>What a thing of the abode is, or null for bare floor, walls, plants and posts.</summary>
    private static string? AbodeThingWord(RoomPlan r, Vector2I p)
    {
        int z = ZoneAt(r, p);
        return TileOf(r, p) switch
        {
            RT.Soil => "A bed of spirit soil",
            RT.Cauldron => "The pill cauldron",
            RT.Furnace => "The furnace",
            RT.Anvil => "The anvil",
            RT.Puppet => "A puppet on its stand",
            RT.Bench => z == (int)AbodeRoom.PillRoom ? "The herb bench" : "The workbench",
            RT.Disk => "A formation disk",
            RT.Dummy => "A training post",
            RT.Rack => z == (int)AbodeRoom.Forge ? "Blades from the forge" : "The weapon rack",
            RT.Spring => "The spirit spring",
            RT.Hollow => "The deep hollow",
            RT.Hoard => r.Den ? "The hoard" : "The storehouse",
            RT.Chest => z == (int)AbodeRoom.Treasury ? "The storehouse" : "A chest",
            RT.Shelf => z is (int)AbodeRoom.TalismanStudy or (int)AbodeRoom.FormationRoom ? "Jade slips and scrolls" : "Jars of herbs and pills",
            RT.Desk => "The talisman desk",
            RT.Seat => "The master's seat",
            RT.Altar => z == (int)AbodeRoom.SeclusionRoom ? "Incense for seclusion" : "The incense table",
            RT.Mat => r.Den ? "Your nest" : "The seclusion cushion",
            _ => null,
        };
    }

    private static string? AbodeThingName(RoomPlan r, Vector2I p)
    {
        if (TileOf(r, p) == RT.Door)
            return "The way out";
        if (AbodeThingWord(r, p) is not { } thing)
            return null;
        int z = ZoneAt(r, p);
        return r.Den || z < 0 ? thing : thing + "  ·  " + AbodeRooms.Of((AbodeRoom)z).Name;
    }

    // --- Drawing it from outside -----------------------------------------------------------------------------

    /// <summary>The abode on the ground of the place: a walled court with its house at the back, or a den's mound.</summary>
    private void AbodeHouse(Control c, Building b, Vector2 o)
    {
        Vector2 p = o + (Vector2)b.R.Position * ts;
        float w = b.R.Size.X * ts, h = b.R.Size.Y * ts;
        Vector2 gate = o + new Vector2((b.Door.X + 0.5f) * ts, (b.Door.Y + 1f) * ts);
        if (b.R.Size.Y <= 2)
        {
            DenMound(c, p, w, h, gate);
            return;
        }
        Color plaster = Palette.Hex(0xe4dccb), coping = Palette.Hex(0x3a3a40), stone = Palette.Hex(0xb4ac98);
        float back = Math.Max(1.6f, b.R.Size.Y * 0.42f) * ts; // how deep the house at the back is

        // The court, paved.
        var court = new Rect2(p + new Vector2(ts * 0.1f, back - ts * 0.2f), new Vector2(w - ts * 0.2f, h - back + ts * 0.2f));
        c.DrawRect(court, stone);
        for (float yy = court.Position.Y + ts * 0.5f; yy < court.End.Y; yy += ts * 0.5f)
            c.DrawLine(new Vector2(court.Position.X, yy), new Vector2(court.End.X, yy), new Color(Palette.Hex(0x6e6656), 0.3f), 1f);

        // The house at the back of it.
        float wall = back * 0.5f;
        var house = new Rect2(p + new Vector2(ts * 0.4f, back - wall), new Vector2(w - ts * 0.8f, wall));
        c.DrawRect(house, plaster);
        c.DrawRect(house, Ink, false, 1.5f);
        float mid = p.X + w / 2f;
        var hdoor = new Rect2(new Vector2(mid - ts * 0.22f, house.End.Y - wall * 0.75f), new Vector2(ts * 0.44f, wall * 0.75f));
        c.DrawRect(hdoor, Palette.Hex(0x5a2a1a));
        c.DrawRect(hdoor, Ink, false, 1.2f);
        for (int k = -1; k <= 1; k += 2)
        {
            var win = new Rect2(new Vector2(mid + k * ts * 1.1f - ts * 0.22f, house.Position.Y + wall * 0.25f), new Vector2(ts * 0.44f, wall * 0.4f));
            if (win.Position.X < house.Position.X + ts * 0.1f || win.End.X > house.End.X - ts * 0.1f)
                continue;
            c.DrawRect(win, Palette.Hex(0xe8dcc0).Lerp(Palette.Hex(0xffe8b0), 0.3f));
            c.DrawLine(win.Position + new Vector2(win.Size.X / 2f, 0), win.Position + new Vector2(win.Size.X / 2f, win.Size.Y), Palette.Hex(0x4a3020), 1.2f);
            c.DrawLine(win.Position + new Vector2(0, win.Size.Y / 2f), win.Position + new Vector2(win.Size.X, win.Size.Y / 2f), Palette.Hex(0x4a3020), 1.2f);
            c.DrawRect(win, Ink, false, 1.2f);
        }
        Roof(c, new Vector2(mid, house.Position.Y), house.Size.X * 1.12f, back - wall + ts * 0.15f, b.Roof);

        // In the court: a plum tree in one corner, an incense burner, and herb beds.
        float cy = court.Position.Y + (court.Size.Y - ts * 0.9f) * 0.55f;
        if (b.R.Size.X >= 5)
        {
            Vector2 tree = new(p.X + ts * 0.85f, cy + ts * 0.35f);
            c.DrawLine(tree, tree + new Vector2(0, -ts * 0.5f), Palette.Hex(0x4a3222), 3f);
            c.DrawCircle(tree + new Vector2(0, -ts * 0.7f), ts * 0.42f, Ink);
            c.DrawCircle(tree + new Vector2(0, -ts * 0.7f), ts * 0.38f, Palette.Hex(0xd88aa0));
            c.DrawCircle(tree + new Vector2(-ts * 0.12f, -ts * 0.82f), ts * 0.17f, Palette.Hex(0xe8a8b8));
            var bed = new Rect2(new Vector2(p.X + w - ts * 1.7f, cy), new Vector2(ts * 1.2f, ts * 0.45f));
            c.DrawRect(bed, Palette.Hex(0x4a3a26));
            c.DrawRect(bed, Palette.Hex(0x5a3a24), false, 2f);
            for (int k = 0; k < 4; k++)
            {
                Vector2 sp = bed.Position + new Vector2(ts * (0.18f + 0.28f * k), ts * 0.3f);
                c.DrawLine(sp, sp + new Vector2(-ts * 0.06f, -ts * 0.16f), Palette.Hex(0x6aa040), 1.5f);
                c.DrawLine(sp, sp + new Vector2(ts * 0.06f, -ts * 0.16f), Palette.Hex(0x6aa040), 1.5f);
            }
        }
        Vector2 burner = new(mid, cy + ts * 0.3f);
        c.DrawCircle(burner, ts * 0.17f, Ink);
        c.DrawCircle(burner, ts * 0.14f, Palette.Hex(0x8a6a30));
        float q = (time * 0.35f) % 1f;
        c.DrawCircle(burner + new Vector2(MathF.Sin(time * 2f) * ts * 0.05f, -ts * (0.2f + q * 0.6f)), ts * (0.04f + q * 0.04f), new Color(Palette.Hex(0xd8d0c8), 0.5f * (1 - q)));

        // The court's wall: down the sides, and along the front either side of the gate.
        float top = back - ts * 0.35f, low = ts * 0.55f;
        foreach (float x in new[] { p.X, p.X + w - ts * 0.22f })
        {
            var side = new Rect2(new Vector2(x, p.Y + top), new Vector2(ts * 0.22f, h - top));
            c.DrawRect(side, plaster);
            c.DrawRect(new Rect2(side.Position - new Vector2(ts * 0.03f, ts * 0.08f), new Vector2(ts * 0.28f, ts * 0.14f)), coping);
            c.DrawRect(side, Ink, false, 1.2f);
        }
        float gx0 = gate.X - ts * 0.55f, gx1 = gate.X + ts * 0.55f, fy = p.Y + h - low;
        foreach (var (x0, x1) in new[] { (p.X, gx0), (gx1, p.X + w) })
        {
            if (x1 - x0 < 1f)
                continue;
            var front = new Rect2(new Vector2(x0, fy), new Vector2(x1 - x0, low));
            c.DrawRect(front, plaster);
            c.DrawRect(new Rect2(new Vector2(x0 - ts * 0.04f, fy - ts * 0.12f), new Vector2(x1 - x0 + ts * 0.08f, ts * 0.18f)), coping);
            c.DrawLine(new Vector2(x0 - ts * 0.04f, fy - ts * 0.12f), new Vector2(x1 + ts * 0.04f, fy - ts * 0.12f), Ink, 1.2f);
            c.DrawRect(front, Ink, false, 1.2f);
        }

        // The gate: two posts, the leaves standing open, a roof over it and a board with the abode's name.
        Color red = Palette.Hex(0x9a2a22);
        foreach (float x in new[] { gx0, gx1 - ts * 0.16f })
        {
            var post = new Rect2(new Vector2(x, fy - ts * 0.55f), new Vector2(ts * 0.16f, low + ts * 0.55f));
            c.DrawRect(post, red);
            c.DrawRect(post, Ink, false, 1.2f);
        }
        foreach (int k in new[] { -1, 1 })
        {
            var leaf = new[] { new Vector2(gate.X + k * ts * 0.39f, gate.Y), new Vector2(gate.X + k * ts * 0.39f, fy - ts * 0.4f), new Vector2(gate.X + k * ts * 0.26f, fy - ts * 0.32f), new Vector2(gate.X + k * ts * 0.26f, gate.Y + ts * 0.05f) };
            c.DrawColoredPolygon(leaf, Palette.Hex(0x5a2a1a));
            c.DrawPolyline(leaf.Append(leaf[0]).ToArray(), Ink, 1f, true);
        }
        Roof(c, new Vector2(gate.X, fy - ts * 0.5f), ts * 1.6f, ts * 0.42f, b.Roof);
        var board = new Rect2(new Vector2(gate.X - ts * 0.32f, fy - ts * 0.48f), new Vector2(ts * 0.64f, ts * 0.2f));
        c.DrawRect(board, Palette.Hex(0x2a1a10));
        c.DrawRect(board, Palette.Gold, false, 1f);
    }

    /// <summary>A den from outside: a hump of rock and earth with a dark mouth in it, bones and moss about it.</summary>
    private void DenMound(Control c, Vector2 p, float w, float h, Vector2 mouth)
    {
        Color rock = CliffTone();
        float bottom = p.Y + h, left = p.X - ts * 0.15f, right = p.X + w + ts * 0.15f, top = p.Y - ts * 0.35f;
        var pts = new List<Vector2>();
        for (int k = 0; k <= 12; k++)
        {
            float a = MathF.PI * k / 12f;
            float wob = 1f + 0.08f * MathF.Sin(k * 2.3f);
            pts.Add(new Vector2((left + right) / 2f - MathF.Cos(a) * (right - left) / 2f, bottom - MathF.Sin(a) * (bottom - top) * wob));
        }
        c.DrawSetTransform(new Vector2((left + right) / 2f + ts * 0.15f, bottom), 0, new Vector2(1, 0.3f));
        c.DrawCircle(Vector2.Zero, (right - left) * 0.52f, new Color(0, 0, 0, 0.25f));
        c.DrawSetTransform(Vector2.Zero, 0, Vector2.One);
        c.DrawColoredPolygon(pts.ToArray(), rock);
        // a lighter crown, and cracks
        var crown = pts.Skip(3).Take(7).ToList();
        crown.Add(new Vector2((left + right) / 2f, top + (bottom - top) * 0.45f));
        c.DrawColoredPolygon(crown.ToArray(), rock.Lightened(0.15f));
        c.DrawPolyline(pts.Append(pts[0]).ToArray(), Ink, 1.5f, true);
        c.DrawLine(new Vector2(left + ts * 0.5f, top + ts * 0.7f), new Vector2(left + ts * 0.8f, bottom - ts * 0.4f), new Color(Ink, 0.4f), 1.2f);
        c.DrawLine(new Vector2(right - ts * 0.6f, top + ts * 0.6f), new Vector2(right - ts * 0.4f, bottom - ts * 0.6f), new Color(Ink, 0.4f), 1.2f);
        // moss on the crown
        foreach (float f in new[] { 0.3f, 0.55f, 0.72f })
            c.DrawCircle(new Vector2(left + (right - left) * f, top + ts * (0.25f + 0.1f * f)), ts * 0.12f, Palette.Hex(0x4e7a3a));
        // the mouth
        var hole = new List<Vector2>();
        for (int k = 0; k <= 10; k++)
        {
            float a = MathF.PI * k / 10f;
            hole.Add(mouth + new Vector2(-MathF.Cos(a) * ts * 0.48f, -MathF.Sin(a) * ts * 0.8f));
        }
        c.DrawColoredPolygon(hole.ToArray(), Palette.Hex(0x120d0a));
        c.DrawPolyline(hole.ToArray(), Ink, 1.5f);
        // claw marks beside it, and bones before it
        for (int k = 0; k < 3; k++)
            c.DrawLine(mouth + new Vector2(ts * (0.6f + 0.1f * k), -ts * 0.9f), mouth + new Vector2(ts * (0.7f + 0.1f * k), -ts * 0.5f), new Color(rock.Darkened(0.4f), 0.8f), 1.5f);
        Color bone = Palette.Hex(0xe8e0cc);
        Vector2 b0 = mouth + new Vector2(-ts * 0.85f, -ts * 0.1f);
        c.DrawLine(b0, b0 + new Vector2(ts * 0.35f, -ts * 0.08f), bone, 2.5f);
        c.DrawCircle(b0, ts * 0.05f, bone);
        c.DrawCircle(b0 + new Vector2(ts * 0.35f, -ts * 0.08f), ts * 0.05f, bone);
    }

    // --- Drawing it inside -----------------------------------------------------------------------------------

    private void AbodeFloor(Control c, RoomPlan r, int x, int y, Vector2 p, float s, Rect2 rect, uint h, float j)
    {
        int z = ZoneAt(r, new Vector2I(x, y));
        if (r.Den)
        {
            Color rock = Palette.Hex(0x5a544c).Lerp(Palette.Hex(0x625b52), j);
            c.DrawRect(rect, rock);
            if ((h & 7) == 0)
                c.DrawCircle(p + new Vector2(s * (0.2f + 0.6f * j), s * 0.6f), s * 0.06f, rock.Darkened(0.25f));
            else if ((h & 7) == 1)
            {
                // old bones on the floor of the hollow
                Vector2 b0 = p + new Vector2(s * 0.25f, s * 0.6f);
                c.DrawLine(b0, b0 + new Vector2(s * 0.4f, -s * 0.12f), Palette.Hex(0xd8d0bc), 2f);
            }
            else if ((h & 15) == 2)
                c.DrawLine(p + new Vector2(s * 0.2f, s * 0.3f), p + new Vector2(s * 0.6f, s * 0.5f), new Color(Palette.Hex(0xb8a060), 0.7f), 1.5f); // straw
            return;
        }
        switch ((AbodeRoom)Math.Max(-1, z))
        {
            case AbodeRoom.Garden:
                c.DrawRect(rect, Palette.Hex(0x6a5a3a).Lerp(Palette.Hex(0x745f40), j));
                if ((h & 3) == 0)
                    c.DrawCircle(p + new Vector2(s * (0.2f + 0.6f * j), s * 0.55f), s * 0.05f, Palette.Hex(0x5a4a30));
                if ((h & 7) == 1)
                {
                    Vector2 q = p + new Vector2(s * 0.5f, s * 0.6f);
                    c.DrawLine(q, q + new Vector2(-s * 0.06f, -s * 0.14f), Palette.Hex(0x6a8a3a), 1.5f);
                    c.DrawLine(q, q + new Vector2(s * 0.06f, -s * 0.14f), Palette.Hex(0x6a8a3a), 1.5f);
                }
                break;
            case AbodeRoom.TrainingGround:
                c.DrawRect(rect, Palette.Hex(0xb8a478).Lerp(Palette.Hex(0xc0ac80), j));
                if ((h & 3) == 0)
                    c.DrawLine(p + new Vector2(s * 0.2f, s * 0.7f), p + new Vector2(s * 0.5f, s * 0.6f), Palette.Hex(0x9a865a), 1.2f);
                break;
            case AbodeRoom.Hall:
            case AbodeRoom.FormationRoom:
            case AbodeRoom.SeclusionRoom:
            case AbodeRoom.Treasury:
            {
                Color stone = z == (int)AbodeRoom.FormationRoom ? Palette.Hex(0x7e7a6e) : z == (int)AbodeRoom.SeclusionRoom ? Palette.Hex(0x6e6a60) : Palette.Hex(0x8e8676);
                c.DrawRect(rect, stone.Lerp(stone.Lightened(0.06f), j));
                c.DrawRect(new Rect2(p, new Vector2(s, s)), new Color(Palette.Hex(0x5a5448), 0.6f), false, 1f);
                break;
            }
            default:
            {
                // Wooden boards: the workshops, and the doorways between rooms.
                c.DrawRect(rect, Palette.Hex(0x7a5a3a).Lerp(Palette.Hex(0x84623e), j));
                for (int k = 1; k < 3; k++)
                    c.DrawLine(p + new Vector2(0, s * k / 3f), p + new Vector2(s, s * k / 3f), new Color(Palette.Hex(0x4a3422), 0.55f), 1f);
                float seam = ((h >> 4) & 3) / 4f + 0.12f;
                c.DrawLine(p + new Vector2(s * seam, 0), p + new Vector2(s * seam, s / 3f), new Color(Palette.Hex(0x4a3422), 0.45f), 1f);
                break;
            }
        }
    }

    /// <summary>The back of a den: bare rock, with roots through it.</summary>
    private static void DenBackWall(Control c, RoomPlan r, Vector2 o, float s)
    {
        var face = new Rect2(o + new Vector2(s, -s * 0.6f), new Vector2((r.RW - 2) * s, s * 1.6f));
        c.DrawRect(face, Palette.Hex(0x4e4840));
        for (int x = 1; x < r.RW - 1; x++)
        {
            float bump = ((x * 37) % 5) / 5f;
            c.DrawCircle(o + new Vector2((x + 0.5f) * s, s * (0.1f + 0.3f * bump)), s * 0.45f, Palette.Hex(0x58514a));
            if (x % 3 == 1)
                c.DrawLine(o + new Vector2((x + 0.3f) * s, -s * 0.6f), o + new Vector2((x + 0.6f) * s, s * 0.5f), Palette.Hex(0x3a2a1c), 2f); // a root
        }
        c.DrawRect(new Rect2(o + new Vector2(0, -s * 0.8f), new Vector2(r.RW * s, s * 0.25f)), Palette.Hex(0x2e2a26));
        c.DrawRect(face, Ink, false, 1.5f);
    }

    /// <summary>The abode's own things, and the walls between its rooms.</summary>
    private void AbodeThing(Control c, RoomPlan r, RT t, Vector2 p, float s, int x, int y)
    {
        Vector2 mid = p + new Vector2(s / 2f, s / 2f), foot = p + new Vector2(s / 2f, s * 0.92f);
        uint h = Hash(x + 977, y + 331);
        switch (t)
        {
            case RT.Wall:
            {
                // A wall between rooms: its top seen from above, and its face where it ends towards you.
                bool below = TileOf(r, new Vector2I(x, y + 1)) == RT.Wall && y + 1 < r.RH - 1;
                Color top = r.Den ? Palette.Hex(0x3e3a36) : Palette.Hex(0x4a3424), plaster = r.Den ? Palette.Hex(0x5a544c) : Palette.Hex(0xd8cbb0);
                if (below)
                    c.DrawRect(new Rect2(p + new Vector2(0, -s * 0.6f), new Vector2(s + 0.5f, s * 1.6f + 0.5f)), top);
                else
                {
                    c.DrawRect(new Rect2(p + new Vector2(0, -s * 0.6f), new Vector2(s + 0.5f, s * 0.8f)), top);
                    c.DrawRect(new Rect2(p + new Vector2(0, s * 0.2f), new Vector2(s + 0.5f, s * 0.8f)), plaster);
                    c.DrawRect(new Rect2(p + new Vector2(0, s * 0.82f), new Vector2(s + 0.5f, s * 0.18f)), Palette.Hex(0x5a3a24));
                    c.DrawLine(p + new Vector2(0, s * 0.2f), p + new Vector2(s, s * 0.2f), Ink, 1.2f);
                    c.DrawLine(p + new Vector2(0, s), p + new Vector2(s, s), Ink, 1.5f);
                }
                bool up = TileOf(r, new Vector2I(x, y - 1)) == RT.Wall && y - 1 > 0;
                if (!up)
                    c.DrawLine(p + new Vector2(0, -s * 0.6f), p + new Vector2(s, -s * 0.6f), Ink, 1.5f);
                if (TileOf(r, new Vector2I(x - 1, y)) != RT.Wall)
                    c.DrawLine(p + new Vector2(0, -s * 0.6f), p + new Vector2(0, s), Ink, 1.5f);
                if (TileOf(r, new Vector2I(x + 1, y)) != RT.Wall)
                    c.DrawLine(p + new Vector2(s, -s * 0.6f), p + new Vector2(s, s), Ink, 1.5f);
                break;
            }
            case RT.Soil:
            {
                // A raised bed of spirit soil; planted, it has rows of herbs, and the soil's qi glints in it.
                var bed = new Rect2(p + new Vector2(s * 0.06f, s * 0.18f), new Vector2(s * 0.88f, s * 0.74f));
                c.DrawRect(bed, Palette.Hex(0x6a4a2c));
                c.DrawRect(bed.Grow(-s * 0.07f), Palette.Hex(0x3e3020));
                c.DrawRect(bed, Ink, false, 1.5f);
                Color herb = Palette.Hex(0x5a9a40).Lerp(Palette.Hex(0x7ab050), ((h >> 3) & 1));
                for (int row = 0; row < 2; row++)
                    for (int k = 0; k < 3; k++)
                    {
                        Vector2 b0 = bed.Position + new Vector2(s * (0.2f + 0.25f * k), s * (0.32f + 0.28f * row));
                        float sway = MathF.Sin(time * 1.5f + k + row + x) * s * 0.02f;
                        c.DrawLine(b0, b0 + new Vector2(-s * 0.07f + sway, -s * 0.16f), herb, 2f);
                        c.DrawLine(b0, b0 + new Vector2(s * 0.07f + sway, -s * 0.16f), herb, 2f);
                        if (((h >> (k + row * 3)) & 7) == 0)
                            c.DrawCircle(b0 + new Vector2(sway, -s * 0.18f), s * 0.04f, Palette.Hex(0xd84a3a)); // a berry
                    }
                if ((r.Abode?.SpiritSoil ?? 0) > 0)
                {
                    float g = (time * 0.5f + (h & 15) / 15f) % 1f;
                    c.DrawCircle(bed.Position + new Vector2(s * (0.2f + 0.5f * ((h >> 5) & 1)), s * (0.6f - 0.4f * g)), s * 0.035f, new Color(Palette.Hex(0x8af0d8), 0.7f * (1 - g)));
                }
                break;
            }
            case RT.Cauldron:
            {
                // A bronze tripod cauldron over a fire, steaming.
                float f = 0.7f + 0.3f * MathF.Sin(time * 6f + x);
                c.DrawCircle(foot + new Vector2(0, -s * 0.05f), s * 0.42f, new Color(Palette.Hex(0xff8a30), 0.18f * f));
                for (int k = -1; k <= 1; k++)
                    c.DrawLine(foot + new Vector2(k * s * 0.22f, -s * 0.35f), foot + new Vector2(k * s * 0.3f, 0), Palette.Hex(0x5a4420), 3f);
                c.DrawCircle(foot + new Vector2(0, -s * 0.06f), s * 0.12f, Palette.Hex(0xe86a2a).Lightened(0.2f * f));
                Vector2 body = foot + new Vector2(0, -s * 0.55f);
                c.DrawCircle(body, s * 0.36f, Ink);
                c.DrawCircle(body, s * 0.33f, Palette.Hex(0x8a6a30));
                c.DrawCircle(body + new Vector2(-s * 0.1f, -s * 0.08f), s * 0.12f, Palette.Hex(0xa88a48));
                c.DrawRect(new Rect2(body + new Vector2(-s * 0.38f, -s * 0.36f), new Vector2(s * 0.76f, s * 0.12f)), Palette.Hex(0x5a4420));
                c.DrawRect(new Rect2(body + new Vector2(-s * 0.38f, -s * 0.36f), new Vector2(s * 0.76f, s * 0.12f)), Ink, false, 1.2f);
                for (int k = 0; k < 2; k++)
                {
                    float q = (time * 0.4f + k * 0.5f) % 1f;
                    c.DrawCircle(body + new Vector2(MathF.Sin(time * 2f + k) * s * 0.1f, -s * (0.45f + q * 0.8f)), s * (0.05f + q * 0.06f), new Color(Palette.Hex(0xe8e4dc), 0.5f * (1 - q)));
                }
                break;
            }
            case RT.Furnace:
            {
                // A brick furnace, its mouth aglow, sparks going up the flue.
                float f = 0.7f + 0.3f * MathF.Sin(time * 5f + x);
                var body = new Rect2(p + new Vector2(s * 0.06f, -s * 0.45f), new Vector2(s * 0.88f, s * 1.35f));
                c.DrawRect(body, Palette.Hex(0x6a4a3a));
                for (int k = 1; k < 5; k++)
                    c.DrawLine(new Vector2(body.Position.X, body.Position.Y + body.Size.Y * k / 5f), new Vector2(body.End.X, body.Position.Y + body.Size.Y * k / 5f), Palette.Hex(0x4a3226), 1f);
                c.DrawRect(new Rect2(body.Position + new Vector2(s * 0.28f, -s * 0.3f), new Vector2(s * 0.32f, s * 0.32f)), Palette.Hex(0x4a3226));
                c.DrawRect(body, Ink, false, 1.5f);
                var hole = new List<Vector2>();
                Vector2 m = new(body.GetCenter().X, body.End.Y - s * 0.12f);
                for (int k = 0; k <= 8; k++)
                {
                    float a = MathF.PI * k / 8f;
                    hole.Add(m + new Vector2(-MathF.Cos(a) * s * 0.26f, -MathF.Sin(a) * s * 0.42f));
                }
                c.DrawColoredPolygon(hole.ToArray(), Palette.Hex(0xe86a2a).Lerp(Palette.Hex(0xffc040), f * 0.5f));
                c.DrawPolyline(hole.ToArray(), Ink, 1.2f);
                float q = (time * 0.7f + (h & 7) / 7f) % 1f;
                c.DrawCircle(body.Position + new Vector2(s * 0.44f, -s * (0.35f + q * 0.7f)), s * 0.03f, new Color(Palette.Hex(0xffb040), 1 - q));
                break;
            }
            case RT.Anvil:
            {
                // An iron anvil on a stump, a hammer leaning on it.
                var stump = new Rect2(foot + new Vector2(-s * 0.2f, -s * 0.38f), new Vector2(s * 0.4f, s * 0.38f));
                c.DrawRect(stump, Palette.Hex(0x6a4a30));
                c.DrawRect(stump, Ink, false, 1.2f);
                var iron = new[] { foot + new Vector2(-s * 0.4f, -s * 0.62f), foot + new Vector2(s * 0.38f, -s * 0.62f), foot + new Vector2(s * 0.3f, -s * 0.5f), foot + new Vector2(s * 0.14f, -s * 0.5f), foot + new Vector2(s * 0.16f, -s * 0.38f), foot + new Vector2(-s * 0.16f, -s * 0.38f), foot + new Vector2(-s * 0.14f, -s * 0.5f), foot + new Vector2(-s * 0.28f, -s * 0.52f) };
                c.DrawColoredPolygon(iron, Palette.Hex(0x3a3a40));
                c.DrawLine(iron[0], iron[1], Palette.Hex(0x7a7a84), 1.5f);
                c.DrawPolyline(iron.Append(iron[0]).ToArray(), Ink, 1.2f, true);
                c.DrawLine(foot + new Vector2(s * 0.3f, 0), foot + new Vector2(s * 0.42f, -s * 0.36f), Palette.Hex(0x6a4a30), 2f);
                c.DrawRect(new Rect2(foot + new Vector2(s * 0.34f, -s * 0.46f), new Vector2(s * 0.18f, s * 0.1f)), Palette.Hex(0x3a3a40));
                break;
            }
            case RT.Puppet:
            {
                // A wooden puppet on a stand, its joints pinned.
                Color wood = Palette.Hex(0xa8825a), dark = Palette.Hex(0x6a4a30);
                c.DrawRect(new Rect2(foot + new Vector2(-s * 0.25f, -s * 0.08f), new Vector2(s * 0.5f, s * 0.08f)), dark);
                c.DrawLine(foot, foot + new Vector2(0, -s * 1.1f), dark, 2f);
                Vector2 hip = foot + new Vector2(0, -s * 0.45f), neck = foot + new Vector2(0, -s * 0.9f);
                c.DrawLine(hip, neck, Ink, 5f);
                c.DrawLine(hip, neck, wood, 3.5f);
                float arm = MathF.Sin(time * 0.8f + x) * s * 0.06f;
                foreach (int k in new[] { -1, 1 })
                {
                    c.DrawLine(neck + new Vector2(0, s * 0.06f), neck + new Vector2(k * s * 0.25f, s * 0.3f + k * arm), wood, 2.5f);
                    c.DrawLine(hip, hip + new Vector2(k * s * 0.15f, s * 0.35f), wood, 2.5f);
                    c.DrawCircle(neck + new Vector2(k * s * 0.25f, s * 0.3f + k * arm), s * 0.04f, dark);
                }
                c.DrawCircle(neck + new Vector2(0, -s * 0.13f), s * 0.13f, Ink);
                c.DrawCircle(neck + new Vector2(0, -s * 0.13f), s * 0.11f, wood);
                c.DrawCircle(hip, s * 0.04f, dark);
                break;
            }
            case RT.Bench:
            {
                // A workbench: herbs drying on it in the pill room, tools and shavings in a workshop.
                c.DrawCircle(foot + new Vector2(s * 0.05f, -s * 0.05f), s * 0.36f, new Color(0, 0, 0, 0.2f));
                var board = new Rect2(p + new Vector2(s * 0.04f, s * 0.22f), new Vector2(s * 0.92f, s * 0.5f));
                c.DrawRect(new Rect2(board.Position + new Vector2(s * 0.06f, board.Size.Y), new Vector2(s * 0.08f, s * 0.22f)), Palette.Hex(0x4a3020));
                c.DrawRect(new Rect2(board.End - new Vector2(s * 0.14f, 0), new Vector2(s * 0.08f, s * 0.22f)), Palette.Hex(0x4a3020));
                c.DrawRect(board, Palette.Hex(0x8a6440));
                c.DrawRect(board, Ink, false, 1.5f);
                if (ZoneAt(r, new Vector2I(x, y)) == (int)AbodeRoom.PillRoom)
                {
                    for (int k = 0; k < 3; k++)
                    {
                        Vector2 b0 = board.Position + new Vector2(s * (0.2f + 0.27f * k), s * 0.3f);
                        c.DrawLine(b0 + new Vector2(-s * 0.1f, 0), b0 + new Vector2(s * 0.1f, -s * 0.05f), Palette.Hex(0x6a9a40), 3f);
                    }
                    c.DrawCircle(board.Position + new Vector2(s * 0.75f, s * 0.15f), s * 0.08f, Palette.Hex(0x8a8478)); // a mortar
                }
                else
                {
                    c.DrawLine(board.Position + new Vector2(s * 0.15f, s * 0.15f), board.Position + new Vector2(s * 0.5f, s * 0.15f), Palette.Hex(0x8a8a90), 2f);
                    c.DrawRect(new Rect2(board.Position + new Vector2(s * 0.55f, s * 0.22f), new Vector2(s * 0.25f, s * 0.12f)), Palette.Hex(0xc8a070));
                    c.DrawCircle(board.Position + new Vector2(s * 0.3f, s * 0.35f), s * 0.04f, Palette.Hex(0xd8b888));
                }
                break;
            }
            case RT.Disk:
            {
                // A formation disk set in the floor: an eight-sided plate, its lines lit, turning slowly.
                float pulse = 0.5f + 0.5f * MathF.Sin(time * 1.6f + x);
                c.DrawSetTransform(mid + new Vector2(0, s * 0.12f), 0, new Vector2(1, 0.6f));
                c.DrawCircle(Vector2.Zero, s * (0.6f + 0.06f * pulse), new Color(Palette.Hex(0x60e0c0), 0.14f));
                var oct = new Vector2[9];
                for (int k = 0; k <= 8; k++)
                {
                    float a = MathF.Tau * k / 8f + MathF.PI / 8f;
                    oct[k] = new Vector2(MathF.Cos(a), MathF.Sin(a)) * s * 0.44f;
                }
                c.DrawColoredPolygon(oct[..8], Palette.Hex(0x3a5a50));
                c.DrawPolyline(oct, Ink, 1.5f, true);
                c.DrawArc(Vector2.Zero, s * 0.3f, 0, MathF.Tau, 24, new Color(Palette.Hex(0x8af0d8), 0.5f + 0.4f * pulse), 1.5f, true);
                for (int k = 0; k < 8; k++)
                {
                    float a = MathF.Tau * k / 8f + time * 0.3f;
                    Vector2 d = new(MathF.Cos(a), MathF.Sin(a));
                    c.DrawLine(d * s * 0.16f, d * s * 0.27f, new Color(Palette.Gold, 0.8f), 1.5f);
                }
                c.DrawCircle(Vector2.Zero, s * 0.07f, Palette.Hex(0x8af0d8).Lerp(Palette.Hex(0xffffff), pulse * 0.4f));
                c.DrawSetTransform(Vector2.Zero, 0, Vector2.One);
                break;
            }
            case RT.Dummy:
            {
                // A wooden training post with its arms, bound in straw, scarred from blows.
                Color wood = Palette.Hex(0x7a5a38);
                c.DrawCircle(foot, s * 0.25f, new Color(0, 0, 0, 0.2f));
                var post = new Rect2(foot + new Vector2(-s * 0.13f, -s * 1.05f), new Vector2(s * 0.26f, s * 1.05f));
                c.DrawRect(post, wood);
                c.DrawRect(post, Ink, false, 1.2f);
                foreach (float a in new[] { -0.75f, -0.5f })
                {
                    c.DrawLine(foot + new Vector2(-s * 0.13f, s * a), foot + new Vector2(-s * 0.4f, s * (a - 0.06f)), Ink, 4f);
                    c.DrawLine(foot + new Vector2(-s * 0.13f, s * a), foot + new Vector2(-s * 0.4f, s * (a - 0.06f)), wood, 2.5f);
                    c.DrawLine(foot + new Vector2(s * 0.13f, s * a), foot + new Vector2(s * 0.4f, s * (a - 0.06f)), Ink, 4f);
                    c.DrawLine(foot + new Vector2(s * 0.13f, s * a), foot + new Vector2(s * 0.4f, s * (a - 0.06f)), wood, 2.5f);
                }
                c.DrawRect(new Rect2(foot + new Vector2(-s * 0.15f, -s * 0.35f), new Vector2(s * 0.3f, s * 0.12f)), Palette.Hex(0xc8b070));
                c.DrawLine(foot + new Vector2(-s * 0.06f, -s * 0.95f), foot + new Vector2(s * 0.05f, -s * 0.85f), Palette.Hex(0x4a3222), 1.2f);
                break;
            }
            case RT.Rack:
            {
                // A rack of spears and swords; in the forge, blades fresh from the anvil.
                Color wood = Palette.Hex(0x5a3a24);
                c.DrawLine(foot + new Vector2(-s * 0.4f, 0), foot + new Vector2(-s * 0.4f, -s * 1.1f), wood, 3f);
                c.DrawLine(foot + new Vector2(s * 0.4f, 0), foot + new Vector2(s * 0.4f, -s * 1.1f), wood, 3f);
                c.DrawLine(foot + new Vector2(-s * 0.44f, -s * 0.75f), foot + new Vector2(s * 0.44f, -s * 0.75f), wood, 2.5f);
                c.DrawLine(foot + new Vector2(-s * 0.44f, -s * 0.2f), foot + new Vector2(s * 0.44f, -s * 0.2f), wood, 2.5f);
                for (int k = 0; k < 4; k++)
                {
                    float sx = s * (-0.27f + 0.18f * k);
                    bool spear = (k + (int)(h & 1)) % 2 == 0;
                    c.DrawLine(foot + new Vector2(sx, -s * 0.1f), foot + new Vector2(sx, -s * (spear ? 1.25f : 0.95f)), spear ? Palette.Hex(0x6a4a30) : Palette.Hex(0xb8bcc4), spear ? 2f : 3f);
                    if (spear)
                        c.DrawColoredPolygon(new[] { foot + new Vector2(sx - s * 0.05f, -s * 1.2f), foot + new Vector2(sx, -s * 1.4f), foot + new Vector2(sx + s * 0.05f, -s * 1.2f) }, Palette.Hex(0xb8bcc4));
                    else
                        c.DrawLine(foot + new Vector2(sx - s * 0.06f, -s * 0.3f), foot + new Vector2(sx + s * 0.06f, -s * 0.3f), Palette.Gold, 2f);
                }
                break;
            }
            case RT.Spring:
            {
                // The den's spirit spring: a pool in a ring of stones, qi rising off it.
                Vector2 m = mid + new Vector2(s * 0.5f, s * 0.15f);
                c.DrawSetTransform(m, 0, new Vector2(1, 0.55f));
                c.DrawCircle(Vector2.Zero, s * 0.95f, Palette.Hex(0x6a6460));
                c.DrawCircle(Vector2.Zero, s * 0.8f, Palette.Hex(0x3f7f9a));
                c.DrawCircle(new Vector2(-s * 0.2f, -s * 0.15f), s * 0.35f, Palette.Hex(0x5a9ab4));
                c.DrawArc(Vector2.Zero, s * 0.95f, 0, MathF.Tau, 32, Ink, 1.5f, true);
                c.DrawSetTransform(Vector2.Zero, 0, Vector2.One);
                for (int k = 0; k < 3; k++)
                {
                    float q = (time * 0.4f + k * 0.33f) % 1f;
                    c.DrawCircle(m + new Vector2((k - 1) * s * 0.35f, -s * q * 0.9f), s * 0.05f, new Color(Palette.Hex(0xd8f2ff), 0.7f * (1 - q)));
                }
                break;
            }
            case RT.Hollow:
            {
                // The deep hollow, for breakthroughs: a pit going down into the dark.
                float pulse = 0.5f + 0.5f * MathF.Sin(time * 1.2f);
                c.DrawSetTransform(mid + new Vector2(0, s * 0.15f), 0, new Vector2(1, 0.6f));
                c.DrawCircle(Vector2.Zero, s * 0.6f, Palette.Hex(0x4a443e));
                c.DrawCircle(Vector2.Zero, s * 0.48f, Palette.Hex(0x0e0a08));
                c.DrawCircle(Vector2.Zero, s * 0.3f, new Color(Palette.Hex(0x8a5fc0), 0.12f + 0.1f * pulse));
                c.DrawArc(Vector2.Zero, s * 0.6f, 0, MathF.Tau, 24, Ink, 1.5f, true);
                c.DrawSetTransform(Vector2.Zero, 0, Vector2.One);
                break;
            }
            case RT.Hoard:
            {
                // A heap of what has been kept: spirit stones, coins and bones, glinting.
                var heap = new[] { foot + new Vector2(-s * 0.45f, 0), foot + new Vector2(-s * 0.3f, -s * 0.35f), foot + new Vector2(0, -s * 0.5f), foot + new Vector2(s * 0.32f, -s * 0.32f), foot + new Vector2(s * 0.45f, 0) };
                c.DrawColoredPolygon(heap, Palette.Hex(0x8a7a5a));
                c.DrawPolyline(heap.Append(heap[0]).ToArray(), Ink, 1.2f, true);
                for (int k = 0; k < 6; k++)
                {
                    Vector2 g = foot + new Vector2(s * (-0.3f + 0.12f * k), -s * (0.1f + 0.25f * (((h >> k) & 1) == 0 ? 0.5f : 0.9f)));
                    c.DrawCircle(g, s * 0.06f, k % 3 == 0 ? Palette.Hex(0x60d0b0) : Palette.Gold);
                }
                if (MathF.Sin(time * 2f + x) > 0.8f)
                    c.DrawCircle(foot + new Vector2(s * 0.1f, -s * 0.42f), s * 0.05f, Palette.Hex(0xffffff));
                c.DrawLine(foot + new Vector2(-s * 0.5f, -s * 0.05f), foot + new Vector2(-s * 0.15f, -s * 0.15f), Palette.Hex(0xe8e0cc), 2.5f);
                break;
            }
            case RT.Mat when r.Den:
            {
                // A nest of straw.
                c.DrawSetTransform(mid + new Vector2(0, s * 0.12f), 0, new Vector2(1, 0.6f));
                c.DrawCircle(Vector2.Zero, s * 0.5f, Palette.Hex(0x8a7440));
                c.DrawCircle(Vector2.Zero, s * 0.32f, Palette.Hex(0x6a5a34));
                for (int k = 0; k < 10; k++)
                {
                    float a = MathF.Tau * k / 10f;
                    Vector2 d = new(MathF.Cos(a), MathF.Sin(a));
                    c.DrawLine(d * s * 0.3f, d * s * 0.52f + new Vector2(-d.Y, d.X) * s * 0.1f, Palette.Hex(0xc8b070), 1.5f);
                }
                c.DrawSetTransform(Vector2.Zero, 0, Vector2.One);
                break;
            }
            case RT.Pillar when r.Den:
            {
                // A pillar of rock where the hollow's roof comes down.
                c.DrawCircle(foot, s * 0.32f, new Color(0, 0, 0, 0.25f));
                var rock = new[] { foot + new Vector2(-s * 0.35f, 0), foot + new Vector2(-s * 0.22f, -s * 0.9f), foot + new Vector2(-s * 0.05f, -s * 1.5f), foot + new Vector2(s * 0.18f, -s * 1.0f), foot + new Vector2(s * 0.35f, 0) };
                c.DrawColoredPolygon(rock, Palette.Hex(0x625b52));
                c.DrawColoredPolygon(new[] { rock[1], rock[2], foot + new Vector2(0, -s * 0.5f) }, Palette.Hex(0x766e64));
                c.DrawPolyline(rock.Append(rock[0]).ToArray(), Ink, 1.5f, true);
                break;
            }
        }
    }
}
