using System.IO;
using System.Numerics;
using System.Threading;
using System.Threading.Tasks;
using ArmouryX.Data;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface.Textures.TextureWraps;
using Glamourer.Api.Enums;
using Newtonsoft.Json.Linq;

namespace ArmouryX.Windows;

public sealed class DesignPage
{
    private readonly ArmouryX plugin;
    private Dictionary<Guid, (string DisplayName, string FullPath, uint DisplayColor, bool ShownInQdb)>? designs;
    private readonly Dictionary<Guid, string?> coverPathCache = [];
    private string? loadError;
    private Guid? selectedDesignId;
    private string searchText = string.Empty;
    private readonly HashSet<string> selectedTagFilters = new(StringComparer.OrdinalIgnoreCase);
    private Guid? captureDesignId;
    private CancellationTokenSource? captureCancellation;
    private Task<byte[]>? captureTask;
    private string tagInput = string.Empty;

    private const float CardWidth = 144f;
    private const float CoverAspectRatio = 405f / 720f;

    public DesignPage(ArmouryX plugin)
    {
        this.plugin = plugin;
    }

    public int? TotalCount => designs?.Count;

    public void Dispose()
    {
        captureCancellation?.Cancel();
        captureCancellation?.Dispose();
    }

    public void Load()
    {
        designs = null;
        loadError = null;
        selectedDesignId = null;
        coverPathCache.Clear();

        if (!plugin.Glamourer.IsAvailable)
        {
            loadError = "Glamourer IPC is unavailable. Ensure Glamourer is installed and loaded.";
            return;
        }

        if (!plugin.Glamourer.TryGetDesignListExtended(out var allDesigns) || allDesigns == null)
        {
            loadError = "Glamourer design list IPC is unavailable.";
            return;
        }

        var applicableDesigns = new Dictionary<Guid, (string DisplayName, string FullPath, uint DisplayColor, bool ShownInQdb)>();
        var allowedGroups = plugin.Configuration.DesignGroupWhitelist.ToHashSet(StringComparer.OrdinalIgnoreCase);
        foreach (var (designId, design) in allDesigns)
        {
            if (allowedGroups.Count > 0 &&
                !DesignGroupPath.GetAncestors(design.FullPath).Any(allowedGroups.Contains))
                continue;

            if (!plugin.Glamourer.TryGetDesignJObject(designId, out var designData) || designData == null)
            {
                loadError = $"Could not read design data for '{design.DisplayName}' from Glamourer.";
                return;
            }

            if (HasGearOrAccessoryApplication(designData))
                applicableDesigns.Add(designId, design);
        }

        designs = applicableDesigns;
    }

    public void Draw()
    {
        if (loadError != null)
        {
            ImGui.TextUnformatted(loadError);
            return;
        }

        if (designs == null)
            return;

        var available = ImGui.GetContentRegionAvail();
        var cardPaneWidth = available.X * 0.64f;
        var paneHeight = Math.Max(1f, available.Y);

        if (ImGui.BeginChild("DesignCards", new Vector2(cardPaneWidth, paneHeight), true))
            DrawDesignCards();

        ImGui.EndChild();
        ImGui.SameLine();

        if (ImGui.BeginChild("DesignDetails", new Vector2(0, paneHeight), true))
            DrawDesignDetails();

        ImGui.EndChild();
    }

    private void DrawDesignCards()
    {
        ImGui.SetNextItemWidth(Math.Max(
            50f,
            ImGui.GetContentRegionAvail().X - 125f - ImGui.GetStyle().ItemSpacing.X));
        ImGui.InputTextWithHint("##DesignNameFilter", "Filter by name", ref searchText, 256);
        ImGui.SameLine();
        TagUi.DrawTagFilters(plugin, "Design", selectedTagFilters);
        ImGui.Separator();

        if (ImGui.BeginChild("DesignCardResults", Vector2.Zero, false))
            DrawDesignCardResults();
        ImGui.EndChild();
    }

    private void DrawDesignCardResults()
    {
        if (designs!.Count == 0)
        {
            ImGui.TextUnformatted("No applicable designs were found.");
            return;
        }

        var visibleDesigns = designs!
            .Where(design => design.Value.DisplayName.Contains(searchText, StringComparison.OrdinalIgnoreCase))
            .Where(design =>
                selectedTagFilters.Count == 0 ||
                (plugin.DesignTagStorage.TryGetTags(design.Key, out var tags) &&
                 TagUi.MatchesTagFilters(tags, selectedTagFilters)))
            .OrderBy(design => design.Value.DisplayName, StringComparer.OrdinalIgnoreCase)
            .ToList();
        if (visibleDesigns.Count == 0)
        {
            ImGui.TextUnformatted("No designs match the current filters.");
            return;
        }

        var spacing = ImGui.GetStyle().ItemSpacing;
        var availableWidth = ImGui.GetContentRegionAvail().X;
        var columnCount = Math.Max(1, (int)((availableWidth + spacing.X) / (CardWidth + spacing.X)));
        var cardWidth = Math.Max(1f, (availableWidth - spacing.X * (columnCount - 1)) / columnCount);

        for (var index = 0; index < visibleDesigns.Count; index++)
        {
            var design = visibleDesigns[index];
            DrawDesignCard(design.Key, design.Value.DisplayName, cardWidth);

            if ((index + 1) % columnCount != 0 && index + 1 < visibleDesigns.Count)
                ImGui.SameLine();
        }
    }

    private static bool HasGearOrAccessoryApplication(JObject designData)
    {
        var equipment = designData["Equipment"] as JObject;
        if (equipment?.Properties().Any(property =>
                property.Value is JObject slot &&
                slot["ItemId"] != null &&
                (slot["Apply"]?.Value<bool?>() == true ||
                 slot["ApplyStain"]?.Value<bool?>() == true ||
                 slot["ApplyCrest"]?.Value<bool?>() == true)) == true)
        {
            return true;
        }

        var bonusItems = designData["Bonus"] as JObject;
        return bonusItems?.Properties().Any(property =>
            property.Value is JObject slot &&
            slot["BonusId"] != null &&
            slot["Apply"]?.Value<bool?>() == true) == true;
    }

    private void DrawDesignCard(Guid designId, string name, float width)
    {
        var imageWidth = width - 8f;
        var imageHeight = imageWidth / CoverAspectRatio;
        var size = new Vector2(width, imageHeight + 40f);
        var position = ImGui.GetCursorScreenPos();
        var clicked = ImGui.InvisibleButton($"DesignCard##{designId}", size);
        var hovered = ImGui.IsItemHovered();
        if (hovered)
            ImGui.SetTooltip(name);

        var selected = selectedDesignId == designId;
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

        if (!DrawCoverImage(designId, imageMin, imageMax))
        {
            const string imagePlaceholder = "No image";
            var placeholderSize = ImGui.CalcTextSize(imagePlaceholder);
            drawList.AddText(
                imageMin + (imageMax - imageMin - placeholderSize) * 0.5f,
                ImGui.GetColorU32(ImGuiCol.TextDisabled),
                imagePlaceholder);
        }

        var textMin = new Vector2(position.X + 6f, imageMax.Y + 8f);
        var textMax = new Vector2(cardMax.X - 6f, cardMax.Y - 4f);
        ImGui.PushClipRect(textMin, textMax, true);
        drawList.AddText(textMin, ImGui.GetColorU32(ImGuiCol.Text), name);
        ImGui.PopClipRect();

        if (clicked)
        {
            selectedDesignId = designId;
        }
    }

    private void DrawDesignDetails()
    {
        ProcessCoverCapture();

        if (selectedDesignId == null || !designs!.TryGetValue(selectedDesignId.Value, out var design))
        {
            ImGui.TextUnformatted("Select a design to view its details.");
            return;
        }

        ImGui.TextUnformatted(design.DisplayName);
        if (ImGui.IsItemHovered())
        {
            ImGui.SetTooltip(
                $"Full Selector Path: {design.FullPath}\n" +
                $"Design ID: {selectedDesignId.Value}\n" +
                $"Shown in Quick Design Bar: {(design.ShownInQdb ? "Yes" : "No")}\n" +
                $"Display Color: 0x{design.DisplayColor:X8}");
        }

        DrawCoverPreview(selectedDesignId.Value);

        if (IconButton.Draw("ArmouryX.Data.OK.png", "##ApplyDesign", "Apply to self"))
            ApplyDesignToSelf(selectedDesignId.Value);

        ImGui.SameLine();
        if (IconButton.Draw("ArmouryX.Data.Pic.png", "##CaptureDesign", "Capture cover") && captureTask == null)
            BeginCoverCapture(selectedDesignId.Value);

        ImGui.SameLine();
        if (IconButton.Draw("ArmouryX.Data.Jump.png", "##OpenDesign", "Open in Glamourer"))
        {
            if (!plugin.Glamourer.IsAvailable)
            {
                ArmouryX.Log.Debug("Glamourer IPC is unavailable.");
            }
            else
            {
                plugin.Glamourer.OpenDesign(selectedDesignId.Value);
                ArmouryX.Log.Debug($"Opened design {design.DisplayName} in Glamourer.");
            }
        }

        var designId = selectedDesignId.Value;
        var tags = plugin.DesignTagStorage.TryGetTags(designId, out var assignedTags)
            ? assignedTags
            : [];
        TagUi.DrawEntityTags(
            plugin,
            $"Design:{designId}",
            tags,
            ref tagInput,
            name =>
            {
                var assignedTags = plugin.DesignTagStorage.GetOrAddTags(designId);
                if (!assignedTags.Contains(name, StringComparer.OrdinalIgnoreCase))
                    assignedTags.Add(name);
                plugin.SaveDesignTags();
            },
            name =>
            {
                tags.RemoveAll(tag => string.Equals(tag, name, StringComparison.OrdinalIgnoreCase));
                if (tags.Count == 0)
                    plugin.DesignTagStorage.RemoveIfEmpty(designId);
                plugin.SaveDesignTags();
            });

        if (captureTask != null)
        {
            ImGui.Spacing();
            ImGui.TextUnformatted("Capturing the current game view...");
        }

        ImGui.Separator();
    }

    private void ApplyDesignToSelf(Guid designId)
    {
        if (!plugin.Glamourer.IsAvailable)
        {
            ArmouryX.Log.Debug("Glamourer IPC is unavailable.");
            return;
        }

        var localPlayer = global::ArmouryX.ArmouryX.ClientState.LocalPlayer;
        if (localPlayer == null)
        {
            ArmouryX.Log.Debug("Your character is not currently available.");
            return;
        }

        var result = (GlamourerApiEc)plugin.Glamourer.ApplyDesign(designId, localPlayer.ObjectIndex);
        var status = result switch
        {
            GlamourerApiEc.Success => "Design applied to your character.",
            GlamourerApiEc.NothingDone => "No changes were made.",
            GlamourerApiEc.ActorNotFound => "Your character was not found by Glamourer.",
            GlamourerApiEc.DesignNotFound => "The selected design was not found.",
            GlamourerApiEc.InvalidKey => "Glamourer rejected the request because the state is locked.",
            _ => $"Failed to apply design: {result}"
        };
        ArmouryX.Log.Debug(status);
    }

    private void BeginCoverCapture(Guid designId)
    {
        if (captureTask != null)
            return;

        captureDesignId = designId;
        captureCancellation = new CancellationTokenSource();
        captureTask = CaptureCoverAsync(ImGui.GetMainViewport().ID, captureCancellation.Token);
    }

    private async Task<byte[]> CaptureCoverAsync(uint viewportId, CancellationToken cancellationToken)
        => await CoverCapture.CaptureAsync(viewportId, 405, 720, "ArmouryX design cover", cancellationToken)
            .ConfigureAwait(false);

    private void ProcessCoverCapture()
    {
        if (captureTask is not { IsCompleted: true } task)
            return;

        var designId = captureDesignId;
        captureTask = null;
        captureDesignId = null;
        captureCancellation?.Dispose();
        captureCancellation = null;

        if (task.IsCanceled)
        {
            ArmouryX.Log.Debug("Design cover capture was cancelled.");
            return;
        }

        if (task.IsFaulted)
        {
            ArmouryX.Log.Error($"Could not capture design cover: {task.Exception?.GetBaseException()}");
            return;
        }

        if (designId == null || !designs!.TryGetValue(designId.Value, out var design))
        {
            ArmouryX.Log.Debug("The selected design is no longer available for cover capture.");
            return;
        }

        try
        {
            var destinationPath = GetCoverPath(designId.Value, ".png");
            File.WriteAllBytes(destinationPath, task.Result);
            coverPathCache[designId.Value] = destinationPath;
            ArmouryX.Log.Debug($"Cover captured for {design.DisplayName}.");
        }
        catch (IOException exception)
        {
            ArmouryX.Log.Error($"Could not save captured cover: {exception}");
        }
        catch (UnauthorizedAccessException exception)
        {
            ArmouryX.Log.Error($"Could not save captured cover: {exception}");
        }
        catch (ArgumentException exception)
        {
            ArmouryX.Log.Error($"Could not save captured cover: {exception}");
        }
    }

    private string GetCoverPath(Guid designId, string extension)
    {
        var coverDirectory = Path.Combine(
            global::ArmouryX.ArmouryX.PluginInterface.ConfigDirectory.FullName,
            "Design-cover",
            designId.ToString("D"));
        Directory.CreateDirectory(coverDirectory);

        string destinationPath;
        do
        {
            var fileName = $"{DateTime.Now.ToString("yyMMddhhmmss", System.Globalization.CultureInfo.InvariantCulture)}{Random.Shared.Next(10000):D4}{extension.ToLowerInvariant()}";
            destinationPath = Path.Combine(coverDirectory, fileName);
        } while (File.Exists(destinationPath));

        return destinationPath;
    }

    private bool DrawCoverImage(Guid designId, Vector2 imageMin, Vector2 imageMax)
    {
        var coverPath = GetCoverPath(designId);
        if (coverPath == null || !File.Exists(coverPath))
            return false;

        var texture = global::ArmouryX.ArmouryX.TextureProvider.GetFromFileAbsolute(coverPath).GetWrapOrEmpty();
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

        ImGui.GetWindowDrawList().AddImageRounded(
            texture.Handle,
            imageMin,
            imageMax,
            uv0,
            uv1,
            0xFFFFFFFF,
            3f);
        return true;
    }

    private string? GetCoverPath(Guid designId)
    {
        if (coverPathCache.TryGetValue(designId, out var cachedPath))
        {
            if (cachedPath == null || File.Exists(cachedPath))
                return cachedPath;

            coverPathCache.Remove(designId);
        }

        var coverDirectory = Path.Combine(
            global::ArmouryX.ArmouryX.PluginInterface.ConfigDirectory.FullName,
            "Design-cover",
            designId.ToString("D"));
        var coverPath = Directory.Exists(coverDirectory)
            ? Directory.EnumerateFiles(coverDirectory)
                .Where(CoverCapture.IsImageFile)
                .OrderByDescending(File.GetLastWriteTimeUtc)
                .FirstOrDefault()
            : null;
        coverPathCache[designId] = coverPath;
        return coverPath;
    }

    private void DrawCoverPreview(Guid designId)
    {
        var availableWidth = ImGui.GetContentRegionAvail().X;
        var width = Math.Min(availableWidth, 405f);
        var size = new Vector2(width, width / CoverAspectRatio);
        ImGui.SetCursorPosX(ImGui.GetCursorPosX() + (availableWidth - width) * 0.5f);
        var imageMin = ImGui.GetCursorScreenPos();
        var imageMax = imageMin + size;
        var drawList = ImGui.GetWindowDrawList();

        drawList.AddRectFilled(imageMin, imageMax, ImGui.GetColorU32(ImGuiCol.FrameBg), 4f);
        if (!DrawCoverImage(designId, imageMin, imageMax))
        {
            const string placeholder = "No cover";
            var textSize = ImGui.CalcTextSize(placeholder);
            drawList.AddText(
                imageMin + (size - textSize) * 0.5f,
                ImGui.GetColorU32(ImGuiCol.TextDisabled),
                placeholder);
        }

        drawList.AddRect(imageMin, imageMax, ImGui.GetColorU32(ImGuiCol.Border), 4f);
        ImGui.Dummy(size);
        ImGui.Spacing();
    }
}
