using System.IO;
using System.Numerics;
using System.Threading;
using System.Threading.Tasks;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface.ImGuiFileDialog;
using Dalamud.Interface.Textures;
using Dalamud.Interface.Textures.TextureWraps;
using Glamourer.Api.Enums;

namespace ArmouryX.Windows;

public sealed class DesignPage
{
    private readonly ArmouryX plugin;
    private readonly FileDialogManager fileDialogManager = new();
    private Dictionary<Guid, (string DisplayName, string FullPath, uint DisplayColor, bool ShownInQdb)>? designs;
    private string? loadError;
    private string? applyStatus;
    private string? coverStatus;
    private Guid? selectedDesignId;
    private Guid? captureDesignId;
    private CancellationTokenSource? captureCancellation;
    private Task<byte[]>? captureTask;

    private const float CardWidth = 144f;
    private const float CoverAspectRatio = 405f / 720f;

    public DesignPage(ArmouryX plugin)
    {
        this.plugin = plugin;
        global::ArmouryX.ArmouryX.PluginInterface.UiBuilder.Draw += fileDialogManager.Draw;
    }

    public void Dispose()
    {
        global::ArmouryX.ArmouryX.PluginInterface.UiBuilder.Draw -= fileDialogManager.Draw;
        captureCancellation?.Cancel();
        captureCancellation?.Dispose();
    }

    public void Load()
    {
        designs = null;
        loadError = null;
        applyStatus = null;
        coverStatus = null;
        selectedDesignId = null;

        if (!plugin.Glamourer.IsAvailable)
        {
            loadError = "Glamourer IPC is unavailable. Ensure Glamourer is installed and loaded.";
            return;
        }

        if (!plugin.Glamourer.TryGetDesignListExtended(out designs))
            loadError = "Glamourer design list IPC is unavailable.";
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

        if (ImGui.BeginChild("DesignCards", new Vector2(cardPaneWidth, 0), true))
            DrawDesignCards();

        ImGui.EndChild();
        ImGui.SameLine();

        if (ImGui.BeginChild("DesignDetails", Vector2.Zero, true))
            DrawDesignDetails();

        ImGui.EndChild();
    }

    private void DrawDesignCards()
    {
        var visibleDesigns = designs!
            .OrderBy(design => design.Value.DisplayName, StringComparer.OrdinalIgnoreCase)
            .ToList();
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

    private void DrawDesignCard(Guid designId, string name, float width)
    {
        var imageWidth = width - 8f;
        var imageHeight = imageWidth / CoverAspectRatio;
        var size = new Vector2(width, imageHeight + 40f);
        var position = ImGui.GetCursorScreenPos();
        var clicked = ImGui.InvisibleButton($"DesignCard##{designId}", size);
        var hovered = ImGui.IsItemHovered();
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
            applyStatus = null;
            coverStatus = null;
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
        DrawCoverPreview(selectedDesignId.Value);
        ImGui.Separator();

        ImGui.TextUnformatted("Full Selector Path");
        ImGui.TextWrapped(design.FullPath);
        ImGui.Spacing();

        ImGui.TextUnformatted("Design ID");
        ImGui.TextWrapped(selectedDesignId.Value.ToString());
        ImGui.Spacing();

        ImGui.TextUnformatted("Shown in Quick Design Bar");
        ImGui.TextUnformatted(design.ShownInQdb ? "Yes" : "No");
        ImGui.Spacing();

        ImGui.TextUnformatted("Display Color");
        ImGui.TextUnformatted($"0x{design.DisplayColor:X8}");
        ImGui.Spacing();

        if (ImGui.Button(plugin.Configuration.DesignCovers.ContainsKey(selectedDesignId.Value)
                ? "Change cover"
                : "Add cover"))
        {
            OpenCoverPicker(selectedDesignId.Value);
        }

        ImGui.SameLine();
        if (ImGui.Button("Capture cover") && captureTask == null)
            BeginCoverCapture(selectedDesignId.Value);

        ImGui.Spacing();
        if (ImGui.Button("Apply to self"))
            ApplyDesignToSelf(selectedDesignId.Value);

        if (captureTask != null)
        {
            ImGui.Spacing();
            ImGui.TextUnformatted("Capturing the current game view...");
        }

        if (coverStatus != null)
        {
            ImGui.Spacing();
            ImGui.TextWrapped(coverStatus);
        }

        if (applyStatus != null)
        {
            ImGui.Spacing();
            ImGui.TextWrapped(applyStatus);
        }
    }

    private void ApplyDesignToSelf(Guid designId)
    {
        if (!plugin.Glamourer.IsAvailable)
        {
            applyStatus = "Glamourer IPC is unavailable.";
            return;
        }

        var localPlayer = global::ArmouryX.ArmouryX.ClientState.LocalPlayer;
        if (localPlayer == null)
        {
            applyStatus = "Your character is not currently available.";
            return;
        }

        var result = (GlamourerApiEc)plugin.Glamourer.ApplyDesign(designId, localPlayer.ObjectIndex);
        applyStatus = result switch
        {
            GlamourerApiEc.Success => "Design applied to your character.",
            GlamourerApiEc.NothingDone => "No changes were made.",
            GlamourerApiEc.ActorNotFound => "Your character was not found by Glamourer.",
            GlamourerApiEc.DesignNotFound => "The selected design was not found.",
            GlamourerApiEc.InvalidKey => "Glamourer rejected the request because the state is locked.",
            _ => $"Failed to apply design: {result}"
        };
    }

    private void OpenCoverPicker(Guid designId)
    {
        fileDialogManager.OpenFileDialog(
            "Choose a design cover",
            "Image files{.png,.jpg,.jpeg}",
            (success, path) =>
            {
                if (!success || string.IsNullOrWhiteSpace(path))
                    return;

                SaveDesignCover(designId, path);
            });
    }

    private void SaveDesignCover(Guid designId, string sourcePath)
    {
        var extension = Path.GetExtension(sourcePath);
        if (!extension.Equals(".png", StringComparison.OrdinalIgnoreCase) &&
            !extension.Equals(".jpg", StringComparison.OrdinalIgnoreCase) &&
            !extension.Equals(".jpeg", StringComparison.OrdinalIgnoreCase))
        {
            applyStatus = "Choose a PNG or JPEG image.";
            return;
        }

        try
        {
            var destinationPath = GetCoverPath(designId, extension);
            File.Copy(sourcePath, destinationPath);
            SetCoverPath(designId, destinationPath);
            coverStatus = "Cover saved.";
        }
        catch (IOException exception)
        {
            coverStatus = $"Could not save cover: {exception.Message}";
        }
        catch (UnauthorizedAccessException exception)
        {
            coverStatus = $"Could not save cover: {exception.Message}";
        }
        catch (ArgumentException exception)
        {
            coverStatus = $"Could not save cover: {exception.Message}";
        }
    }

    private void BeginCoverCapture(Guid designId)
    {
        if (captureTask != null)
            return;

        captureDesignId = designId;
        captureCancellation = new CancellationTokenSource();
        coverStatus = null;
        captureTask = CaptureCoverAsync(ImGui.GetMainViewport().ID, captureCancellation.Token);
    }

    private async Task<byte[]> CaptureCoverAsync(uint viewportId, CancellationToken cancellationToken)
    {
        var pngEncoder = global::ArmouryX.ArmouryX.TextureReadbackProvider
            .GetSupportedImageEncoderInfos()
            .FirstOrDefault(encoder => encoder.MimeTypes.Any(mime => mime.Equals("image/png", StringComparison.OrdinalIgnoreCase)));
        if (pngEncoder == null)
            throw new InvalidOperationException("No PNG encoder is available.");

        var (uv0, uv1) = GetCenteredCaptureUvs();
        var viewportArgs = new ImGuiViewportTextureArgs
        {
            ViewportId = viewportId,
            AutoUpdate = false,
            TakeBeforeImGuiRender = true,
            KeepTransparency = false,
            Uv0 = uv0,
            Uv1 = uv1
        };

        using var frame = await global::ArmouryX.ArmouryX.TextureProvider
            .CreateFromImGuiViewportAsync(viewportArgs, "ArmouryX design cover", cancellationToken)
            .ConfigureAwait(false);

        using var resizedFrame = await global::ArmouryX.ArmouryX.TextureProvider
            .CreateFromExistingTextureAsync(
                frame,
                new TextureModificationArgs
                {
                    Uv0 = Vector2.Zero,
                    Uv1 = Vector2.One,
                    MakeOpaque = true,
                    NewWidth = 405,
                    NewHeight = 720
                },
                true,
                "ArmouryX resized design cover",
                cancellationToken)
            .ConfigureAwait(false);

        using var buffer = new MemoryStream();
        await global::ArmouryX.ArmouryX.TextureReadbackProvider
            .SaveToStreamAsync(resizedFrame, pngEncoder.ContainerGuid, buffer, null, true, true, cancellationToken)
            .ConfigureAwait(false);

        if (buffer.Length == 0)
            throw new InvalidDataException("The captured image is empty.");

        return buffer.ToArray();
    }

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
            coverStatus = "Cover capture was cancelled.";
            return;
        }

        if (task.IsFaulted)
        {
            coverStatus = $"Could not capture cover: {task.Exception?.GetBaseException().Message}";
            return;
        }

        if (designId == null || !designs!.TryGetValue(designId.Value, out var design))
        {
            coverStatus = "The selected design is no longer available.";
            return;
        }

        try
        {
            var destinationPath = GetCoverPath(designId.Value, ".png");
            File.WriteAllBytes(destinationPath, task.Result);
            SetCoverPath(designId.Value, destinationPath);
            coverStatus = $"Cover captured for {design.DisplayName}.";
        }
        catch (IOException exception)
        {
            coverStatus = $"Could not save captured cover: {exception.Message}";
        }
        catch (UnauthorizedAccessException exception)
        {
            coverStatus = $"Could not save captured cover: {exception.Message}";
        }
        catch (ArgumentException exception)
        {
            coverStatus = $"Could not save captured cover: {exception.Message}";
        }
    }

    private string GetCoverPath(Guid designId, string extension)
    {
        var coverDirectory = Path.Combine(
            global::ArmouryX.ArmouryX.PluginInterface.ConfigDirectory.FullName,
            "design-covers",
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

    private static (Vector2 Uv0, Vector2 Uv1) GetCenteredCaptureUvs()
    {
        var viewportSize = ImGui.GetMainViewport().Size * ImGui.GetIO().DisplayFramebufferScale;
        if (viewportSize.X <= 0f || viewportSize.Y <= 0f)
            throw new InvalidOperationException("The game viewport has no drawable area.");

        var scale = Math.Min(1f, Math.Min(viewportSize.X / 810f, viewportSize.Y / 1440f));
        var cropSize = new Vector2(810f, 1440f) * scale;
        var topLeft = (viewportSize - cropSize) * 0.5f;
        return (topLeft / viewportSize, (topLeft + cropSize) / viewportSize);
    }

    private void SetCoverPath(Guid designId, string path)
    {
        plugin.Configuration.DesignCovers[designId] = path;
        plugin.Configuration.Save();
    }

    private bool DrawCoverImage(Guid designId, Vector2 imageMin, Vector2 imageMax)
    {
        if (!plugin.Configuration.DesignCovers.TryGetValue(designId, out var coverPath) || !File.Exists(coverPath))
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
