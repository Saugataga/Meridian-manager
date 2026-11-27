namespace HeavenDefier;

/// <summary>Heaven Defier's saved settings: Meridian/config/meridian.heavendefier.json.</summary>
public sealed class Settings
{
    // Dao
    public double DaoSpeed { get; set; } = 1;
    public bool InstantDao { get; set; }

    // Arts
    public bool PerfectTempering { get; set; }
    public bool NoBacklashHarm { get; set; }

    // Professions
    public bool AlwaysMasterpiece { get; set; }
    public bool KeepSaint { get; set; }
}
