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
            var usedTags = plugin.Configuration.DesignTags.Values
                .Concat(plugin.Configuration.ModTags.Values)
                .SelectMany(assigned => assigned)
                .ToHashSet(StringComparer.OrdinalIgnoreCase);
            var removedCount = plugin.Configuration.Tags.RemoveAll(tag => !usedTags.Contains(tag.Name));
            if (removedCount > 0)
            {
                foreach (var tagName in colorInputs.Keys
                             .Where(name => !plugin.Configuration.Tags.Any(tag =>
                                 string.Equals(tag.Name, name, StringComparison.OrdinalIgnoreCase)))
                             .ToList())
                    colorInputs.Remove(tagName);

                plugin.Configuration.Save();
            }
        }

        ImGui.SameLine();
        ImGui.TextUnformatted("Click a tag to edit its RGB color.");
        ImGui.Separator();

        var tags = plugin.Configuration.Tags;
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
            var designCount = plugin.Configuration.DesignTags.Values.Count(assigned =>
                assigned.Contains(tag.Name, StringComparer.OrdinalIgnoreCase));
            var modCount = plugin.Configuration.ModTags.Values.Count(assigned =>
                assigned.Contains(tag.Name, StringComparer.OrdinalIgnoreCase));
            if (!colorInputs.TryGetValue(tag.Name, out var colorText))
            {
                colorText = tag.Color.ToString("X6", System.Globalization.CultureInfo.InvariantCulture);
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
