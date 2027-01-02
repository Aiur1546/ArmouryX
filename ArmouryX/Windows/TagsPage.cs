using ArmouryX.Data;
using Dalamud.Bindings.ImGui;

namespace ArmouryX.Windows;

public sealed class TagsPage
{
    private readonly ArmouryX plugin;
    private readonly Dictionary<string, string> colorInputs = new(StringComparer.OrdinalIgnoreCase);

    public TagsPage(ArmouryX plugin)
    {
        this.plugin = plugin;
    }

    public void Draw()
    {
        if (ImGui.Button("Clean unused tags"))
        {
            var usedTags = plugin.DesignTagStorage.Entries.Select(entry => entry.Tags)
                .Concat(plugin.ModTagStorage.Entries.Select(entry => entry.Tags))
                .SelectMany(assigned => assigned)
                .ToHashSet(StringComparer.OrdinalIgnoreCase);
            var removedCount = plugin.TagStorage.Tags.RemoveAll(tag => !usedTags.Contains(tag.Name));
            if (removedCount > 0)
            {
                foreach (var tagName in colorInputs.Keys
                             .Where(name => !plugin.TagStorage.Tags.Any(tag =>
                                 string.Equals(tag.Name, name, StringComparison.OrdinalIgnoreCase)))
                             .ToList())
                    colorInputs.Remove(tagName);

                plugin.SaveTags();
            }
        }

        ImGui.SameLine();
        ImGui.TextUnformatted("Click a tag to edit its RGB color.");
        ImGui.Separator();

        var tags = plugin.TagStorage.Tags;
        if (tags.Count == 0)
        {
            ImGui.TextUnformatted("No tags have been created.");
            return;
        }

        var rowStart = ImGui.GetCursorPosX();
        var rowWidth = ImGui.GetContentRegionAvail().X;
        var isFirst = true;
        for (var index = 0; index < tags.Count; index++)
        {
            var tag = tags[index];
            var designCount = plugin.DesignTagStorage.Entries.Count(entry =>
                entry.Tags.Contains(tag.Name, StringComparer.OrdinalIgnoreCase));
            var modCount = plugin.ModTagStorage.Entries.Count(entry =>
                entry.Tags.Contains(tag.Name, StringComparer.OrdinalIgnoreCase));
            if (!colorInputs.TryGetValue(tag.Name, out var colorText))
            {
                colorText = tag.RGB.ToString("X6", System.Globalization.CultureInfo.InvariantCulture);
                colorInputs[tag.Name] = colorText;
            }

            var editedColorText = colorText;
            TagUi.DrawManagedTag(
                plugin,
                tag,
                designCount,
                modCount,
                index.ToString(),
                ref editedColorText,
                ref rowStart,
                rowWidth,
                ref isFirst);

            colorInputs[tag.Name] = editedColorText;
        }
    }
}
