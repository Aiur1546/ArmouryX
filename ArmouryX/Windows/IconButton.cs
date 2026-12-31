using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface.Textures;
using Dalamud.Interface.Textures.TextureWraps;

namespace ArmouryX.Windows;

internal static class IconButton
{
    private const float ButtonSize = 30f;
    private const float IconSize = 18f;
    internal const float TryOnButtonSize = 72f;
    private const float TryOnIconSize = 72f;

    public static bool Draw(string resourceName, string id, string tooltip)
    {
        var icon = global::ArmouryX.ArmouryX.TextureProvider
            .GetFromManifestResource(typeof(IconButton).Assembly, resourceName)
            .GetWrapOrEmpty();
        return Draw(icon, id, tooltip, ButtonSize, IconSize);
    }

    public static bool DrawGameIcon(uint iconId, string id, string tooltip)
    {
        var icon = global::ArmouryX.ArmouryX.TextureProvider
            .GetFromGameIcon(new GameIconLookup(iconId, false, false, null))
            .GetWrapOrEmpty();
        return Draw(icon, id, tooltip, TryOnButtonSize, TryOnIconSize);
    }

    public static void DrawIcon(string resourceName, Vector2 position, Vector2 size)
    {
        var icon = global::ArmouryX.ArmouryX.TextureProvider
            .GetFromManifestResource(typeof(IconButton).Assembly, resourceName)
            .GetWrapOrEmpty();
        ImGui.GetWindowDrawList().AddImage(
            icon.Handle,
            position,
            position + size,
            Vector2.Zero,
            Vector2.One,
            ImGui.GetColorU32(ImGuiCol.Text));
    }

    private static bool Draw(
        IDalamudTextureWrap icon,
        string id,
        string tooltip,
        float buttonSize,
        float iconSize)
    {
        var buttonPosition = ImGui.GetCursorScreenPos();
        var clicked = ImGui.Button(id, new Vector2(buttonSize));
        var iconPosition = buttonPosition + new Vector2((buttonSize - iconSize) * 0.5f);
        ImGui.GetWindowDrawList().AddImage(
            icon.Handle,
            iconPosition,
            iconPosition + new Vector2(iconSize),
            Vector2.Zero,
            Vector2.One,
            ImGui.GetColorU32(ImGuiCol.Text));

        if (ImGui.IsItemHovered())
            ImGui.SetTooltip(tooltip);

        return clicked;
    }
}
