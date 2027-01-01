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
        ImGui.TextUnformatted("Click a tag to edit its RGB color. Drag tags to change their display order.");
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
            if (TagUi.DrawManagedTag(
                    plugin,
                    tag,
                    designCount,
                    modCount,
                    index.ToString(),
                    index,
                    ref editedColorText,
                    ref rowStart,
                    rowWidth,
                    ref isFirst))
                return;

            colorInputs[tag.Name] = editedColorText;
        }
    }
}
