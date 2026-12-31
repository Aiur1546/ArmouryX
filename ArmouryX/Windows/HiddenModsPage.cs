using ArmouryX.Data;
using Dalamud.Bindings.ImGui;
using ECommons.ExcelServices;

namespace ArmouryX.Windows;

public sealed class HiddenModsPage
{
    private readonly ArmouryX plugin;
    private readonly Action<EquipSlotCategoryEnum> refreshEquipmentPage;

    public HiddenModsPage(ArmouryX plugin, Action<EquipSlotCategoryEnum> refreshEquipmentPage)
    {
        this.plugin = plugin;
        this.refreshEquipmentPage = refreshEquipmentPage;
    }

    public void Draw()
    {
        var hiddenMods = plugin.Configuration.HiddenMods;
        if (hiddenMods.Count == 0)
        {
            ImGui.TextUnformatted("No hidden mod cards.");
            return;
        }

        if (!ImGui.BeginTable(
                "HiddenMods",
                3,
                ImGuiTableFlags.Borders | ImGuiTableFlags.RowBg | ImGuiTableFlags.SizingStretchProp))
            return;

        ImGui.TableSetupColumn("Mod");
        ImGui.TableSetupColumn("Equipment slot");
        ImGui.TableSetupColumn("Action");
        ImGui.TableHeadersRow();

        foreach (var hiddenMod in hiddenMods.ToList())
        {
            ImGui.TableNextRow();
            ImGui.TableNextColumn();
            ImGui.TextUnformatted(hiddenMod.ModName);
            ImGui.TableNextColumn();
            ImGui.TextUnformatted(hiddenMod.SlotName);
            ImGui.TableNextColumn();
            if (!ImGui.Button($"Restore##{hiddenMod.SlotId}:{hiddenMod.ModDirectory}"))
                continue;

            plugin.Configuration.HiddenMods.RemoveAll(hidden =>
                hidden.SlotId == hiddenMod.SlotId &&
                string.Equals(
                    hidden.ModDirectory,
                    hiddenMod.ModDirectory,
                    StringComparison.OrdinalIgnoreCase));
            plugin.Configuration.Save();
            refreshEquipmentPage(hiddenMod.SlotId);
        }

        ImGui.EndTable();
    }
}
