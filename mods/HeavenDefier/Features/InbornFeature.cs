using System.Diagnostics;
using System.Reflection;
using System.Reflection.Emit;
using Cultivation.Sim.Characters;
using Cultivation.Sim.Systems;
using Cultivation.Sim.Worlds;
using HarmonyLib;
using Meridian;

namespace HeavenDefier.Features;

/// <summary>
/// Inborn gifts (0.14.11+): special eyes, a dao bone and a soul nature. The game gives a character
/// one of each, in <see cref="Character.Eyes"/>, <see cref="Character.Bone"/> and
/// <see cref="Character.SoulNature"/>. Choosing one writes straight into those properties, so it is
/// saved with the game.
///
/// "Also carries" stacks more gifts on top. The game asks "does c have X" by reading the property
/// and comparing it with a constant (<c>c.Eyes == SpecialEyes.Void</c>), about seventy times across
/// Cultivation.Sim. At load every method of the game is scanned for a read of one of the three
/// properties followed at once by a constant and a beq / bne.un / ceq, and only those methods get a
/// transpiler that turns the read and the compare into <see cref="HasEyes"/> (and its two siblings):
/// the chosen gift, or a carried one. Comparisons with "none" are left alone, so the game still
/// sees the chosen gift as the one a rite can tear out or a rebirth passes on.
///
/// In 0.14.11 that is 73 checks in 62 methods, two of them the value-type instantiations of the
/// generic CultivationSystem.Gather (cultivation speed: Twin Soul, Eyes of Yin and Death). Since
/// 0.14.15 the game asks most questions about eyes through InbornGifts.Has and AnyEyes (made and
/// sewn-in eyes count there), which get a postfix; 0.14.18 leaves 43 checks in 40 methods to rewrite.
///
/// Not covered, on purpose: the gaze in a fight (CombatSession.Gaze and GazeChoice switch on the
/// chosen eyes, InbornGifts.Gazes asks "eyes >= Petrifying", one gaze a fight), so the gaze stays
/// with the chosen eyes and those methods are skipped; reads the game stores in a local first (NPC
/// Twin and Dream Soul yearly insight, the harvest rites, which take only the chosen eye or bone).
/// The dao bone's faster contemplation (InbornGifts.Contemplation, which switches on the bone) gets
/// a postfix instead. The gift lists the character sheet and the Relations tab show
/// (InbornGifts.Lines, SeenBy) get the carried gifts added, and so do Any and Worth.
///
/// Carried gifts are kept per save and per character in Meridian's per-save data, never in
/// Settings, so presets and Reset do not touch them.
/// </summary>
[Feature]
internal static class InbornFeature
{
    public const string StackFeature = "origins.carried-gifts";

    private const string GiftsKey = "inborn.carried";
    private const string CarriersKey = "inborn.carriers";

    /// <summary>The gifts carried beside the chosen ones, as saved.</summary>
    public sealed class CarriedGifts
    {
        public List<SpecialEyes> Eyes = new();
        public List<CarriedBone> Bones = new();
        public List<SoulNature> Souls = new();

        [System.Text.Json.Serialization.JsonIgnore]
        public bool Empty => Eyes.Count == 0 && Bones.Count == 0 && Souls.Count == 0;
    }

    public sealed class CarriedBone
    {
        public DaoBone Bone;
        public DaoPath? Dao;
    }

    /// <summary>What <see cref="HasEyes"/> and the others read: one bit per gift, built when the gifts change.</summary>
    private sealed class Masks
    {
        public uint Eyes, Bones, Souls;
        public CarriedBone[] BoneList = Array.Empty<CarriedBone>();
    }

    /// <summary>
    /// Characters with carried gifts. Replaced whole on every change (never edited in place), so the
    /// game's threads can read it without a lock. Null when nobody carries anything.
    /// </summary>
    private static volatile Dictionary<Character, Masks>? carried;

    /// <summary>How many game methods were rewritten at load. Zero means stacking is unavailable.</summary>
    public static int PatchedMethods { get; private set; }

    public static int PatchedSites { get; private set; }

    // --- The questions the game asks --------------------------------------------------------------

    /// <summary>Stands in for <c>c.Eyes == (SpecialEyes)eyes</c>. Called on hot combat paths: no allocation.</summary>
    public static bool HasEyes(Character c, int eyes)
    {
        if ((int)c.Eyes == eyes)
            return true;
        Dictionary<Character, Masks>? map = carried;
        return map != null && (uint)eyes < 32 && map.TryGetValue(c, out Masks? m) && (m.Eyes & (1u << eyes)) != 0;
    }

    /// <summary>Stands in for <c>c.Bone == (DaoBone)bone</c>.</summary>
    public static bool HasBone(Character c, int bone)
    {
        if ((int)c.Bone == bone)
            return true;
        Dictionary<Character, Masks>? map = carried;
        return map != null && (uint)bone < 32 && map.TryGetValue(c, out Masks? m) && (m.Bones & (1u << bone)) != 0;
    }

    /// <summary>Stands in for <c>c.SoulNature == (SoulNature)soul</c>.</summary>
    public static bool HasSoul(Character c, int soul)
    {
        if ((int)c.SoulNature == soul)
            return true;
        Dictionary<Character, Masks>? map = carried;
        return map != null && (uint)soul < 32 && map.TryGetValue(c, out Masks? m) && (m.Souls & (1u << soul)) != 0;
    }

    // --- Install ----------------------------------------------------------------------------------

    private static MethodInfo? getEyes, getBone, getSoul;

    /// <summary>The gaze in a fight follows the chosen eyes only (one gaze a fight, chosen by a switch on them).</summary>
    private static readonly HashSet<string> Skipped = new()
    {
        "Cultivation.Sim.Combat.CombatSession::CannotGaze",
        "Cultivation.Sim.Combat.CombatSession::Gaze",
        "Cultivation.Sim.Combat.CombatSession::GazeChoice",
    };

    public static void Install(Harmony harmony)
    {
        ModData.Loaded += Reload;

        try
        {
            getEyes = AccessTools.PropertyGetter(typeof(Character), nameof(Character.Eyes));
            getBone = AccessTools.PropertyGetter(typeof(Character), nameof(Character.Bone));
            getSoul = AccessTools.PropertyGetter(typeof(Character), nameof(Character.SoulNature));
            if (getEyes == null || getBone == null || getSoul == null)
                throw new MissingMemberException("Character.Eyes, Bone or SoulNature");

            var watch = Stopwatch.StartNew();
            var transpiler = new HarmonyMethod(typeof(InbornFeature), nameof(Transpiler));
            var guard = new HarmonyMethod(typeof(InbornFeature), nameof(ScreenFinalizer));
            int failed = 0;
            foreach (MethodBase method in Targets())
            {
                try
                {
                    bool screen = method.DeclaringType?.Assembly == ScreenAssembly;
                    harmony.Patch(method, transpiler: transpiler, finalizer: screen ? guard : null);
                    PatchedMethods++;
                }
                catch (Exception e)
                {
                    failed++;
                    HeavenDefierMod.Instance.Log.Warn($"Carried gifts: could not rewrite {method.DeclaringType?.FullName}::{method.Name}: {e.Message}");
                }
            }
            if (PatchedMethods == 0)
                throw new InvalidOperationException("no comparison with Eyes, Bone or SoulNature found in the game");

            Hooks.Patch(harmony, StackFeature, "Cultivation.Sim.Characters.InbornGifts:Contemplation", typeof(InbornFeature), postfix: nameof(ContemplationPostfix));
            Hooks.Patch(harmony, StackFeature, "Cultivation.Sim.Characters.InbornGifts:Lines", typeof(InbornFeature), postfix: nameof(LinesPostfix));
            Hooks.Patch(harmony, StackFeature, "Cultivation.Sim.Characters.InbornGifts:SeenBy", typeof(InbornFeature), postfix: nameof(SeenByPostfix));
            Hooks.Patch(harmony, StackFeature, "Cultivation.Sim.Characters.InbornGifts:Any", typeof(InbornFeature), postfix: nameof(AnyPostfix));
            // Since 0.14.15 most of the game asks InbornGifts.Has(c, eyes) (own, made or sewn-in eyes)
            // instead of comparing c.Eyes with a constant, and AnyEyes instead of c.Eyes != None.
            Hooks.Patch(harmony, StackFeature, "Cultivation.Sim.Characters.InbornGifts:Has", typeof(InbornFeature), postfix: nameof(HasPostfix),
                args: new[] { typeof(Character), typeof(SpecialEyes) });
            Hooks.Patch(harmony, StackFeature, "Cultivation.Sim.Characters.InbornGifts:AnyEyes", typeof(InbornFeature), postfix: nameof(AnyEyesPostfix));
            Hooks.Patch(harmony, StackFeature, "Cultivation.Sim.Characters.InbornGifts:Worth", typeof(InbornFeature), postfix: nameof(WorthPostfix));

            HeavenDefierMod.Instance.Log.Info($"Carried gifts: {PatchedSites} gift checks in {PatchedMethods} game methods answer for carried gifts ({failed} failed, {watch.ElapsedMilliseconds} ms).");
        }
        catch (Exception e)
        {
            Hooks.MarkUnavailable(StackFeature, "Cultivation.Sim.Characters.Character.Eyes", e);
        }
    }

    /// <summary>The game's screens (SandboxCultivation.dll), as opposed to its rules (Cultivation.Sim.dll).</summary>
    private static readonly Assembly ScreenAssembly = typeof(SandboxCultivation.Ui.CharacterText).Assembly;

    /// <summary>True on Mono, the runtime the game uses on Android. Windows runs CoreCLR.</summary>
    private static readonly bool OnMono = Type.GetType("Mono.RuntimeStructs") != null;

    /// <summary>
    /// Every method of Cultivation.Sim and SandboxCultivation that compares one of the three gifts
    /// with a constant. A quick pass over the raw IL finds methods that call a getter at all; the
    /// match itself is then checked on Harmony's reading of the original instructions.
    ///
    /// On Android the screens are left alone. Rewriting LocationTab.BuildLocalMap there emptied the
    /// whole Location tab below the step buttons (0.3.5): the tab builds the lay of the land right
    /// after them, and nothing after a failed call is drawn. The rules still answer for carried
    /// gifts on Android; only the map's gold mark for carried Treasure-Seeking Eyes and the blood
    /// debts line for carried Karmic Eyes on the character sheet stay with the chosen eyes.
    /// </summary>
    private static IEnumerable<MethodBase> Targets()
    {
        Assembly[] assemblies = OnMono
            ? new[] { typeof(Character).Assembly }
            : new[] { typeof(Character).Assembly, ScreenAssembly };
        foreach (Assembly assembly in assemblies)
        {
            var calls = new Dictionary<int, bool>();
            Type[] types;
            try
            {
                types = assembly.GetTypes();
            }
            catch (ReflectionTypeLoadException e)
            {
                types = e.Types.OfType<Type>().ToArray();
            }
            foreach (Type type in types)
            {
                if (type.ContainsGenericParameters)
                    continue;
                foreach (MethodBase method in MethodsOf(type))
                {
                    if (method.IsAbstract)
                        continue;
                    if (Skipped.Contains($"{type.FullName}::{method.Name}"))
                        continue;
                    byte[]? il;
                    try
                    {
                        il = method.GetMethodBody()?.GetILAsByteArray();
                    }
                    catch
                    {
                        continue;
                    }
                    if (il == null || !CallsGetter(method.Module, il, calls))
                        continue;
                    IEnumerable<MethodBase> code = method.ContainsGenericParameters
                        ? method is MethodInfo generic ? Instantiations(generic) : Array.Empty<MethodBase>()
                        : new[] { method };
                    foreach (MethodBase target in code)
                        if (HasSites(target))
                            yield return target;
                }
            }
        }
    }

    private static bool HasSites(MethodBase method)
    {
        try
        {
            return Sites(PatchProcessor.GetOriginalInstructions(method)) > 0;
        }
        catch (Exception e)
        {
            HeavenDefierMod.Instance.Log.Warn($"Carried gifts: could not read {method.DeclaringType?.FullName}::{method.Name}: {e.Message}");
            return false;
        }
    }

    private static IEnumerable<MethodBase> MethodsOf(Type type)
    {
        const BindingFlags all = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Static | BindingFlags.DeclaredOnly;
        return type.GetMethods(all).Cast<MethodBase>().Concat(type.GetConstructors(all).Where(c => !c.IsStatic));
    }

    /// <summary>
    /// A generic method has no code of its own to patch (CultivationSystem.Gather&lt;TSink&gt;, where
    /// the game adds up cultivation speed, Twin Soul and Eyes of Yin and Death among it). Each
    /// value-type instantiation is compiled on its own, so the ones its own type (and nested types)
    /// call are found by their MethodSpec tokens and patched one by one.
    /// </summary>
    private static IEnumerable<MethodBase> Instantiations(MethodInfo generic)
    {
        Type owner = generic.DeclaringType!;
        while (owner.DeclaringType != null)
            owner = owner.DeclaringType;
        var found = new HashSet<MethodBase>();
        foreach (Type type in owner.GetNestedTypes(BindingFlags.Public | BindingFlags.NonPublic).Prepend(owner))
        {
            foreach (MethodBase caller in MethodsOf(type))
            {
                byte[]? il;
                try
                {
                    il = caller.GetMethodBody()?.GetILAsByteArray();
                }
                catch
                {
                    continue;
                }
                if (il == null)
                    continue;
                for (int i = 0; i + 4 < il.Length; i++)
                {
                    if ((il[i] != 0x28 && il[i] != 0x6F) || il[i + 4] != 0x2B)
                        continue;
                    try
                    {
                        if (caller.Module.ResolveMethod(BitConverter.ToInt32(il, i + 1)) is MethodInfo { IsGenericMethod: true, ContainsGenericParameters: false } m
                            && m.GetGenericMethodDefinition() == generic)
                            found.Add(m);
                    }
                    catch
                    {
                        // not a token
                    }
                }
            }
        }
        return found;
    }

    /// <summary>True when the IL holds a call or callvirt whose token is one of the three getters.</summary>
    private static bool CallsGetter(Module module, byte[] il, Dictionary<int, bool> known)
    {
        for (int i = 0; i + 4 < il.Length; i++)
        {
            if (il[i] != 0x28 && il[i] != 0x6F)
                continue;
            int token = BitConverter.ToInt32(il, i + 1);
            int table = (int)((uint)token >> 24);
            if (table != 0x06 && table != 0x0A)
                continue;
            if (!known.TryGetValue(token, out bool getter))
            {
                try
                {
                    getter = module.ResolveMethod(token) is MethodInfo m && (m == getEyes || m == getBone || m == getSoul);
                }
                catch
                {
                    getter = false;
                }
                known[token] = getter;
            }
            if (getter)
                return true;
        }
        return false;
    }

    /// <summary>The helper standing in for this getter, or null.</summary>
    private static MethodInfo? HelperFor(CodeInstruction ci)
    {
        if ((ci.opcode != OpCodes.Call && ci.opcode != OpCodes.Callvirt) || ci.operand is not MethodInfo m)
            return null;
        if (m == getEyes)
            return hasEyes;
        if (m == getBone)
            return hasBone;
        if (m == getSoul)
            return hasSoul;
        return null;
    }

    private static readonly MethodInfo hasEyes = AccessTools.Method(typeof(InbornFeature), nameof(HasEyes));
    private static readonly MethodInfo hasBone = AccessTools.Method(typeof(InbornFeature), nameof(HasBone));
    private static readonly MethodInfo hasSoul = AccessTools.Method(typeof(InbornFeature), nameof(HasSoul));

    private static int? Constant(CodeInstruction ci)
    {
        if (ci.opcode == OpCodes.Ldc_I4_1) return 1;
        if (ci.opcode == OpCodes.Ldc_I4_2) return 2;
        if (ci.opcode == OpCodes.Ldc_I4_3) return 3;
        if (ci.opcode == OpCodes.Ldc_I4_4) return 4;
        if (ci.opcode == OpCodes.Ldc_I4_5) return 5;
        if (ci.opcode == OpCodes.Ldc_I4_6) return 6;
        if (ci.opcode == OpCodes.Ldc_I4_7) return 7;
        if (ci.opcode == OpCodes.Ldc_I4_8) return 8;
        if (ci.opcode == OpCodes.Ldc_I4_S) return Convert.ToInt32(ci.operand);
        if (ci.opcode == OpCodes.Ldc_I4) return Convert.ToInt32(ci.operand);
        return null; // ldc.i4.0 is "none": those checks stay on the chosen gift
    }

    private static bool IsCompare(CodeInstruction ci) =>
        ci.opcode == OpCodes.Beq || ci.opcode == OpCodes.Beq_S
        || ci.opcode == OpCodes.Bne_Un || ci.opcode == OpCodes.Bne_Un_S
        || ci.opcode == OpCodes.Ceq;

    /// <summary>getter; ldc K (K &gt; 0); beq/bne.un/ceq, with nothing jumping into the middle.</summary>
    private static bool IsSite(List<CodeInstruction> code, int i) =>
        i + 2 < code.Count
        && HelperFor(code[i]) != null
        && Constant(code[i + 1]) is > 0 and < 32
        && IsCompare(code[i + 2])
        && code[i + 1].labels.Count == 0 && code[i + 2].labels.Count == 0
        && code[i + 1].blocks.Count == 0 && code[i + 2].blocks.Count == 0;

    private static int Sites(IEnumerable<CodeInstruction> instructions)
    {
        List<CodeInstruction> code = instructions.ToList();
        int n = 0;
        for (int i = 0; i < code.Count; i++)
            if (IsSite(code, i))
                n++;
        return n;
    }

    /// <summary>
    /// [c] getter ldc.K beq L  ->  [c] ldc.K call Has brtrue L  (bne.un -> brfalse, ceq -> the bool).
    /// The getter's own instruction keeps its labels and blocks, so jumps to it still land.
    /// </summary>
    private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions)
    {
        List<CodeInstruction> code = instructions.ToList();
        for (int i = 0; i < code.Count; i++)
        {
            if (!IsSite(code, i))
                continue;
            MethodInfo helper = HelperFor(code[i])!;
            CodeInstruction getter = code[i], constant = code[i + 1], compare = code[i + 2];
            getter.opcode = constant.opcode;
            getter.operand = constant.operand;
            constant.opcode = OpCodes.Call;
            constant.operand = helper;
            if (compare.opcode == OpCodes.Ceq)
            {
                compare.opcode = OpCodes.Nop;
                compare.operand = null;
            }
            else
            {
                bool equal = compare.opcode == OpCodes.Beq || compare.opcode == OpCodes.Beq_S;
                compare.opcode = equal ? OpCodes.Brtrue : OpCodes.Brfalse;
            }
            PatchedSites++;
            i += 2;
        }
        return code;
    }

    private static int screenWarnings;

    /// <summary>
    /// On a rewritten screen method (the Location tab's lay of the land, the character sheet): an
    /// error is logged and dropped, so the rest of the screen is still drawn. The game builds a tab
    /// in one pass, and an error part way through leaves everything after it blank.
    /// </summary>
    private static Exception? ScreenFinalizer(Exception? __exception, MethodBase __originalMethod)
    {
        if (__exception != null && Interlocked.Increment(ref screenWarnings) <= 5)
            HeavenDefierMod.Instance.Log.Warn($"Carried gifts: {__originalMethod.DeclaringType?.Name}::{__originalMethod.Name} failed, the rest of the screen is drawn: {__exception}");
        return null;
    }

    // --- Postfixes --------------------------------------------------------------------------------

    /// <summary>The bone's contemplation pace: the fastest any of the bones gives for this dao.</summary>
    private static void ContemplationPostfix(Character c, DaoPath dao, ref double __result)
    {
        Dictionary<Character, Masks>? map = carried;
        if (map == null || !map.TryGetValue(c, out Masks? m))
            return;
        // Since 0.14.18 the game multiplies the bone's pace by Dao-Comprehending Eyes, but asks only
        // when c has chosen or sewn-in eyes. Take the bone part alone, then put the eyes back on.
        bool daoEyes = InbornGifts.Has(c, SpecialEyes.DaoComprehending); // HasPostfix counts carried eyes
        if (daoEyes && (c.Eyes != SpecialEyes.None || c.Body.Spliced.Count > 0))
            __result /= InbornGifts.DaoEyePace;
        foreach (CarriedBone b in m.BoneList)
        {
            foreach (DaoPath d in InbornGifts.DaosOf(b.Bone, b.Dao))
            {
                if (d != dao)
                    continue;
                double pace = b.Bone switch
                {
                    DaoBone.Dan => InbornGifts.DanPace,
                    DaoBone.Supreme => InbornGifts.SupremePace,
                    _ => InbornGifts.BonePace,
                };
                __result = Math.Max(__result, pace);
            }
        }
        if (daoEyes)
            __result *= InbornGifts.DaoEyePace;
    }

    /// <summary>
    /// The character sheet's gift list (CharacterText.Gifts): each carried gift after the game's own
    /// lines of its kind (the chosen or made eyes and any sewn in, the bone, the soul).
    /// </summary>
    private static void LinesPostfix(Character c, ref List<(string Name, string Words, string Effect)> __result)
    {
        if (Of(c) is not { } k || __result == null)
            return;
        var lines = new List<(string Name, string Words, string Effect)>(__result);
        int at = Math.Min(lines.Count, (c.Eyes != SpecialEyes.None ? 1 : 0) + SewnEyes(c).Count());
        lines.InsertRange(at, k.Eyes.Select(Line));
        at += k.Eyes.Count + (c.Bone != DaoBone.None ? 1 : 0);
        at = Math.Min(lines.Count, at);
        lines.InsertRange(at, k.Bones.Select(b => Line(b.Bone, b.Dao)));
        at += k.Bones.Count + (c.SoulNature != SoulNature.None ? 1 : 0);
        at = Math.Min(lines.Count, at);
        lines.InsertRange(at, k.Souls.Select(Line));
        __result = lines;
    }

    /// <summary>Eyes sewn into the body that still see, as the game's gift list counts them.</summary>
    private static IEnumerable<SpecialEyes> SewnEyes(Character c) =>
        c.Body.Spliced.Where(s => s.Kind == Cultivation.Sim.Bodies.FleshPart.Eyes && s.Gift != SpecialEyes.None && !s.Inert).Select(s => s.Gift);

    private static (string, string, string) Line(SpecialEyes e) => (InbornGifts.Of(e).Name, InbornGifts.Of(e).Words, InbornGifts.Of(e).Effect);

    private static (string, string, string) Line(DaoBone b, DaoPath? dao) => (InbornGifts.BoneName(b, dao), InbornGifts.Of(b).Words, InbornGifts.BoneEffect(b, dao));

    private static (string, string, string) Line(SoulNature s) => (InbornGifts.Of(s).Name, InbornGifts.Of(s).Words, InbornGifts.Of(s).Effect);

    /// <summary>What another sees on the Relations tab: eyes always, bone and soul with divine sense, as the game shows the chosen ones.</summary>
    private static void SeenByPostfix(Character viewer, Character c, ref string? __result)
    {
        if (Of(c) is not { } k)
            return;
        bool deep = viewer.Id == c.Id || (DivineSense.Unlocked(viewer) && DivineSense.CanGauge(viewer, c));
        var names = new List<string>();
        if (c.Eyes != SpecialEyes.None)
            names.Add(InbornGifts.EyesName(c));
        names.AddRange(SewnEyes(c).Select(e => InbornGifts.Of(e).Name + ", sewn in"));
        names.AddRange(k.Eyes.Select(e => InbornGifts.Of(e).Name));
        if (deep)
        {
            if (c.Bone != DaoBone.None)
                names.Add(InbornGifts.BoneName(c));
            names.AddRange(k.Bones.Select(b => InbornGifts.BoneName(b.Bone, b.Dao)));
            if (c.SoulNature != SoulNature.None)
                names.Add(InbornGifts.Of(c.SoulNature).Name);
            names.AddRange(k.Souls.Select(s => InbornGifts.Of(s).Name));
            if (GiftSets.Of(c) is { } set)
                names.Add(GiftSets.Name(set));
        }
        __result = names.Count == 0 ? null : string.Join(", ", names);
    }

    private static void AnyPostfix(Character c, ref bool __result)
    {
        if (!__result && Of(c) is { Empty: false })
            __result = true;
    }

    /// <summary>InbornGifts.Has (0.14.15+): a carried pair of eyes answers as the chosen ones do.</summary>
    private static void HasPostfix(Character c, SpecialEyes e, ref bool __result)
    {
        if (!__result && e != SpecialEyes.None && HasEyes(c, (int)e))
            __result = true;
    }

    private static void AnyEyesPostfix(Character c, ref bool __result)
    {
        if (!__result && Of(c) is { Eyes.Count: > 0 })
            __result = true;
    }

    /// <summary>The rankings' weight of a gifted person (InbornGifts.Worth): carried gifts count as the chosen do.</summary>
    private static void WorthPostfix(Character c, ref double __result)
    {
        if (Of(c) is not { } k)
            return;
        double worth = __result;
        foreach (SpecialEyes e in k.Eyes)
            worth *= InbornGifts.Of(e).Worth;
        foreach (CarriedBone b in k.Bones)
            worth *= InbornGifts.Of(b.Bone).Worth;
        foreach (SoulNature s in k.Souls)
            worth *= InbornGifts.Of(s).Worth;
        __result = worth;
    }

    // --- Choosing the chosen gifts ----------------------------------------------------------------

    public static void SetEyes(Character c, SpecialEyes eyes)
    {
        c.Eyes = eyes;
        if (Of(c) is { } k && k.Eyes.Remove(eyes))
            Changed(c, k);
    }

    /// <summary>
    /// As birth does it (PointBuy.Create): InbornGifts.SetBone, which opens each of the bone's daos
    /// whole. Daos an old bone opened stay open, as when a rite takes a bone.
    /// </summary>
    public static void SetBone(Character c, DaoBone bone, DaoPath? dao)
    {
        InbornGifts.SetBone(c, bone, bone == DaoBone.Plain ? dao ?? c.BoneDao ?? DaoPath.Metal : null);
        if (Of(c) is { } k && k.Bones.RemoveAll(b => Same(b, c.Bone, c.BoneDao)) > 0)
            Changed(c, k);
    }

    public static void SetSoul(Character c, SoulNature soul)
    {
        c.SoulNature = soul;
        if (Of(c) is { } k && k.Souls.Remove(soul))
            Changed(c, k);
    }

    private static bool Same(CarriedBone b, DaoBone bone, DaoPath? dao) => b.Bone == bone && (bone != DaoBone.Plain || b.Dao == dao);

    // --- Carried gifts ----------------------------------------------------------------------------

    /// <summary>The character's carried gifts, or null when none.</summary>
    public static CarriedGifts? Of(Character c)
    {
        Dictionary<Character, Masks>? map = carried;
        if (map == null || !map.ContainsKey(c))
            return null;
        return Bag(c)?.Get<CarriedGifts>(GiftsKey);
    }

    private static DataBag? Bag(Character c) => Game.World == null ? null : HeavenDefierMod.Instance.Data.Of(c);

    private static CarriedGifts Load(Character c)
    {
        DataBag bag = HeavenDefierMod.Instance.Data.Of(c);
        CarriedGifts? k = bag.Get<CarriedGifts>(GiftsKey);
        if (k == null)
        {
            k = new CarriedGifts();
            bag.Set(GiftsKey, k);
        }
        return k;
    }

    /// <summary>Adds eyes beside the chosen ones. Null when done, else why not.</summary>
    public static string? AddEyes(Character c, SpecialEyes e)
    {
        if (e == SpecialEyes.None)
            return null;
        if (c.Eyes == e)
            return $"{InbornGifts.Of(e).Name} are already the chosen eyes.";
        CarriedGifts k = Load(c);
        if (k.Eyes.Contains(e))
            return $"Already carries {InbornGifts.Of(e).Name}.";
        k.Eyes.Add(e);
        Changed(c, k);
        return null;
    }

    /// <summary>
    /// Adds a bone. Its daos open as at birth, through InbornGifts.SetBone (the chosen bone is put
    /// back right after), so each carried bone opens its own daos once.
    /// </summary>
    public static string? AddBone(Character c, DaoBone bone, DaoPath? dao)
    {
        if (bone == DaoBone.None)
            return null;
        dao = bone == DaoBone.Plain ? dao ?? DaoPath.Metal : null;
        string name = InbornGifts.BoneName(bone, dao);
        if (c.Bone == bone && (bone != DaoBone.Plain || c.BoneDao == dao))
            return $"The {name} is already the chosen bone.";
        CarriedGifts k = Load(c);
        if (k.Bones.Any(b => Same(b, bone, dao)))
            return $"Already carries the {name}.";
        DaoBone chosen = c.Bone;
        DaoPath? chosenDao = c.BoneDao;
        InbornGifts.SetBone(c, bone, dao);
        c.Bone = chosen;
        c.BoneDao = chosenDao;
        k.Bones.Add(new CarriedBone { Bone = bone, Dao = dao });
        Changed(c, k);
        return null;
    }

    public static string? AddSoul(Character c, SoulNature s)
    {
        if (s == SoulNature.None)
            return null;
        if (c.SoulNature == s)
            return $"{InbornGifts.Of(s).Name} is already the chosen soul.";
        CarriedGifts k = Load(c);
        if (k.Souls.Contains(s))
            return $"Already carries {InbornGifts.Of(s).Name}.";
        k.Souls.Add(s);
        Changed(c, k);
        return null;
    }

    /// <summary>The gifts that take more than they give: Heavy Soul (dearer soul arts) and Dull Soul (half insight).</summary>
    public static bool Drawback(SoulNature s) => s is SoulNature.Heavy or SoulNature.Dull;

    /// <summary>Every eye and bone (the plain Dao Bone needs a dao and is left out), every soul but the drawbacks. Returns how many were added.</summary>
    public static int AddAllButDrawbacks(Character c)
    {
        int n = 0;
        foreach (SpecialEyes e in Enum.GetValues<SpecialEyes>().Skip(1))
            if (AddEyes(c, e) == null)
                n++;
        foreach (DaoBone b in Enum.GetValues<DaoBone>().Skip(1).Where(b => b != DaoBone.Plain))
            if (AddBone(c, b, null) == null)
                n++;
        foreach (SoulNature s in Enum.GetValues<SoulNature>().Skip(1).Where(s => !Drawback(s)))
            if (AddSoul(c, s) == null)
                n++;
        return n;
    }

    /// <summary>Removes one carried gift by its list key ("eyes:3", "bone:1:Fire", "soul:2"). Returns its name, or null.</summary>
    public static string? Remove(Character c, string key)
    {
        if (Of(c) is not { } k)
            return null;
        string[] parts = key.Split(':');
        string? name = null;
        if (parts[0] == "eyes" && Enum.TryParse(parts[1], out SpecialEyes e) && k.Eyes.Remove(e))
            name = InbornGifts.Of(e).Name;
        else if (parts[0] == "soul" && Enum.TryParse(parts[1], out SoulNature s) && k.Souls.Remove(s))
            name = InbornGifts.Of(s).Name;
        else if (parts[0] == "bone" && Enum.TryParse(parts[1], out DaoBone b))
        {
            DaoPath? dao = parts.Length > 2 && Enum.TryParse(parts[2], out DaoPath d) ? d : null;
            if (k.Bones.RemoveAll(x => Same(x, b, dao)) > 0)
                name = InbornGifts.BoneName(b, dao);
        }
        if (name != null)
            Changed(c, k);
        return name;
    }

    public static void Clear(Character c)
    {
        if (Of(c) is not { } k)
            return;
        k.Eyes.Clear();
        k.Bones.Clear();
        k.Souls.Clear();
        Changed(c, k);
    }

    /// <summary>The carried gifts as list rows for the page: key, the game's name, its effect.</summary>
    public static List<(string Key, string Name, string Effect)> Rows(Character c)
    {
        var rows = new List<(string, string, string)>();
        if (Of(c) is not { } k)
            return rows;
        rows.AddRange(k.Eyes.Select(e => ($"eyes:{e}", InbornGifts.Of(e).Name, InbornGifts.Of(e).Effect)));
        rows.AddRange(k.Bones.Select(b => ($"bone:{b.Bone}:{b.Dao}", InbornGifts.BoneName(b.Bone, b.Dao), InbornGifts.BoneEffect(b.Bone, b.Dao))));
        rows.AddRange(k.Souls.Select(s => ($"soul:{s}", InbornGifts.Of(s).Name, InbornGifts.Of(s).Effect)));
        return rows;
    }

    /// <summary>Saves the change (the bag holds the same object) and rebuilds what the game's checks read.</summary>
    private static void Changed(Character c, CarriedGifts k)
    {
        World? world = Game.World;
        if (world == null)
            return;
        HeavenDefierMod.Instance.Data.Of(c).Set(GiftsKey, k.Empty ? null : k);
        DataBag bag = HeavenDefierMod.Instance.Data.Of(world);
        List<int> ids = bag.Get<List<int>>(CarriersKey) ?? new List<int>();
        ids.Remove(c.Id);
        if (!k.Empty)
            ids.Add(c.Id);
        bag.Set(CarriersKey, ids.Count == 0 ? null : ids);

        Dictionary<Character, Masks>? old = carried;
        var map = old == null ? new Dictionary<Character, Masks>(ReferenceEqualityComparer.Instance) : new Dictionary<Character, Masks>(old, ReferenceEqualityComparer.Instance);
        map.Remove(c);
        if (!k.Empty)
            map[c] = MasksOf(k);
        carried = map.Count == 0 ? null : map;
    }

    private static Masks MasksOf(CarriedGifts k)
    {
        var m = new Masks { BoneList = k.Bones.ToArray() };
        foreach (SpecialEyes e in k.Eyes)
            m.Eyes |= 1u << (int)e;
        foreach (CarriedBone b in k.Bones)
            m.Bones |= 1u << (int)b.Bone;
        foreach (SoulNature s in k.Souls)
            m.Souls |= 1u << (int)s;
        return m;
    }

    /// <summary>A journey became current: read who carries what from its save.</summary>
    private static void Reload(World world)
    {
        var map = new Dictionary<Character, Masks>(ReferenceEqualityComparer.Instance);
        DataBag bag = HeavenDefierMod.Instance.Data.Of(world);
        List<int> ids = bag.Get<List<int>>(CarriersKey) ?? new List<int>();
        foreach (int id in ids.ToList())
        {
            CarriedGifts? k = world.Find(id) is { } c ? HeavenDefierMod.Instance.Data.Of(c, world).Get<CarriedGifts>(GiftsKey) : null;
            if (k == null || k.Empty)
            {
                ids.Remove(id); // gone from the world, or its data with it
                continue;
            }
            map[world.Find(id)!] = MasksOf(k);
        }
        bag.Set(CarriersKey, ids.Count == 0 ? null : ids);
        carried = map.Count == 0 ? null : map;
        if (map.Count > 0)
            HeavenDefierMod.Instance.Log.Info($"Carried gifts: {map.Count} character(s) in this journey carry more than one gift of a kind.");
    }
}
