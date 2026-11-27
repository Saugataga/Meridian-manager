namespace HeavenDefier;

public sealed partial class Settings
{
    /// <summary>Multiplies how often every event on the Fate page comes to the player (1 = the game's pace).</summary>
    public double FateOverall { get; set; } = 1;

    /// <summary>
    /// Per event odds, keyed by the game's event id (e.g. "remnant_soul", "more:betrothal").
    /// 0 = never, 5 / 25 = that many times as often, -1 = always when it can. Missing = the game's odds.
    /// </summary>
    public Dictionary<string, double> FateOdds { get; set; } = new();

    /// <summary>The voice in the ring can come again after the first (the game allows one a life).</summary>
    public bool RingAgain { get; set; }
}
