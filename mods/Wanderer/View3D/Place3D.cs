using Cultivation.Sim.Worlds;
using Godot;
using Meridian;
using Wanderer.Core;
using PlaceScene = Wanderer.View.PlaceScene;

namespace Wanderer.View3D;

/// <summary>
/// The place you are in (the walkable <see cref="PlaceScene"/>), at true scale in 3D: its ground, streets, water,
/// walls, houses, trees and stones, its people and beasts, you, and the room you have gone into. Nothing here decides
/// anything: the 2D scene still runs every rule (walking, what blocks, doors and rooms, people, talk, shops, the
/// way out, the clock) and this only draws what it says and hands it the clicks on the 3D ground as clicks on its
/// squares. One square of the place is <see cref="Tile"/> metres (a person is 1.75 m, a door 2.2 m); a square of a
/// room is <see cref="RoomTile"/> metres.
/// <para>
/// How to host it (Map3D owns the SubViewport, camera, sun and environment):
/// <code>
/// // Each frame, after Walker.Update has run the scene:
/// if (place3d?.Scene != Walker.Scene) { place3d?.Dispose(); place3d = null; }
/// if (place3d == null &amp;&amp; Walker.Scene is { } s) {
///     place3d = Place3D.Create(s, world, lit, flora);  // hides the 2D scene's drawing (it keeps running)
///     world3d.AddChild(place3d.Root);                  // at the world's origin (leave it there); hide the overworld content
/// }
/// if (place3d != null) {
///     place3d.Update(world, dt, cam, sub.Size);         // moves the camera, the figures, the cutaway uniforms
///     place3d.ApplySky(world, sun, env);                // the place's own hour (instead of Map3D.Sky)
///     // optional: show place3d.HoverText at cam.UnprojectPosition(place3d.HoverWorld) * rect.Size / sub.Size
/// }
/// // In the TextureRect's GuiInput, while inside:
/// if (place3d != null &amp;&amp; place3d.GuiInput(e, cam, rect.Size, sub.Size)) rect.AcceptEvent();
/// // Leaving the place (Walker.Scene becomes null) or turning the 3D map off: place3d.Dispose() (shows the 2D scene again).
/// </code>
/// Keys need nothing: the scene reads WASD itself, and Place3D turns them by the camera (PlaceScene.KeyTurn); E and
/// the line at the foot of the map stay the Walker's. Mouse: click to walk / to go up to someone or something and see
/// to it, drag (either button) to turn the camera, wheel to zoom.
/// </para>
/// </summary>
internal sealed partial class Place3D : IDisposable
{
    /// <summary>Metres to one square of the place: a street is a square wide, a house three to seven squares long.</summary>
    public const float Tile = 2f;

    /// <summary>Metres to one square inside a building (rooms are planned finer: a bed, a counter, a cushion a square).</summary>
    public const float RoomTile = 1.5f;

    public PlaceScene Scene { get; }
    public Node3D Root { get; }

    /// <summary>The name of whoever (or whatever) is under the mouse, as the 2D scene labels it; null for none.</summary>
    public string? HoverText { get; private set; }
    public Color HoverColor { get; private set; } = Palette.Gold;

    /// <summary>Where to put <see cref="HoverText"/>: a point over their head, in the 3D world.</summary>
    public Vector3 HoverWorld { get; private set; }

    /// <summary>The title of where you are (the place, or the room you are in), for the host to show if it likes.</summary>
    public string Title => Scene.Title3D;

    private readonly ShaderMaterial lit, flora;
    private readonly Node3D town;
    private Node3D? roomNode;
    private object? roomOf;
    private bool roomBuilt;
    private MeshInstance3D? landMesh;
    private int landStamp = int.MinValue;
    private MeshInstance3D? exitsNode;
    private readonly Crowd crowd;
    private readonly Node3D me;
    private readonly Figure3D figure;
    private readonly MeshInstance3D alertMark;

    // Camera: orbiting you, low behind.
    private float yaw, pitchAdd, dist = 15f;
    private Vector3 target;
    private bool snapped;
    private Vector2? pressAt;
    private bool dragging;
    private Vector2? mouseAt;
    private Vector2 lastRect = Vector2.One, lastSub = Vector2.One;
    private float meYaw;
    private float lastDt = 1f / 60f;
    private bool disposed;

    private Place3D(PlaceScene scene, World world, ShaderMaterial lit, ShaderMaterial flora)
    {
        Scene = scene;
        this.lit = lit;
        this.flora = flora;
        Root = new Node3D { Name = "WandererPlace3D" };
        town = new Node3D { Name = "Town" };
        Root.AddChild(town);
        BuildTown(world);          // Place3D.Town.cs
        crowd = new Crowd(Root, lit); // Place3D.Figures.cs
        var who = world.Player ?? Game.World?.Player;
        figure = new Figure3D(who != null ? View.MapIcons.LookOf(who) : new View.MapIcons.Look(false, Palette.Hex(0x6a3a2a), Palette.Gold), lit);
        me = figure.Root;
        me.Name = "You";
        alertMark = new MeshInstance3D { Mesh = AlertMesh().ToMesh(), MaterialOverride = lit, Visible = false, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off };
        me.AddChild(alertMark);
        Root.AddChild(me);
        meYaw = FacingYaw(scene.Facing3D);
        yaw = 0f; // the camera to the south, looking north: up the 2D view's screen
        scene.Show2D = false;
    }

    /// <summary>Builds the 3D place for a scene and hides the scene's 2D drawing. Add <see cref="Root"/> to the 3D world.</summary>
    public static Place3D Create(PlaceScene scene, World world, ShaderMaterial lit, ShaderMaterial flora) => new(scene, world, lit, flora);

    public void Dispose()
    {
        if (disposed)
            return;
        disposed = true;
        Scene.KeyTurn = null;
        Scene.Show2D = true;
        flora.SetShaderParameter("cut", false);
        ResetWeather(); // Place3D.Weather.cs
        if (GodotObject.IsInstanceValid(Root))
            Root.QueueFree();
    }

    private bool Inside => Scene.RoomRef3D != null;
    private float Scale => Inside ? RoomTile : Tile;

    /// <summary>A square's centre (fractional squares too) in metres, on the ground of the place or the room.</summary>
    private Vector3 At(Vector2 sq, float y = 0f) => new((sq.X + 0.5f) * Scale, y, (sq.Y + 0.5f) * Scale);

    private static float FacingYaw(Vector2I f) => f == Vector2I.Zero ? 0f : MathF.Atan2(f.X, f.Y);

    // --- Each frame ---------------------------------------------------------------------------------

    /// <summary>
    /// Every frame: follows the scene (the room you are in, what the land shows), puts you and everyone where the
    /// scene has them, and places <paramref name="cam"/> behind you. <paramref name="viewportSize"/>: the
    /// SubViewport's size in pixels.
    /// </summary>
    public void Update(World world, float dt, Camera3D cam, Vector2 viewportSize)
    {
        if (disposed || !GodotObject.IsInstanceValid(Root))
            return;
        dt = Math.Min(dt, 0.1f);
        lastDt = dt;
        float t = Scene.Time3D;
        if (viewportSize.X > 0 && viewportSize.Y > 0)
            lastSub = viewportSize;

        // In or out of a building: the room's own ground, or the place's.
        object? r = Scene.RoomRef3D;
        if (!ReferenceEquals(r, roomOf) || (r != null) != roomBuilt)
        {
            roomOf = r;
            roomNode?.QueueFree();
            roomNode = null;
            roomBuilt = r != null;
            if (r != null)
            {
                roomNode = BuildRoom(); // Place3D.Room.cs
                Root.AddChild(roomNode);
            }
            town.Visible = r == null;
            if (exitsNode != null)
                exitsNode.Visible = r == null;
            snapped = false;
            yaw = 0f;
            dist = r != null ? 10f : 15f;
            pitchAdd = 0f;
        }
        if (r == null && Scene.LandStamp3D(world) is var stamp && stamp != landStamp)
        {
            landStamp = stamp;
            RebuildLand(world); // Place3D.Town.cs
        }
        if (r == null)
            UpdateScars(world); // Place3D.Scars.cs

        // The keys walk you about the camera's view: W away from it.
        float y0 = yaw;
        Scene.KeyTurn = d =>
        {
            Vector3 fwd = new(-MathF.Sin(y0), 0, -MathF.Cos(y0)), right = new(MathF.Cos(y0), 0, -MathF.Sin(y0));
            Vector3 w = right * d.X - fwd * d.Y;
            return MathF.Abs(w.X) >= MathF.Abs(w.Z) ? new Vector2I(Math.Sign(w.X), 0) : new Vector2I(0, Math.Sign(w.Z));
        };

        // You.
        Vector2 sq = Scene.Me3D;
        Vector3 at = At(sq, GroundY(sq));
        meYaw = Mathf.LerpAngle(meYaw, FacingYaw(Scene.Facing3D), 1f - MathF.Exp(-dt * 14f));
        bool moving = Scene.MeMoving3D;
        float bob = moving ? MathF.Abs(MathF.Sin(Scene.MePhase3D * MathF.PI)) * 0.06f : 0f;
        me.Position = at + new Vector3(0, bob, 0);
        me.Rotation = new Vector3(0, meYaw, 0);
        figure.Animate(Scene.MePhase3D, moving, false, dt);
        alertMark.Visible = Scene.Alert3D;
        if (alertMark.Visible)
            alertMark.Scale = Vector3.One * (1f + 0.15f * MathF.Sin(t * 20f));

        // Everyone else.
        crowd.Update(this, world, dt, t);

        // The way out, bobbing.
        if (exitsNode != null)
            exitsNode.Position = new Vector3(0, 0.15f + 0.12f * MathF.Sin(t * 3f), 0);
        if (roomNode != null)
            RoomFrame(cam, t); // Place3D.Room.cs: the near walls drop away

        Steer(cam, dt, at);
        Hover(world, cam);
    }

    /// <summary>The height of the walking surface under a square (a bridge's deck stands over the water).</summary>
    private float GroundY(Vector2 sq)
    {
        if (Inside)
            return 0f;
        var p = new Vector2I((int)MathF.Round(sq.X), (int)MathF.Round(sq.Y));
        if (Scene.GroundAt3D(p.X, p.Y) == PlaceScene.Ground3D.Bridge)
            return Hs0(p.X, p.Y) + BridgeDeck;
        // Wading a water square (a beast, now and then): at the water's level, not on its bed.
        if (Wet(p.X, p.Y))
            return Hs0(p.X, p.Y);
        return GroundH((sq.X + 0.5f) * Tile, (sq.Y + 0.5f) * Tile); // Place3D.Height.cs
    }

    // --- The camera ---------------------------------------------------------------------------------

    private float MinDist => 3.5f;
    private float MaxDist => Inside ? 20f : 48f;

    private void Steer(Camera3D cam, float dt, Vector3 meAt)
    {
        Vector3 look = meAt + new Vector3(0, 1.3f, 0);
        target = snapped ? target.Lerp(look, 1f - MathF.Exp(-dt * 10f)) : look;
        snapped = true;
        // Walking to somewhere clicked, the camera swings slowly round behind you.
        if (!dragging && Scene.OnWay3D && Scene.MeMoving3D)
            yaw = Mathf.LerpAngle(yaw, meYaw + MathF.PI, 1f - MathF.Exp(-dt * 0.9f));
        // Low behind you close in, higher as you pull out; higher still in a room, to see over its furniture.
        float w = Math.Clamp((dist - MinDist) / 40f, 0f, 1f);
        // Looking down the street over the eaves (a low camera puts whole house fronts between it and you).
        float pitchDeg = Inside ? Mathf.Lerp(40f, 62f, MathF.Sqrt(w)) : Mathf.Lerp(34f, 55f, MathF.Sqrt(w));
        float pitch = Mathf.DegToRad(Math.Clamp(pitchDeg + pitchAdd, 6f, 80f));
        Vector3 dir = new(MathF.Sin(yaw) * MathF.Cos(pitch), MathF.Sin(pitch), MathF.Cos(yaw) * MathF.Cos(pitch));
        Vector3 pos = target + dir * dist;
        float floor = (Inside ? 0f : SurfaceH(pos.X, pos.Z)) + 0.6f;
        if (pos.Y < floor)
            pos.Y = floor;
        cam.LookAtFromPosition(pos, target, Vector3.Up);
        cam.Near = 0.15f;
        cam.Far = 600f;
        // What stands between the camera and you thins away (walls, roofs, trees).
        flora.SetShaderParameter("cut", true);
        flora.SetShaderParameter("cut_a", pos);
        flora.SetShaderParameter("cut_b", meAt + new Vector3(0, 1.0f, 0));
        flora.SetShaderParameter("cut_r", Math.Clamp(dist * 0.16f, 1.6f, 3.2f));
    }

    // --- The mouse ----------------------------------------------------------------------------------

    /// <summary>
    /// The 3D view's mouse while inside a place. <paramref name="rectSize"/>: the TextureRect's size (event
    /// positions are in it); <paramref name="subSize"/>: the SubViewport's. True when it took the event.
    /// </summary>
    public bool GuiInput(InputEvent e, Camera3D cam, Vector2 rectSize, Vector2 subSize)
    {
        if (disposed)
            return false;
        lastRect = rectSize;
        lastSub = subSize;
        switch (e)
        {
            case InputEventMouseButton mb:
                if (mb.ButtonIndex == MouseButton.WheelUp && mb.Pressed)
                    dist = Math.Clamp(dist * 0.88f, MinDist, MaxDist);
                else if (mb.ButtonIndex == MouseButton.WheelDown && mb.Pressed)
                    dist = Math.Clamp(dist * 1.14f, MinDist, MaxDist);
                else if (mb.ButtonIndex is MouseButton.Left or MouseButton.Right or MouseButton.Middle)
                {
                    if (mb.Pressed)
                    {
                        pressAt = mb.Position;
                        dragging = false;
                    }
                    else
                    {
                        if (!dragging && pressAt is { } p0 && p0.DistanceTo(mb.Position) < 6f && mb.ButtonIndex != MouseButton.Middle)
                            Click(cam, mb.Position);
                        pressAt = null;
                        dragging = false;
                    }
                }
                return true;
            case InputEventMouseMotion mm:
                mouseAt = mm.Position;
                if (pressAt is { } p && (mm.ButtonMask & (MouseButtonMask.Left | MouseButtonMask.Right | MouseButtonMask.Middle)) != 0)
                {
                    if (!dragging && p.DistanceTo(mm.Position) >= 6f)
                        dragging = true;
                    if (dragging)
                    {
                        yaw -= mm.Relative.X * 0.006f;
                        pitchAdd = Math.Clamp(pitchAdd + mm.Relative.Y * 0.12f, -12f, 30f);
                    }
                }
                return true;
        }
        return false;
    }

    private void Click(Camera3D cam, Vector2 onRect)
    {
        if (Game.World is not { } world || Pick(cam, onRect, out _) is not { } sq)
            return;
        Scene.Click3D(world, sq);
    }

    private void Hover(World world, Camera3D cam)
    {
        HoverText = null;
        if (mouseAt is not { } m || Pick(cam, m, out Vector3 over) is not { } sq)
            return;
        if (Scene.NameAt3D(world, sq) is not { } name)
            return;
        HoverText = name.Text;
        HoverColor = name.Col;
        HoverWorld = over;
    }

    /// <summary>
    /// The square under a point of the view: whoever stands there first, else the first thing the ray from the
    /// camera meets (a house gives its door, so a click on a house goes in), else the ground.
    /// <paramref name="over"/>: a point over the head of what was picked, for its name.
    /// </summary>
    private Vector2I? Pick(Camera3D cam, Vector2 onRect, out Vector3 over)
    {
        over = default;
        if (!GodotObject.IsInstanceValid(cam) || lastRect.X <= 0 || lastRect.Y <= 0)
            return null;
        Vector2 p = onRect * lastSub / lastRect;
        Vector3 o = cam.ProjectRayOrigin(p), d = cam.ProjectRayNormal(p);
        float s = Scale;

        // The things on the ground, marched square by square.
        float best = float.MaxValue;
        Vector2I? hit = null;
        const float step = 0.08f;
        // What stands between the camera and you is cut away on screen: the ray passes through it to the ground.
        float clearTo = dist * 0.8f;
        for (float t = 0; t < 400f; t += step)
        {
            Vector3 q = o + d * t;
            if (q.Y < hMin - 2f)
                break;
            var sqr = new Vector2I((int)MathF.Floor(q.X / s), (int)MathF.Floor(q.Z / s));
            float ground = Inside ? 0f : SurfaceH(q.X, q.Z); // the raised ground of a terraced place (Place3D.Height.cs)
            if (q.Y <= ground + (t < clearTo ? 0f : HeightAt(sqr)))
            {
                best = t;
                hit = sqr;
                over = new Vector3((sqr.X + 0.5f) * s, ground + Math.Max(HeightAt(sqr), 0f) + 1.0f, (sqr.Y + 0.5f) * s);
                break;
            }
        }

        // Someone standing in the way of the ray, nearer than that.
        Vector2 dxz = new(d.X, d.Z);
        float dd = dxz.LengthSquared();
        if (dd > 1e-6f && Game.World is { } world)
            foreach (PlaceScene.Figure3D f in Scene.Figures3D(world))
            {
                Vector3 c = At(f.Pos, GroundY(f.Pos));
                float tc = ((c.X - o.X) * d.X + (c.Z - o.Z) * d.Z) / dd;
                if (tc <= 0 || tc >= best)
                    continue;
                Vector3 q = o + d * tc;
                float hgt = f.Beast == null ? 1.85f : f.Beast.Plan == View.Beasts.Plan.Bird ? 2.2f : 1.2f * Math.Clamp(f.Beast.Size, 0.8f, 2f);
                float rad = f.Beast != null ? 0.5f * Math.Clamp(f.Beast.Size, 1f, 2f) : 0.5f;
                if (new Vector2(q.X - c.X, q.Z - c.Z).Length() > rad || q.Y < c.Y || q.Y > c.Y + hgt)
                    continue;
                best = tc;
                hit = new Vector2I((int)MathF.Round(f.Pos.X), (int)MathF.Round(f.Pos.Y));
                over = c + new Vector3(0, hgt + 0.45f, 0);
            }
        if (hit is { } h && !Inside && Scene.ThingAt3D(h.X, h.Y) == PlaceScene.Thing3D.Wall && Scene.DoorOf3D(h) is { } door)
            return door;
        return hit;
    }
}
