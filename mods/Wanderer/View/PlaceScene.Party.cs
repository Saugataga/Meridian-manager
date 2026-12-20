using Cultivation.Sim.Characters;
using Cultivation.Sim.Social;
using Cultivation.Sim.Worlds;
using Godot;
using Wanderer.Core;

namespace Wanderer.View;

// Your companions (the game's Companions.Of: the people who travel with you, and your beasts) walk behind you,
// along the way you came, each a step behind the one before. They do not stand in your way: you walk through them
// as if they were not there. Point at one for their name; face one and E to deal with them, as with anyone here.
internal sealed partial class PlaceScene
{
    private sealed class Follower
    {
        public Character Who = null!;
        public Beasts.Spec? Beast;
        public Vector2I T, From;
        public float Prog = 1f;
        public int Face = 1;
    }

    private readonly List<Follower> party = new();
    private readonly List<Vector2I> trail = new(); // the squares you have left, the latest first
    private float partyPace = 0.2f;                 // seconds a step takes you now
    private float partyCheck;
    private bool regather = true;

    /// <summary>Your companions who are here with you now.</summary>
    private static List<Character> CompanionsHere(World world, Character player) =>
        Companions.Of(world, player).Where(c => c != player && Companions.Away(world, player, c) == null).Take(8).ToList();

    /// <summary>A beast companion, drawn as its kind is.</summary>
    private static Beasts.Spec CompanionBeast(Character c)
    {
        var kind = Cultivation.Sim.Combat.Beasts.KindOf(c);
        return kind != null ? BeastLook(kind) : SpecOf(c.Species ?? "");
    }

    /// <summary>Your companions, on the nearest open squares about you (outside, or in the room you are in).</summary>
    private void Gather(World world, Character player)
    {
        party.Clear();
        trail.Clear();
        var who = CompanionsHere(world, player);
        if (who.Count == 0)
            return;
        Vector2I at = room is { } r ? r.Me : me;
        Func<Vector2I, bool> open = room is { } rr ? p => RoomWalkable(rr, p) && p != rr.Door : p => Walkable(p) && In(p) && ground[Idx(p.X, p.Y)] != G.Edge && OtherAt(p) == null;
        // The nearest open squares, behind you first.
        var seen = new HashSet<Vector2I> { at };
        var q = new Queue<Vector2I>();
        q.Enqueue(at);
        var spots = new List<Vector2I>();
        Vector2I back = room != null ? new Vector2I(0, 1) : -facing;
        Vector2I[] dirs = { back, new(back.Y, back.X), new(-back.Y, -back.X), -back };
        while (q.Count > 0 && spots.Count < who.Count && seen.Count < 400)
        {
            Vector2I p = q.Dequeue();
            foreach (Vector2I d in dirs)
            {
                Vector2I n = p + d;
                if (!seen.Add(n) || !open(n))
                    continue;
                spots.Add(n);
                q.Enqueue(n);
            }
        }
        for (int k = 0; k < who.Count; k++)
        {
            Vector2I s = k < spots.Count ? spots[k] : spots.Count > 0 ? spots[^1] : at;
            trail.Add(s);
            party.Add(new Follower { Who = who[k], Beast = who[k].IsBeast ? CompanionBeast(who[k]) : null, T = s, From = s, Face = Math.Sign(at.X - s.X) is var f && f != 0 ? f : 1 });
        }
    }

    /// <summary>You have stepped off <paramref name="left"/>: those behind you each move up one along your way.</summary>
    private void Trod(Vector2I left)
    {
        if (party.Count == 0)
            return;
        trail.Insert(0, left);
        if (trail.Count > party.Count + 2)
            trail.RemoveRange(party.Count + 2, trail.Count - party.Count - 2);
        for (int k = 0; k < party.Count; k++)
        {
            Follower f = party[k];
            Vector2I to = trail[Math.Min(k, trail.Count - 1)];
            if (to == f.T)
                continue;
            f.From = f.T;
            f.T = to;
            f.Prog = 0f;
            if (to.X != f.From.X)
                f.Face = Math.Sign(to.X - f.From.X);
        }
    }

    /// <summary>A frame for those behind you: they keep up, and when they stand they turn to you.</summary>
    private void PartyUpdate(World world, Character player, float dt)
    {
        if ((partyCheck -= dt) <= 0f)
        {
            // Someone joined you, left you, or fell: gather again.
            partyCheck = 1f;
            var now = CompanionsHere(world, player);
            if (now.Count != party.Count || now.Where((c, k) => party[k].Who != c).Any())
                regather = true;
        }
        if (regather)
        {
            regather = false;
            Gather(world, player);
        }
        Vector2I at = room is { } r ? r.Me : me;
        foreach (Follower f in party)
        {
            if (f.Prog < 1f)
                f.Prog = Math.Min(1f, f.Prog + dt / Math.Max(0.08f, partyPace));
            else if (at.X != f.T.X)
                f.Face = Math.Sign(at.X - f.T.X);
        }
    }

    private Follower? FollowerAt(Vector2I p) => party.FirstOrDefault(f => f.T == p);

    private static Vector2 FollowerPos(Follower f) => ((Vector2)f.From).Lerp(f.T, Ease(f.Prog));

    /// <summary>One of your companions, drawn as the others of the place are (feet on the square, <paramref name="s"/> a square).</summary>
    private void DrawFollower(Control c, Follower f, Vector2 o, float s)
    {
        Vector2 feet = o + (FollowerPos(f) + new Vector2(0.5f, 0.9f)) * s;
        bool moving = f.Prog < 1f;
        if (f.Beast is { } spec)
        {
            float L = s * 0.95f;
            c.DrawSetTransform(feet, 0, new Vector2(1, 0.35f));
            c.DrawCircle(Vector2.Zero, L * 0.42f, new Color(0, 0, 0, 0.35f));
            c.DrawSetTransform(feet, 0, new Vector2(f.Face, 1));
            Beasts.Draw(c, spec, L, moving ? time * 9f : 0f, moving, time + f.Who.Id, 1f);
            c.DrawSetTransform(Vector2.Zero, 0, Vector2.One);
            return;
        }
        MapIcons.Cultivator(c, feet, s * 1.2f, time + f.Who.Id, People.LookOf(f.Who), moving ? time * 3f : -1f, f.Face, false, quiet: true);
    }

    /// <summary>The name over a companion under the mouse, as over anyone of the place.</summary>
    private bool FollowerLabel(Control c, Font font, int fs, Vector2I under, Vector2 o, float s)
    {
        if (party.FirstOrDefault(f => (Vector2I)FollowerPos(f).Round() == under) is not { } f)
            return false;
        Vector2 at = o + (FollowerPos(f) + new Vector2(0.5f, 0f)) * s - new Vector2(0, s * 0.85f);
        Label(c, font, fs, at, f.Who.FullName + "  ·  " + Realm(f.Who), Palette.Gold);
        return true;
    }
}
