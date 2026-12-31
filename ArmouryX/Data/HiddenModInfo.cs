using ECommons.ExcelServices;

namespace ArmouryX.Data;

[Serializable]
public sealed class HiddenModInfo
{
    public string ModDirectory { get; set; } = string.Empty;
    public string ModName { get; set; } = string.Empty;
    public EquipSlotCategoryEnum SlotId { get; set; }
    public string SlotName { get; set; } = string.Empty;
}
