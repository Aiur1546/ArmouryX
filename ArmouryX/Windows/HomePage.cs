using System;
using System.IO;
using System.Linq;
using ArmouryX.Data;
using Dalamud.Bindings.ImGui;

namespace ArmouryX.Windows;

public sealed class HomePage
{
    private readonly ArmouryX plugin;
    private readonly Configuration configuration;
    private bool penumbraAvailable;
    private bool glamourerAvailable;
    private bool? lastLoggedNavigationAvailability;
    private bool designGroupsLoaded;
    private List<string> designGroups = [];
    private string? designGroupLoadError;

    public HomePage(ArmouryX plugin)
    {
        this.plugin = plugin;
        configuration = plugin.Configuration;
    }

    public bool CanNavigateToOtherPages => penumbraAvailable && glamourerAvailable;

    public void RefreshPluginAvailability()
    {
        penumbraAvailable = plugin.Penumbra.IsAvailable;
        glamourerAvailable = plugin.Glamourer.IsAvailable;
        if (lastLoggedNavigationAvailability != CanNavigateToOtherPages)
        {
            ArmouryX.Log.Debug(CanNavigateToOtherPages
                ? "Penumbra and Glamourer IPC are available."
                : "Penumbra and Glamourer IPC are not both available; other pages remain locked.");
            lastLoggedNavigationAvailability = CanNavigateToOtherPages;
        }
    }

    public void Draw()
    {
        DrawPluginVersion("Penumbra", penumbraAvailable);
        DrawPluginVersion("Glamourer", glamourerAvailable);
        ImGui.Separator();

        var readTemporarySettings = configuration.ReadTemporaryModSettings;
        if (ImGui.Checkbox("Use temporary settings for mod changes", ref readTemporarySettings))
        {
            configuration.ReadTemporaryModSettings = readTemporarySettings;
            configuration.Save();
        }

        var movable = configuration.IsConfigWindowMovable;
        if (ImGui.Checkbox("Movable main window", ref movable))
        {
            configuration.IsConfigWindowMovable = movable;
            configuration.Save();
        }

        ImGui.Separator();
        DrawDesignGroupWhitelist();

        ImGui.Separator();
        DrawCoverManagement(
            "Design covers",
            GetCoverDirectory("Design-cover"),
            CleanDesignCovers,
            ClearDesignCovers);

        ImGui.Separator();
        DrawCoverManagement(
            "Mod covers",
            GetCoverDirectory("Simple-cover"),
            CleanModCovers,
            ClearModCovers);
    }

    private void DrawDesignGroupWhitelist()
    {
        if (!ImGui.CollapsingHeader("Design group whitelist"))
            return;

        ImGui.TextWrapped("Select groups to show in Design. Selecting a parent group includes its subgroups; an empty whitelist shows all designs.");

        if (!designGroupsLoaded)
            RefreshDesignGroups();

        if (ImGui.Button("Refresh design groups"))
            RefreshDesignGroups();

        if (designGroupLoadError != null)
        {
            ImGui.TextUnformatted(designGroupLoadError);
            return;
        }

        if (designGroups.Count == 0)
        {
            ImGui.TextUnformatted("No design groups found.");
            return;
        }

        foreach (var group in designGroups)
        {
            var isWhitelisted = configuration.DesignGroupWhitelist.Contains(
                group,
                StringComparer.OrdinalIgnoreCase);
            if (!ImGui.Checkbox($"{group}##DesignGroup:{group}", ref isWhitelisted))
                continue;

            if (isWhitelisted)
                configuration.DesignGroupWhitelist.Add(group);
            else
                configuration.DesignGroupWhitelist.RemoveAll(
                    entry => string.Equals(entry, group, StringComparison.OrdinalIgnoreCase));

            configuration.Save();
        }
    }

    private void RefreshDesignGroups()
    {
        designGroupsLoaded = true;
        designGroupLoadError = null;
        designGroups = [];

        if (!plugin.Glamourer.IsAvailable)
        {
            designGroupLoadError = "Glamourer IPC is unavailable.";
            return;
        }

        if (!plugin.Glamourer.TryGetDesignListExtended(out var designs) || designs == null)
        {
            designGroupLoadError = "Could not load design groups from Glamourer.";
            ArmouryX.Log.Debug(designGroupLoadError);
            return;
        }

        designGroups = designs.Values
            .SelectMany(design => DesignGroupPath.GetAncestors(design.FullPath))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .OrderBy(group => group, StringComparer.OrdinalIgnoreCase)
            .ToList();
    }

    private void DrawCoverManagement(
        string title,
        string directory,
        Action clean,
        Action clear)
    {
        ImGui.TextUnformatted(title);
        try
        {
            ImGui.TextUnformatted($"Storage used: {FormatBytes(GetDirectorySize(directory))}");
        }
        catch (IOException exception)
        {
            ArmouryX.Log.Error($"Could not read cover storage: {exception}");
        }
        catch (UnauthorizedAccessException exception)
        {
            ArmouryX.Log.Error($"Could not read cover storage: {exception}");
        }

        if (ImGui.Button($"Clean##{title}"))
            RunCoverAction(clean, "clean");

        ImGui.SameLine();
        if (ImGui.Button($"Clear##{title}"))
            RunCoverAction(clear, "clear");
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
        CleanLatestPerDirectory(GetCoverDirectory("Design-cover"));
        ArmouryX.Log.Debug("Design covers cleaned; retained the latest cover per design.");
    }

    private void ClearDesignCovers()
    {
        DeleteCoverFiles(GetCoverDirectory("Design-cover"));
        ArmouryX.Log.Debug("All design covers cleared.");
    }

    private void CleanModCovers()
    {
        CleanLatestPerDirectory(GetCoverDirectory("Simple-cover"));
        ArmouryX.Log.Debug("Mod covers cleaned; retained the latest cover per item.");
    }

    private void ClearModCovers()
    {
        DeleteCoverFiles(GetCoverDirectory("Simple-cover"));
        ArmouryX.Log.Debug("All mod covers cleared.");
    }

    private static void CleanLatestPerDirectory(string directory)
    {
        if (!Directory.Exists(directory))
            return;

        foreach (var group in EnumerateCoverFiles(directory).GroupBy(
                     path => Path.GetDirectoryName(Path.GetFullPath(path))!,
                     StringComparer.OrdinalIgnoreCase))
        {
            var orderedFiles = group
                .Where(CoverCapture.IsImageFile)
                .OrderByDescending(File.GetLastWriteTimeUtc)
                .ThenBy(path => path, StringComparer.OrdinalIgnoreCase)
                .ToList();
            foreach (var oldCover in orderedFiles.Skip(1))
                File.Delete(oldCover);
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

    private static void RunCoverAction(Action action, string actionName)
    {
        try
        {
            action();
        }
        catch (IOException exception)
        {
            ArmouryX.Log.Error($"Could not {actionName} covers: {exception}");
        }
        catch (UnauthorizedAccessException exception)
        {
            ArmouryX.Log.Error($"Could not {actionName} covers: {exception}");
        }
    }

    private static void DrawPluginVersion(string internalName, bool ipcAvailable)
    {
        ImGui.AlignTextToFramePadding();
        ImGui.Text($"{internalName} version:");
        ImGui.SameLine(140 * Dalamud.Interface.Utility.ImGuiHelpers.GlobalScale);

        var installedPlugin = global::ArmouryX.ArmouryX.PluginInterface.InstalledPlugins
            .FirstOrDefault(plugin => string.Equals(plugin.InternalName, internalName, StringComparison.OrdinalIgnoreCase));
        ImGui.Text(installedPlugin?.Version.ToString() ?? "Not installed");
        ImGui.SameLine();
        ImGui.Text(ipcAvailable ? "Connected" : "IPC unavailable");
    }
}
