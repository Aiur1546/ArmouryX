using System;
using System.Collections.Generic;

namespace ArmouryX.Data;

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
