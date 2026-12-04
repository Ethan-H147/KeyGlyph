using System;
using System.IO;
using System.Linq;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization;
using System.Text.Unicode;
using KeyGlyph.Models;

namespace KeyGlyph.Storage;

public sealed class SettingsStore(string path)
{
    public string FilePath { get; } = Path.GetFullPath(path);
    public static string DefaultPath => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "KeyGlyph", "bindings.json");

    private static readonly JsonSerializerOptions Options = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        WriteIndented = true,
        Encoder = JavaScriptEncoder.Create(UnicodeRanges.All),
        ReadCommentHandling = JsonCommentHandling.Skip,
        AllowTrailingCommas = true,
        UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
        Converters = { new JsonStringEnumConverter(allowIntegerValues: false) }
    };

    public LibrarySettings LoadOrCreate(out string? recoveredCopy)
    {
        recoveredCopy = null;
        try { return Read(FilePath); }
        catch (Exception ex) when (ex is FileNotFoundException or DirectoryNotFoundException) { }
        catch (Exception ex) when (ex is JsonException or InvalidDataException)
        {
            recoveredCopy = Path.Combine(Path.GetDirectoryName(FilePath)!, $"bindings.invalid-{Guid.NewGuid():N}.json");
            File.Copy(FilePath, recoveredCopy);
        }
        var defaults = Presets.CreateDefaults();
        Write(FilePath, defaults);
        return defaults;
    }

    public static LibrarySettings Read(string path)
    {
        using var input = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read | FileShare.Delete);
        if (input.Length > 32 * 1024 * 1024) throw new InvalidDataException("A bindings file must be under 32 MB.");
        using var document = JsonDocument.Parse(input, new JsonDocumentOptions { AllowTrailingCommas = true, CommentHandling = JsonCommentHandling.Skip });
        if (document.RootElement.ValueKind == JsonValueKind.Object && document.RootElement.TryGetProperty("version", out var version)
            && version.ValueKind == JsonValueKind.Number && version.TryGetInt32(out int number) && number != LibrarySettings.CurrentVersion)
            throw new NotSupportedException($"Bindings file version {number} is unsupported. This version of KeyGlyph reads version {LibrarySettings.CurrentVersion}.");
        var root = document.RootElement;
        if (root.ValueKind == JsonValueKind.Object && root.TryGetProperty("greekToggleKey", out _))
        {
            var migrated = JsonObject.Create(root)!;
            var legacyKey = migrated["greekToggleKey"];
            migrated.Remove("greekToggleKey");
            if (!migrated.ContainsKey("alphabetToggleKey")) migrated["alphabetToggleKey"] = legacyKey;
            root = JsonSerializer.SerializeToElement(migrated);
        }
        var settings = root.Deserialize<LibrarySettings>(Options) ?? throw new InvalidDataException("The bindings file is empty.");
        // An existing library keeps any symbol already assigned to a new default shortcut.
        if (!root.TryGetProperty("insertMenuShortcut", out _) && settings.Bindings?.Any(b => b is { Enabled: true } && b.Shortcut == Shortcut.InsertMenu) == true)
            settings = settings with { InsertMenuShortcut = null };
        if (!root.TryGetProperty("saveSelectionShortcut", out _) && settings.Bindings?.Any(b => b is { Enabled: true } && b.Shortcut == Shortcut.SaveSelection) == true)
            settings = settings with { SaveSelectionShortcut = null };
        return settings.Checked();
    }

    public static void Write(string path, LibrarySettings settings)
    {
        settings.Checked();
        string destination = Path.GetFullPath(path);
        string directory = Path.GetDirectoryName(destination)!;
        Directory.CreateDirectory(directory);
        string temporary = Path.Combine(directory, $".keyglyph-{Guid.NewGuid():N}.tmp");
        try
        {
            using (var output = new FileStream(temporary, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            {
                JsonSerializer.Serialize(output, settings, Options);
                output.Flush(flushToDisk: true);
            }
            File.Move(temporary, destination, overwrite: true);
        }
        finally { File.Delete(temporary); }
    }
}
