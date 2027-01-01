using System.Globalization;
using ArmouryX.Data;
using Dalamud.Bindings.ImGui;
using ECommons.ImGuiMethods;

namespace ArmouryX.Windows;

internal static class TagUi
{
    private const string TagDragDropId = "ARMOURYX_TAG";

    public static void DrawEntityTags(
        ArmouryX plugin,
        string id,
        List<string> assignedTags,
        ref string inputText,
        Action<string> addTag,
        Action<string> removeTag)
    {
        var rowStart = ImGui.GetCursorPosX();
        var rowWidth = ImGui.GetContentRegionAvail().X;
        var isFirst = true;
        var orderedTags = assignedTags
            .Select(name => plugin.Configuration.Tags.FirstOrDefault(tag =>
                string.Equals(tag.Name, name, StringComparison.OrdinalIgnoreCase)))
            .Where(tag => tag != null)
            .OrderBy(tag => plugin.Configuration.Tags.IndexOf(tag!))
            .Select(tag => tag!)
            .ToList();

        foreach (var tag in orderedTags)
        {
            var labelWidth = ImGui.CalcTextSize(tag.Name).X + ImGui.GetStyle().FramePadding.X * 2;
            PlaceNext(labelWidth, ref isFirst, ref rowStart, rowWidth);

            var color = new Vector4(
                ((tag.Color >> 16) & 0xFF) / 255f,
                ((tag.Color >> 8) & 0xFF) / 255f,
                (tag.Color & 0xFF) / 255f,
                1f);
            var textColor = color.X * 0.299f + color.Y * 0.587f + color.Z * 0.114f > 0.6f
                ? new Vector4(0f, 0f, 0f, 1f)
                : new Vector4(1f, 1f, 1f, 1f);

            ImGui.PushStyleColor(ImGuiCol.Button, color);
            ImGui.PushStyleColor(ImGuiCol.ButtonHovered, Vector4.Lerp(color, Vector4.One, 0.15f));
            ImGui.PushStyleColor(ImGuiCol.ButtonActive, Vector4.Lerp(color, Vector4.Zero, 0.15f));
            ImGui.PushStyleColor(ImGuiCol.Text, textColor);
            ImGui.Button($"{tag.Name}##Tag:{id}:{tag.Name}");
            var hovered = ImGui.IsItemHovered();
            var remove = hovered &&
                         ImGui.IsItemClicked(ImGuiMouseButton.Right) &&
                         ImGui.GetIO().KeyCtrl;
            ImGui.PopStyleColor(4);

            if (hovered)
                ImGui.SetTooltip("Hold Ctrl and right-click to remove this tag.");
            if (remove)
                removeTag(tag.Name);
        }

        const float addButtonWidth = 30f;
        PlaceNext(addButtonWidth, ref isFirst, ref rowStart, rowWidth);
        if (IconButton.Draw("ArmouryX.Data.New.png", $"##AddTag:{id}", "Add tags"))
        {
            inputText = string.Empty;
            ImGui.OpenPopup($"AddTagPopup:{id}");
        }

        if (!ImGui.BeginPopup($"AddTagPopup:{id}"))
            return;

        ImGui.SetNextItemWidth(240f);
        if (ImGui.InputText(
            $"Tags##TagInput:{id}",
            ref inputText,
            1024,
            ImGuiInputTextFlags.EnterReturnsTrue))
        {
            AddEnteredTags(plugin, assignedTags, inputText, addTag);
            ImGui.CloseCurrentPopup();
        }

        if (ImGui.Button($"Add##ConfirmTag:{id}"))
        {
            AddEnteredTags(plugin, assignedTags, inputText, addTag);
            ImGui.CloseCurrentPopup();
        }
        ImGui.SameLine();
        if (ImGui.Button($"Cancel##CancelTag:{id}"))
            ImGui.CloseCurrentPopup();

        ImGui.EndPopup();
    }

    private static void AddEnteredTags(
        ArmouryX plugin,
        List<string> assignedTags,
        string inputText,
        Action<string> addTag)
    {
        var names = inputText
            .Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .Where(name => !assignedTags.Contains(name, StringComparer.OrdinalIgnoreCase))
            .ToList();

        if (names.Count == 0)
            return;

        foreach (var name in names)
        {
            var existingTag = plugin.Configuration.Tags.FirstOrDefault(tag =>
                string.Equals(tag.Name, name, StringComparison.OrdinalIgnoreCase));
            if (existingTag == null)
            {
                existingTag = new TagInfo { Name = name };
                plugin.Configuration.Tags.Add(existingTag);
            }

            addTag(existingTag.Name);
        }
    }

    public static bool DrawManagedTag(
        ArmouryX plugin,
        TagInfo tag,
        int designCount,
        int modCount,
        string id,
        int tagIndex,
        ref string colorText,
        ref float rowStart,
        float rowWidth,
        ref bool isFirst)
    {
        var labelWidth = ImGui.CalcTextSize(tag.Name).X + ImGui.GetStyle().FramePadding.X * 2;
        PlaceNext(labelWidth, ref isFirst, ref rowStart, rowWidth);

        var color = new Vector4(
            ((tag.Color >> 16) & 0xFF) / 255f,
            ((tag.Color >> 8) & 0xFF) / 255f,
            (tag.Color & 0xFF) / 255f,
            1f);
        ImGui.PushStyleColor(ImGuiCol.Button, color);
        ImGui.Button($"{tag.Name}##ManagedTag:{id}");
        var hovered = ImGui.IsItemHovered();
        var clicked = ImGui.IsItemClicked(ImGuiMouseButton.Left);

        if (ImGui.BeginDragDropSource())
        {
            ImGuiDragDrop.SetDragDropPayload(TagDragDropId, tagIndex);
            ImGui.TextUnformatted(tag.Name);
            ImGui.EndDragDropSource();
        }

        var reordered = false;
        if (ImGui.BeginDragDropTarget())
        {
            if (ImGuiDragDrop.AcceptDragDropPayload<int>(TagDragDropId, out var sourceIndex))
            {
                var tags = plugin.Configuration.Tags;
                var targetIndex = tags.IndexOf(tag);
                if (sourceIndex >= 0 && targetIndex >= 0 && sourceIndex != targetIndex)
                {
                    var draggedTag = tags[sourceIndex];
                    tags.RemoveAt(sourceIndex);
                    tags.Insert(sourceIndex < targetIndex ? targetIndex - 1 : targetIndex, draggedTag);
                    plugin.Configuration.Save();
                    reordered = true;
                }
            }
            ImGui.EndDragDropTarget();
        }
        ImGui.PopStyleColor();

        if (hovered)
            ImGui.SetTooltip($"Designs: {designCount}\nMods: {modCount}\nDrag to change display order.");

        var popupId = $"EditTag:{id}";
        if (clicked)
            ImGui.OpenPopup(popupId);
        if (ImGui.BeginPopup(popupId))
        {
            DrawColorEditor(plugin, tag, id, ref colorText);
            ImGui.EndPopup();
        }

        return reordered;
    }

    private static void DrawColorEditor(ArmouryX plugin, TagInfo tag, string id, ref string colorText)
    {
        ImGui.TextUnformatted($"Tag color: {tag.Name}");
        ImGui.SetNextItemWidth(120f);
        ImGui.InputText(
            $"RGB##TagColor:{id}",
            ref colorText,
            7,
            ImGuiInputTextFlags.CharsHexadecimal);

        if (colorText.Length == 6 &&
            uint.TryParse(colorText, NumberStyles.HexNumber, CultureInfo.InvariantCulture, out var color))
        {
            if (ImGui.Button($"Save##TagColor:{id}"))
            {
                tag.Color = color;
                plugin.Configuration.Save();
                ImGui.CloseCurrentPopup();
            }
        }
        else
        {
            ImGui.TextColored(new Vector4(1f, 0.35f, 0.35f, 1f), "Enter exactly 6 hexadecimal RGB digits.");
            ImGui.BeginDisabled();
            ImGui.Button($"Save##TagColor:{id}");
            ImGui.EndDisabled();
        }
    }

    private static void PlaceNext(float itemWidth, ref bool isFirst, ref float rowStart, float rowWidth)
    {
        if (isFirst)
        {
            isFirst = false;
            return;
        }

        var spacing = ImGui.GetStyle().ItemSpacing.X;
        var previousItemRight = ImGui.GetItemRectMax().X - ImGui.GetWindowPos().X;
        if (previousItemRight + spacing + itemWidth > rowStart + rowWidth)
        {
            rowStart = ImGui.GetCursorPosX();
        }
        else
        {
            ImGui.SameLine();
        }
    }
}
