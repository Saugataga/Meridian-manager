using System.Collections.Concurrent;
using System.Diagnostics;
using Godot;
using Wanderer.Core;

namespace Wanderer.View;

/// <summary>
/// Streams the land around the view. The world is cut into square chunks at three levels of detail;
/// only the chunks the view needs are built, on background threads, and handed to the scene a few at a
/// time so a frame never stalls. A level below the one wanted stays underneath until the finer one is
/// ready, so there are never holes, and a far, coarse picture of the whole land lies under everything.
/// Built chunks are kept in a cache between openings; chunks left far behind are freed.
/// </summary>
internal sealed class ChunkStreamer
{
    /// <param name="Cells">Side of a chunk, in land cells.</param>
    /// <param name="Px">Texture side in pixels.</param>
    /// <param name="MinPpc">Screen pixels per land cell from which this level is drawn.</param>
    public sealed record Level(int Index, float Cells, int Px, int Detail, bool Props, float MinPpc);

    public static readonly Level[] Levels =
    {
        new(1, 16, 128, 0, false, 5f),
        new(2, 8, 256, 1, false, 20f),
        new(3, 4, 256, 2, true, 56f),
        // Walking close: ground only. The props stay on level 3, which is always drawn just under the top level.
        new(4, 1, 256, 3, false, 150f),
        // Closest: a quarter of a cell per chunk, so the ground stays crisp at the deepest zoom.
        new(5, 0.25f, 256, 3, false, 400f),
    };

    /// <summary>The level whose chunks carry the trees, peaks and rocks: drawn whenever you are close enough.</summary>
    private const int PropLevel = 2;

    private sealed class Chunk
    {
        public required Level L;
        public int X, Y;
        public Sprite2D? Sprite;
        public MeshInstance2D? Props;
        public bool Ready, Building;
        public volatile bool Wanted;
        public ulong Seen;
    }

    private sealed record Built(ImageTexture Texture, ArrayMesh? Mesh);

    // Kept between openings of the map; textures are resources and outlive the nodes showing them.
    private static readonly Dictionary<(long, int, int, int), Built> cache = new();
    private static readonly LinkedList<(long, int, int, int)> cacheOrder = new();
    private static Built? cachedBase;
    private static long cachedBaseKey;
    private const int CacheLimit = 140;

    private readonly Atlas atlas;
    private readonly Dictionary<(int, int, int), Chunk> chunks = new();
    private readonly ConcurrentQueue<(Chunk C, byte[]? Pixels, MeshData? Mesh, Exception? Error)> done = new();
    private readonly int maxJobs = Math.Clamp(System.Environment.ProcessorCount - 1, 1, 4);
    private int jobs;
    private ulong frame;
    private bool baseStarted;
    private Sprite2D? baseSprite;
    private volatile bool disposed;

    public Node2D Root { get; } = new() { Name = "Land" };

    // Draw order comes from these fixed layers (not z-index, which would lift the land over the game's own panels):
    // the whole-land picture, then each level finer than the last, then the trees and peaks on top.
    private readonly Node2D baseLayer = new() { Name = "Base" };
    private readonly Node2D[] levelLayers = Levels.Select(l => new Node2D { Name = $"Level{l.Index}" }).ToArray();
    private readonly Node2D propLayer = new() { Name = "Props" };

    /// <summary>Drawn over the land and its props: for whatever lives on it.</summary>
    public Node2D Above { get; } = new() { Name = "Above" };
    public int Jobs => jobs;
    public bool BaseReady => baseSprite != null;
    public Action<string>? OnError { get; set; }

    public ChunkStreamer(Atlas atlas)
    {
        this.atlas = atlas;
        Root.AddChild(baseLayer);
        foreach (Node2D l in levelLayers)
            Root.AddChild(l);
        Root.AddChild(propLayer);
        Root.AddChild(Above);
    }

    /// <summary>Call every frame with the part of the world on screen and how close the view is.</summary>
    public void Update(Rect2 view, float ppc)
    {
        frame++;
        StartBase();
        Drain();

        int top = -1;
        for (int i = 0; i < Levels.Length; i++)
            if (ppc >= Levels[i].MinPpc)
                top = i;

        var wanted = new HashSet<(int, int, int)>();
        var shown = new List<int>();
        if (top > PropLevel + 1)
            shown.Add(PropLevel);
        for (int li = Math.Max(0, top - 1); li <= top && li >= 0; li++)
            shown.Add(li);
        foreach (int li in shown)
        {
            Level L = Levels[li];
            float size = L.Cells * atlas.Land.Cell;
            Rect2 r = view.Grow(size * 0.5f).Intersection(atlas.Land.Bounds.Grow(size));
            int x0 = (int)MathF.Floor(r.Position.X / size), x1 = (int)MathF.Floor(r.End.X / size);
            int y0 = (int)MathF.Floor(r.Position.Y / size), y1 = (int)MathF.Floor(r.End.Y / size);
            if ((x1 - x0 + 1) * (y1 - y0 + 1) > 220)
                continue; // never ask for more than a screenful and a margin
            for (int y = y0; y <= y1; y++)
                for (int x = x0; x <= x1; x++)
                {
                    var key = (L.Index, x, y);
                    wanted.Add(key);
                    if (!chunks.TryGetValue(key, out Chunk? c))
                    {
                        c = new Chunk { L = L, X = x, Y = y };
                        chunks[key] = c;
                        TakeFromCache(c);
                    }
                    c.Wanted = true;
                    c.Seen = frame;
                }
        }

        // Start the most useful builds: the coarser level first (it covers fastest), nearest the centre first.
        if (jobs < maxJobs)
        {
            Vector2 centre = view.GetCenter();
            var next = chunks.Values.Where(c => c.Wanted && !c.Ready && !c.Building && wanted.Contains((c.L.Index, c.X, c.Y)))
                .OrderBy(c => c.L.Index)
                .ThenBy(c => (Centre(c) - centre).LengthSquared())
                .Take(maxJobs - jobs)
                .ToList();
            foreach (Chunk c in next)
                Build(c);
        }

        // Show what is wanted; hide the rest, and free what has been out of sight a while.
        var drop = new List<(int, int, int)>();
        foreach (var (key, c) in chunks)
        {
            bool want = wanted.Contains(key);
            c.Wanted = want;
            if (c.Sprite != null)
                c.Sprite.Visible = want;
            if (c.Props != null)
                c.Props.Visible = want;
            if (!want && !c.Building && frame - c.Seen > 120)
                drop.Add(key);
        }
        foreach (var key in drop)
        {
            Free(chunks[key]);
            chunks.Remove(key);
        }
        Stats = $"ppc {ppc:0} top L{(top >= 0 ? Levels[top].Index : 0)}: " + string.Join(", ", Levels.Select(L => $"L{L.Index} {chunks.Values.Count(c => c.L == L && c.Ready && c.Wanted)}/{chunks.Values.Count(c => c.L == L && c.Wanted)}")) + $", jobs {jobs}";
    }

    /// <summary>For the log while testing: how much of each level is on screen.</summary>
    public string Stats { get; private set; } = "";

    private Vector2 Centre(Chunk c)
    {
        float size = c.L.Cells * atlas.Land.Cell;
        return new Vector2((c.X + 0.5f) * size, (c.Y + 0.5f) * size);
    }

    private void Build(Chunk c)
    {
        c.Building = true;
        jobs++;
        float size = c.L.Cells * atlas.Land.Cell;
        float x0 = c.X * size, y0 = c.Y * size;
        Task.Run(() =>
        {
            if (disposed || !c.Wanted)
            {
                done.Enqueue((c, null, null, null));
                return;
            }
            try
            {
                byte[] px = atlas.Shader.Paint(x0, y0, size, c.L.Px, c.L.Detail);
                MeshData? mesh = c.L.Props ? Props.Build(atlas.Shader, x0, y0, size, atlas.ClearingsIn(new Rect2(x0, y0, size, size))) : null;
                done.Enqueue((c, px, mesh, null));
            }
            catch (Exception e)
            {
                done.Enqueue((c, null, null, e));
            }
        });
    }

    /// <summary>Hands finished chunks to the scene, within a small time budget per frame.</summary>
    private void Drain()
    {
        var sw = Stopwatch.StartNew();
        while (sw.Elapsed.TotalMilliseconds < 4 && done.TryDequeue(out var item))
        {
            var (c, px, mesh, error) = item;
            if (c == null!)
                continue;
            if (c.L.Index == 0)
            {
                // the whole-land picture
                if (px != null && !disposed)
                {
                    int n = (int)MathF.Sqrt(px.Length / 4) - 2;
                    var built = new Built(ToTexture(px, n), null);
                    cachedBase = built;
                    cachedBaseKey = atlas.Key;
                    ShowBase(built, n);
                }
                continue;
            }
            jobs--;
            c.Building = false;
            if (error != null)
            {
                OnError?.Invoke($"A part of the map could not be drawn: {error.Message}");
                continue;
            }
            if (px == null || disposed || !chunks.ContainsKey((c.L.Index, c.X, c.Y)))
                continue;
            var b = new Built(ToTexture(px, c.L.Px), mesh == null || mesh.Empty ? null : ToMesh(mesh));
            Remember((atlas.Key, c.L.Index, c.X, c.Y), b);
            Show(c, b);
        }
    }

    private void TakeFromCache(Chunk c)
    {
        var key = (atlas.Key, c.L.Index, c.X, c.Y);
        if (!cache.TryGetValue(key, out Built? b))
            return;
        cacheOrder.Remove(key);
        cacheOrder.AddLast(key);
        Show(c, b);
    }

    private static void Remember((long, int, int, int) key, Built b)
    {
        if (cache.ContainsKey(key))
            cacheOrder.Remove(key);
        cache[key] = b;
        cacheOrder.AddLast(key);
        while (cache.Count > CacheLimit && cacheOrder.First is { } oldest)
        {
            cache.Remove(oldest.Value);
            cacheOrder.RemoveFirst();
        }
    }

    private void Show(Chunk c, Built b)
    {
        float size = c.L.Cells * atlas.Land.Cell;
        c.Sprite = new Sprite2D
        {
            Texture = b.Texture,
            Centered = false,
            RegionEnabled = true,
            RegionRect = new Rect2(1, 1, c.L.Px, c.L.Px),
            Position = new Vector2(c.X * size, c.Y * size),
            Scale = Vector2.One * (size / c.L.Px),
            TextureFilter = CanvasItem.TextureFilterEnum.Linear,
        };
        levelLayers[c.L.Index - 1].AddChild(c.Sprite);
        if (b.Mesh != null)
        {
            c.Props = new MeshInstance2D { Mesh = b.Mesh };
            propLayer.AddChild(c.Props);
        }
        c.Ready = true;
    }

    private void Free(Chunk c)
    {
        c.Sprite?.QueueFree();
        c.Props?.QueueFree();
        c.Sprite = null;
        c.Props = null;
        c.Ready = false;
    }

    /// <summary>The whole land, coarse: drawn once, under everything.</summary>
    private void StartBase()
    {
        if (baseStarted)
            return;
        baseStarted = true;
        Rect2 b = atlas.Land.Bounds;
        float size = Math.Max(b.Size.X, b.Size.Y);
        int px = Math.Clamp((int)(size / atlas.Land.Cell * 2), 256, 1024);
        if (cachedBase != null && cachedBaseKey == atlas.Key)
        {
            ShowBase(cachedBase, px);
            return;
        }
        var marker = new Chunk { L = new Level(0, 0, px, 0, false, 0) };
        Task.Run(() =>
        {
            try
            {
                done.Enqueue((marker, atlas.Shader.Paint(b.Position.X, b.Position.Y, size, px, 0), null, null));
            }
            catch (Exception e)
            {
                done.Enqueue((marker, null, null, e));
            }
        });
    }

    private void ShowBase(Built built, int px)
    {
        Rect2 b = atlas.Land.Bounds;
        float size = Math.Max(b.Size.X, b.Size.Y);
        baseSprite = new Sprite2D
        {
            Texture = built.Texture,
            Centered = false,
            RegionEnabled = true,
            RegionRect = new Rect2(1, 1, px, px),
            Position = b.Position,
            Scale = Vector2.One * (size / px),
            TextureFilter = CanvasItem.TextureFilterEnum.Linear,
        };
        baseLayer.AddChild(baseSprite);
    }

    private static ImageTexture ToTexture(byte[] px, int n)
    {
        Image img = Image.CreateFromData(n + 2, n + 2, false, Image.Format.Rgba8, px);
        return ImageTexture.CreateFromImage(img);
    }

    private static ArrayMesh ToMesh(MeshData m)
    {
        var arrays = new Godot.Collections.Array();
        arrays.Resize((int)Mesh.ArrayType.Max);
        arrays[(int)Mesh.ArrayType.Vertex] = m.Points.ToArray();
        arrays[(int)Mesh.ArrayType.Color] = m.Colors.ToArray();
        arrays[(int)Mesh.ArrayType.Index] = m.Indices.ToArray();
        var mesh = new ArrayMesh();
        mesh.AddSurfaceFromArrays(Mesh.PrimitiveType.Triangles, arrays);
        return mesh;
    }

    /// <summary>Stops all work; builds still running finish and are thrown away.</summary>
    public void Dispose()
    {
        disposed = true;
        foreach (Chunk c in chunks.Values)
            c.Wanted = false;
        chunks.Clear();
        if (GodotObject.IsInstanceValid(Root))
            Root.QueueFree();
    }
}
