using System;
using System.Collections.Generic;
using ArmouryX.Data;
using Dalamud.Configuration;

namespace ArmouryX;

[Serializable]
public class Configuration : IPluginConfiguration
{
    public int Version { get; set; } = 0;

    public bool IsConfigWindowMovable { get; set; } = true;
    public bool ReadTemporaryModSettings { get; set; }
    public Dictionary<string, TryOnModInfo> TryOnMods { get; set; } = new(StringComparer.OrdinalIgnoreCase);
    public List<string> DesignGroupWhitelist { get; set; } = [];
    public List<HiddenModInfo> HiddenMods { get; set; } = [];
    public List<TagInfo> Tags { get; set; } = [];
    public Dictionary<Guid, List<string>> DesignTags { get; set; } = new();
    public Dictionary<string, List<string>> ModTags { get; set; } = new(StringComparer.OrdinalIgnoreCase);

    // The below exists just to make saving less cumbersome
    public void Save()
    {
        global::ArmouryX.ArmouryX.PluginInterface.SavePluginConfig(this);
    }
}
