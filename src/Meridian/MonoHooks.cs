using System.Reflection;
using System.Reflection.Emit;
using HarmonyLib;

namespace Meridian;

/// <summary>
/// Makes Harmony patches work on Mono (Android) for game methods that set <c>init</c>-only
/// properties.
/// </summary>
/// <remarks>
/// An <c>init</c> setter's signature carries a required modifier (<c>IsExternalInit</c>). When
/// Harmony rebuilds a patched method on Mono, it copies each call through reflection, which drops
/// that modifier. Mono then finds no setter with the stripped signature, and the patch fails with
/// "Method not found". This transpiler turns each such call into a call to a helper that runs the
/// setter through a delegate, so the copy no longer names the setter at all. On CoreCLR (Windows)
/// nothing needs it, and <see cref="Transpiler"/> is null.
/// </remarks>
public static class MonoHooks
{
    /// <summary>True when the game runs on Mono.</summary>
    public static bool OnMono { get; } = Type.GetType("Mono.RuntimeStructs") != null;

    /// <summary>
    /// The transpiler to add to a patch, or null where it is not needed. Pass it as the
    /// <c>transpiler</c> argument of <c>Harmony.Patch</c>.
    /// </summary>
    public static HarmonyMethod? Transpiler =>
        OnMono ? new HarmonyMethod(typeof(MonoHooks), nameof(InitSetters)) : null;

    private delegate void RefSetter<T, V>(ref T target, V value);

    private static readonly List<Delegate> setters = new();
    private static readonly Dictionary<MethodInfo, int> slots = new();

    public static IEnumerable<CodeInstruction> InitSetters(IEnumerable<CodeInstruction> instructions)
    {
        foreach (CodeInstruction ci in instructions)
        {
            if ((ci.opcode == OpCodes.Call || ci.opcode == OpCodes.Callvirt)
                && ci.operand is MethodInfo setter && IsInitSetter(setter))
            {
                Type owner = setter.DeclaringType!;
                Type value = setter.GetParameters()[0].ParameterType;
                // The target and the value are on the stack: add the slot of the setter's delegate.
                var slot = new CodeInstruction(OpCodes.Ldc_I4, Slot(setter, owner, value));
                slot.labels.AddRange(ci.labels);
                ci.labels.Clear();
                slot.blocks.AddRange(ci.blocks);
                ci.blocks.Clear();
                yield return slot;
                string helper = owner.IsValueType ? nameof(SetRef) : nameof(Set);
                ci.opcode = OpCodes.Call;
                ci.operand = typeof(MonoHooks).GetMethod(helper, BindingFlags.Static | BindingFlags.NonPublic)!
                    .MakeGenericMethod(owner, value);
            }
            yield return ci;
        }
    }

    private static bool IsInitSetter(MethodInfo method)
    {
        if (method.IsStatic || !method.Name.StartsWith("set_", StringComparison.Ordinal) || method.GetParameters().Length != 1)
            return false;
        try
        {
            return method.ReturnParameter.GetRequiredCustomModifiers()
                .Any(t => t.FullName == "System.Runtime.CompilerServices.IsExternalInit");
        }
        catch (Exception)
        {
            return false;
        }
    }

    private static int Slot(MethodInfo setter, Type owner, Type value)
    {
        lock (setters)
        {
            if (slots.TryGetValue(setter, out int found))
                return found;
            Type kind = owner.IsValueType
                ? typeof(RefSetter<,>).MakeGenericType(owner, value)
                : typeof(Action<,>).MakeGenericType(owner, value);
            setters.Add(setter.CreateDelegate(kind));
            slots[setter] = setters.Count - 1;
            return setters.Count - 1;
        }
    }

    private static void Set<T, V>(T target, V value, int slot) =>
        ((Action<T, V>)setters[slot])(target, value);

    private static void SetRef<T, V>(ref T target, V value, int slot) =>
        ((RefSetter<T, V>)setters[slot])(ref target, value);
}
