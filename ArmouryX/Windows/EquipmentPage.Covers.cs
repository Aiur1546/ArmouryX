using System.IO;
using System.Numerics;
using System.Threading;
using System.Threading.Tasks;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface.Textures.TextureWraps;

namespace ArmouryX.Windows;

public sealed partial class EquipmentPage
{
    private CaptureRequest? captureRequest;
    private CancellationTokenSource? captureCancellation;
    private Task<byte[]>? captureTask;

    public void Dispose()
    {
        captureCancellation?.Cancel();
        captureCancellation?.Dispose();
    }

    private void BeginCoverCapture(GearMod mod, string itemName)
    {
        captureRequest = new CaptureRequest(mod.Directory, mod.Name, itemName);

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
            ArmouryX.Log.Debug("Cover capture was canceled.");
            return;
        }

        if (task.IsFaulted)
        {
            ArmouryX.Log.Error($"Could not capture screenshot: {task.Exception?.GetBaseException()}");
            return;
        }

        if (request == null)
        {
            ArmouryX.Log.Error("The equipment screenshot request is missing.");
            return;
        }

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
                var fileName = $"{DateTime.Now.ToString("yyMMddHHmmss", System.Globalization.CultureInfo.InvariantCulture)}{Random.Shared.Next(10000):D4}.png";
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
            ArmouryX.Log.Information($"Screenshot saved as the mod card cover: {destinationPath}");
        }
        catch (IOException exception)
        {
            ArmouryX.Log.Error($"Could not save screenshot: {exception}");
        }
        catch (UnauthorizedAccessException exception)
        {
            ArmouryX.Log.Error($"Could not save screenshot: {exception}");
        }
        catch (ArgumentException exception)
        {
            ArmouryX.Log.Error($"Could not save screenshot: {exception}");
        }
    }

    private static string SanitizeDirectoryName(string name)
    {
        var invalidCharacters = Path.GetInvalidFileNameChars();
        var safeName = string.Concat(name.Select(character =>
            invalidCharacters.Contains(character) ? '_' : character)).Trim().TrimEnd('.');
        if (safeName.Length == 0 || safeName is "." or "..")
            throw new ArgumentException("The mod or equipment name cannot be used as a folder name.", nameof(name));

        // Windows reserves these device names even when an extension is appended.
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

        // Older configurations stored one cover per mod; reuse it only when its folder identifies a slot.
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

    private sealed record CaptureRequest(string ModDirectory, string ModName, string ItemName);
}
