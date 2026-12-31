using ECommons.ExcelServices;
using Lumina.Excel.Sheets;

namespace ArmouryX.Data;

public sealed record Gear(EquipSlotCategoryEnum SlotId, string Name, uint Icon, uint ItemId)
{
    public static EquipSlotCategoryEnum SlotOf(uint category)
    {
        return category switch
        {
            // These Lumina category IDs map to the shared Body slot in ArmouryX.
            15 or 16 or 19 or 20 or 21 or 22 or 23 => EquipSlotCategoryEnum.Body,
            18 => EquipSlotCategoryEnum.Legs,
            _ => Enum.Parse<EquipSlotCategoryEnum>(category.ToString())
        };
    }
}