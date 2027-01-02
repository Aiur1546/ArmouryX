using System.IO;
using System.Text.Json;

namespace ArmouryX.Data;

public sealed class TagStorage
{
    private readonly string filePath;

    public List<TagInfo> Tags { get; }

    public TagStorage(string filePath)
    {
        this.filePath = filePath;
        if (File.Exists(filePath))
        {
            Tags = JsonSerializer.Deserialize<List<TagInfo>>(File.ReadAllText(filePath))
                ?? throw new InvalidDataException($"Tag file '{filePath}' contains no tag list.");
            if (Tags.Any(tag => tag == null || string.IsNullOrWhiteSpace(tag.Name)))
                throw new InvalidDataException($"Tag file '{filePath}' contains an invalid tag.");
            return;
        }

        Tags = [];
        Save();
    }

    public void Save()
    {
        Directory.CreateDirectory(Path.GetDirectoryName(filePath)!);
        File.WriteAllText(filePath, JsonSerializer.Serialize(Tags, new JsonSerializerOptions
        {
            WriteIndented = true
        }));
    }
}
