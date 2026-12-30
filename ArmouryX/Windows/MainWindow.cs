using System;
using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface.Utility;
using Dalamud.Interface.Utility.Raii;
using Dalamud.Interface.Windowing;

namespace ArmouryX.Windows;

public class MainWindow : Window, IDisposable
{
    private enum Page
    {
        Home,
        Design
    }

    private readonly ArmouryX plugin;
    private readonly DesignPage designPage;
    private bool sidebarCollapsed;
    private Page currentPage;

    public MainWindow(ArmouryX plugin)
        : base("ArmouryX", ImGuiWindowFlags.NoScrollbar | ImGuiWindowFlags.NoScrollWithMouse)
    {
        SizeConstraints = new WindowSizeConstraints
        {
            MinimumSize = new Vector2(375, 330),
            MaximumSize = new Vector2(float.MaxValue, float.MaxValue)
        };

        this.plugin = plugin;
        designPage = new DesignPage(plugin);
    }

    public void Dispose()
    {
        designPage.Dispose();
    }

    public override void Draw()
    {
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

                if (ImGui.Button(sidebarCollapsed ? "H" : "Home", new Vector2(-1, 0)))
                    currentPage = Page.Home;

                if (sidebarCollapsed && ImGui.IsItemHovered())
                    ImGui.SetTooltip("Home");

                if (ImGui.Button(sidebarCollapsed ? "D" : "Design", new Vector2(-1, 0)))
                {
                    currentPage = Page.Design;
                    designPage.Load();
                }

                if (sidebarCollapsed && ImGui.IsItemHovered())
                    ImGui.SetTooltip("Design");

                var settingsY = ImGui.GetWindowHeight() - ImGui.GetFrameHeight() - ImGui.GetStyle().WindowPadding.Y;
                ImGui.SetCursorPosY(settingsY);

                if (ImGui.Button(sidebarCollapsed ? "S" : "Settings", new Vector2(-1, 0)))
                    plugin.ToggleConfigUi();

                if (sidebarCollapsed && ImGui.IsItemHovered())
                    ImGui.SetTooltip("Settings");
            }
        }

        ImGui.SameLine(0, 0);
        using var workspace = ImRaii.Child("Workspace", Vector2.Zero, true);
        if (!workspace.Success)
            return;

        switch (currentPage)
        {
            case Page.Home:
                HomePage.Draw();
                break;
            case Page.Design:
                designPage.Draw();
                break;
        }
    }
}
