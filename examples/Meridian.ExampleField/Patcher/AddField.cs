using Mono.Cecil;

namespace Meridian.ExampleField.Patcher;

/// <summary>
/// Adds <c>public int MeridianExampleMark;</c> to the game's Character class. A new field is
/// something Harmony can't do at run time, which is what install-time patchers are for; anything
/// else (changing what a method does) belongs in a Harmony patch in the mod itself.
///
/// The field is public but not a property, so the game's save code (System.Text.Json, properties
/// only) does not write it into the save: the mod keeps its value in ModData instead, and saves
/// stay loadable without the mod.
/// </summary>
public static class AddField
{
    public const string FieldName = "MeridianExampleMark";

    /// <summary>Called by Meridian once per target in the manifest, here only Cultivation.Sim.dll, on the game's original file.</summary>
    public static void Patch(ModuleDefinition module, IReadOnlyDictionary<string, string> info)
    {
        TypeDefinition character = module.GetType("Cultivation.Sim.Characters.Character")
            ?? throw new InvalidOperationException("Cultivation.Sim.Characters.Character not found; the game changed.");
        if (character.Fields.Any(f => f.Name == FieldName))
            return;
        character.Fields.Add(new FieldDefinition(FieldName, FieldAttributes.Public, module.TypeSystem.Int32));
    }
}
