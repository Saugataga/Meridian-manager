using System.Collections.Concurrent;
using System.Reflection;
using System.Reflection.Emit;

namespace Meridian;

/// <summary>
/// Checks, before a Harmony patch goes in, that the patch method can run against this game version.
///
/// A mod built against one game version and run on another can refer to a game member that is gone
/// or has changed its type (Character.Contribution went from int to long in 0.14.16). Nothing fails
/// at load: the patch is applied, and the first time the game runs the patched method, the runtime
/// cannot compile the patch and throws MissingMethodException from inside the game's own method.
/// Whatever the game was doing (an event's choice, a fight, the month) stops there, every time.
///
/// <see cref="Problem"/> reads the patch's IL, and the IL of every method of the same mod it calls,
/// and resolves each member it names; it also checks that the parameters Harmony will fill
/// (__result, __instance, the target's own parameters by name, ___fields) have the target's types.
/// A patch with a problem should not be applied: the feature is lost, the game keeps working.
/// </summary>
public static class PatchCheck
{
    private static readonly Dictionary<short, OpCode> opcodes = typeof(OpCodes)
        .GetFields(BindingFlags.Public | BindingFlags.Static)
        .Select(f => (OpCode)f.GetValue(null)!)
        .ToDictionary(o => o.Value);

    /// <summary>Per method: the first member it (or what it calls in its own assembly) names that doesn't resolve.</summary>
    private static readonly ConcurrentDictionary<MethodBase, string?> references = new();

    /// <summary>True while this thread resolves a member on purpose (its errors are expected, not the game's).</summary>
    [ThreadStatic] internal static bool Scanning;

    /// <summary>Why <paramref name="patch"/> can't be applied to <paramref name="target"/>, or null if it can.</summary>
    public static string? Problem(MethodBase target, MethodInfo patch)
    {
        try
        {
            return Binding(target, patch) ?? Unresolved(patch);
        }
        catch (Exception e)
        {
            // The check itself must never cost a feature: when unsure, let Harmony decide.
            Log.Debug($"PatchCheck could not read {patch.DeclaringType?.Name}.{patch.Name}: {e.Message}");
            return null;
        }
    }

    /// <summary>
    /// The first game member (or other outside member) that <paramref name="method"/>, or a method of
    /// its own assembly it calls, refers to and this game doesn't have; null when all resolve.
    /// </summary>
    public static string? Unresolved(MethodBase method) => Unresolved(method, method.Module.Assembly, new HashSet<MethodBase>());

    /// <summary>Every method of an assembly that refers to a member this game lacks, one line each.</summary>
    public static List<string> Audit(Assembly assembly)
    {
        var found = new List<string>();
        Type?[] types;
        try
        {
            types = assembly.GetTypes();
        }
        catch (ReflectionTypeLoadException e)
        {
            types = e.Types;
            found.AddRange(e.LoaderExceptions.OfType<Exception>().Select(x => x.Message).Distinct().Take(10));
        }
        const BindingFlags all = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Static | BindingFlags.DeclaredOnly;
        foreach (Type? type in types)
        {
            if (type == null)
                continue;
            IEnumerable<MethodBase> methods;
            try
            {
                methods = type.GetMethods(all).Cast<MethodBase>().Concat(type.GetConstructors(all)).ToList();
            }
            catch (Exception e) when (e is TypeLoadException or FileNotFoundException or MissingMemberException)
            {
                found.Add($"{type.FullName}: {e.Message}");
                continue;
            }
            // Only what each method names itself: its callees are listed on their own.
            foreach (MethodBase m in methods)
            {
                try
                {
                    if (Own(m) is { } problem)
                        found.Add(problem);
                }
                catch (Exception e)
                {
                    // One unreadable method must not end the check of the rest.
                    found.Add($"{type.Name}.{m.Name}: {e.Message}");
                }
            }
        }
        return found;
    }

    // --- Parameters ----------------------------------------------------------------------------

    private static string? Binding(MethodBase target, MethodInfo patch)
    {
        ParameterInfo[] targetParams = target.GetParameters();
        Type? returns = (target as MethodInfo)?.ReturnType;
        foreach (ParameterInfo p in patch.GetParameters())
        {
            string name = p.Name ?? "";
            Type type = p.ParameterType.IsByRef ? p.ParameterType.GetElementType()! : p.ParameterType;
            string? problem = name switch
            {
                "__instance" => target.IsStatic ? "__instance on a static method"
                    : Fits(type, target.DeclaringType!, exact: false) ? null : $"__instance is {target.DeclaringType!.Name}, not {type.Name}",
                "__result" => returns == null || returns == typeof(void) ? "__result on a method that returns nothing"
                    : Fits(type, returns, exact: p.ParameterType.IsByRef) ? null : $"__result is {Name(returns)}, not {Name(type)}",
                "__state" or "__exception" or "__originalMethod" or "__args" or "__runOriginal" => null,
                _ when name.StartsWith("___", StringComparison.Ordinal) => FieldProblem(target, name[3..], type),
                _ when name.StartsWith("__", StringComparison.Ordinal) && int.TryParse(name[2..], out int index) =>
                    index >= targetParams.Length ? $"no parameter {index}"
                    : Fits(type, Plain(targetParams[index].ParameterType), exact: p.ParameterType.IsByRef) ? null
                    : $"parameter {index} is {Name(targetParams[index].ParameterType)}, not {Name(type)}",
                _ => targetParams.FirstOrDefault(t => t.Name == name) is not { } tp ? $"no parameter named {name}"
                    : Fits(type, Plain(tp.ParameterType), exact: p.ParameterType.IsByRef) ? null
                    : $"{name} is {Name(tp.ParameterType)}, not {Name(type)}",
            };
            if (problem != null)
                return $"{patch.DeclaringType?.Name}.{patch.Name} doesn't fit {target.DeclaringType?.Name}.{target.Name}: {problem}";
        }
        return null;
    }

    private static string? FieldProblem(MethodBase target, string field, Type type)
    {
        FieldInfo? f = HarmonyLib.AccessTools.Field(target.DeclaringType, field);
        if (f == null)
            return $"no field {field}";
        return Fits(type, f.FieldType, exact: true) ? null : $"field {field} is {Name(f.FieldType)}, not {Name(type)}";
    }

    /// <summary>A by-ref parameter must have the exact type; a value passed in may be a base type or object.</summary>
    private static bool Fits(Type patch, Type game, bool exact) =>
        patch == game || (!exact && patch.IsAssignableFrom(game)) || (patch == typeof(object) && !game.IsValueType);

    private static Type Plain(Type t) => t.IsByRef ? t.GetElementType()! : t;

    private static string Name(Type t) => Plain(t).Name;

    // --- IL ------------------------------------------------------------------------------------

    private static string? Unresolved(MethodBase method, Assembly home, HashSet<MethodBase> seen)
    {
        if (!seen.Add(method))
            return null;
        string? problem = Own(method);
        if (problem != null)
            return problem;
        foreach (MethodBase callee in Callees(method))
        {
            if (callee.Module.Assembly == home && Unresolved(callee, home, seen) is { } deeper)
                return $"{deeper} (through {method.DeclaringType?.Name}.{method.Name})";
        }
        return null;
    }

    /// <summary>The first member this method's own IL names that doesn't resolve.</summary>
    private static string? Own(MethodBase method) => references.GetOrAdd(method, m =>
    {
        Operands(m, out string? problem);
        return problem;
    });

    private static IEnumerable<MethodBase> Callees(MethodBase method) =>
        Operands(method, out _).OfType<MethodBase>().Where(c => c.Module.Assembly == method.Module.Assembly && HasBody(c)).ToList();

    private static bool HasBody(MethodBase m) =>
        !m.IsAbstract && (m.MethodImplementationFlags & MethodImplAttributes.Runtime) == 0 && !m.DeclaringType!.IsInterface;

    /// <summary>The members the method's IL names, resolved; stops at the first that doesn't resolve.</summary>
    private static List<object?> Operands(MethodBase method, out string? problem)
    {
        problem = null;
        var result = new List<object?>();
        byte[]? il;
        try
        {
            il = method.GetMethodBody()?.GetILAsByteArray();
        }
        catch (Exception e) when (e is InvalidOperationException or NotSupportedException)
        {
            return result;
        }
        catch (Exception e) when (e is TypeLoadException or FileNotFoundException or MissingMemberException or BadImageFormatException)
        {
            // The body's own locals name a type this game lacks: the method can't run at all.
            problem = $"{method.DeclaringType?.Name}.{method.Name} refers to something this game version lacks: {e.Message}";
            return result;
        }
        if (il == null)
            return result;

        Module module = method.Module;
        Type[]? typeArgs = method.DeclaringType is { IsGenericType: true } dt ? dt.GetGenericArguments() : null;
        Type[]? methodArgs = method.IsGenericMethod ? method.GetGenericArguments() : null;

        int i = 0;
        while (i < il.Length)
        {
            short value = il[i++];
            if (value == 0xFE && i < il.Length)
                value = unchecked((short)(0xFE00 | il[i++]));
            if (!opcodes.TryGetValue(value, out OpCode op))
                return result; // not an opcode we know: stop rather than misread
            switch (op.OperandType)
            {
                case OperandType.InlineNone:
                    break;
                case OperandType.ShortInlineBrTarget:
                case OperandType.ShortInlineI:
                case OperandType.ShortInlineVar:
                    i += 1;
                    break;
                case OperandType.InlineVar:
                    i += 2;
                    break;
                case OperandType.InlineI8:
                case OperandType.InlineR:
                    i += 8;
                    break;
                case OperandType.InlineSwitch:
                    int count = BitConverter.ToInt32(il, i);
                    i += 4 + 4 * count;
                    break;
                case OperandType.InlineField:
                case OperandType.InlineMethod:
                case OperandType.InlineType:
                case OperandType.InlineTok:
                    int token = BitConverter.ToInt32(il, i);
                    i += 4;
                    try
                    {
                        Scanning = true;
                        result.Add(module.ResolveMember(token, typeArgs, methodArgs));
                    }
                    catch (Exception e) when (e is MissingMemberException or TypeLoadException or FileNotFoundException or BadImageFormatException)
                    {
                        problem = $"{method.DeclaringType?.Name}.{method.Name} refers to something this game version lacks: {e.Message}";
                        return result;
                    }
                    catch (ArgumentException)
                    {
                        // A generic context this scan can't supply: not a missing member.
                    }
                    finally
                    {
                        Scanning = false;
                    }
                    break;
                default: // InlineBrTarget, InlineI, InlineString, InlineSig, ShortInlineR
                    i += 4;
                    break;
            }
        }
        return result;
    }
}
