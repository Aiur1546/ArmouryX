using System.IO;
using System.Text.Json;

namespace ArmouryX.Data;

public sealed class DesignTagStorage
{
    private readonly string filePath;

    public List<DesignTagInfo> Entries { get; }

    public DesignTagStorage(string filePath)
    {
        this.filePath = filePath;
        if (File.Exists(filePath))
        {
            Entries = JsonSerializer.Deserialize<List<DesignTagInfo>>(File.ReadAllText(filePath))
                ?? throw new InvalidDataException($"Design tag file '{filePath}' contains no entry list.");
            if (Entries.Any(entry => entry == null || entry.Tags == null) ||
                Entries.Select(entry => entry.GUID).Distinct().Count() != Entries.Count)
                throw new InvalidDataException($"Design tag file '{filePath}' contains invalid or duplicate entries.");
            return;
        }

        Entries = [];
        Save();
    }

    public bool TryGetTags(Guid designId, out List<string> tags)
    {
        var entry = Entries.FirstOrDefault(entry => entry.GUID == designId);
        if (entry == null)
        {
            tags = [];
            return false;
        }

        tags = entry.Tags;
        return true;
    }

    public List<string> GetOrAddTags(Guid designId)
    {
        if (TryGetTags(designId, out var tags))
            return tags;

        tags = [];
        Entries.Add(new DesignTagInfo { GUID = designId, Tags = tags });
        return tags;
    }

    public void RemoveIfEmpty(Guid designId)
        => Entries.RemoveAll(entry => entry.Tags.Count == 0 && entry.GUID == designId);

    public void Save()
    {
        Directory.CreateDirectory(Path.GetDirectoryName(filePath)!);
        File.WriteAllText(filePath, JsonSerializer.Serialize(Entries, new JsonSerializerOptions
        {
            WriteIndented = true
        }));
    }
}

public sealed class DesignTagInfo
{
    public Guid GUID { get; set; }
    public List<string> Tags { get; set; } = [];
}
