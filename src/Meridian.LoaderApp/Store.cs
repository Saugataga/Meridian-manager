using Android.Content;
using Meridian.ApkPatch;

namespace Meridian.LoaderApp;

/// <summary>One mod the loader can put into the game.</summary>
internal sealed record ModEntry(ModPackage Package, bool BuiltIn)
{
    public string Id => Package.Id;
}

/// <summary>
/// The loader's own files and settings, all in app-private storage:
/// files/signing-key.pem (the key that signs the patched game), files/mods/&lt;id&gt;/ (mods the
/// player added), and preferences (which mods are on, what was installed last).
/// The built-in payload (Meridian, Harmony, Heaven Defier) is in the app's assets under payload/.
/// </summary>
internal sealed class Store(Context ctx)
{
    private readonly ISharedPreferences prefs = ctx.GetSharedPreferences("loader", FileCreationMode.Private)!;
    private string FilesDir => ctx.FilesDir!.AbsolutePath;
    private string KeyPath => Path.Combine(FilesDir, "signing-key.pem");
    private string ModsDir => Path.Combine(FilesDir, "mods");

    // --- Payload ---------------------------------------------------------------------------------

    public byte[] Asset(string path)
    {
        using Stream s = ctx.Assets!.Open(path);
        var m = new MemoryStream();
        s.CopyTo(m);
        return m.ToArray();
    }

    public string MeridianVersion => System.Text.Encoding.UTF8.GetString(Asset("payload/meridian-version.txt")).Trim();

    private IEnumerable<KeyValuePair<string, byte[]>> AssetTree(string dir, string rel = "")
    {
        foreach (string name in ctx.Assets!.List(dir) ?? [])
        {
            string path = dir + "/" + name;
            string[]? children = ctx.Assets.List(path);
            if (children is { Length: > 0 })
            {
                foreach (var f in AssetTree(path, rel + name + "/"))
                    yield return f;
            }
            else
                yield return new(rel + name, Asset(path));
        }
    }

    // --- Mods ----------------------------------------------------------------------------------------

    /// <summary>Built-in mods, then added ones; an added mod with a built-in mod's id replaces it.</summary>
    public List<ModEntry> Mods(List<string> problems)
    {
        var added = new Dictionary<string, ModEntry>(StringComparer.OrdinalIgnoreCase);
        if (Directory.Exists(ModsDir))
        {
            foreach (string dir in Directory.GetDirectories(ModsDir).Order(StringComparer.Ordinal))
            {
                try
                {
                    ModPackage p = ModPackage.FromFolder(dir);
                    added[p.Id] = new ModEntry(p, false);
                }
                catch (Exception e) when (e is InvalidDataException or IOException)
                {
                    problems.Add($"{Path.GetFileName(dir)}: {e.Message}");
                }
            }
        }
        var list = new List<ModEntry>();
        foreach (string id in ctx.Assets!.List("payload/mods") ?? [])
        {
            if (added.ContainsKey(id))
                continue;
            list.Add(new ModEntry(ModPackage.FromFiles(AssetTree("payload/mods/" + id)), true));
        }
        list.AddRange(added.Values);
        return list;
    }

    public bool IsOn(string id) => prefs.GetBoolean("mod_on:" + id, true);

    public void SetOn(string id, bool on) => prefs.Edit()!.PutBoolean("mod_on:" + id, on)!.Apply();

    /// <summary>Validates a mod .zip and keeps it (replacing an added mod with the same id).</summary>
    public ModPackage AddMod(Stream zip)
    {
        var m = new MemoryStream();
        zip.CopyTo(m);
        m.Position = 0;
        ModPackage p = ModPackage.FromZip(m);
        string dir = Path.Combine(ModsDir, p.Id);
        if (Directory.Exists(dir))
            Directory.Delete(dir, true);
        p.WriteTo(dir);
        SetOn(p.Id, true);
        return p;
    }

    public void RemoveMod(string id)
    {
        string dir = Path.Combine(ModsDir, id);
        if (Directory.Exists(dir))
            Directory.Delete(dir, true);
    }

    // --- Signing key ---------------------------------------------------------------------------------

    public bool HasKey => File.Exists(KeyPath);

    public SigningKey? LoadKey() => HasKey ? SigningKey.FromPem(File.ReadAllText(KeyPath)) : null;

    /// <summary>The key, made on first use. Every later patch must be signed with it to update the copy.</summary>
    public SigningKey LoadOrCreateKey()
    {
        SigningKey? key = LoadKey();
        if (key != null)
            return key;
        key = SigningKey.Generate();
        SaveKeyText(key.ToPem());
        return key;
    }

    public string KeyText() => File.ReadAllText(KeyPath);

    public void SaveKeyText(string pem)
    {
        using (SigningKey.FromPem(pem)) { } // valid?
        Directory.CreateDirectory(FilesDir);
        string temp = KeyPath + ".tmp";
        File.WriteAllText(temp, pem);
        File.Move(temp, KeyPath, overwrite: true);
    }

    // --- Last install --------------------------------------------------------------------------------

    public string? LastInstall
    {
        get => prefs.GetString("last_install", null);
        set => prefs.Edit()!.PutString("last_install", value)!.Apply();
    }
}
