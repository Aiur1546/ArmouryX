using Dalamud.Configuration;
using System;
using System.Collections.Generic;

namespace ArmouryX;

[Serializable]
public class Configuration : IPluginConfiguration
{
    public int Version { get; set; } = 0;

    public bool IsConfigWindowMovable { get; set; } = true;
    public bool SomePropertyToBeSavedAndWithADefault { get; set; } = true;
    public Dictionary<Guid, string> DesignCovers { get; set; } = new();
    public Dictionary<string, string> SimpleCovers { get; set; } = new(StringComparer.OrdinalIgnoreCase);
    public Dictionary<string, Dictionary<string, string>> SimpleCoversByEquipment { get; set; } = new(StringComparer.OrdinalIgnoreCase);

    // The below exists just to make saving less cumbersome
    public void Save()
    {
        global::ArmouryX.ArmouryX.PluginInterface.SavePluginConfig(this);
    }
}
