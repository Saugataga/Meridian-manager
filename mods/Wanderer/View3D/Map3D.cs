using System.Diagnostics;
using Cultivation.Sim.Worlds;
using Godot;
using Meridian;
using Wanderer.Core;
using Walker = Wanderer.View.Walker;
using MapView = SandboxCultivation.Ui.Widgets.MapView;

namespace Wanderer.View3D;

/// <summary>
/// The 3D map inside the game's Map tab: a SubViewport shown through a TextureRect behind the map's buttons, with
/// a painted-light world (Region3D), a camera that orbits and zooms from the whole region down to the ground, the
/// time of day, quality levels, labels for the places, and a readout of what it costs to draw.
/// </summary>
internal sealed class Map3D
{
    private static readonly Dictionary<MapView, Map3D> hosts = new();

    /// <summary>The 3D map is chosen (the "3D" button on the new map).</summary>
    public static bool On => WandererMod.Instance.S.Map3D;

    private readonly MapView view;
    private readonly TextureRect rect;
    private readonly SubViewport sub;
    private readonly Node3D world;
    private readonly Camera3D cam;
    private readonly DirectionalLight3D sun;
    private readonly Godot.Environment env;
    private readonly ShaderMaterial lit, flora, roadMat, streetMat, water, mist, post;
    private readonly Label readout, status;
    private readonly List<(Label L, Vector3 At, Place P)> labels = new();

    private Atlas? atlasOf;
    private Region3D? region;
    private Task<Region3D>? building;
    private Node3D? content;
    private Node3D? me;
    private double buildMs;
    private Vector2 builtAround;

    // The camera: what it looks at, from how far, turned how far round.
    private Vector3 target;
    private float dist = 520f, yaw = 0.35f;
    private bool dragPan, dragTurn;

    private int timeKey = 3;
    private int lowView;
    private int tier = 1; // 0 Low, 1 Medium, 2 High
    private static readonly string[] TierNames = { "Low", "Medium", "High" };

    private Map3D(MapView view)
    {
        this.view = view;
        lit = Mat(Shaders3D.Lit);
        // Trees, stones and buildings: the same light, but they thin away between the camera and you as you walk.
        flora = new ShaderMaterial { Shader = lit.Shader };
        // Roads: the same light, with the worn-earth texture.
        roadMat = new ShaderMaterial { Shader = lit.Shader };
        roadMat.SetShaderParameter("road", true);
        roadMat.SetShaderParameter("road_half", 2.0f);
        // Streets in the settlements: paving stones (UV as the roads': metres across, metres along).
        streetMat = new ShaderMaterial { Shader = lit.Shader };
        streetMat.SetShaderParameter("road", true);
        streetMat.SetShaderParameter("cobble", true);
        streetMat.SetShaderParameter("road_half", 2.5f);
        water = Mat(Shaders3D.Water);
        mist = Mat(Shaders3D.Mist);
        post = new ShaderMaterial { Shader = new Shader { Code = Shaders3D.Post } };

        sub = new SubViewport
        {
            OwnWorld3D = true,
            TransparentBg = false,
            Size = new Vector2I(64, 64),
            RenderTargetUpdateMode = SubViewport.UpdateMode.Always,
            Msaa3D = Viewport.Msaa.Msaa4X,
        };
        world = new Node3D();
        sub.AddChild(world);
        cam = new Camera3D { Fov = 32f, Near = 2f, Far = 9000f, Current = true };
        world.AddChild(cam);
        sun = new DirectionalLight3D { ShadowEnabled = true, DirectionalShadowMode = DirectionalLight3D.ShadowMode.Parallel2Splits, ShadowBlur = 1.6f };
        world.AddChild(sun);
        env = new Godot.Environment
        {
            BackgroundMode = Godot.Environment.BGMode.Color,
            AmbientLightSource = Godot.Environment.AmbientSource.Color,
            AmbientLightColor = new Color(0.2f, 0.2f, 0.25f),
            AmbientLightEnergy = 0.2f,
            TonemapMode = Godot.Environment.ToneMapper.Filmic,
            TonemapExposure = 1.0f,
            FogEnabled = true,
            GlowEnabled = true,
            GlowIntensity = 0.6f,
            GlowBloom = 0.05f,
            GlowHdrThreshold = 0.85f,
            AdjustmentEnabled = true,
            AdjustmentSaturation = 1.05f,
            AdjustmentContrast = 1.04f,
        };
        world.AddChild(new WorldEnvironment { Environment = env });

        rect = new TextureRect
        {
            Name = "Wanderer3D",
            ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
            StretchMode = TextureRect.StretchModeEnum.Scale,
            TextureFilter = CanvasItem.TextureFilterEnum.Linear,
            MouseFilter = Control.MouseFilterEnum.Stop,
            Material = post,
        };
        rect.SetAnchorsPreset(Control.LayoutPreset.FullRect);
        rect.AddChild(sub);
        rect.Texture = sub.GetTexture();
        rect.GuiInput += OnGui;
        view.AddChild(rect);
        view.MoveChild(rect, 0);

        readout = new Label { Position = new Vector2(8, 0), MouseFilter = Control.MouseFilterEnum.Ignore };
        readout.AddThemeFontSizeOverride("font_size", 12);
        readout.AddThemeColorOverride("font_color", new Color("e8dcc0"));
        readout.AddThemeColorOverride("font_outline_color", new Color("15110c"));
        readout.AddThemeConstantOverride("outline_size", 4);
        rect.AddChild(readout);
        status = new Label { MouseFilter = Control.MouseFilterEnum.Ignore, HorizontalAlignment = HorizontalAlignment.Center };
        status.AddThemeColorOverride("font_color", new Color("e8dcc0"));
        status.AddThemeColorOverride("font_outline_color", new Color("15110c"));
        status.AddThemeConstantOverride("outline_size", 6);
        rect.AddChild(status);
        ApplyTier();
    }

    private void SetLit(string name, Variant v)
    {
        lit.SetShaderParameter(name, v);
        flora.SetShaderParameter(name, v);
        roadMat.SetShaderParameter(name, v);
        streetMat.SetShaderParameter(name, v);
    }

    private static ShaderMaterial Mat(string code) => new() { Shader = new Shader { Code = code } };

    // --- From the map ------------------------------------------------------------------------------

    /// <summary>Whether the 3D map is what this map shows now (the 2D drawing then stands aside).</summary>
    public static bool Showing(MapView view) => On && hosts.TryGetValue(view, out var h) && GodotObject.IsInstanceValid(h.rect) && h.rect.Visible;

    /// <summary>Every frame while the new map's land is ready.</summary>
    public static void Update(MapView view, Atlas atlas, float dt)
    {
        if (!On)
        {
            Hide(view);
            return;
        }
        if (!hosts.TryGetValue(view, out Map3D? h) || !GodotObject.IsInstanceValid(h.rect))
            hosts[view] = h = new Map3D(view);
        h.rect.Visible = true;
        h.sub.RenderTargetUpdateMode = view.IsVisibleInTree() ? SubViewport.UpdateMode.Always : SubViewport.UpdateMode.Disabled;
        h.Tick(atlas, dt);
    }

    public static void Hide(MapView view)
    {
        Walker.Turn = null;
        Walker.Blocked = null;
        Walker.Pace = 1f;
        if (hosts.TryGetValue(view, out Map3D? h) && GodotObject.IsInstanceValid(h.rect))
            h.LeavePlace();
        if (h != null && GodotObject.IsInstanceValid(h.rect) && h.rect.Visible)
        {
            h.rect.Visible = false;
            h.sub.RenderTargetUpdateMode = SubViewport.UpdateMode.Disabled;
        }
    }

    /// <summary>Keys for the 3D map: WASD and arrows move, Q/E turn, Z/X zoom, T the time of day, G the quality.</summary>
    public static bool OnKey(InputEventKey k)
    {
        Map3D? h = hosts.Values.FirstOrDefault(x => GodotObject.IsInstanceValid(x.rect) && x.rect.IsVisibleInTree());
        if (h == null || !On)
            return false;
        Key key = k.Keycode != Key.None ? k.Keycode : k.PhysicalKeycode;
        // Inside a place its own keys rule (WASD walk you there); only the quality key is the map's.
        if (h.place3d != null)
        {
            if (k.Pressed && !k.Echo && key == Key.G)
            {
                h.tier = (h.tier + 1) % 3;
                h.ApplyTier();
                return true;
            }
            return false;
        }
        if (k.Echo)
            return IsMoveKey(key);
        if (k.Pressed && key == Key.T)
        {
            h.timeKey = (h.timeKey + 1) % Keys.Length;
            return true;
        }
        if (k.Pressed && key == Key.G)
        {
            h.tier = (h.tier + 1) % 3;
            h.ApplyTier();
            return true;
        }
        if (k.Pressed && key == Key.H)
        {
            h.SwapTest();
            return true;
        }
        if (k.Pressed && key == Key.M && h.region != null)
        {
            h.target = h.region.Peak();
            h.dist = 1400f;
            return true;
        }
        if (k.Pressed && key == Key.N && h.atlasOf != null)
        {
            h.BuildAtRange(h.atlasOf);
            return true;
        }
        if (k.Pressed && key == Key.L)
        {
            h.lowView = (h.lowView + 1) % 3;
            return true;
        }
        if (k.Pressed && key == Key.B && h.region != null)
        {
            var spots = h.region.BridgeSpots();
            WandererMod.Instance.Log.Info($"3D test: {spots.Count} bridges");
            if (spots.Count > 0)
            {
                h.target = spots[h.testTurn++ % spots.Count];
                h.dist = 90f;
            }
            return true;
        }
        if (k.Pressed && key == Key.J && h.region != null)
        {
            var ends = h.region.RoadEnds().Where(e => MathF.Abs(e.X) < h.region.SizeM / 2 - 60 && MathF.Abs(e.Z) < h.region.SizeM / 2 - 60).ToList();
            WandererMod.Instance.Log.Info($"3D test: {ends.Count} road ends inside");
            if (ends.Count > 0)
            {
                h.target = ends[h.testTurn++ % ends.Count];
                h.dist = 110f;
            }
            return true;
        }
        if (k.Pressed && key == Key.F)
        {
            h.NextPlace();
            return true;
        }
        if (k.Pressed && key == Key.R)
        {
            h.ResetCamera();
            return true;
        }
        return IsMoveKey(key);
    }

    private static bool IsMoveKey(Key k) => k is Key.W or Key.A or Key.S or Key.D or Key.Q or Key.E or Key.Z or Key.X or Key.Up or Key.Down or Key.Left or Key.Right;

    // --- Building the region -------------------------------------------------------------------------

    private void Tick(Atlas atlas, float dt)
    {
        Vector2 here = HereOf(atlas);
        if (Walking)
            forcedAt = null;
        // The land is raised about you, and raised afresh as you walk on (well before you near its edge).
        float reach = atlas.Land.Cell * (Walking ? 16f : 40f);
        if (!ReferenceEquals(atlas, atlasOf) || (region == null && building == null) || (region != null && building == null && forcedAt == null && here.DistanceTo(builtAround) > reach))
            StartBuild(atlas, here);
        if (building is { IsCompleted: true } t)
        {
            building = null;
            if (t.IsCompletedSuccessfully)
                Show(t.Result);
            else
                WandererMod.Instance.Log.Error($"The 3D map could not be built: {t.Exception?.GetBaseException().Message}");
        }

        status.Visible = building != null;
        status.Text = "Raising the land...";
        status.Position = new Vector2(0, rect.Size.Y / 2 - 12);
        status.Size = new Vector2(rect.Size.X, 24);

        // Render at the screen's real pixels (times the quality's scale), not the UI's.
        Vector2 win = DisplayServer.WindowGetSize();
        Vector2 vis = rect.GetViewport().GetVisibleRect().Size;
        float px = vis.X > 0 ? win.X / vis.X : 1f;
        float rs = tier switch { 0 => 0.66f, 1 => 0.85f, _ => 1f };
        var size = new Vector2I(Math.Max(64, (int)(rect.Size.X * px * rs)), Math.Max(64, (int)(rect.Size.Y * px * rs)));
        if (sub.Size != size)
            sub.Size = size;

        if (PlaceTick(dt))
        {
            status.Visible = false;
            return;
        }
        if (region == null)
            return;
        Walk(dt);
        Steer(dt);
        Sky();
        PlaceLabels();
        Readout();
    }

    private static bool Walking => Walker.On && Walker.Scene == null;

    private static Vector2 HereOf(Atlas atlas)
    {
        if (Walking)
            return Walker.Pos;
        var player = Game.World?.Player;
        if (player != null && atlas.ById.TryGetValue(player.LocationId, out Place? p))
            return p.P;
        return atlas.Places.Count > 0 ? atlas.Places[0].P : atlas.Land.Bounds.GetCenter();
    }

    private void StartBuild(Atlas atlas, Vector2 around)
    {
        atlasOf = atlas;
        builtAround = around;
        float half = tier == 0 ? 44f : 60f;
        building = Task.Run(() =>
        {
            var sw = Stopwatch.StartNew();
            var r = new Region3D(atlas, around, half);
            r.Build();
            buildMs = sw.Elapsed.TotalMilliseconds;
            return r;
        });
    }

    private Vector2? forcedAt;

    /// <summary>Test: build the region over the nearest big stretch of mountain or snow country.</summary>
    private void BuildAtRange(Atlas atlas)
    {
        LandField land = atlas.Land;
        Vector2 here = HereOf(atlas);
        Vector2 best = here;
        float bestD = float.MaxValue;
        for (int j = 4; j < land.Ny - 4; j += 3)
            for (int i = 4; i < land.Nx - 4; i += 3)
            {
                // The heart of a range: this cell and a ring 5 cells out are all high country.
                bool all = true;
                for (int d = 0; d < 9 && all; d++)
                {
                    int ii = i + (d % 3 - 1) * 5, jj = j + (d / 3 - 1) * 5;
                    if (ii < 0 || jj < 0 || ii >= land.Nx || jj >= land.Ny) { all = false; break; }
                    all = land.Style[ii + jj * land.Nx] is Ground.Mountain or Ground.Snow;
                }
                if (!all)
                    continue;
                var p = new Vector2(land.Bounds.Position.X + i * land.Cell, land.Bounds.Position.Y + j * land.Cell);
                float d2 = p.DistanceSquaredTo(here);
                if (d2 < bestD) { bestD = d2; best = p; }
            }
        forcedAt = best;
        StartBuild(atlas, best);
    }

    private void Show(Region3D r)
    {
        // Raised afresh about you as you walk: the camera keeps its place on the land.
        Vector3? keep = region != null ? r.Local(region.Game(target.X, target.Z), target.Y) : null;
        content?.QueueFree();
        foreach (var (l, _, _) in labels)
            l.QueueFree();
        labels.Clear();
        region = r;
        content = new Node3D();
        world.AddChild(content);

        foreach (Mesh3D c in r.Chunks)
            content.AddChild(new MeshInstance3D { Mesh = c.ToMesh(), MaterialOverride = lit });
        content.AddChild(new MeshInstance3D { Mesh = r.Roads.ToMesh(), MaterialOverride = roadMat, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off });
        if (r.Streets.Triangles > 0)
            content.AddChild(new MeshInstance3D { Mesh = r.Streets.ToMesh(), MaterialOverride = streetMat, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off });
        if (r.Bridges.Triangles > 0)
            content.AddChild(new MeshInstance3D { Mesh = r.Bridges.ToMesh(), MaterialOverride = lit });
        foreach (var (pad, mesh, at) in r.Places)
        {
            content.AddChild(new MeshInstance3D { Mesh = mesh.ToMesh(), MaterialOverride = flora, Position = at });
            AddLabel(pad.Place, at + new Vector3(0, LabelLift(pad.Place.Type), 0));
        }
        foreach (Place p in r.Atlas.Places)
            if (!r.Places.Any(x => x.Pad.Place.Id == p.Id) && MathF.Abs(p.P.X - r.CentreG.X) < r.HalfG && MathF.Abs(p.P.Y - r.CentreG.Y) < r.HalfG)
            {
                Vector3 at = r.Local(p.P, 0);
                at.Y = r.SurfaceY(at.X, at.Z);
                AddLabel(p, at + new Vector3(0, 12, 0));
            }

        // Water over everything below the sea line, coloured by the shore map.
        var img = Image.CreateFromData(r.ShoreSize, r.ShoreSize, false, Image.Format.L8, r.Shore);
        water.SetShaderParameter("shore", ImageTexture.CreateFromImage(img));
        float s = r.SizeM;
        water.SetShaderParameter("region", new Vector4(-s / 2, -s / 2, s, s));
        var wm = new Mesh3D();
        int wn = 48;
        for (int j = 0; j < wn; j++)
            for (int i = 0; i < wn; i++)
            {
                float x0 = -s / 2 + s * i / wn, x1 = -s / 2 + s * (i + 1) / wn, z0 = -s / 2 + s * j / wn, z1 = -s / 2 + s * (j + 1) / wn;
                wm.QuadFacing(new Vector3(x0, 0, z0), new Vector3(x1, 0, z0), new Vector3(x1, 0, z1), new Vector3(x0, 0, z1), Vector3.Up, Colors.White);
            }
        content.AddChild(new MeshInstance3D { Mesh = wm.ToMesh(), MaterialOverride = water, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off });

        AddFlora(r);
        AddMist(r);
        AddMe(r);
        marker = new MeshInstance3D { Mesh = Ring(0.9f, 0.6f, Palette.Gold).ToMesh(), MaterialOverride = lit, Visible = false, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off };
        content.AddChild(marker);
        if (keep is { } k && Walking)
            target = k;
        else
            ResetCamera();
        WandererMod.Instance.Log.Info("3D map growth: " + string.Join(", ", r.Flora.OrderByDescending(x => x.Value.Count).Take(14).Select(x => $"{x.Key} {x.Value.Count}")));
        WandererMod.Instance.Log.Info($"3D map: region of {r.SizeM / 1000f:0.0} km built in {buildMs:0} ms, {r.Triangles / 1000}k land and place triangles, {r.Flora.Values.Sum(l => l.Count)} trees and stones, {r.TrunkCount} solid.");
    }

    private static float LabelLift(LocationType t) => t switch
    {
        LocationType.SecretRealm => 80f,
        LocationType.SectGate => 50f,
        LocationType.City => 40f,
        _ => 24f,
    };

    /// <summary>Trees and stones: one MultiMesh per kind per block of the region, so far blocks can drop out.</summary>
    private const float FarFrom = 650f;

    private void AddFlora(Region3D r)
    {
        float s = r.SizeM;
        foreach (var (kind, list) in r.Flora)
        {
            bool small = Flora3D.IsClutter(kind);
            bool land = kind is Flora3D.K.Pillar or Flora3D.K.KarstHill;
            float range = Flora3D.ViewRange(kind) * (tier == 0 ? 0.6f : 1f);
            // Blocks so far ones can drop out: many for the small and numerous, few for the rare (fewer draws).
            int blocks = small ? 8 : list.Count > 2000 ? 4 : list.Count > 300 ? 2 : 1;
            Mesh3D full = Flora3D.Build(kind);
            Mesh near = full.ToMesh();
            // Trees beyond ~650 m are drawn as a simple stand-in of the same size and colours.
            Mesh? far = !small && !land && range > FarFrom * 1.2f ? Impostor(full).ToMesh() : null;
            var byBlock = list.GroupBy(t => (Math.Clamp((int)((t.Origin.X + s / 2) / s * blocks), 0, blocks - 1), Math.Clamp((int)((t.Origin.Z + s / 2) / s * blocks), 0, blocks - 1)));
            foreach (var g in byBlock)
            {
                var items = g.ToList();
                bool shade = Flora3D.CastsShade(kind) && !small;
                AddBlock(near, items, 0f, far != null ? FarFrom : range, shade);
                if (far != null)
                    AddBlock(far, items, FarFrom, range, false);
            }
        }
    }

    private void AddBlock(Mesh mesh, List<Transform3D> items, float from, float to, bool shadow)
    {
        var mm = new MultiMesh { TransformFormat = MultiMesh.TransformFormatEnum.Transform3D, Mesh = mesh, InstanceCount = items.Count };
        for (int i = 0; i < items.Count; i++)
            mm.SetInstanceTransform(i, items[i]);
        var mmi = new MultiMeshInstance3D { Multimesh = mm, MaterialOverride = flora };
        mmi.VisibilityRangeBegin = from;
        mmi.VisibilityRangeEnd = to;
        mmi.VisibilityRangeEndMargin = to > 0 ? to * 0.06f : 0f;
        mmi.VisibilityRangeFadeMode = GeometryInstance3D.VisibilityRangeFadeModeEnum.Disabled;
        mmi.CastShadow = shadow ? GeometryInstance3D.ShadowCastingSetting.On : GeometryInstance3D.ShadowCastingSetting.Off;
        content!.AddChild(mmi);
    }

    /// <summary>
    /// A far stand-in for a tree: a slim trunk and a faceted lens crown filling the tree's own bounds, in the
    /// average colours of its crown and trunk. About 20 triangles instead of 100-150.
    /// </summary>
    private static Mesh3D Impostor(Mesh3D m)
    {
        float minY = float.MaxValue, maxY = float.MinValue, rad = 0;
        foreach (Vector3 v in m.V)
        {
            minY = MathF.Min(minY, v.Y);
            maxY = MathF.Max(maxY, v.Y);
            rad = MathF.Max(rad, new Vector2(v.X, v.Z).Length());
        }
        float hgt = MathF.Max(maxY, 0.5f);
        Color crown = Avg(m, v => v.Y > hgt * 0.5f), trunk = Avg(m, v => v.Y < hgt * 0.25f && new Vector2(v.X, v.Z).Length() < rad * 0.2f);
        var o = new Mesh3D();
        o.Prism(Vector3.Zero, MathF.Max(rad * 0.06f, 0.2f), MathF.Max(rad * 0.04f, 0.12f), hgt * 0.5f, 4, trunk);
        float y0 = hgt * 0.35f, ym = hgt * 0.62f, r = rad * 0.85f;
        const int sides = 6;
        for (int i = 0; i < sides; i++)
        {
            float a0 = Mathf.Tau * i / sides, a1 = Mathf.Tau * (i + 1) / sides;
            Vector3 p0 = new(MathF.Cos(a0) * r, ym, MathF.Sin(a0) * r), p1 = new(MathF.Cos(a1) * r, ym, MathF.Sin(a1) * r);
            Vector3 top = new(0, hgt, 0), bot = new(0, y0, 0);
            Vector3 mid = (p0 + p1) / 2;
            o.TriFacing(p0, p1, top, new Vector3(mid.X, 0.6f * r, mid.Z), crown.Lightened(i % 2 * 0.05f));
            o.TriFacing(p0, p1, bot, new Vector3(mid.X, -0.8f * r, mid.Z), crown.Darkened(0.25f));
        }
        return o;
    }

    private static Color Avg(Mesh3D m, Func<Vector3, bool> where)
    {
        float r = 0, g = 0, b = 0;
        int n = 0;
        for (int i = 0; i < m.V.Count; i++)
            if (where(m.V[i]))
            {
                r += m.C[i].R;
                g += m.C[i].G;
                b += m.C[i].B;
                n++;
            }
        return n == 0 ? new Color(0.3f, 0.45f, 0.3f) : new Color(r / n, g / n, b / n);
    }

    /// <summary>Mist bands over the high ground and a sea of cloud round the region's edge.</summary>
    private void AddMist(Region3D r)
    {
        float s = r.SizeM;
        var rnd = new Random(7);
        // Over the mountains: bands at the feet of the peaks.
        for (int i = 0; i < 10; i++)
        {
            float x = (float)(rnd.NextDouble() - 0.5) * s * 0.9f, z = (float)(rnd.NextDouble() - 0.5) * s * 0.9f;
            float ground = r.SurfaceY(x, z);
            if (ground < 60f)
                continue;
            float y = ground * (0.45f + 0.2f * (float)rnd.NextDouble());
            AddCard(new Vector3(x, y, z), 420f + (float)rnd.NextDouble() * 300f, 0.55f);
        }
        // Low mist in the valleys.
        for (int i = 0; i < 6; i++)
        {
            float x = (float)(rnd.NextDouble() - 0.5) * s * 0.8f, z = (float)(rnd.NextDouble() - 0.5) * s * 0.8f;
            AddCard(new Vector3(x, MathF.Max(6f, r.SurfaceY(x, z) + 8f), z), 360f, 0.16f);
        }
        // The cloud sea at the rim: the region ends in cloud, like a diorama.
        float rim = 520f;
        for (int k = 0; k < 4; k++)
            for (int i = -2; i <= 2; i++)
            {
                float along = i * s / 4.5f;
                Vector3 at = k switch
                {
                    0 => new(along, 14f, -s / 2 - 40f),
                    1 => new(s / 2 + 40f, 14f, along),
                    2 => new(along, 14f, s / 2 + 40f),
                    _ => new(-s / 2 - 40f, 14f, along),
                };
                AddCard(at, rim, 0.95f);
            }
    }

    private void AddCard(Vector3 at, float size, float strength)
    {
        var m = (ShaderMaterial)mist.Duplicate();
        m.SetShaderParameter("strength", strength);
        content!.AddChild(new MeshInstance3D
        {
            Mesh = new PlaneMesh { Size = new Vector2(size, size) },
            MaterialOverride = m,
            Position = at,
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
        });
    }

    /// <summary>You: a cultivator in your robe at your place, with a ring of gold light so you are found from far off.</summary>
    private void AddMe(Region3D r)
    {
        var player = Game.World?.Player;
        var look = player != null ? View.MapIcons.LookOf(player) : new View.MapIcons.Look(false, Palette.Hex(0x6a3a2a), Palette.Gold);
        figure = new Figure3D(look, lit);
        // The gold ring that finds you from far off: its own piece, put away when you walk close by.
        var ring = new Mesh3D();
        int n = 24;
        for (int i = 0; i < n; i++)
        {
            float a0 = Mathf.Tau * i / n, a1 = Mathf.Tau * (i + 1) / n;
            Vector3 p0 = new(MathF.Cos(a0) * 1.4f, 0.25f, MathF.Sin(a0) * 1.4f), p1 = new(MathF.Cos(a1) * 1.4f, 0.25f, MathF.Sin(a1) * 1.4f);
            ring.QuadFacing(p0, p1, p1 * 0.82f + new Vector3(0, 0.05f, 0), p0 * 0.82f + new Vector3(0, 0.05f, 0), Vector3.Up, Palette.Gold, glow: 1f);
        }
        meRing = new MeshInstance3D { Mesh = ring.ToMesh(), MaterialOverride = lit, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off };
        me = figure.Root;
        me.AddChild(meRing);
        Vector3 at = Vector3.Zero;
        if (player != null && r.Atlas.ById.TryGetValue(player.LocationId, out Place? here))
        {
            at = r.Local(here.P, 0) + new Vector3(Kit3D.Footprint(here.Type) + 6f, 0, 8f);
            at.Y = r.SurfaceY(at.X, at.Z);
        }
        me.Position = at;
        content!.AddChild(me);
    }

    private void AddLabel(Place p, Vector3 at)
    {
        var l = new Label { Text = p.Name, MouseFilter = Control.MouseFilterEnum.Ignore, HorizontalAlignment = HorizontalAlignment.Center };
        bool big = p.Type is LocationType.City or LocationType.SectGate or LocationType.MortalTown or LocationType.ClanEstate;
        l.AddThemeFontSizeOverride("font_size", big ? 16 : 13);
        l.AddThemeColorOverride("font_color", big ? new Color("f2e6c8") : new Color("d8ccb0"));
        l.AddThemeColorOverride("font_outline_color", new Color("15110c"));
        l.AddThemeConstantOverride("outline_size", 5);
        rect.AddChild(l);
        labels.Add((l, at, p));
    }

    // --- Each frame -----------------------------------------------------------------------------------

    private StandardMaterial3D? plain;

    /// <summary>Test: the engine's own material in place of the painted light, to compare shadows.</summary>
    private void SwapTest()
    {
        plain ??= new StandardMaterial3D { VertexColorUseAsAlbedo = true, VertexColorIsSrgb = true };
        if (content == null)
            return;
        foreach (Node n in content.GetChildren())
            if (n is GeometryInstance3D g && (g.MaterialOverride == lit || g.MaterialOverride == plain))
                g.MaterialOverride = g.MaterialOverride == lit ? plain : lit;
        WandererMod.Instance.Log.Info($"3D map test: shadows {sun.ShadowEnabled}, mode {sun.DirectionalShadowMode}, max {sun.DirectionalShadowMaxDistance}");
    }

    private int placeTurn, testTurn;

    /// <summary>The camera to the next settlement round about, close enough to see its streets.</summary>
    private void NextPlace()
    {
        if (region == null || region.Places.Count == 0)
            return;
        var order = region.Places.OrderBy(x => x.At.Length()).ToList();
        var (pad, _, at) = order[placeTurn++ % order.Count];
        target = at;
        dist = Math.Max(160f, pad.R * 4.2f);
    }

    private void ResetCamera()
    {
        follow = true;
        if (region == null)
            return;
        target = me?.Position ?? Vector3.Zero;
        dist = Walking ? 13f : 1100f;
        yaw = Walking ? yaw : 0.35f;
    }

    // --- Inside a place -----------------------------------------------------------------------------------

    private Place3D? place3d;
    private Label? hover;

    /// <summary>
    /// Inside a place (walking into it, or the game has you in it): the place in 3D, at true scale, run by its own
    /// scene; the land waits hidden behind it until you walk out. True while inside.
    /// </summary>
    private bool PlaceTick(float dt)
    {
        View.PlaceScene? scene = Walker.On ? Walker.Scene : null;
        if (place3d != null && place3d.Scene != scene)
            LeavePlace();
        if (scene == null || Game.World is not { } w)
            return false;
        if (place3d == null)
        {
            place3d = Place3D.Create(scene, w, lit, flora);
            world.AddChild(place3d.Root);
            if (content != null)
                content.Visible = false;
            foreach (var (l, _, _) in labels)
                l.Visible = false;
        }
        place3d.Update(w, dt, cam, sub.Size);
        place3d.ApplySky(w, sun, env);
        // The name of who or what is under the mouse, in the map's own label style.
        if (hover == null || !GodotObject.IsInstanceValid(hover))
        {
            hover = new Label { MouseFilter = Control.MouseFilterEnum.Ignore, HorizontalAlignment = HorizontalAlignment.Center };
            hover.AddThemeFontSizeOverride("font_size", 14);
            hover.AddThemeColorOverride("font_outline_color", new Color("15110c"));
            hover.AddThemeConstantOverride("outline_size", 5);
            rect.AddChild(hover);
        }
        hover.Visible = place3d.HoverText != null && !cam.IsPositionBehind(place3d.HoverWorld);
        if (hover.Visible)
        {
            hover.Text = place3d.HoverText;
            hover.AddThemeColorOverride("font_color", place3d.HoverColor);
            Vector2 size = hover.GetMinimumSize();
            hover.Size = size;
            hover.Position = cam.UnprojectPosition(place3d.HoverWorld) * rect.Size / (Vector2)sub.Size - new Vector2(size.X / 2, size.Y);
        }
        int draws = (int)sub.GetRenderInfo(Viewport.RenderInfoType.Visible, Viewport.RenderInfo.DrawCallsInFrame);
        readout.Text = $"{Engine.GetFramesPerSecond():0} fps   {draws} draws   {TierNames[tier]}   {place3d.Title}\n" +
                       "Click to walk, or on someone or something to see to it.  WASD to walk, drag to turn, wheel to zoom";
        readout.Position = new Vector2(8, rect.Size.Y - 44);
        return true;
    }

    private void LeavePlace()
    {
        if (place3d == null)
            return;
        place3d.Dispose();
        place3d = null;
        if (hover != null && GodotObject.IsInstanceValid(hover))
            hover.Visible = false;
        if (content != null && GodotObject.IsInstanceValid(content))
            content.Visible = true;
        // Back on the land: the walking camera picks you up afresh.
        wasWalking = false;
    }

    // --- Walking ----------------------------------------------------------------------------------------

    private bool follow = true, wasWalking;

    /// <summary>How close the camera may come: over your shoulder walking, further out over the map.</summary>
    private static float MinDist => Walking ? 4f : 30f;
    private Vector2? pressAt;
    private MeshInstance3D? marker, meRing;
    private Figure3D? figure;
    private float meYaw;
    private Vector2 lastPos;

    /// <summary>
    /// While you walk: the walker (the game's rules) moves you; here the keys are turned to the camera, the land
    /// says what blocks you, you are drawn where you stand, and the camera follows you.
    /// </summary>
    private void Walk(float dt)
    {
        Region3D r = region!;
        if (!Walking)
        {
            if (Walker.Turn != null)
            {
                Walker.Turn = null;
                Walker.Blocked = null;
                Walker.Pace = 1f;
            }
            if (marker != null)
                marker.Visible = false;
            wasWalking = false;
            return;
        }
        // Screen up is the camera's forward; the land's x and z are the map's x and y.
        float y0 = yaw;
        Walker.Turn = d =>
        {
            Vector3 fwd = new(-MathF.Sin(y0), 0, -MathF.Cos(y0)), right = new(MathF.Cos(y0), 0, -MathF.Sin(y0));
            Vector3 w = right * d.X - fwd * d.Y;
            return new Vector2(w.X, w.Z).Normalized();
        };
        Walker.Blocked = q =>
        {
            Vector3 l = r.Local(q, 0);
            return r.Blocks(l.X, l.Z);
        };
        // Drawn life size, you go at a person's pace, not the 2D map's (Shift still hurries you).
        Walker.Pace = 0.5f;
        if (!wasWalking)
        {
            wasWalking = true;
            follow = true;
            dist = 13f;
            lastPos = Walker.Pos;
        }
        if (me == null)
            return;
        Vector3 at = r.Local(Walker.Pos, 0);
        at.Y = r.WalkY(at.X, at.Z);
        Vector2 moved = Walker.Pos - lastPos;
        lastPos = Walker.Pos;
        if (moved.LengthSquared() > 1e-8f)
            meYaw = Mathf.LerpAngle(meYaw, MathF.Atan2(moved.X, moved.Y), 1f - MathF.Exp(-dt * 12f));
        float bob = Walker.Moving && !Walker.Flying ? MathF.Abs(MathF.Sin(Walker.Phase * MathF.PI)) * 0.07f : 0f;
        me.Position = at + new Vector3(0, bob + (Walker.Flying ? 2.5f : 0f), 0);
        me.Rotation = new Vector3(0, meYaw, 0);
        // The walker counts a step per 1.9 m (the 2D map's), the figure steps about 0.75 m: match its stride to the ground.
        figure?.Animate(Walker.Phase * 2.5f, Walker.Moving, Walker.Flying, dt);
        if (follow)
            target = target.Lerp(at, 1f - MathF.Exp(-dt * 10f));
        // Walking to a spot you clicked, the camera swings round behind you (with the keys it stays put: they
        // walk you about the camera's view).
        if (follow && !dragTurn && Walker.Moving && Walker.Target != null)
            yaw = Mathf.LerpAngle(yaw, meYaw + MathF.PI, 1f - MathF.Exp(-dt * 1.8f));
        if (marker != null)
        {
            marker.Visible = Walker.Target is not null;
            if (Walker.Target is { } t)
            {
                Vector3 m = r.Local(t, 0);
                m.Y = r.WalkY(m.X, m.Z) + 0.05f;
                marker.Position = m;
                float pulse = 1f + 0.12f * MathF.Sin((float)Time.GetTicksMsec() / 180f);
                marker.Scale = new Vector3(pulse, 1, pulse);
            }
        }
    }

    /// <summary>The point of the land under a spot on the map (a ray from the camera, marched until it meets the ground).</summary>
    private Vector3? GroundAt(Vector2 onRect)
    {
        if (region == null)
            return null;
        Vector2 p = onRect * (Vector2)sub.Size / rect.Size;
        Vector3 o = cam.ProjectRayOrigin(p), d = cam.ProjectRayNormal(p);
        float step = MathF.Max(0.5f, dist * 0.004f), t = 0;
        for (int i = 0; i < 6000 && t < cam.Far; i++, t += step)
        {
            Vector3 q = o + d * t;
            if (q.Y <= region.WalkY(q.X, q.Z))
            {
                // Back up and close in on the crossing.
                float a = t - step, b = t;
                for (int k = 0; k < 12; k++)
                {
                    float m = (a + b) / 2;
                    Vector3 qm = o + d * m;
                    if (qm.Y <= region.WalkY(qm.X, qm.Z)) b = m; else a = m;
                }
                return o + d * b;
            }
            step *= 1.004f;
        }
        return null;
    }

    private static Mesh3D Ring(float r, float w, Color c)
    {
        var m = new Mesh3D();
        int n = 20;
        for (int i = 0; i < n; i++)
        {
            float a0 = Mathf.Tau * i / n, a1 = Mathf.Tau * (i + 1) / n;
            Vector3 p0 = new(MathF.Cos(a0) * r, 0, MathF.Sin(a0) * r), p1 = new(MathF.Cos(a1) * r, 0, MathF.Sin(a1) * r);
            m.QuadFacing(p0, p1, p1 * w, p0 * w, Vector3.Up, c, glow: 1f);
        }
        return m;
    }

    private void Steer(float dt)
    {
        float pan = dist * 0.9f * dt;
        Vector3 fwd = new Vector3(-MathF.Sin(yaw), 0, -MathF.Cos(yaw)), right = new Vector3(MathF.Cos(yaw), 0, -MathF.Sin(yaw));
        if (view.IsVisibleInTree() && !Walking)
        {
            if (Input.IsPhysicalKeyPressed(Key.W) || Input.IsPhysicalKeyPressed(Key.Up)) target += fwd * pan;
            if (Input.IsPhysicalKeyPressed(Key.S) || Input.IsPhysicalKeyPressed(Key.Down)) target -= fwd * pan;
            if (Input.IsPhysicalKeyPressed(Key.D) || Input.IsPhysicalKeyPressed(Key.Right)) target += right * pan;
            if (Input.IsPhysicalKeyPressed(Key.A) || Input.IsPhysicalKeyPressed(Key.Left)) target -= right * pan;
            if (Input.IsPhysicalKeyPressed(Key.Q)) yaw += 1.2f * dt;
            if (Input.IsPhysicalKeyPressed(Key.E)) yaw -= 1.2f * dt;
            if (Input.IsPhysicalKeyPressed(Key.Z)) dist = Math.Clamp(dist * (1f - 1.4f * dt), MinDist, 5200f);
            if (Input.IsPhysicalKeyPressed(Key.X)) dist = Math.Clamp(dist * (1f + 1.4f * dt), MinDist, 5200f);
        }
        float half = region!.SizeM / 2 - 40f;
        target.X = Math.Clamp(target.X, -half, half);
        target.Z = Math.Clamp(target.Z, -half, half);
        target.Y = MathF.Max(0f, region.SurfaceY(target.X, target.Z));

        // The tilt follows the zoom: low and close to the ground, steeper the further out (Bannerlord, CK3).
        float t = Math.Clamp((MathF.Log(dist) - MathF.Log(40f)) / (MathF.Log(4500f) - MathF.Log(40f)), 0f, 1f);
        float pitch = Mathf.DegToRad(MathF.Max(9f, Mathf.Lerp(24f, 64f, t * t * (3 - 2 * t)) - lowView * 14f));
        // Walking: a third-person camera, low behind you, rising as you zoom out.
        if (Walking)
        {
            float w = Math.Clamp((dist - 4f) / 70f, 0f, 1f);
            pitch = Mathf.DegToRad(Mathf.Lerp(12f, 42f, MathF.Sqrt(w)));
        }
        Vector3 dir = new(MathF.Sin(yaw) * MathF.Cos(pitch), MathF.Sin(pitch), MathF.Cos(yaw) * MathF.Cos(pitch));
        Vector3 look = Walking ? target + new Vector3(0, 1.3f, 0) : target;
        Vector3 pos = look + dir * dist;
        float ground = region.SurfaceY(pos.X, pos.Z);
        float clear = Walking ? 1.2f : 12f;
        if (pos.Y < ground + clear)
            pos.Y = ground + clear;
        if (Walking)
        {
            // A hill between you and the camera lifts the camera over it.
            for (int i = 1; i < 8; i++)
            {
                float f = i / 8f;
                Vector3 p = look.Lerp(pos, f);
                float need = region.SurfaceY(p.X, p.Z) + 0.8f;
                if (p.Y < need)
                    pos.Y = MathF.Max(pos.Y, look.Y + (need - look.Y) / f);
            }
        }
        cam.LookAtFromPosition(pos, Walking ? look : target + new Vector3(0, Math.Min(dist * 0.02f, 6f), 0), Vector3.Up);
        flora.SetShaderParameter("cut", Walking);
        if (Walking)
        {
            flora.SetShaderParameter("cut_a", pos);
            flora.SetShaderParameter("cut_b", (me?.Position ?? target) + new Vector3(0, 1.0f, 0));
            flora.SetShaderParameter("cut_r", Math.Clamp(dist * 0.28f, 3.4f, 9f));
        }
        cam.Near = Math.Clamp(dist * 0.01f, 0.3f, 20f);
        cam.Far = dist * 5f + 3000f;
        sun.DirectionalShadowMaxDistance = Math.Clamp(dist * 2.6f, 200f, 4500f);
        // You grow as the camera pulls away, so you are always to be found (walking, close by, you are life size).
        if (me != null)
        {
            float sc = Math.Clamp(dist / 140f, 1f, 30f);
            if (meRing != null)
                meRing.Visible = !Walking || dist > 45f;
            me.Scale = new Vector3(sc, sc, sc);
        }
        env.FogDensity = 0.35f / (dist * 3f + 1200f);
    }

    private void OnGui(InputEvent e)
    {
        if (place3d != null)
        {
            if (place3d.GuiInput(e, cam, rect.Size, sub.Size))
                rect.AcceptEvent();
            return;
        }
        switch (e)
        {
            case InputEventMouseButton mb:
                if (mb.ButtonIndex == MouseButton.WheelUp && mb.Pressed)
                    dist = Math.Clamp(dist * 0.88f, MinDist, 5200f);
                else if (mb.ButtonIndex == MouseButton.WheelDown && mb.Pressed)
                    dist = Math.Clamp(dist * 1.14f, MinDist, 5200f);
                else if (mb.ButtonIndex == MouseButton.Left)
                {
                    dragPan = mb.Pressed;
                    if (mb.Pressed)
                        pressAt = mb.Position;
                    else if (Walking && pressAt is { } at && at.DistanceTo(mb.Position) < 6f && GroundAt(mb.Position) is { } g)
                    {
                        // A click on the land walks you there.
                        Walker.WalkToMap(region!.Game(g.X, g.Z));
                        follow = true;
                    }
                }
                else if (mb.ButtonIndex is MouseButton.Right or MouseButton.Middle)
                    dragTurn = mb.Pressed;
                rect.AcceptEvent();
                break;
            case InputEventMouseMotion mm:
                if (dragPan && Walking && pressAt is { } p0 && p0.DistanceTo(mm.Position) >= 6f)
                    follow = false;
                if (dragPan)
                {
                    float k = dist * 0.0021f;
                    Vector3 fwd = new(-MathF.Sin(yaw), 0, -MathF.Cos(yaw)), right = new(MathF.Cos(yaw), 0, -MathF.Sin(yaw));
                    target -= right * mm.Relative.X * k;
                    target += fwd * mm.Relative.Y * k;
                }
                if (dragTurn)
                    yaw -= mm.Relative.X * 0.006f;
                rect.AcceptEvent();
                break;
        }
    }

    private void PlaceLabels()
    {
        Vector2 scale = rect.Size / (Vector2)sub.Size;
        var taken = new List<Rect2>();
        foreach (var (l, at, p) in labels.OrderBy(x => x.P.Type is LocationType.City or LocationType.SectGate ? 0 : x.P.Type is LocationType.MortalTown or LocationType.ClanEstate ? 1 : 2))
        {
            float d = cam.GlobalPosition.DistanceTo(at);
            bool minor = p.Type is LocationType.Wilderness or LocationType.SpiritVein;
            if (cam.IsPositionBehind(at) || d > (minor ? 1800f : 4200f))
            {
                l.Visible = false;
                continue;
            }
            Vector2 s = cam.UnprojectPosition(at) * scale;
            Vector2 size = l.GetMinimumSize();
            var r = new Rect2(s - new Vector2(size.X / 2, size.Y), size);
            if (!new Rect2(Vector2.Zero, rect.Size).Grow(-4).Encloses(r) || taken.Any(t => t.Intersects(r)))
            {
                l.Visible = false;
                continue;
            }
            taken.Add(r.Grow(3));
            l.Visible = true;
            l.Position = r.Position;
            l.Size = size;
        }
    }

    private void Readout()
    {
        int draws = (int)sub.GetRenderInfo(Viewport.RenderInfoType.Visible, Viewport.RenderInfo.DrawCallsInFrame);
        int prims = (int)sub.GetRenderInfo(Viewport.RenderInfoType.Visible, Viewport.RenderInfo.PrimitivesInFrame);
        ulong vram = RenderingServer.GetRenderingInfo(RenderingServer.RenderingInfo.VideoMemUsed);
        readout.Text = $"{Engine.GetFramesPerSecond():0} fps   {draws} draws   {prims / 1000}k tris   {vram / (1024 * 1024)} MB video   {TierNames[tier]}   {Keys[timeKey].Name}   built in {buildMs / 1000:0.0} s\n" +
                       (Walking ? "Click the land or WASD to walk, Shift to hurry, T or E to act.  Drag to look about, right-drag to turn, wheel to zoom   R back to you"
                                : "Drag to move, right-drag to turn, wheel to zoom.  F next place   M highest peak   L lower the view   T time of day   G quality   R back to you");
        readout.Position = new Vector2(8, rect.Size.Y - 44);
    }

    private void ApplyTier()
    {
        sun.ShadowEnabled = tier > 0;
        sun.DirectionalShadowMode = tier == 2 ? DirectionalLight3D.ShadowMode.Parallel2Splits : DirectionalLight3D.ShadowMode.Orthogonal;
        sub.Msaa3D = tier == 0 ? Viewport.Msaa.Disabled : tier == 1 ? Viewport.Msaa.Msaa2X : Viewport.Msaa.Msaa4X;
        post.SetShaderParameter("tilt", tier == 0 ? 0f : 1f);
        SetLit("cloud_k", tier == 0 ? 0f : 0.22f);
    }

    // --- The time of day (art bible 6) ----------------------------------------------------------------

    private readonly record struct Key3(string Name, Color Sun, float Energy, float Elev, Color Horizon, Color HemiSky, Color HemiGnd, Color ShTint, Color Mist, float Glow, Color Shallow, Color Deep);

    private static Color X(uint v) => Palette.Hex(v);

    private static readonly Key3[] Keys =
    {
        new("Dawn", X(0xffb48a), 0.85f, 10f, X(0xf2c6a0), X(0x8a96c0), X(0x6a4a40), X(0x6a6aa8), X(0xf6dcc6), 0.4f, X(0x5a8a96), X(0x1e3a52)),
        new("Morning", X(0xffe6c6), 1.05f, 30f, X(0xd8e4ea), X(0xa3b6d6), X(0x7a6450), X(0x7a80b8), X(0xeef2f2), 0f, X(0x4f9a92), X(0x173a4e)),
        new("Noon", X(0xfff6e6), 1.2f, 55f, X(0xcfe0e6), X(0xa8bcd8), X(0x80705a), X(0x8088bc), X(0xf2f4f2), 0f, X(0x4f9a92), X(0x173a4e)),
        new("Golden hour", X(0xffd6a0), 1.0f, 14f, X(0xead8bc), X(0x9aa6c8), X(0x7a5a40), X(0x6e6aa6), X(0xfbe3b8), 0.5f, X(0x5a9a8a), X(0x1e3a4e)),
        new("Dusk", X(0xff8f5a), 0.7f, 5f, X(0xc98f86), X(0x6e78a6), X(0x5a3a3a), X(0x5e5aa0), X(0xd8a8a0), 0.85f, X(0x4a6a7a), X(0x182a40)),
        new("Night", X(0xa8bce8), 0.42f, 35f, X(0x2c3d5e), X(0x4a5f8a), X(0x28242e), X(0x4a5a9a), X(0x5a6c90), 1.0f, X(0x1e4652), X(0x0c1c2c)),
    };

    private void Sky()
    {
        Key3 k = Keys[timeKey];
        float az = Mathf.DegToRad(Region3D.SunAzimuthDeg);
        float el = Mathf.DegToRad(k.Elev);
        var dir = new Vector3(MathF.Cos(el) * MathF.Sin(az), MathF.Sin(el), MathF.Cos(el) * MathF.Cos(az));
        sun.LookAtFromPosition(dir * 100f, Vector3.Zero, Vector3.Up);
        sun.LightColor = k.Sun;
        sun.LightEnergy = k.Energy;
        env.BackgroundColor = k.Horizon;
        env.FogLightColor = k.Horizon;
        env.FogHeight = 4f;
        env.FogHeightDensity = 0.0009f;
        SetLit("sh_tint", k.ShTint.Lightened(0.1f));
        SetLit("sky_amb", ToV(k.HemiSky));
        SetLit("gnd_amb", ToV(k.HemiGnd));
        SetLit("amb_k", k.Name == "Night" ? 0.55f : 0.34f);
        SetLit("glow", k.Glow);
        SetLit("sun_elev", k.Elev / 90f);
        water.SetShaderParameter("shallow", ToV(k.Shallow));
        water.SetShaderParameter("deep", ToV(k.Deep));
        water.SetShaderParameter("sky", ToV(k.Horizon));
        water.SetShaderParameter("sun_dir", dir);
        water.SetShaderParameter("light_k", k.Name == "Night" ? 0.7f : 1f);
        mist.SetShaderParameter("mist_col", new Color(k.Mist, 1f));
        if (content != null)
            foreach (Node n in content.GetChildren())
                if (n is MeshInstance3D { MaterialOverride: ShaderMaterial sm } && sm != lit && sm != water && sm.Shader == mist.Shader)
                    sm.SetShaderParameter("mist_col", new Color(k.Mist, 1f));
        post.SetShaderParameter("paper_k", k.Name == "Night" ? 0.03f : 0.08f);
    }

    private static Color ToV(Color c) => c;
}
