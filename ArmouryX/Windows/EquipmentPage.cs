using System.IO;
using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface.Textures.TextureWraps;
using ECommons.ExcelServices;
using FFXIVClientStructs.FFXIV.Client.Game.Network;

namespace ArmouryX.Windows;

public sealed class EquipmentPage
{
    private const float CardWidth = 144f;
    private const float CoverAspectRatio = 405f / 720f;

    private readonly ArmouryX plugin;
    private readonly string slotName;
    private readonly EquipSlotCategoryEnum slotId;
    private List<GearMod>? mods;
    private string? loadError;
    private string? selectedModDirectory;

    public EquipmentPage(ArmouryX plugin, string slotName, EquipSlotCategoryEnum slotId)
    {
        this.plugin = plugin;
        this.slotName = slotName;
        this.slotId = slotId;
    }

    public void Load()
    {
        mods = null;
        loadError = null;
        selectedModDirectory = null;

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
        if (loadError != null)
        {
            ImGui.TextUnformatted(loadError);
            return;
        }

        if (mods == null)
            return;

        var available = ImGui.GetContentRegionAvail();
        var contentPosition = ImGui.GetCursorScreenPos();
        var cardPaneWidth = available.X * 0.64f;

        if (ImGui.BeginChild($"{slotName}ModCards", new Vector2(cardPaneWidth, 0), true))
            DrawModCards();

        ImGui.EndChild();
        ImGui.SameLine();

        if (ImGui.BeginChild($"{slotName}ModDetails", Vector2.Zero, true))
            DrawModDetails();

        ImGui.EndChild();

        var cardCount = $"Total cards: {mods.Count}";
        var textSize = ImGui.CalcTextSize(cardCount);
        ImGui.GetWindowDrawList().AddText(
            contentPosition + available - textSize,
            ImGui.GetColorU32(ImGuiCol.Text),
            cardCount);
    }

    private void DrawModCards()
    {
        if (mods!.Count == 0)
        {
            ImGui.TextUnformatted($"No mods changing {slotName.ToLowerInvariant()} equipment (s:1) were found.");
            return;
        }

        var spacing = ImGui.GetStyle().ItemSpacing;
        var availableWidth = ImGui.GetContentRegionAvail().X;
        var columnCount = Math.Max(1, (int)((availableWidth + spacing.X) / (CardWidth + spacing.X)));
        var cardWidth = Math.Max(1f, (availableWidth - spacing.X * (columnCount - 1)) / columnCount);

        for (var index = 0; index < mods.Count; index++)
        {
            var mod = mods[index];
            DrawModCard(mod, cardWidth);

            if ((index + 1) % columnCount != 0 && index + 1 < mods.Count)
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

        if (!DrawCoverImage(mod.ImagePath, imageMin, imageMax))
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
            selectedModDirectory = mod.Directory;
    }

    private void DrawModDetails()
    {
        var mod = mods!.FirstOrDefault(item => item.Directory == selectedModDirectory);
        if (mod == null)
        {
            ImGui.TextUnformatted("Select a mod to view its details.");
            return;
        }

        ImGui.TextUnformatted(mod.Name);
        DrawCoverPreview(mod.ImagePath);

        ImGui.Separator();
        DrawDetail("Author", mod.Author);
        DrawDetail("Version", mod.Version);
        DrawDetail("Website", mod.Website);
        DrawDetail("Mod directory", mod.Directory);
        DrawDetail("Path", mod.Path);
        DrawDetail("Description", mod.Description);

        ImGui.TextUnformatted($"{slotName} equipment changes (s:1)");
        foreach (var item in mod.SlotItems)
            ImGui.TextWrapped(item);
    }

    private static void DrawDetail(string label, string value)
    {
        if (string.IsNullOrWhiteSpace(value))
            return;

        ImGui.Spacing();
        ImGui.TextUnformatted(label);
        ImGui.TextWrapped(value);
    }

    private static bool DrawCoverImage(string? imagePath, Vector2 imageMin, Vector2 imageMax)
    {
        if (string.IsNullOrWhiteSpace(imagePath) || !File.Exists(imagePath))
            return false;

        var texture = global::ArmouryX.ArmouryX.TextureProvider.GetFromFileAbsolute(imagePath).GetWrapOrEmpty();
        if (texture.Handle == IntPtr.Zero || texture.Width <= 0 || texture.Height <= 0)
            return false;

        var targetAspect = (imageMax.X - imageMin.X) / (imageMax.Y - imageMin.Y);
        var textureAspect = (float)texture.Width / texture.Height;
        var uv0 = Vector2.Zero;
        var uv1 = Vector2.One;
        if (textureAspect > targetAspect)
        {
            var visibleWidth = targetAspect / textureAspect;
            uv0.X = (1f - visibleWidth) * 0.5f;
            uv1.X = uv0.X + visibleWidth;
        }
        else
        {
            var visibleHeight = textureAspect / targetAspect;
            uv0.Y = (1f - visibleHeight) * 0.5f;
            uv1.Y = uv0.Y + visibleHeight;
        }

        ImGui.GetWindowDrawList().AddImageRounded(texture.Handle, imageMin, imageMax, uv0, uv1, 0xFFFFFFFF, 3f);
        return true;
    }

    private static Vector2 GetPreviewSize()
    {
        var width = Math.Min(ImGui.GetContentRegionAvail().X, 405f);
        return new Vector2(width, width / CoverAspectRatio);
    }

    private static void DrawCoverPreview(string? imagePath)
    {
        var availableWidth = ImGui.GetContentRegionAvail().X;
        var size = GetPreviewSize();
        ImGui.SetCursorPosX(ImGui.GetCursorPosX() + (availableWidth - size.X) * 0.5f);

        var imageMin = ImGui.GetCursorScreenPos();
        var imageMax = imageMin + size;
        var drawList = ImGui.GetWindowDrawList();
        drawList.AddRectFilled(imageMin, imageMax, ImGui.GetColorU32(ImGuiCol.FrameBg), 4f);
        if (!DrawCoverImage(imagePath, imageMin, imageMax))
        {
            const string placeholder = "No image";
            var textSize = ImGui.CalcTextSize(placeholder);
            drawList.AddText(
                imageMin + (imageMax - imageMin - textSize) * 0.5f,
                ImGui.GetColorU32(ImGuiCol.TextDisabled),
                placeholder);
        }

        ImGui.Dummy(size);
    }

    private bool SlotSelector(String name, EquipSlotCategoryEnum slotId)
    {
        if (string.IsNullOrWhiteSpace(name))
            return false;

        return plugin.Gears.TryGetValue(name, out var gear) && gear.SlotId == slotId;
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
