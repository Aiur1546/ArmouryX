using System;
using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface.Utility;
using Dalamud.Interface.Utility.Raii;
using Dalamud.Interface.Windowing;
using ECommons.ExcelServices;

namespace ArmouryX.Windows;

public class MainWindow : Window, IDisposable
{
    private enum Page
    {
        Home,
        Head,
        Body,
        Hands,
        Legs,
        Feet,
        Ears,
        Neck,
        Wrists,
        Fingers,
        Design
    }

    private static readonly (Page Page, string Label, EquipSlotCategoryEnum Slot)[] EquipmentPageDefinitions =
    [
        (Page.Head, "Head", EquipSlotCategoryEnum.Head),
        (Page.Body, "Body", EquipSlotCategoryEnum.Body),
        (Page.Hands, "Hands", EquipSlotCategoryEnum.Gloves),
        (Page.Legs, "Legs", EquipSlotCategoryEnum.Legs),
        (Page.Feet, "Feet", EquipSlotCategoryEnum.Feet),
        (Page.Ears, "Ears", EquipSlotCategoryEnum.Ears),
        (Page.Neck, "Neck", EquipSlotCategoryEnum.Neck),
        (Page.Wrists, "Wrists", EquipSlotCategoryEnum.Wrists),
        (Page.Fingers, "Fingers", EquipSlotCategoryEnum.Ring)
    ];

    private readonly ArmouryX plugin;
    private readonly HomePage homePage;
    private readonly DesignPage designPage;
    private readonly Dictionary<Page, EquipmentPage> equipmentPages;
    private bool sidebarCollapsed;
    private Page currentPage;

    public MainWindow(ArmouryX plugin)
        : base("ArmouryX", ImGuiWindowFlags.NoScrollbar | ImGuiWindowFlags.NoScrollWithMouse)
    {
        this.plugin = plugin;
        SizeConstraints = new WindowSizeConstraints
        {
            MinimumSize = new Vector2(375, 330),
            MaximumSize = new Vector2(float.MaxValue, float.MaxValue)
        };

        homePage = new HomePage(plugin);
        designPage = new DesignPage(plugin);
        equipmentPages = EquipmentPageDefinitions.ToDictionary(
            definition => definition.Page,
            definition => new EquipmentPage(plugin, definition.Label, definition.Slot));
    }

    public override void PreDraw()
    {
        if (plugin.Configuration.IsConfigWindowMovable)
            Flags &= ~ImGuiWindowFlags.NoMove;
        else
            Flags |= ImGuiWindowFlags.NoMove;
    }

    public void Dispose()
    {
        designPage.Dispose();
        foreach (var equipmentPage in equipmentPages.Values)
            equipmentPage.Dispose();
    }

    public override void Draw()
    {
        homePage.RefreshPluginAvailability();
        var canNavigateToOtherPages = homePage.CanNavigateToOtherPages;
        if (!canNavigateToOtherPages)
            currentPage = Page.Home;

        var scale = ImGuiHelpers.GlobalScale;
        var sidebarWidth = (sidebarCollapsed ? 40f : 150f) * scale;

        using (var sidebar = ImRaii.Child("Sidebar", new Vector2(sidebarWidth, 0), true))
        {
            if (sidebar.Success)
            {
                if (ImGui.Button(sidebarCollapsed ? ">" : "<", new Vector2(-1, 0)))
                    sidebarCollapsed = !sidebarCollapsed;

                if (ImGui.IsItemHovered())
                    ImGui.SetTooltip(sidebarCollapsed ? "Expand sidebar" : "Collapse sidebar");

                DrawSidebarButton(Page.Home, "Home", "H");
                ImGui.BeginDisabled(!canNavigateToOtherPages);
                if (DrawSidebarButton(Page.Design, "Design", "D"))
                    designPage.Load();

                foreach (var definition in EquipmentPageDefinitions)
                {
                    if (DrawSidebarButton(definition.Page, definition.Label, definition.Label[..1]))
                        equipmentPages[definition.Page].Load();
                }
                ImGui.EndDisabled();
            }
        }

        ImGui.SameLine(0, 0);
        using var workspace = ImRaii.Child("Workspace", Vector2.Zero, true);
        if (!workspace.Success)
            return;

        switch (currentPage)
        {
            case Page.Home:
                homePage.Draw();
                break;
            case Page.Design:
                designPage.Draw();
                break;
            default:
                if (equipmentPages.TryGetValue(currentPage, out var equipmentPage))
                    equipmentPage.Draw();
                break;
        }
    }

    private bool DrawSidebarButton(Page page, string label, string collapsedLabel)
    {
        var buttonLabel = sidebarCollapsed ? $"{collapsedLabel}##{page}" : $"{label}##{page}";
        var clicked = ImGui.Button(buttonLabel, new Vector2(-1, 0));
        if (sidebarCollapsed && ImGui.IsItemHovered())
            ImGui.SetTooltip(label);

        if (clicked)
            currentPage = page;

        return clicked;
    }
}
