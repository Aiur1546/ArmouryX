using System;
using System.Numerics;
using ArmouryX.Data;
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
        Hair,
        Head,
        Body,
        Hands,
        Legs,
        Feet,
        Ears,
        Neck,
        Wrists,
        Fingers,
        Design,
        Tags,
        HiddenMods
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
    private readonly HairPage hairPage;
    private readonly DesignPage designPage;
    private readonly TagsPage tagsPage;
    private readonly HiddenModsPage hiddenModsPage;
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
        hairPage = new HairPage(plugin);
        designPage = new DesignPage(plugin);
        tagsPage = new TagsPage(plugin);
        equipmentPages = EquipmentPageDefinitions.ToDictionary(
            definition => definition.Page,
            definition => new EquipmentPage(plugin, definition.Label, definition.Slot));
        hiddenModsPage = new HiddenModsPage(plugin, RefreshEquipmentPage);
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
        hairPage.Dispose();
        designPage.Dispose();
        foreach (var equipmentPage in equipmentPages.Values)
            equipmentPage.Dispose();
    }

    public override void Draw()
    {
        homePage.RefreshPluginAvailability();
        var canNavigateToOtherPages = homePage.CanNavigateToOtherPages;
        if (!canNavigateToOtherPages && currentPage is not (Page.HiddenMods or Page.Tags))
            currentPage = Page.Home;

        var scale = ImGuiHelpers.GlobalScale;
        var sidebarWidth = (sidebarCollapsed ? 40f : 150f) * scale;

        using (var sidebar = ImRaii.Child("Sidebar", new Vector2(sidebarWidth, 0), true))
        {
            if (sidebar.Success)
            {
                var toggleSidebarClicked = ImGui.Button("##ToggleSidebar", new Vector2(-1, 0));
                var toggleSidebarHovered = ImGui.IsItemHovered();
                var toggleButtonMin = ImGui.GetItemRectMin();
                var toggleButtonMax = ImGui.GetItemRectMax();
                var toggleIconSize = new Vector2(20f * scale);
                var toggleIconPosition = new Vector2(
                    toggleButtonMin.X + ImGui.GetStyle().FramePadding.X,
                    toggleButtonMin.Y + (toggleButtonMax.Y - toggleButtonMin.Y - toggleIconSize.Y) * 0.5f);
                IconButton.DrawIcon("ArmouryX.Data.List.png", toggleIconPosition, toggleIconSize);

                if (toggleSidebarHovered)
                    ImGui.SetTooltip(sidebarCollapsed ? "Expand sidebar" : "Collapse sidebar");

                if (toggleSidebarClicked)
                    sidebarCollapsed = !sidebarCollapsed;

                var bottomButtonsHeight =
                    (ImGui.GetFrameHeightWithSpacing() * 2f) - ImGui.GetStyle().ItemSpacing.Y;
                using (var navigation = ImRaii.Child(
                           "SidebarNavigation",
                           new Vector2(0, -bottomButtonsHeight)))
                {
                    if (navigation.Success)
                    {
                        DrawSidebarButton(Page.Home, "Home", "H");
                        ImGui.BeginDisabled(!canNavigateToOtherPages);
                        if (DrawSidebarButton(
                                Page.Design,
                                "Design",
                                "D",
                                designPage.TotalCount,
                                "ArmouryX.Data.Info.png"))
                            designPage.Load();

                        if (DrawSidebarButton(Page.Hair, "Hair", "H", hairPage.TotalCount))
                            hairPage.Load();

                        foreach (var definition in EquipmentPageDefinitions)
                        {
                            var equipmentPage = equipmentPages[definition.Page];
                            if (DrawSidebarButton(
                                    definition.Page,
                                    definition.Label,
                                    definition.Label[..1],
                                    equipmentPage.TotalCount))
                                equipmentPage.Load();
                        }
                        ImGui.EndDisabled();
                    }
                }

                DrawSidebarButton(Page.Tags, "Tags", "T");
                DrawSidebarButton(
                    Page.HiddenMods,
                    "Hidden",
                    "V",
                    plugin.Configuration.HiddenMods.Count,
                    "ArmouryX.Data.Hide.png");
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
            case Page.Hair:
                hairPage.Draw();
                break;
            case Page.HiddenMods:
                hiddenModsPage.Draw();
                break;
            case Page.Tags:
                tagsPage.Draw();
                break;
            default:
                if (equipmentPages.TryGetValue(currentPage, out var equipmentPage))
                    equipmentPage.Draw();
                break;
        }
    }

    private bool DrawSidebarButton(
        Page page,
        string label,
        string collapsedLabel,
        int? totalCount = null,
        string? iconResource = null)
    {
        if (page == Page.Home || iconResource != null)
        {
            var iconButtonClicked = ImGui.Button($"##{page}", new Vector2(-1, 0));
            var iconButtonHovered = ImGui.IsItemHovered();
            var buttonMin = ImGui.GetItemRectMin();
            var buttonMax = ImGui.GetItemRectMax();
            var iconSize = 20f * ImGuiHelpers.GlobalScale;
            var iconPosition = sidebarCollapsed
                ? buttonMin + (buttonMax - buttonMin - new Vector2(iconSize)) * 0.5f
                : new Vector2(
                    buttonMin.X + ImGui.GetStyle().FramePadding.X,
                    buttonMin.Y + (buttonMax.Y - buttonMin.Y - iconSize) * 0.5f);
            IconButton.DrawIcon(
                iconResource ?? "ArmouryX.Data.Main.png",
                iconPosition,
                new Vector2(iconSize));

            if (!sidebarCollapsed)
            {
                var labelSize = ImGui.CalcTextSize(label);
                var textPosition = new Vector2(
                    iconPosition.X + iconSize + ImGui.GetStyle().ItemInnerSpacing.X,
                    buttonMin.Y + (buttonMax.Y - buttonMin.Y - labelSize.Y) * 0.5f);
                ImGui.GetWindowDrawList().AddText(
                    textPosition,
                    ImGui.GetColorU32(ImGuiCol.Text),
                    label);
            }

            if (sidebarCollapsed && iconButtonHovered)
                ImGui.SetTooltip(totalCount.HasValue ? $"{label}\nTotal:{totalCount.Value}" : label);

            if (!sidebarCollapsed && totalCount.HasValue)
                DrawSidebarCount(totalCount.Value, buttonMin, buttonMax);

            if (iconButtonClicked)
                currentPage = page;

            return iconButtonClicked;
        }

        var buttonLabel = sidebarCollapsed ? $"{collapsedLabel}##{page}" : $"{label}##{page}";
        ImGui.PushStyleVar(
            ImGuiStyleVar.ButtonTextAlign,
            new Vector2(sidebarCollapsed ? 0.5f : 0f, 0.5f));
        var clicked = ImGui.Button(buttonLabel, new Vector2(-1, 0));
        ImGui.PopStyleVar();
        var hovered = ImGui.IsItemHovered();
        if (sidebarCollapsed && hovered)
            ImGui.SetTooltip(totalCount.HasValue ? $"{label}\nTotal:{totalCount.Value}" : label);

        if (!sidebarCollapsed && totalCount.HasValue)
            DrawSidebarCount(totalCount.Value, ImGui.GetItemRectMin(), ImGui.GetItemRectMax());

        if (clicked)
            currentPage = page;

        return clicked;
    }

    private static void DrawSidebarCount(int totalCount, Vector2 buttonMin, Vector2 buttonMax)
    {
        var countLabel = $"{totalCount}";
        var textSize = ImGui.CalcTextSize(countLabel);
        var framePadding = ImGui.GetStyle().FramePadding;
        var textPosition = new Vector2(
            buttonMax.X - framePadding.X - textSize.X,
            buttonMin.Y + (buttonMax.Y - buttonMin.Y - textSize.Y) * 0.5f);
        ImGui.GetWindowDrawList().AddText(
            textPosition,
            ImGui.GetColorU32(ImGuiCol.Text),
            countLabel);
    }

    private void RefreshEquipmentPage(HiddenModInfo hiddenMod)
    {
        if (string.Equals(hiddenMod.SlotName, "Hair", StringComparison.OrdinalIgnoreCase))
        {
            hairPage.Load();
            return;
        }

        foreach (var definition in EquipmentPageDefinitions)
        {
            if (definition.Slot != hiddenMod.SlotId)
                continue;

            equipmentPages[definition.Page].Load();
            return;
        }

    }
}
