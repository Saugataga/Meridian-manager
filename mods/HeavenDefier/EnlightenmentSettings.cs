namespace HeavenDefier;

public sealed partial class Settings
{
    /// <summary>A held enlightenment never fades (the game lets it fade after 10 years).</summary>
    public bool EnlightenmentLasts { get; set; }

    /// <summary>Multiplies the natural monthly chance of an enlightenment (1 = the game's pace).</summary>
    public double EnlightenmentRate { get; set; } = 1;
}
