using System.IO;
using System.Numerics;
using System.Threading;
using System.Threading.Tasks;
using Dalamud.Interface.Textures;

namespace ArmouryX.Windows;

internal static class CoverCapture
{
    public static bool IsImageFile(string path)
        => Path.GetExtension(path).ToLowerInvariant() is ".png" or ".jpg" or ".jpeg" or ".bmp" or ".webp";

    public static async Task<byte[]> CaptureAsync(
        uint viewportId,
        int width,
        int height,
        string textureName,
        CancellationToken cancellationToken)
    {
        var pngEncoder = global::ArmouryX.ArmouryX.TextureReadbackProvider
            .GetSupportedImageEncoderInfos()
            .FirstOrDefault(encoder => encoder.MimeTypes.Any(mime => mime.Equals("image/png", StringComparison.OrdinalIgnoreCase)));
        if (pngEncoder == null)
            throw new InvalidOperationException("No PNG encoder is available.");

        var viewportSize = ImGui.GetMainViewport().Size * ImGui.GetIO().DisplayFramebufferScale;
        if (viewportSize.X <= 0f || viewportSize.Y <= 0f)
            throw new InvalidOperationException("The game viewport has no drawable area.");

        var cropSize = new Vector2(width * 2f, height * 2f);
        var scale = Math.Min(1f, Math.Min(viewportSize.X / cropSize.X, viewportSize.Y / cropSize.Y));
        cropSize *= scale;
        var topLeft = (viewportSize - cropSize) * 0.5f;
        var uv0 = topLeft / viewportSize;
        var uv1 = (topLeft + cropSize) / viewportSize;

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
            .CreateFromImGuiViewportAsync(viewportArgs, textureName, cancellationToken)
            .ConfigureAwait(false);

        using var resizedFrame = await global::ArmouryX.ArmouryX.TextureProvider
            .CreateFromExistingTextureAsync(
                frame,
                new TextureModificationArgs
                {
                    Uv0 = Vector2.Zero,
                    Uv1 = Vector2.One,
                    MakeOpaque = true,
                    NewWidth = width,
                    NewHeight = height
                },
                true,
                $"ArmouryX resized {textureName}",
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
}
