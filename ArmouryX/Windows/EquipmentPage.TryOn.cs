using System.Collections.Generic;
using System.Linq;
using ArmouryX.Data;
using ECommons.ExcelServices;
using FFXIVClientStructs.FFXIV.Client.Game.Network;
using Glamourer.Api.Enums;
using Penumbra.Api.Enums;

namespace ArmouryX.Windows;

public sealed partial class EquipmentPage
{
    private void TryOnMod(GearMod mod, string itemName)
    {
        if (!plugin.Glamourer.IsAvailable)
        {
            ArmouryX.Log.Debug("Glamourer IPC is unavailable.");
            return;
        }

        if (!plugin.Penumbra.IsAvailable)
        {
            ArmouryX.Log.Debug("Penumbra IPC is unavailable.");
            return;
        }

        var localPlayer = global::ArmouryX.ArmouryX.ClientState.LocalPlayer;
        if (localPlayer == null)
        {
            ArmouryX.Log.Debug("Your character is not currently available.");
            return;
        }

        if (slotId is not { } category ||
            !plugin.Gears.TryGetValue(itemName, out var gear) ||
            gear.SlotId != category ||
            !TryGetApiEquipSlot(category, out var equipSlot))
        {
            ArmouryX.Log.Debug($"Could not determine the equipment slot for {itemName}.");
            return;
        }

        var (objectValid, _, collection) = plugin.Penumbra.GetCollectionForObject(localPlayer.ObjectIndex);
        if (!objectValid)
        {
            ArmouryX.Log.Debug("Penumbra could not determine the current collection.");
            return;
        }

        var tryOnKey = category.ToString();
        // Keep the previous try-on available for restoration until the replacement is fully applied.
        plugin.Configuration.TryOnMods.TryGetValue(tryOnKey, out var previousTryOn);
        if (previousTryOn != null)
        {
            var disableResult = SetTryOnModEnabled(localPlayer.ObjectIndex, previousTryOn, false);
            if (disableResult == PenumbraApiEc.ModMissing)
            {
                ArmouryX.Log.Warning(
                    $"The previous try-on mod {previousTryOn.ModName} is no longer available; removing its stale record.");
                plugin.Configuration.TryOnMods.Remove(tryOnKey);
                plugin.Configuration.Save();
                previousTryOn = null;
            }
            else if (disableResult is not (PenumbraApiEc.Success or PenumbraApiEc.NothingChanged))
            {
                ArmouryX.Log.Warning($"Could not disable the previous try-on mod: {disableResult}");
                return;
            }
        }

        ModSettingsState? settings = null;
        if (plugin.Configuration.ReadTemporaryModSettings)
        {
            LoadModSettings(mod);
            if (!modSettings.TryGetValue(mod.Directory, out settings) || settings.Error != null)
            {
                var restoreStatus = RestorePreviousTryOn(localPlayer.ObjectIndex, previousTryOn);
                ArmouryX.Log.Warning($"{settings?.Error ?? "Could not read the mod settings for a temporary try-on."}{restoreStatus}");
                return;
            }
        }

        // Save the effective settings so a temporary try-on can be reapplied later.
        var currentTryOn = new TryOnModInfo
        {
            CollectionId = collection.Id,
            ModDirectory = mod.Directory,
            ModName = mod.Name,
            ItemName = itemName,
            UsesTemporarySettings = settings != null,
            Priority = settings?.Priority ?? 0,
            Settings = settings?.Options.ToDictionary(
                pair => pair.Key,
                pair => new List<string>(pair.Value),
                StringComparer.OrdinalIgnoreCase) ?? new Dictionary<string, List<string>>(StringComparer.OrdinalIgnoreCase)
        };

        var enableResult = SetTryOnModEnabled(localPlayer.ObjectIndex, currentTryOn, true);
        if (enableResult is not (PenumbraApiEc.Success or PenumbraApiEc.NothingChanged))
        {
            var restoreStatus = RestorePreviousTryOn(localPlayer.ObjectIndex, previousTryOn);
            ArmouryX.Log.Warning($"Could not enable the mod in Penumbra: {enableResult}{restoreStatus}");
            return;
        }

        var itemApplied = plugin.Glamourer.TrySetItem(
            localPlayer.ObjectIndex,
            equipSlot,
            gear.ItemId,
            [0, 0],
            out var applyResult);
        if (!itemApplied || applyResult is not (GlamourerApiEc.Success or GlamourerApiEc.NothingDone))
        {
            var rollbackResult = SetTryOnModEnabled(localPlayer.ObjectIndex, currentTryOn, false);
            var rollbackStatus = rollbackResult is PenumbraApiEc.Success or PenumbraApiEc.NothingChanged
                ? string.Empty
                : $" Could not disable the new mod: {rollbackResult}.";
            var applyError = itemApplied
                ? $"Glamourer could not apply {itemName}: {applyResult}."
                : "Glamourer SetItem IPC is unavailable.";
            ArmouryX.Log.Warning($"{applyError}{rollbackStatus}{RestorePreviousTryOn(localPlayer.ObjectIndex, previousTryOn)}");
            return;
        }

        plugin.Configuration.TryOnMods[tryOnKey] = currentTryOn;
        plugin.Configuration.Save();
        LoadModSettings(mod);
        ArmouryX.Log.Debug($"Trying on {itemName} with {mod.Name}.");
    }

    private PenumbraApiEc SetTryOnModEnabled(int objectIndex, TryOnModInfo tryOn, bool enabled)
    {
        if (!tryOn.UsesTemporarySettings)
        {
            return plugin.Penumbra.SetModEnabled(
                tryOn.CollectionId,
                tryOn.ModDirectory,
                tryOn.ModName,
                enabled);
        }

        var settings = tryOn.Settings.ToDictionary(
            pair => pair.Key,
            pair => (IReadOnlyList<string>)pair.Value,
            StringComparer.OrdinalIgnoreCase);
        return plugin.Penumbra.SetTemporaryModSettingsPlayer(
            objectIndex,
            tryOn.ModDirectory,
            tryOn.ModName,
            enabled,
            tryOn.Priority,
            settings,
            "ArmouryX try-on");
    }

    private string RestorePreviousTryOn(int objectIndex, TryOnModInfo? previousTryOn)
    {
        if (previousTryOn == null)
            return string.Empty;

        var result = SetTryOnModEnabled(objectIndex, previousTryOn, true);
        return result is PenumbraApiEc.Success or PenumbraApiEc.NothingChanged
            ? " The previous try-on mod was restored."
            : $" Could not restore the previous try-on mod: {result}.";
    }

    private static bool TryGetApiEquipSlot(EquipSlotCategoryEnum category, out ApiEquipSlot slot)
    {
        slot = category switch
        {
            EquipSlotCategoryEnum.Head => ApiEquipSlot.Head,
            EquipSlotCategoryEnum.Body => ApiEquipSlot.Body,
            EquipSlotCategoryEnum.Gloves => ApiEquipSlot.Hands,
            EquipSlotCategoryEnum.Legs => ApiEquipSlot.Legs,
            EquipSlotCategoryEnum.Feet => ApiEquipSlot.Feet,
            EquipSlotCategoryEnum.Ears => ApiEquipSlot.Ears,
            EquipSlotCategoryEnum.Neck => ApiEquipSlot.Neck,
            EquipSlotCategoryEnum.Wrists => ApiEquipSlot.Wrists,
            EquipSlotCategoryEnum.Ring => ApiEquipSlot.RFinger,
            _ => ApiEquipSlot.Unknown
        };
        return slot != ApiEquipSlot.Unknown;
    }
}
