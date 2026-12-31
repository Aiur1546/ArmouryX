using System.IO;
using System.Numerics;
using System.Threading;
using System.Threading.Tasks;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface.Textures.TextureWraps;
using ECommons.ExcelServices;
using FFXIVClientStructs.FFXIV.Client.Game.Network;

namespace ArmouryX.Windows;

public sealed class EquipmentPage
{
    private const float CardWidth = 144f;
    private const float CoverAspectRatio = 2f / 3f;

    private readonly ArmouryX plugin;
    private readonly string slotName;
    private readonly EquipSlotCategoryEnum slotId;
    private readonly Dictionary<string, string?> coverPathCache = new(StringComparer.OrdinalIgnoreCase);
    private List<GearMod>? mods;
    private string? loadError;
    private string? selectedModDirectory;
    private string? openModStatus;
    private string? coverStatus;
    private string? coverStatusModDirectory;
    private CaptureRequest? captureRequest;
    private CancellationTokenSource? captureCancellation;
    private Task<byte[]>? captureTask;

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
        openModStatus = null;
        coverPathCache.Clear();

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
        ProcessCoverCapture();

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
            openModStatus = null;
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

        ImGui.TextUnformatted(mod.Name);
        DrawCoverPreview(GetModCoverPath(mod));

        ImGui.Separator();
        DrawDetail("Author", mod.Author);
        DrawDetail("Version", mod.Version);
        DrawDetail("Website", mod.Website);
        DrawDetail("Mod directory", mod.Directory);
        DrawDetail("Path", mod.Path);
        DrawDetail("Description", mod.Description);

        if (ImGui.Button("Open in Penumbra"))
        {
            var result = plugin.Penumbra.OpenMod(mod.Directory, mod.Name);
            openModStatus = result == Penumbra.Api.Enums.PenumbraApiEc.Success
                ? "Opened the mod in Penumbra."
                : $"Could not open the mod in Penumbra: {result}";
        }

        ImGui.SameLine();
        if (ImGui.Button(captureTask == null ? "Capture screenshot" : "Capturing...") && captureTask == null)
            BeginCoverCapture(mod, mod.SlotItems[0]);

        if (openModStatus != null)
            ImGui.TextWrapped(openModStatus);

        ImGui.TextUnformatted($"{slotName} equipment changes (s:1)");
        foreach (var item in mod.SlotItems)
            ImGui.TextWrapped(item);

        if (coverStatus != null && coverStatusModDirectory == mod.Directory)
            ImGui.TextWrapped(coverStatus);
    }

    public void Dispose()
    {
        captureCancellation?.Cancel();
        captureCancellation?.Dispose();
    }

    private void BeginCoverCapture(GearMod mod, string itemName)
    {
        captureRequest = new CaptureRequest(mod.Directory, mod.Name, itemName);
        coverStatusModDirectory = mod.Directory;
        coverStatus = "Capturing screenshot...";
        captureCancellation = new CancellationTokenSource();
        captureTask = CoverCapture.CaptureAsync(
            ImGui.GetMainViewport().ID,
            600,
            900,
            "ArmouryX equipment cover",
            captureCancellation.Token);
    }

    private void ProcessCoverCapture()
    {
        if (captureTask is not { IsCompleted: true } task)
            return;

        var request = captureRequest;
        captureTask = null;
        captureRequest = null;
        captureCancellation?.Dispose();
        captureCancellation = null;

        if (task.IsCanceled)
        {
            coverStatus = "Screenshot capture was cancelled.";
            return;
        }

        if (task.IsFaulted)
        {
            coverStatus = $"Could not capture screenshot: {task.Exception?.GetBaseException().Message}";
            return;
        }

        if (request == null)
            throw new InvalidOperationException("The equipment screenshot request is missing.");

        try
        {
            var coverDirectory = Path.Combine(
                global::ArmouryX.ArmouryX.PluginInterface.ConfigDirectory.FullName,
                "Simple-covers",
                SanitizeDirectoryName(request.ModName),
                SanitizeDirectoryName(request.ItemName));
            Directory.CreateDirectory(coverDirectory);

            string destinationPath;
            do
            {
                var fileName = $"{DateTime.Now.ToString("yyyyMMddHHmmss", System.Globalization.CultureInfo.InvariantCulture)}{Random.Shared.Next(10000):D4}.png";
                destinationPath = Path.Combine(coverDirectory, fileName);
            } while (File.Exists(destinationPath));

            File.WriteAllBytes(destinationPath, task.Result);
            if (!plugin.Configuration.SimpleCoversByEquipment.TryGetValue(request.ModDirectory, out var equipmentCovers))
            {
                equipmentCovers = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
                plugin.Configuration.SimpleCoversByEquipment.Add(request.ModDirectory, equipmentCovers);
            }

            equipmentCovers[request.ItemName] = destinationPath;
            plugin.Configuration.SimpleCovers[request.ModDirectory] = destinationPath;
            plugin.Configuration.Save();
            coverPathCache[request.ModDirectory] = destinationPath;
            coverStatusModDirectory = request.ModDirectory;
            coverStatus = $"Screenshot saved as the mod card cover: {destinationPath}";
        }
        catch (IOException exception)
        {
            coverStatus = $"Could not save screenshot: {exception.Message}";
        }
        catch (UnauthorizedAccessException exception)
        {
            coverStatus = $"Could not save screenshot: {exception.Message}";
        }
        catch (ArgumentException exception)
        {
            coverStatus = $"Could not save screenshot: {exception.Message}";
        }
    }

    private static string SanitizeDirectoryName(string name)
    {
        var invalidCharacters = Path.GetInvalidFileNameChars();
        var safeName = string.Concat(name.Select(character =>
            invalidCharacters.Contains(character) ? '_' : character)).Trim().TrimEnd('.');
        if (safeName.Length == 0 || safeName is "." or "..")
            throw new ArgumentException("The mod or equipment name cannot be used as a folder name.", nameof(name));

        var deviceName = safeName.Split('.')[0];
        if (deviceName.Equals("CON", StringComparison.OrdinalIgnoreCase) ||
            deviceName.Equals("PRN", StringComparison.OrdinalIgnoreCase) ||
            deviceName.Equals("AUX", StringComparison.OrdinalIgnoreCase) ||
            deviceName.Equals("NUL", StringComparison.OrdinalIgnoreCase) ||
            (deviceName.Length == 4 &&
             (deviceName.StartsWith("COM", StringComparison.OrdinalIgnoreCase) ||
              deviceName.StartsWith("LPT", StringComparison.OrdinalIgnoreCase)) &&
             deviceName[3] is >= '1' and <= '9'))
        {
            safeName = $"_{safeName}";
        }

        return safeName;
    }

    private string? GetModCoverPath(GearMod mod)
    {
        if (coverPathCache.TryGetValue(mod.Directory, out var cachedCoverPath))
        {
            if (cachedCoverPath == null || File.Exists(cachedCoverPath))
                return cachedCoverPath ?? mod.ImagePath;

            coverPathCache.Remove(mod.Directory);
        }

        var localCoverPaths = new List<string>();
        if (plugin.Configuration.SimpleCoversByEquipment.TryGetValue(mod.Directory, out var equipmentCovers))
        {
            foreach (var itemName in mod.SlotItems)
            {
                if (equipmentCovers.TryGetValue(itemName, out var itemCoverPath) && File.Exists(itemCoverPath))
                    localCoverPaths.Add(itemCoverPath);
            }
        }

        if (plugin.Configuration.SimpleCovers.TryGetValue(mod.Directory, out var previousCoverPath) &&
            File.Exists(previousCoverPath) &&
            mod.SlotItems.Any(itemName =>
                string.Equals(
                    Path.GetFileName(Path.GetDirectoryName(previousCoverPath)),
                    SanitizeDirectoryName(itemName),
                    StringComparison.OrdinalIgnoreCase)))
        {
            localCoverPaths.Add(previousCoverPath);
        }

        var coverPath = localCoverPaths
            .OrderByDescending(File.GetLastWriteTimeUtc)
            .FirstOrDefault();
        coverPathCache[mod.Directory] = coverPath;
        return coverPath ?? mod.ImagePath;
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

    private sealed record CaptureRequest(string ModDirectory, string ModName, string ItemName);
}
