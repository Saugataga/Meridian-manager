namespace HeavenDefier;

public sealed partial class Settings
{
    // Combat
    public double CombatDamageDealt { get; set; } = 1;
    public double CombatDamageTaken { get; set; } = 1;
    public double CombatSpeed { get; set; } = 1;
    public bool CombatEndlessQi { get; set; }
    public bool CombatNoCooldowns { get; set; }
    public bool CombatNeverMiss { get; set; }
    public bool CombatSureEscape { get; set; }
    public bool CombatFoesCannotFlee { get; set; }
    public bool CombatEpiphany { get; set; }
    public bool CombatWinUnseen { get; set; }
    public bool CombatFullPlunder { get; set; }
    public double CombatStones { get; set; } = 1;
}
