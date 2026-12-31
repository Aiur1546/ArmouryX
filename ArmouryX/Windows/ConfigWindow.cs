using System;
using System.IO;
using System.Linq;
using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface.Windowing;

namespace ArmouryX.Windows;

public class ConfigWindow : Window, IDisposable
{
    private readonly Configuration configuration;
    private string? designCoverStatus;
    private string? modCoverStatus;

    // We give this window a constant ID using ###.
    // This allows for labels to be dynamic, like "{FPS Counter}fps###XYZ counter window",
    // and the window ID will always be "###XYZ counter window" for ImGui
    public ConfigWindow(ArmouryX plugin) : base("ArmouryX Settings###ArmouryXSettings")
    {
        Flags = ImGuiWindowFlags.NoResize | ImGuiWindowFlags.NoCollapse;

        Size = new Vector2(480, 540);
        SizeCondition = ImGuiCond.Always;

        configuration = plugin.Configuration;
    }

    public void Dispose() { }

    public override void PreDraw()
    {
        // Flags must be added or removed before Draw() is being called, or they won't apply
        if (configuration.IsConfigWindowMovable)
        {
            Flags &= ~ImGuiWindowFlags.NoMove;
        }
        else
        {
            Flags |= ImGuiWindowFlags.NoMove;
        }
    }

    public override void Draw()
    {
        DrawPluginVersion("Penumbra");
        DrawPluginVersion("Glamourer");
        ImGui.Separator();

        var readTemporarySettings = configuration.ReadTemporaryModSettings;
        if (ImGui.Checkbox("Read temporary mod settings", ref readTemporarySettings))
        {
            configuration.ReadTemporaryModSettings = readTemporarySettings;
            configuration.Save();
        }

        var movable = configuration.IsConfigWindowMovable;
        if (ImGui.Checkbox("Movable Config Window", ref movable))
        {
            configuration.IsConfigWindowMovable = movable;
            configuration.Save();
        }

        ImGui.Separator();
        DrawCoverManagement(
            "Design covers",
            GetCoverDirectory("design-covers"),
            CleanDesignCovers,
            ClearDesignCovers,
            ref designCoverStatus);

        ImGui.Separator();
        DrawCoverManagement(
            "Mod covers",
            GetCoverDirectory("Simple-covers"),
            CleanModCovers,
            ClearModCovers,
            ref modCoverStatus);
    }

    private void DrawCoverManagement(
        string title,
        string directory,
        Action clean,
        Action clear,
        ref string? status)
    {
        ImGui.TextUnformatted(title);
        try
        {
            ImGui.TextUnformatted($"Storage used: {FormatBytes(GetDirectorySize(directory))}");
        }
        catch (IOException exception)
        {
            status = $"Could not read cover storage: {exception.Message}";
        }
        catch (UnauthorizedAccessException exception)
        {
            status = $"Could not read cover storage: {exception.Message}";
        }

        if (ImGui.Button($"Clean##{title}"))
            RunCoverAction(clean, "clean", ref status);

        ImGui.SameLine();
        if (ImGui.Button($"Clear##{title}"))
            RunCoverAction(clear, "clear", ref status);

        if (status != null)
            ImGui.TextWrapped(status);
    }

    private static string GetCoverDirectory(string directory)
        => Path.Combine(
            global::ArmouryX.ArmouryX.PluginInterface.ConfigDirectory.FullName,
            directory);

    private static long GetDirectorySize(string directory)
    {
        if (!Directory.Exists(directory))
            return 0;

        return EnumerateCoverFiles(directory).Sum(path => new FileInfo(path).Length);
    }

    private static string FormatBytes(long bytes)
    {
        string[] units = ["B", "KB", "MB", "GB", "TB"];
        var size = (double)bytes;
        var unit = 0;
        while (size >= 1024 && unit < units.Length - 1)
        {
            size /= 1024;
            unit++;
        }

        return $"{size:0.##} {units[unit]}";
    }

    private void CleanDesignCovers()
    {
        var directory = GetCoverDirectory("design-covers");
        var retainedCovers = CleanLatestPerDirectory(directory);

        foreach (var (designId, path) in configuration.DesignCovers.ToList())
        {
            if (!IsWithinDirectory(path, directory))
                continue;

            var coverDirectory = Path.GetDirectoryName(Path.GetFullPath(path))!;
            if (retainedCovers.TryGetValue(coverDirectory, out var retainedPath))
                configuration.DesignCovers[designId] = retainedPath;
            else
                configuration.DesignCovers.Remove(designId);
        }

        configuration.Save();
        designCoverStatus = "Design covers cleaned (latest cover kept per design).";
    }

    private void ClearDesignCovers()
    {
        DeleteCoverFiles(GetCoverDirectory("design-covers"));
        configuration.DesignCovers.Clear();
        configuration.Save();
        designCoverStatus = "All design covers cleared.";
    }

    private void CleanModCovers()
    {
        var directory = GetCoverDirectory("Simple-covers");
        var retainedCovers = CleanLatestPerDirectory(directory, true);

        UpdateCoverPaths(configuration.SimpleCovers, directory, retainedCovers, true);
        foreach (var (modDirectory, equipmentCovers) in configuration.SimpleCoversByEquipment.ToList())
        {
            UpdateCoverPaths(equipmentCovers, directory, retainedCovers, true);
            if (equipmentCovers.Count == 0)
                configuration.SimpleCoversByEquipment.Remove(modDirectory);
        }

        configuration.Save();
        modCoverStatus = "Mod covers cleaned (latest cover kept per mod).";
    }

    private void ClearModCovers()
    {
        DeleteCoverFiles(GetCoverDirectory("Simple-covers"));
        configuration.SimpleCovers.Clear();
        configuration.SimpleCoversByEquipment.Clear();
        configuration.Save();
        modCoverStatus = "All mod covers cleared.";
    }

    private static Dictionary<string, string> CleanLatestPerDirectory(string directory, bool groupByMod = false)
    {
        var retainedCovers = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        if (!Directory.Exists(directory))
            return retainedCovers;

        foreach (var group in EnumerateCoverFiles(directory).GroupBy(
                     path => GetCoverGroupDirectory(path, directory, groupByMod),
                     StringComparer.OrdinalIgnoreCase))
        {
            var orderedFiles = group
                .OrderByDescending(File.GetLastWriteTimeUtc)
                .ThenBy(path => path, StringComparer.OrdinalIgnoreCase)
                .ToList();
            var latest = orderedFiles[0];
            retainedCovers.Add(group.Key, latest);

            foreach (var oldCover in orderedFiles.Skip(1))
                File.Delete(oldCover);
        }

        return retainedCovers;
    }

    private static void UpdateCoverPaths(
        System.Collections.Generic.Dictionary<string, string> coverPaths,
        string rootDirectory,
        System.Collections.Generic.Dictionary<string, string> retainedCovers,
        bool groupByMod = false)
    {
        foreach (var (key, path) in coverPaths.ToList())
        {
            if (!IsWithinDirectory(path, rootDirectory))
                continue;

            var coverDirectory = GetCoverGroupDirectory(path, rootDirectory, groupByMod);
            if (retainedCovers.TryGetValue(coverDirectory, out var retainedPath))
                coverPaths[key] = retainedPath;
            else
                coverPaths.Remove(key);
        }
    }

    private static void DeleteCoverFiles(string directory)
    {
        if (!Directory.Exists(directory))
            return;

        foreach (var path in EnumerateCoverFiles(directory))
            File.Delete(path);
    }

    private static string[] EnumerateCoverFiles(string directory)
        => Directory.EnumerateFiles(
            directory,
            "*",
            new EnumerationOptions
            {
                RecurseSubdirectories = true,
                AttributesToSkip = FileAttributes.ReparsePoint
            }).ToArray();

    private static string GetCoverGroupDirectory(string path, string rootDirectory, bool groupByMod)
    {
        var fullPath = Path.GetFullPath(path);
        if (!groupByMod)
            return Path.GetDirectoryName(fullPath)!;

        var relativePath = Path.GetRelativePath(rootDirectory, fullPath);
        var modDirectory = relativePath.Split(
            [Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar],
            StringSplitOptions.RemoveEmptyEntries)[0];
        return Path.Combine(Path.GetFullPath(rootDirectory), modDirectory);
    }

    private static bool IsWithinDirectory(string path, string directory)
    {
        var fullPath = Path.GetFullPath(path);
        var fullDirectory = Path.GetFullPath(directory)
            .TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar)
            + Path.DirectorySeparatorChar;
        return fullPath.StartsWith(fullDirectory, StringComparison.OrdinalIgnoreCase);
    }

    private static void RunCoverAction(Action action, string actionName, ref string? status)
    {
        try
        {
            action();
        }
        catch (IOException exception)
        {
            status = $"Could not {actionName} covers: {exception.Message}";
        }
        catch (UnauthorizedAccessException exception)
        {
            status = $"Could not {actionName} covers: {exception.Message}";
        }
    }

    private static void DrawPluginVersion(string internalName)
    {
        ImGui.AlignTextToFramePadding();
        ImGui.Text($"{internalName} version:");
        ImGui.SameLine(140 * Dalamud.Interface.Utility.ImGuiHelpers.GlobalScale);

        var installedPlugin = global::ArmouryX.ArmouryX.PluginInterface.InstalledPlugins
            .FirstOrDefault(plugin => string.Equals(plugin.InternalName, internalName, StringComparison.OrdinalIgnoreCase));
        ImGui.Text(installedPlugin?.Version.ToString() ?? "Not installed");
    }
}
