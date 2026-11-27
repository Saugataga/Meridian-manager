namespace HeavenDefier;

public sealed partial class Settings
{
    /// <summary>Multiplies the mastery the player gains from practice and from battle (1 = the game's pace).</summary>
    public double MasteryRate { get; set; } = 1;

    /// <summary>Learning an art from a manual or a library, and attuning one, takes no time.</summary>
    public bool InstantStudy { get; set; }

    /// <summary>The comprehension an art asks is never too much (what the body cannot hold still is).</summary>
    public bool ComprehendAny { get; set; }

    /// <summary>Practising an art that clashes with the player's qi never ends in a qi deviation.</summary>
    public bool SafePractice { get; set; }

    /// <summary>Copying an art seen in battle never strains the soul.</summary>
    public bool UnstrainedCopy { get; set; }

    /// <summary>Creating an art in seclusion always succeeds.</summary>
    public bool SureCreation { get; set; }

    /// <summary>Arts may be created up to the highest grade whatever the realm.</summary>
    public bool NoArtGradeCap { get; set; }

    /// <summary>Forging a method's traits: 99 rerolls and every lock the method allows.</summary>
    public bool ForgingPlenty { get; set; }

    /// <summary>Every trait on a method the player forges rolls at its strongest.</summary>
    public bool BestMethodTraits { get; set; }

    /// <summary>Forbidden arts take no lifespan, blood or cultivation from the player.</summary>
    public bool NoForbiddenPrice { get; set; }

    /// <summary>Demonic arts and methods cost the player no karma, infamy, foundation or failed breakthroughs.</summary>
    public bool NoDemonicToll { get; set; }
}
