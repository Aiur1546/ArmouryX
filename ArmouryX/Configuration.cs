using Dalamud.Configuration;
using System;
using System.Collections.Generic;

namespace ArmouryX;

[Serializable]
public class Configuration : IPluginConfiguration
{
    public int Version { get; set; } = 0;

    public bool IsConfigWindowMovable { get; set; } = true;
    public bool ReadTemporaryModSettings { get; set; }
    public Dictionary<string, TryOnModInfo> TryOnMods { get; set; } = new(StringComparer.OrdinalIgnoreCase);
    public Dictionary<Guid, string> DesignCovers { get; set; } = new();
    public Dictionary<string, string> SimpleCovers { get; set; } = new(StringComparer.OrdinalIgnoreCase);
    public Dictionary<string, Dictionary<string, string>> SimpleCoversByEquipment { get; set; } = new(StringComparer.OrdinalIgnoreCase);

    // The below exists just to make saving less cumbersome
    public void Save()
    {
        global::ArmouryX.ArmouryX.PluginInterface.SavePluginConfig(this);
    }
}

[Serializable]
public sealed class TryOnModInfo
{
    public Guid CollectionId { get; set; }
    public string ModDirectory { get; set; } = string.Empty;
    public string ModName { get; set; } = string.Empty;
    public string ItemName { get; set; } = string.Empty;
    public bool UsesTemporarySettings { get; set; }
    public int Priority { get; set; }
    public Dictionary<string, List<string>> Settings { get; set; } = new(StringComparer.OrdinalIgnoreCase);
}
