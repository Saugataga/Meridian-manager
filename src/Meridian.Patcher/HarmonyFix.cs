using Mono.Cecil;
using Mono.Cecil.Cil;
using Mono.Cecil.Rocks;

namespace Meridian.Patcher;

/// <summary>
/// Android runs .NET 9 on Mono, which Harmony 3 (rc.10) does not quite recognise. Two small fixes:
/// <list type="number">
/// <item>Harmony decides it runs on Mono when a type Mono.Runtime exists. .NET 9's Mono has none,
/// so Harmony takes the CoreCLR path while its MonoMod (which also checks Mono.RuntimeStructs)
/// takes the Mono one, and no patch can be made. Harmony is made to check Mono.RuntimeStructs,
/// as MonoMod does.</item>
/// <item>MonoMod's detour engine has no Android backend, though Android is Linux underneath and
/// its Linux backend works there. On Android it is given the Linux one.</item>
/// <item>That backend loads a small native helper (used on ARM64 to flush the instruction cache
/// after patching). The helper was linked against libgcc_s.so.1, which Android does not have; the
/// four functions it takes from there are in Android's libc.so, so it is made to need libc.so.</item>
/// <item>Android's C library (bionic) has some functions under other names than desktop Linux
/// (glibc): errno is __errno, not __errno_location, the dynamic linker is libdl.so, not
/// libdl.so.2, and the page size is sysconf(39), not sysconf(30). MonoMod is given the Android
/// names. (With the glibc number it gets a wrong page size and cannot unprotect code to patch.)</item>
/// <item>Harmony copies each parameter's attributes from the original method onto the method it
/// generates, including HasDefault and HasFieldMarshal, but not the default value or marshalling
/// they announce. Mono on Android then asserts (and ends the process) when it reads that method's
/// parameters, e.g. for GameSession.Save(bool aside = false). Those two flags are cleared there.</item>
/// <item>MonoMod finds the layout of Mono's assembly names by reading the private field
/// TypeLoadException.AssemblyName (or assemblyName). .NET 9's Mono names it _assemblyName, so
/// the check throws. "_assemblyName" is added as a further name to try.</item>
/// </list>
/// Nothing else in Harmony is changed.
/// </summary>
internal static class HarmonyFix
{
    private const string TypeName = "MonoMod.Utils.Extensions";
    private const string MethodName = "DetectMonoAssemblyNameHasNameFlags";

    /// <returns>True when written, false when the input already had the fixes.</returns>
    public static bool Apply(string input, string output)
    {
        using var asm = AssemblyDefinition.ReadAssembly(input, new ReaderParameters { ReadSymbols = false });
        bool runtime = FixMonoCheck(asm);
        bool layout = FixNameLayout(asm);
        bool system = FixAndroidSystem(asm);
        bool helper = FixHelper(asm);
        bool bionic = FixBionicNames(asm);
        bool parameters = FixParameterFlags(asm);
        if (!runtime && !layout && !system && !helper && !bionic && !parameters)
            return false;
        asm.Write(output);
        return true;
    }

    private const int OsKindAndroid = 41;

    private static bool FixAndroidSystem(AssemblyDefinition asm)
    {
        ModuleDefinition module = asm.MainModule;
        MethodDefinition method = module.GetType("MonoMod.Core.Platforms.PlatformTriple")?.Methods.FirstOrDefault(m => m.Name == "CreateCurrentSystem")
            ?? throw new PatcherException("PlatformTriple.CreateCurrentSystem not found: not a Harmony 3 build this fix knows");
        MethodDefinition linux = module.GetType("MonoMod.Core.Platforms.Systems.LinuxSystem")?.Methods.FirstOrDefault(m => m.IsConstructor && !m.IsStatic && !m.HasParameters)
            ?? throw new PatcherException("LinuxSystem not found: not a Harmony 3 build this fix knows");
        var body = method.Body.Instructions;
        Instruction first = body[0];
        if (first.OpCode != OpCodes.Call || ((MethodReference)first.Operand).Name != "get_OS")
            throw new PatcherException("Unexpected start of PlatformTriple.CreateCurrentSystem");
        if (body.Count > 3 && body[1].OpCode == OpCodes.Ldc_I4 && (int)body[1].Operand == OsKindAndroid)
            return false;
        // if (PlatformDetection.OS == OSKind.Android) return new LinuxSystem();
        var il = method.Body.GetILProcessor();
        il.InsertBefore(first, Instruction.Create(OpCodes.Call, (MethodReference)first.Operand));
        il.InsertBefore(first, Instruction.Create(OpCodes.Ldc_I4, OsKindAndroid));
        il.InsertBefore(first, Instruction.Create(OpCodes.Bne_Un, first));
        il.InsertBefore(first, Instruction.Create(OpCodes.Newobj, linux));
        il.InsertBefore(first, Instruction.Create(OpCodes.Ret));
        return true;
    }

    private static bool FixBionicNames(AssemblyDefinition asm)
    {
        ModuleDefinition module = asm.MainModule;
        bool changed = false;
        foreach (ModuleReference lib in module.ModuleReferences)
        {
            if (lib.Name == "libdl.so.2")
            {
                lib.Name = "libdl.so";
                changed = true;
            }
        }
        MethodDefinition errno = module.GetType("MonoMod.Core.Interop.Unix")?.Methods.FirstOrDefault(m => m.Name == "__errno_location")
            ?? throw new PatcherException("MonoMod's __errno_location import not found: not a Harmony 3 build this fix knows");
        if (errno.PInvokeInfo.EntryPoint != "__errno")
        {
            errno.PInvokeInfo.EntryPoint = "__errno";
            changed = true;
        }
        MethodDefinition linuxCtor = module.GetType("MonoMod.Core.Platforms.Systems.LinuxSystem")?.Methods.FirstOrDefault(m => m.IsConstructor && !m.IsStatic && !m.HasParameters)
            ?? throw new PatcherException("LinuxSystem not found: not a Harmony 3 build this fix knows");
        Instruction? sysconf = linuxCtor.Body.Instructions.FirstOrDefault(i => (i.OpCode == OpCodes.Call) && ((MethodReference)i.Operand).Name == "Sysconf");
        Instruction? name = sysconf?.Previous;
        if (name == null || !name.OpCode.Name.StartsWith("ldc.i4", StringComparison.Ordinal))
            throw new PatcherException("LinuxSystem's page size query not found: not a Harmony 3 build this fix knows");
        int value = name.Operand == null ? 0 : Convert.ToInt32(name.Operand);
        if (value == GlibcPageSize)
        {
            name.OpCode = OpCodes.Ldc_I4;
            name.Operand = BionicPageSize;
            changed = true;
        }
        else if (value != BionicPageSize)
            throw new PatcherException($"LinuxSystem asks sysconf({value}) for the page size: not a Harmony 3 build this fix knows");
        return changed;
    }

    private const int GlibcPageSize = 30;  // _SC_PAGESIZE in glibc
    private const int BionicPageSize = 39; // _SC_PAGESIZE in bionic (0x0027)

    /// <summary>ParameterAttributes without HasDefault (0x1000) and HasFieldMarshal (0x2000).</summary>
    private const int ParameterFlagsMask = ~0x3000;

    private static bool FixParameterFlags(AssemblyDefinition asm)
    {
        MethodDefinition[] methods = asm.MainModule.GetType("HarmonyLib.MethodPatcherTools")?.Methods.Where(m => m.HasBody).ToArray()
            ?? throw new PatcherException("HarmonyLib.MethodPatcherTools not found: not a Harmony 3 build this fix knows");
        int found = 0, changed = 0;
        foreach (MethodDefinition method in methods)
        {
            var body = method.Body.Instructions;
            for (int i = 0; i < body.Count - 1; i++)
            {
                // parameterDefinition.Attributes = (Mono.Cecil.ParameterAttributes)parameters[i].Attributes;
                if (body[i].Operand is not MethodReference get || get.Name != "get_Attributes" || get.DeclaringType.FullName != "System.Reflection.ParameterInfo")
                    continue;
                Instruction next = body[i + 1];
                if (next.OpCode == OpCodes.Conv_U2 && next.Next != null)
                    next = next.Next; // (ushort) cast to Cecil's ParameterAttributes
                if (next.OpCode == OpCodes.Ldc_I4 && next.Operand is int mask && mask == ParameterFlagsMask)
                {
                    found++;
                    continue;
                }
                if (next.Operand is not MethodReference set || set.Name != "set_Attributes" || set.DeclaringType.FullName != "Mono.Cecil.ParameterDefinition")
                    continue;
                found++;
                // Mask before the cast: ... .Attributes & ~0x3000, then conv.u2, then the setter.
                Instruction at = body[i + 1];
                var il = method.Body.GetILProcessor();
                il.InsertBefore(at, Instruction.Create(OpCodes.Ldc_I4, ParameterFlagsMask));
                il.InsertBefore(at, Instruction.Create(OpCodes.And));
                changed++;
            }
        }
        if (found == 0)
            throw new PatcherException("Harmony's parameter copy was not found: not a Harmony 3 build this fix knows");
        return changed > 0;
    }

    private static bool FixHelper(AssemblyDefinition asm)
    {
        const string name = "exhelper_linux_arm64.so";
        ModuleDefinition module = asm.MainModule;
        var resource = module.Resources.OfType<EmbeddedResource>().FirstOrDefault(r => r.Name == name)
            ?? throw new PatcherException($"Harmony has no {name}: not a Harmony 3 build this fix knows");
        byte[] data = resource.GetResourceData();
        byte[] from = "libgcc_s.so.1\0"u8.ToArray();
        byte[] to = new byte[from.Length];
        "libc.so\0"u8.CopyTo(to);
        int at = data.AsSpan().IndexOf(from);
        if (at < 0)
        {
            if (data.AsSpan().IndexOf("libc.so\0"u8) >= 0)
                return false;
            throw new PatcherException($"{name} does not need libgcc_s.so.1: not a Harmony 3 build this fix knows");
        }
        if (data.AsSpan(at + 1).IndexOf(from) >= 0)
            throw new PatcherException($"{name} names libgcc_s.so.1 more than once");
        to.CopyTo(data, at);
        int index = module.Resources.IndexOf(resource);
        module.Resources[index] = new EmbeddedResource(name, resource.Attributes, data);
        return true;
    }

    private static bool FixMonoCheck(AssemblyDefinition asm)
    {
        MethodDefinition cctor = asm.MainModule.GetType("HarmonyLib.AccessTools")?.Methods.FirstOrDefault(m => m.Name == ".cctor")
            ?? throw new PatcherException("HarmonyLib.AccessTools has no static constructor: not a Harmony 3 build this fix knows");
        Instruction? check = cctor.Body.Instructions.FirstOrDefault(i => i.OpCode == OpCodes.Ldstr && (string)i.Operand == "Mono.Runtime");
        if (check == null)
        {
            if (cctor.Body.Instructions.Any(i => i.OpCode == OpCodes.Ldstr && (string)i.Operand == "Mono.RuntimeStructs"))
                return false;
            throw new PatcherException("Harmony's Mono check was not found: not a Harmony 3 build this fix knows");
        }
        check.Operand = "Mono.RuntimeStructs";
        return true;
    }

    private static bool FixNameLayout(AssemblyDefinition asm)
    {
        MethodDefinition method = asm.MainModule.GetType(TypeName)?.Methods.FirstOrDefault(m => m.Name == MethodName)
            ?? throw new PatcherException($"{TypeName}.{MethodName} not found: not a Harmony 3 build this fix knows");

        method.Body.SimplifyMacros();
        var il = method.Body.GetILProcessor();
        var instructions = method.Body.Instructions;
        if (instructions.Any(i => i.OpCode == OpCodes.Ldstr && (string)i.Operand == "_assemblyName"))
            return false;

        // ... ?? typeof(TypeLoadException).GetField("assemblyName", flags)  ->  ... ?? (that ?? GetField("_assemblyName", flags))
        Instruction name = instructions.FirstOrDefault(i => i.OpCode == OpCodes.Ldstr && (string)i.Operand == "assemblyName")
            ?? throw new PatcherException("The field lookup in Harmony was not found: not a Harmony 3 build this fix knows");
        Instruction flags = name.Next;
        Instruction getField = flags.Next;
        if (getField.OpCode != OpCodes.Callvirt && getField.OpCode != OpCodes.Call)
            throw new PatcherException("Unexpected code around the field lookup in Harmony");
        var methodRef = (MethodReference)getField.Operand;

        Instruction after = getField.Next;
        Instruction typeOf = name.Previous;
        Instruction typeLoad = typeOf.Previous;
        if (typeLoad.OpCode != OpCodes.Ldtoken)
            throw new PatcherException("Unexpected code around the field lookup in Harmony");
        int flagValue = Convert.ToInt32(flags.Operand);
        Instruction done = Instruction.Create(OpCodes.Nop);
        // dup; brtrue done; pop; ldtoken TLE; call GetTypeFromHandle; ldstr "_assemblyName"; <flags>; callvirt GetField; done:
        il.InsertBefore(after, Instruction.Create(OpCodes.Dup));
        il.InsertBefore(after, Instruction.Create(OpCodes.Brtrue, done));
        il.InsertBefore(after, Instruction.Create(OpCodes.Pop));
        il.InsertBefore(after, Instruction.Create(OpCodes.Ldtoken, (TypeReference)typeLoad.Operand));
        il.InsertBefore(after, Instruction.Create(typeOf.OpCode, (MethodReference)typeOf.Operand));
        il.InsertBefore(after, Instruction.Create(OpCodes.Ldstr, "_assemblyName"));
        il.InsertBefore(after, Instruction.Create(OpCodes.Ldc_I4, flagValue));
        il.InsertBefore(after, Instruction.Create(getField.OpCode, methodRef));
        il.InsertBefore(after, done);
        method.Body.OptimizeMacros();
        return true;
    }
}
