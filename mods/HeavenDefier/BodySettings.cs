namespace HeavenDefier;

public sealed partial class Settings
{
    // Body
    public bool Undying { get; set; }
    public bool Unharmed { get; set; }
    public bool Ageless { get; set; }

    // Cultivation
    public double CultivationSpeed { get; set; } = 1;
    public bool SureBreakthroughs { get; set; }
    public bool HeavenlyQuality { get; set; }
}
