using Dalamud.Bindings.ImGui;

namespace ArmouryX.Windows;

public sealed class DesignPage
{
    private readonly ArmouryX plugin;
    private Dictionary<Guid, (string DisplayName, string FullPath, uint DisplayColor, bool ShownInQdb)>? designs;
    private string? loadError;

    public DesignPage(ArmouryX plugin)
    {
        this.plugin = plugin;
    }

    public void Load()
    {
        designs = null;
        loadError = null;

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

        if (!ImGui.BeginTable("GlamourerDesigns", 2, ImGuiTableFlags.Borders | ImGuiTableFlags.RowBg | ImGuiTableFlags.SizingStretchProp))
            return;

        ImGui.TableSetupColumn("Name");
        ImGui.TableSetupColumn("Full Selector Path");
        ImGui.TableHeadersRow();

        foreach (var design in designs.Values.OrderBy(design => design.FullPath, StringComparer.OrdinalIgnoreCase))
        {
            ImGui.TableNextRow();
            ImGui.TableSetColumnIndex(0);
            ImGui.TextUnformatted(design.DisplayName);
            ImGui.TableSetColumnIndex(1);
            ImGui.TextWrapped(design.FullPath);
        }

        ImGui.EndTable();
    }
}
