using System.IO;
using Dalamud.Game.Command;
using Dalamud.IoC;
using Dalamud.Plugin;
using Dalamud.Interface.Windowing;
using Dalamud.Plugin.Services;
using ECommons;
using ECommons.EzIpcManager;
using Lumina.Excel.Sheets;
using ArmouryX.IPC;
using ArmouryX.Windows;
using ArmouryX.Data;
using ECommons.ExcelServices;

namespace ArmouryX;

public sealed class ArmouryX : IDalamudPlugin
{
    [PluginService] internal static IDalamudPluginInterface PluginInterface { get; private set; } = null!;
    [PluginService] internal static ITextureProvider TextureProvider { get; private set; } = null!;
    [PluginService] internal static ITextureReadbackProvider TextureReadbackProvider { get; private set; } = null!;
    [PluginService] internal static ICommandManager CommandManager { get; private set; } = null!;
    [PluginService] internal static IClientState ClientState { get; private set; } = null!;
    [PluginService] internal static IPlayerState PlayerState { get; private set; } = null!;
    [PluginService] internal static IDataManager DataManager { get; private set; } = null!;
    [PluginService] internal static IPluginLog Log { get; private set; } = null!;

    private const string CommandName = "/pax";

    public Configuration Configuration { get; init; }
    public TagStorage TagStorage { get; }
    public ModTagStorage ModTagStorage { get; }
    public DesignTagStorage DesignTagStorage { get; }
    public PenumbraIpc Penumbra { get; }
    public GlamourerIpc Glamourer { get; }
    public Dictionary<string, Gear> Gears { get; }

    public readonly WindowSystem WindowSystem = new("ArmouryX");
    private MainWindow MainWindow { get; init; }

    public ArmouryX()
    {
        ECommonsMain.Init(PluginInterface, this);
        
        Penumbra = new PenumbraIpc();
        Glamourer = new GlamourerIpc();
        Configuration = PluginInterface.GetPluginConfig() as Configuration ?? new Configuration();
        TagStorage = new TagStorage(
            Path.Combine(PluginInterface.ConfigDirectory.FullName, "Tags.json"));
        ModTagStorage = new ModTagStorage(
            Path.Combine(PluginInterface.ConfigDirectory.FullName, "ModTags.json"));
        DesignTagStorage = new DesignTagStorage(
            Path.Combine(PluginInterface.ConfigDirectory.FullName, "DesignTags.json"));

        MainWindow = new MainWindow(this);

        var itemSheet = DataManager.GetExcelSheet<Item>()
            ?? throw new InvalidOperationException("The Item Excel sheet is unavailable.");
        var gears = new Dictionary<string, Gear>();
        itemSheet
            .Where(item => item.Name.ToString().Trim()!="")
            .Where(item => item.EquipSlotCategory.RowId != 0)
            .Each(item => gears.Add(item.Name.ToString(), new Gear(Gear.SlotOf(item.EquipSlotCategory.RowId), item.Name.ToString(), item.Icon, item.RowId)));
        Gears = gears;

        WindowSystem.AddWindow(MainWindow);

        CommandManager.AddHandler(CommandName, new CommandInfo(OnCommand)
        {
            HelpMessage = "A useful message to display in /xlhelp"
        });

        // Tell the UI system that we want our windows to be drawn through the window system
        PluginInterface.UiBuilder.Draw += WindowSystem.Draw;

        // This adds a button to the plugin installer entry of this plugin which allows
        // toggling the display status of the configuration ui
        PluginInterface.UiBuilder.OpenConfigUi += ToggleConfigUi;

        // Adds another button doing the same but for the main ui of the plugin
        PluginInterface.UiBuilder.OpenMainUi += ToggleMainUi;

        // Add a simple message to the log with level set to information
        // Use /xllog to open the log window in-game
        // Example Output: 00:57:54.959 | INF | [ArmouryX] ===A cool log message from Sample Plugin===
        Log.Information($"===A cool log message from {PluginInterface.Manifest.Name}===");
    }

    public void Dispose()
    {
        // Unregister all actions to not leak anything during disposal of plugin
        PluginInterface.UiBuilder.Draw -= WindowSystem.Draw;
        PluginInterface.UiBuilder.OpenConfigUi -= ToggleConfigUi;
        PluginInterface.UiBuilder.OpenMainUi -= ToggleMainUi;
        
        WindowSystem.RemoveAllWindows();

        MainWindow.Dispose();

        CommandManager.RemoveHandler(CommandName);
        ECommonsMain.Dispose();
    }

    public void SaveTags() => TagStorage.Save();
    public void SaveDesignTags() => DesignTagStorage.Save();

    private void OnCommand(string command, string args)
    {
        // In response to the slash command, toggle the display status of our main ui
        MainWindow.Toggle();
    }
    
    public void ToggleConfigUi() => MainWindow.Toggle();
    public void ToggleMainUi() => MainWindow.Toggle();
}
