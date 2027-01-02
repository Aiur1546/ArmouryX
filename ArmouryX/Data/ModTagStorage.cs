using System.IO;
using System.Text.Json;

namespace ArmouryX.Data;

public sealed class ModTagStorage
{
    private readonly string filePath;

    public List<ModTagInfo> Entries { get; }

    public ModTagStorage(string filePath)
    {
        this.filePath = filePath;
        if (File.Exists(filePath))
        {
            Entries = JsonSerializer.Deserialize<List<ModTagInfo>>(File.ReadAllText(filePath))
                ?? throw new InvalidDataException($"Mod tag file '{filePath}' contains no entry list.");
            if (Entries.Any(entry =>
                    entry == null ||
                    string.IsNullOrWhiteSpace(entry.ModName) ||
                    entry.Tags == null) ||
                Entries.Select(entry => entry.ModName).Distinct(StringComparer.OrdinalIgnoreCase).Count() != Entries.Count)
                throw new InvalidDataException($"Mod tag file '{filePath}' contains invalid or duplicate entries.");
            return;
        }

        Entries = [];
        Save();
    }

    public bool TryGetTags(string modName, out List<string> tags)
    {
        var entry = Entries.FirstOrDefault(entry =>
            string.Equals(entry.ModName, modName, StringComparison.OrdinalIgnoreCase));
        if (entry == null)
        {
            tags = [];
            return false;
        }

        tags = entry.Tags;
        return true;
    }

    public List<string> GetOrAddTags(string modName)
    {
        if (TryGetTags(modName, out var tags))
            return tags;

        tags = [];
        Entries.Add(new ModTagInfo { ModName = modName, Tags = tags });
        return tags;
    }

    public void RemoveIfEmpty(string modName)
        => Entries.RemoveAll(entry =>
            entry.Tags.Count == 0 &&
            string.Equals(entry.ModName, modName, StringComparison.OrdinalIgnoreCase));

    public void Save()
    {
        Directory.CreateDirectory(Path.GetDirectoryName(filePath)!);
        File.WriteAllText(filePath, JsonSerializer.Serialize(Entries, new JsonSerializerOptions
        {
            WriteIndented = true
        }));
    }
}

public sealed class ModTagInfo
{
    public string ModName { get; set; } = string.Empty;
    public List<string> Tags { get; set; } = [];
}
