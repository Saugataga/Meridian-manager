using Cultivation.Sim.Characters;
using Cultivation.Sim.Core;
using Cultivation.Sim.Systems;
using Cultivation.Sim.Worlds;

namespace Wanderer.View;

// Time inside a place runs as days, by the game's own rule: a month allows StepsPerMonth steps between its spots,
// so each spot you walk into costs a month over that, and walking within a spot costs nothing. The days walked are kept in the game's own step count too
// (LocalSteps, rounded up), so the Location tab's walk cannot add free steps on top, and a reload keeps them.
internal sealed partial class PlaceScene
{
    private const int DaysInMonth = 30;
    private static int clockChar = -1, clockMonth = int.MinValue, clockWrote;
    private static double clockDays;

    /// <summary>Days walked this month inside places, as the game's step count and ours agree.</summary>
    private static double Days(World world, Character p)
    {
        int now = world.Date.TotalMonths, spm = LocalMap.StepsPerMonth(world, p);
        int theirs = p.LocalStepsMonth == now ? p.LocalSteps : 0;
        if (clockChar != p.Id || clockMonth != now)
        {
            clockChar = p.Id;
            clockMonth = now;
            clockDays = theirs * (double)DaysInMonth / spm;
            clockWrote = theirs;
        }
        else if (theirs > clockWrote)
        {
            // The game walked you further than we know of (its own Location tab): that counts too.
            clockDays = Math.Max(clockDays, theirs * (double)DaysInMonth / spm);
            clockWrote = theirs;
        }
        return clockDays;
    }

    private int outSpots; // spots crossed on the way out (free, as the game's travel covers it), unless abandoned

    /// <summary>
    /// Into another spot of the place: its share of the month, as the game charges a step between spots
    /// (a month over its steps per month). Walking about within a spot is free, as standing in it is in the game.
    /// Full months pass the game's way, with its events; the way you were going carries on after.
    /// </summary>
    private void Tread(World world, Character p, int spots)
    {
        // Among a settlement's streets and courts a walk is a matter of minutes, not of the game's spot-steps
        // (which measure the wild's ground): free. The spot's qi differs little there, and the game's own free
        // step each month reaches any of them soon enough, so nothing is gained that the game would not give.
        if (Settled)
            return;
        // The walk out to the land is part of the journey the game charges for; abandon it, and it counts after all.
        if (walkingOut)
        {
            outSpots += spots;
            return;
        }
        spots += outSpots;
        outSpots = 0;
        int spm = LocalMap.StepsPerMonth(world, p);
        double d = Days(world, p) + spots * DaysInMonth / (double)spm;
        if (d < DaysInMonth - 1e-9)
        {
            clockDays = d;
            Write(world, p, spm);
            return;
        }
        int months = (int)Math.Floor(d / DaysInMonth + 1e-9);
        double rest = Math.Max(0, d - months * DaysInMonth);
        clockDays = DaysInMonth;
        var screen = GameMap.ScreenOf(view);
        if (screen == null)
            return;
        screen.Undertake("Walking", () => PlayerActions.PassTime(world, months, Activity.Busy).StopReason, stop =>
        {
            clockChar = p.Id;
            clockMonth = world.Date.TotalMonths;
            clockDays = rest;
            Write(world, p, spm);
            if (!string.IsNullOrEmpty(stop))
                Tell(stop);
            screen.AfterAction();
        });
    }

    private static void Write(World world, Character p, int spm)
    {
        int steps = Math.Clamp((int)Math.Ceiling(clockDays / DaysInMonth * spm - 1e-9), 0, spm);
        p.LocalSteps = steps;
        p.LocalStepsMonth = world.Date.TotalMonths;
        clockWrote = steps;
    }

    /// <summary>Into another spot of the place: the game's own place for you moves with you; the time is the walking.</summary>
    private void EnterSpot(World world, Character p, int block)
    {
        int from = LocalMap.TileOf(world, p);
        Tread(world, p, Math.Max(1, LocalMap.Distance(grid, from, block)));
        p.TilePlaceId = Loc.Id;
        p.TileIndex = block;
        Spot spot = LocalMap.At(world, Loc, block);
        Say(wild ? $"{Cap(LocalMap.Name(Loc, grid.Tiles[block]))} of {Loc.Name}: danger {spot.Danger}, qi ×{spot.Qi:0.00}." : $"{Cap(LocalMap.Name(Loc, grid.Tiles[block]))} of {Loc.Name}.");
        GameMap.ScreenOf(view)?.AfterAction();
    }

    /// <summary>
    /// What the game would toast (it goes to the Chronicle, out of sight of the map): logged as the game logs it,
    /// and said on the walking bar so it is seen.
    /// </summary>
    private void Tell(string text)
    {
        if (string.IsNullOrEmpty(text))
            return;
        GameMap.ScreenOf(view)?.Toast(text);
        Say(text);
    }

    /// <summary>A town, city, sect or clan seat: walking about it costs no time.</summary>
    private bool Settled => !wild || Loc.Type is LocationType.SectGate or LocationType.ClanEstate or LocationType.City or LocationType.MortalTown;

    /// <summary>"Day 12 of the Osmanthus Month".</summary>
    private static string DayWords(World world, Character p) =>
        $"Day {Math.Min(DaysInMonth, (int)Days(world, p) + 1)} of the {GameDate.MonthNames[world.Date.Month - 1]}";
}
