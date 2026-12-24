using System.Security.Cryptography;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace Meridian.Patcher;

/// <summary>
/// What the patcher last wrote: data_*/meridian-patch.json, next to the files and their
/// *.meridian-original backups. Repair compares against it to know whether a game file on disk is
/// one Meridian wrote (so the backup holds the original) or a new one from a game update (so the
/// file on disk is the original). Restore uses it to put back exactly the original bytes. The
/// loader reads it to skip a mod whose patch is not applied.
/// </summary>
public sealed class PatchRecord
{
    public const string FileName = "meridian-patch.json";
    public const int CurrentFormat = 1;

    public int Format { get; set; } = CurrentFormat;

    /// <summary>The Meridian.Patcher version that wrote this record.</summary>
    public string Meridian { get; set; } = "";

    public DateTime Written { get; set; }

    /// <summary>File name in the data folder -> its original and patched SHA-256.</summary>
    public Dictionary<string, PatchedFile> Files { get; set; } = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>Mod patchers applied, in the order they ran.</summary>
    public List<AppliedPatcher> Mods { get; set; } = new();

    /// <summary>Mod patchers that were enabled but not applied: they threw, produced a broken assembly, or were skipped.</summary>
    public List<FailedPatcher> Failed { get; set; } = new();

    private static readonly JsonSerializerOptions Options = new()
    {
        WriteIndented = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        PropertyNameCaseInsensitive = true,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
    };

    public static string PathFor(GameInstall game) => Path.Combine(game.DataDir, FileName);

    /// <summary>The record, or null if there is none or it can't be read.</summary>
    public static PatchRecord? Read(GameInstall game)
    {
        string path = PathFor(game);
        try
        {
            return File.Exists(path) ? JsonSerializer.Deserialize<PatchRecord>(File.ReadAllText(path), Options) : null;
        }
        catch (Exception)
        {
            return null;
        }
    }

    internal void Write(GameInstall game)
    {
        string path = PathFor(game);
        string temp = path + ".meridian-tmp";
        File.WriteAllText(temp, JsonSerializer.Serialize(this, Options));
        File.Move(temp, path, overwrite: true);
    }

    internal static void Delete(GameInstall game)
    {
        string path = PathFor(game);
        if (File.Exists(path))
            File.Delete(path);
    }

    public static string Hash(byte[] data) => Convert.ToHexString(SHA256.HashData(data));
}

public sealed class PatchedFile
{
    public string Original { get; set; } = "";
    public string Patched { get; set; } = "";

    /// <summary>The patched file before this one, still recognised in case the last run was cut short.</summary>
    public string? Previous { get; set; }

    /// <summary>What went into the file: "meridian" (the bootstrap call), "plain-il", and "mod:&lt;id&gt;" per mod patcher.</summary>
    public List<string> Changes { get; set; } = new();
}

public sealed class AppliedPatcher
{
    public string Id { get; set; } = "";
    public string Version { get; set; } = "";
    public string Hash { get; set; } = "";
    public List<string> Targets { get; set; } = new();
}

public sealed class FailedPatcher
{
    public string Id { get; set; } = "";
    public string Version { get; set; } = "";
    public string Hash { get; set; } = "";
    public string Error { get; set; } = "";
}
