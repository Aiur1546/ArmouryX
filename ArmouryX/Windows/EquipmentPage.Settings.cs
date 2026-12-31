using Dalamud.Bindings.ImGui;
using Penumbra.Api.Enums;

namespace ArmouryX.Windows;

public sealed partial class EquipmentPage
{
    private void DrawModSettings(GearMod mod)
    {
        ImGui.TextUnformatted("Penumbra settings");
        if (!modSettings.TryGetValue(mod.Directory, out var settings) || settings.Error != null)
            return;

        var enabled = settings.Enabled;
        if (ImGui.Checkbox($"Enabled##{slotName}{mod.Directory}", ref enabled))
        {
            var result = plugin.Penumbra.SetModEnabled(
                settings.CollectionId,
                mod.Directory,
                mod.Name,
                enabled);
            if (result is PenumbraApiEc.Success or PenumbraApiEc.NothingChanged)
            {
                settings.Enabled = enabled;
                settings.Inherited = false;
                ArmouryX.Log.Debug($"Enabled state updated for {mod.Name}.");
            }
            else
                ArmouryX.Log.Debug($"Could not update enabled state for {mod.Name}: {result}");
        }

        var priority = settings.Priority;
        if (ImGui.InputInt(
                $"Priority##{slotName}{mod.Directory}",
                ref priority,
                1,
                10,
                flags: ImGuiInputTextFlags.CharsDecimal | ImGuiInputTextFlags.EnterReturnsTrue))
        {
            var result = plugin.Penumbra.SetModPriority(
                settings.CollectionId,
                mod.Directory,
                mod.Name,
                priority);
            if (result is PenumbraApiEc.Success or PenumbraApiEc.NothingChanged)
            {
                settings.Priority = priority;
                settings.Inherited = false;
                ArmouryX.Log.Debug($"Priority updated for {mod.Name}.");
            }
            else
                ArmouryX.Log.Debug($"Could not update priority for {mod.Name}: {result}");
        }

        var spacing = ImGui.GetStyle().ItemSpacing.X;
        var availableWidth = ImGui.GetContentRegionAvail().X;
        var buttonsPerRow = Math.Max(
            1,
            (int)((availableWidth + spacing) / (IconButton.TryOnButtonSize + spacing)));
        var buttonIndex = 0;
        foreach (var itemName in mod.SlotItems)
        {
            if (!plugin.Gears.TryGetValue(itemName, out var gear))
            {
                ArmouryX.Log.Error($"Could not find gear data for {itemName}.");
                continue;
            }

            if (buttonIndex > 0 && buttonIndex % buttonsPerRow != 0)
                ImGui.SameLine();

            if (IconButton.DrawGameIcon(
                    gear.Icon,
                    $"##TryOn{slotName}{mod.Directory}{itemName}",
                    itemName))
                TryOnMod(mod, itemName);

            buttonIndex++;
        }
    }

    private void LoadModSettings(GearMod mod)
    {
        loadedTemporarySettingsOption = plugin.Configuration.ReadTemporaryModSettings;

        var localPlayer = global::ArmouryX.ArmouryX.ClientState.LocalPlayer;
        if (localPlayer == null)
        {
            modSettings[mod.Directory] = new ModSettingsState("Local player is unavailable; mod settings could not be loaded.");
            return;
        }

        var (objectValid, _, effectiveCollection) =
            plugin.Penumbra.GetCollectionForObject(localPlayer.ObjectIndex);
        if (!objectValid)
        {
            modSettings[mod.Directory] = new ModSettingsState("Penumbra could not determine the current collection.");
            return;
        }

        if (!plugin.Penumbra.TryGetCurrentModSettingsWithTemp(
            effectiveCollection.Id,
            mod.Directory,
            mod.Name,
            plugin.Configuration.ReadTemporaryModSettings,
            out var result,
            out var settings))
        {
            modSettings[mod.Directory] = new ModSettingsState("Penumbra temporary mod settings IPC is unavailable.");
            return;
        }

        ArmouryX.Log.Information($"GetCurrentModSettings {mod.Name} in {effectiveCollection.Name}  result: {result}, settings: {settings}");
        if (result != PenumbraApiEc.Success || settings == null)
        {
            modSettings[mod.Directory] = new ModSettingsState(effectiveCollection.Id, false, 0, false, [], false);
            return;
        }

        modSettings[mod.Directory] = new ModSettingsState(
            effectiveCollection.Id,
            settings.Value.Enabled,
            settings.Value.Priority,
            settings.Value.Inherited,
            settings.Value.Settings ?? [],
            settings.Value.Temporary);
    }

    private sealed class ModSettingsState
    {
        public ModSettingsState(
            Guid collectionId,
            bool enabled,
            int priority,
            bool inherited,
            Dictionary<string, List<string>> options,
            bool temporary)
        {
            CollectionId = collectionId;
            Enabled = enabled;
            Priority = priority;
            Inherited = inherited;
            Options = options;
            Temporary = temporary;
        }

        public ModSettingsState(string error)
        {
            CollectionId = Guid.Empty;
            Error = error;
            Options = [];
            ArmouryX.Log.Debug(error);
        }

        public Guid CollectionId { get; }
        public bool Enabled { get; set; }
        public int Priority { get; set; }
        public bool Inherited { get; set; }
        public bool Temporary { get; }
        public string? Error { get; }

        public Dictionary<string, List<string>> Options { get; set; }
    }
}
