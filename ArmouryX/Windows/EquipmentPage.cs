using System.IO;
using System.Numerics;
using ArmouryX.Data;
using Dalamud.Bindings.ImGui;
using ECommons.ExcelServices;
using Penumbra.Api.Enums;

namespace ArmouryX.Windows;

public sealed partial class EquipmentPage
{
    private const float CardWidth = 144f;
    private const float CoverAspectRatio = 2f / 3f;

    private readonly ArmouryX plugin;
    private readonly string slotName;
    private readonly EquipSlotCategoryEnum? slotId;
    private readonly Dictionary<string, string?> coverPathCache = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, ModSettingsState> modSettings = new(StringComparer.OrdinalIgnoreCase);
    private List<GearMod>? mods;
    private string? loadError;
    private string? selectedModDirectory;
    private string searchText = string.Empty;
    private readonly HashSet<string> selectedTagFilters = new(StringComparer.OrdinalIgnoreCase);
    private string tagInput = string.Empty;
    private bool? loadedTemporarySettingsOption;

    public EquipmentPage(ArmouryX plugin, string slotName, EquipSlotCategoryEnum? slotId)
    {
        this.plugin = plugin;
        this.slotName = slotName;
        this.slotId = slotId;
    }

    public int? TotalCount => mods?.Count;

    public void Load()
    {
        mods = null;
        loadError = null;
        selectedModDirectory = null;
        coverPathCache.Clear();
        modSettings.Clear();

        if (!plugin.Penumbra.IsAvailable)
        {
            loadError = "Penumbra IPC is unavailable. Ensure Penumbra is installed and loaded.";
            return;
        }

        var changedItemList = plugin.Penumbra.GetChangedItemAdapterList();
        var changedItems = changedItemList
            .ToDictionary(entry => entry.ModDirectory, entry => entry.ChangedItems, StringComparer.OrdinalIgnoreCase);
        var loadedMods = new List<GearMod>();

        using var modList = plugin.Penumbra.GetModListAdapterOld();
        for (var index = 0; index < modList.Count; index++)
        {
            using var mod = modList[index];
            if (plugin.Configuration.HiddenMods.Any(hidden =>
                    hidden.SlotId == (slotId ?? (EquipSlotCategoryEnum)0) &&
                    string.Equals(hidden.ModDirectory, mod.Identifier, StringComparison.OrdinalIgnoreCase)))
                continue;

            if (!changedItems.TryGetValue(mod.Name, out var items))
                continue;

            var slotItems = items.Keys
                .Where(name => SlotSelector(name, slotId))
                .ToList();
            if (slotItems.Count == 0)
                continue;

            var imagePath = string.IsNullOrWhiteSpace(mod.Image)
                ? null
                : Path.IsPathRooted(mod.Image)
                    ? mod.Image
                    : Path.Combine(mod.ModPath.FullName, mod.Image);

            loadedMods.Add(new GearMod(
                mod.Identifier,
                mod.Name,
                mod.Author,
                mod.Description,
                mod.Version,
                mod.Website,
                mod.ModPath.FullName,
                imagePath,
                slotItems));
        }

        mods = loadedMods
            .OrderBy(mod => mod.Name, StringComparer.OrdinalIgnoreCase)
            .ToList();
    }

    public void Draw()
    {
        ProcessCoverCapture();

        if (loadError != null)
        {
            ImGui.TextUnformatted(loadError);
            return;
        }

        if (mods == null)
            return;

        var available = ImGui.GetContentRegionAvail();
        var cardPaneWidth = available.X * 0.64f;
        var paneHeight = Math.Max(1f, available.Y);

        if (ImGui.BeginChild($"{slotName}ModCards", new Vector2(cardPaneWidth, paneHeight), true))
            DrawModCards();

        ImGui.EndChild();
        ImGui.SameLine();

        if (ImGui.BeginChild($"{slotName}ModDetails", new Vector2(0, paneHeight), true))
            DrawModDetails();

        ImGui.EndChild();
    }

    private void DrawModCards()
    {
        ImGui.SetNextItemWidth(Math.Max(
            50f,
            ImGui.GetContentRegionAvail().X - 125f - ImGui.GetStyle().ItemSpacing.X));
        ImGui.InputTextWithHint("##ModNameFilter", "Filter by name", ref searchText, 256);
        ImGui.SameLine();
        TagUi.DrawTagFilters(plugin, $"Mod:{slotName}", selectedTagFilters);
        ImGui.Separator();

        if (ImGui.BeginChild($"{slotName}ModCardResults", Vector2.Zero, false))
            DrawModCardResults();
        ImGui.EndChild();
    }

    private void DrawModCardResults()
    {
        if (mods!.Count == 0)
        {
            ImGui.TextUnformatted($"No mods changing {slotName.ToLowerInvariant()} equipment (s:1) were found.");
            return;
        }

        var visibleMods = mods
            .Where(mod => mod.Name.Contains(searchText, StringComparison.OrdinalIgnoreCase))
            .Where(mod =>
                selectedTagFilters.Count == 0 ||
                (plugin.Configuration.ModTags.TryGetValue(mod.Directory, out var tags) &&
                 TagUi.MatchesTagFilters(tags, selectedTagFilters)))
            .ToList();
        if (visibleMods.Count == 0)
        {
            ImGui.TextUnformatted("No mods match the current filters.");
            return;
        }

        var spacing = ImGui.GetStyle().ItemSpacing;
        var availableWidth = ImGui.GetContentRegionAvail().X;
        var columnCount = Math.Max(1, (int)((availableWidth + spacing.X) / (CardWidth + spacing.X)));
        var cardWidth = Math.Max(1f, (availableWidth - spacing.X * (columnCount - 1)) / columnCount);

        for (var index = 0; index < visibleMods.Count; index++)
        {
            var mod = visibleMods[index];
            DrawModCard(mod, cardWidth);

            if ((index + 1) % columnCount != 0 && index + 1 < visibleMods.Count)
                ImGui.SameLine();
        }
    }

    private void DrawModCard(GearMod mod, float width)
    {
        var imageWidth = width - 8f;
        var imageHeight = imageWidth / CoverAspectRatio;
        var size = new Vector2(width, imageHeight + 40f);
        var position = ImGui.GetCursorScreenPos();
        var clicked = ImGui.InvisibleButton($"{slotName}ModCard##{mod.Directory}", size);
        var hovered = ImGui.IsItemHovered();
        if (hovered)
            ImGui.SetTooltip(mod.Name);

        var selected = selectedModDirectory == mod.Directory;
        var drawList = ImGui.GetWindowDrawList();
        var cardMax = position + size;
        var cardColor = selected
            ? ImGui.GetColorU32(ImGuiCol.HeaderActive)
            : hovered
                ? ImGui.GetColorU32(ImGuiCol.FrameBgHovered)
                : ImGui.GetColorU32(ImGuiCol.FrameBg);

        drawList.AddRectFilled(position, cardMax, cardColor, 4f);
        drawList.AddRect(position, cardMax, ImGui.GetColorU32(selected ? ImGuiCol.ButtonActive : ImGuiCol.Border), 4f);

        var imageMin = position + new Vector2(4f, 4f);
        var imageMax = imageMin + new Vector2(imageWidth, imageHeight);
        drawList.AddRectFilled(imageMin, imageMax, ImGui.GetColorU32(ImGuiCol.FrameBg), 3f);

        if (!DrawCoverImage(GetModCoverPath(mod), imageMin, imageMax))
        {
            const string placeholder = "No image";
            var textSize = ImGui.CalcTextSize(placeholder);
            drawList.AddText(
                imageMin + (imageMax - imageMin - textSize) * 0.5f,
                ImGui.GetColorU32(ImGuiCol.TextDisabled),
                placeholder);
        }

        var textMin = new Vector2(position.X + 6f, imageMax.Y + 8f);
        var textMax = new Vector2(cardMax.X - 6f, cardMax.Y - 4f);
        ImGui.PushClipRect(textMin, textMax, true);
        drawList.AddText(textMin, ImGui.GetColorU32(ImGuiCol.Text), mod.Name);
        ImGui.PopClipRect();

        if (clicked)
        {
            selectedModDirectory = mod.Directory;
            LoadModSettings(mod);
        }
    }

    private void DrawModDetails()
    {
        var mod = mods!.FirstOrDefault(item => item.Directory == selectedModDirectory);
        if (mod == null)
        {
            ImGui.TextUnformatted("Select a mod to view its details.");
            return;
        }

        if (loadedTemporarySettingsOption != plugin.Configuration.ReadTemporaryModSettings)
            LoadModSettings(mod);

        ImGui.TextUnformatted(mod.Name);
        if (ImGui.IsItemHovered())
        {
            var details = new (string Label, string Value)[]
            {
                ("Author", mod.Author),
                ("Version", mod.Version),
                ("Website", mod.Website),
                ("Mod directory", mod.Directory),
                ("Path", mod.Path),
                ("Description", mod.Description)
            };
            ImGui.SetTooltip(string.Join(
                "\n",
                details
                    .Where(detail => !string.IsNullOrWhiteSpace(detail.Value))
                    .Select(detail => $"{detail.Label}: {detail.Value}")));
        }

        DrawCoverPreview(GetModCoverPath(mod));

        if (IconButton.Draw("ArmouryX.Data.Pic.png", $"##CaptureMod{slotName}", "Capture screenshot") &&
            captureTask == null)
            BeginCoverCapture(mod, slotId == null ? slotName : mod.SlotItems[0]);

        ImGui.SameLine();
        if (IconButton.Draw("ArmouryX.Data.Jump.png", $"##OpenMod{slotName}", "Open in Penumbra"))
        {
            var result = plugin.Penumbra.OpenMod(mod.Directory, mod.Name);
            ArmouryX.Log.Debug(result == Penumbra.Api.Enums.PenumbraApiEc.Success
                ? $"Opened {mod.Name} in Penumbra."
                : $"Could not open {mod.Name} in Penumbra: {result}");
        }

        ImGui.SameLine();
        if (IconButton.Draw("ArmouryX.Data.Hide.png", $"##HideMod{slotName}", "Hide this mod card"))
        {
            HideMod(mod);
            return;
        }

        var tags = plugin.Configuration.ModTags.TryGetValue(mod.Directory, out var assignedTags)
            ? assignedTags
            : [];
        TagUi.DrawEntityTags(
            plugin,
            $"Mod:{mod.Directory}",
            tags,
            ref tagInput,
            name =>
            {
                if (!plugin.Configuration.ModTags.ContainsKey(mod.Directory))
                    plugin.Configuration.ModTags[mod.Directory] = tags;
                tags.Add(name);
                plugin.Configuration.Save();
            },
            name =>
            {
                tags.RemoveAll(tag => string.Equals(tag, name, StringComparison.OrdinalIgnoreCase));
                if (tags.Count == 0)
                    plugin.Configuration.ModTags.Remove(mod.Directory);
                plugin.Configuration.Save();
            });

        DrawModSettings(mod);

        ImGui.Separator();
    }

    private bool SlotSelector(string name, EquipSlotCategoryEnum? category)
    {
        if (string.IsNullOrWhiteSpace(name))
            return false;

        if (category == null)
            return name.Contains("/obj/hair/", StringComparison.OrdinalIgnoreCase);

        return plugin.Gears.TryGetValue(name, out var gear) && gear.SlotId == category;
    }

    private void HideMod(GearMod mod)
    {
        if (!plugin.Configuration.HiddenMods.Any(hidden =>
                hidden.SlotId == slotId &&
                string.Equals(hidden.ModDirectory, mod.Directory, StringComparison.OrdinalIgnoreCase)))
        {
            plugin.Configuration.HiddenMods.Add(new HiddenModInfo
            {
                ModDirectory = mod.Directory,
                ModName = mod.Name,
                SlotId = slotId ?? (EquipSlotCategoryEnum)0,
                SlotName = slotName
            });
            plugin.Configuration.Save();
        }

        mods?.RemoveAll(item =>
            string.Equals(item.Directory, mod.Directory, StringComparison.OrdinalIgnoreCase));
        selectedModDirectory = null;
        modSettings.Remove(mod.Directory);
    }

    private sealed record GearMod(
        string Directory,
        string Name,
        string Author,
        string Description,
        string Version,
        string Website,
        string Path,
        string? ImagePath,
        List<string> SlotItems);
}
