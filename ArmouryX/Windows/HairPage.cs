using System.IO;
using System.Numerics;
using System.Threading;
using System.Threading.Tasks;
using ArmouryX.Data;
using Dalamud.Bindings.ImGui;
using Lumina.Excel.Sheets;
using Penumbra.Api.Enums;

namespace ArmouryX.Windows;

public sealed class HairPage
{
    private const float CardWidth = 144f;
    private const float CoverAspectRatio = 2f / 3f;

    private readonly ArmouryX plugin;
    private readonly Dictionary<string, ModSettingsState> modSettings = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, string?> coverPathCache = new(StringComparer.OrdinalIgnoreCase);
    private readonly List<(uint RowId, string Name)> races = [];
    private int selectedRaceIndex;
    private byte selectedSex;
    private List<HairMod>? mods;
    private string? loadError;
    private string? selectedModDirectory;
    private string searchText = string.Empty;
    private string tagInput = string.Empty;
    private readonly HashSet<string> selectedTagFilters = new(StringComparer.OrdinalIgnoreCase);
    private bool? loadedTemporarySettingsOption;
    private CaptureRequest? captureRequest;
    private CancellationTokenSource? captureCancellation;
    private Task<byte[]>? captureTask;

    public HairPage(ArmouryX plugin)
    {
        this.plugin = plugin;
        InitializeCharacterOptions();
    }

    public int? TotalCount => mods?.Count;

    private void InitializeCharacterOptions()
    {
        races.Clear();
        var raceSheet = ArmouryX.DataManager.GetExcelSheet<Race>();
        if (raceSheet != null)
        {
            races.AddRange(raceSheet
                .Where(race => race.RowId != 0)
                .Select(race =>
                {
                    var name = race.Masculine.ToString();
                    return (race.RowId, string.IsNullOrWhiteSpace(name) ? race.Feminine.ToString() : name);
                })
                .Where(race => !string.IsNullOrWhiteSpace(race.Item2))
                .DistinctBy(race => race.Item2, StringComparer.OrdinalIgnoreCase)
                .OrderBy(race => race.Item2, StringComparer.OrdinalIgnoreCase));
        }

        var currentRaceId = Player.Race.RowId;
        selectedRaceIndex = races.FindIndex(race => race.RowId == currentRaceId);
        if (selectedRaceIndex < 0)
            selectedRaceIndex = 0;

        selectedSex = (byte)Player.Sex;
    }

    private void DrawCharacterOptions()
    {
        var sexLabel = selectedSex == 1 ? "Female" : "Male";
        if (ImGui.Button($"{sexLabel}##HairSex"))
            selectedSex = selectedSex == 1 ? (byte)0 : (byte)1;

        ImGui.SameLine();
        var raceNames = races.Select(race => race.Name).ToArray();
        if (raceNames.Length > 0)
        {
            ImGui.TextUnformatted("Race");
            ImGui.SameLine();
            ImGui.SetNextItemWidth(180f);
            ImGui.Combo("##HairRace", ref selectedRaceIndex, raceNames, raceNames.Length);
        }
    }

    private bool MatchesCharacterOptions(string hairItemName)
    {
        if (selectedRaceIndex >= 0 && selectedRaceIndex < races.Count)
        {
            var raceName = races[selectedRaceIndex].Name;
            if (ContainsKnownRace(hairItemName) &&
                !MatchesRace(hairItemName, raceName))
                return false;
        }

        if (hairItemName.Contains("Male", StringComparison.OrdinalIgnoreCase) &&
            !hairItemName.Contains("Female", StringComparison.OrdinalIgnoreCase))
        {
            return selectedSex == 0;
        }

        if (hairItemName.Contains("Female", StringComparison.OrdinalIgnoreCase))
            return selectedSex == 1;

        return true;
    }

    private static bool ContainsKnownRace(string name)
    {
        return KnownRaceAliases.Keys.Any(alias =>
            name.Contains(alias, StringComparison.OrdinalIgnoreCase));
    }

    private static bool MatchesRace(string name, string selectedRaceName)
    {
        if (!KnownRaceAliases.TryGetValue(
                selectedRaceName,
                out var aliases))
            return name.Contains(selectedRaceName, StringComparison.OrdinalIgnoreCase);

        return aliases.Any(alias =>
            name.Contains(alias, StringComparison.OrdinalIgnoreCase));
    }

    private static readonly IReadOnlyDictionary<string, string[]> KnownRaceAliases =
        new Dictionary<string, string[]>(StringComparer.OrdinalIgnoreCase)
        {
            ["Hyur"] = ["Hyur"],
            ["Elezen"] = ["Elezen"],
            ["Lalafell"] = ["Lalafell"],
            ["Miqo'te"] = ["Miqo'te", "Miqote", "MiqoTe"],
            ["Roegadyn"] = ["Roegadyn"],
            ["Au Ra"] = ["Au Ra", "Aura", "AuRa"],
            ["Hrothgar"] = ["Hrothgar"],
            ["Viera"] = ["Viera"]
        };

    public void Dispose()
    {
        captureCancellation?.Cancel();
        captureCancellation?.Dispose();
    }

    public void Load()
    {
        InitializeCharacterOptions();
        mods = null;
        loadError = null;
        selectedModDirectory = null;
        modSettings.Clear();
        coverPathCache.Clear();

        if (!plugin.Penumbra.IsAvailable)
        {
            loadError = "Penumbra IPC is unavailable. Ensure Penumbra is installed and loaded.";
            return;
        }

        var changedItemList = plugin.Penumbra.GetChangedItemAdapterList();
        var changedItems = changedItemList.ToDictionary(
            entry => entry.ModDirectory,
            entry => entry.ChangedItems,
            StringComparer.OrdinalIgnoreCase);
        var loadedMods = new List<HairMod>();

        using var modList = plugin.Penumbra.GetModListAdapterOld();
        for (var index = 0; index < modList.Count; index++)
        {
            using var mod = modList[index];
            if (plugin.Configuration.HiddenMods.Any(hidden =>
                    hidden.SlotName.Equals("Hair", StringComparison.OrdinalIgnoreCase) &&
                    string.Equals(hidden.ModDirectory, mod.Identifier, StringComparison.OrdinalIgnoreCase)))
                continue;

            if (!changedItems.TryGetValue(mod.Name, out var items))
                continue;

            var hairItems = items.Keys
                .Where(name => name.Contains("Hair", StringComparison.OrdinalIgnoreCase))
                .ToList();
            if (hairItems.Count == 0)
                continue;

            var imagePath = string.IsNullOrWhiteSpace(mod.Image)
                ? null
                : Path.IsPathRooted(mod.Image)
                    ? mod.Image
                    : Path.Combine(mod.ModPath.FullName, mod.Image);

            loadedMods.Add(new HairMod(
                mod.Identifier,
                mod.Name,
                mod.Author,
                mod.Description,
                mod.Version,
                mod.Website,
                mod.ModPath.FullName,
                imagePath,
                hairItems));
        }

        mods = loadedMods
            .OrderBy(mod => mod.Name, StringComparer.OrdinalIgnoreCase)
            .ToList();
    }

    public void Draw()
    {
        ProcessCoverCapture();

        if (loadError != null)
        {
            ImGui.TextUnformatted(loadError);
            return;
        }

        if (mods == null)
            return;

        DrawCharacterOptions();
        ImGui.Separator();

        var available = ImGui.GetContentRegionAvail();
        var cardPaneWidth = available.X * 0.64f;
        var paneHeight = Math.Max(1f, available.Y);

        if (ImGui.BeginChild("HairModCards", new Vector2(cardPaneWidth, paneHeight), true))
            DrawModCards();
        ImGui.EndChild();

        ImGui.SameLine();
        if (ImGui.BeginChild("HairModDetails", new Vector2(0, paneHeight), true))
            DrawModDetails();
        ImGui.EndChild();
    }

    private void DrawModCards()
    {
        ImGui.SetNextItemWidth(Math.Max(
            50f,
            ImGui.GetContentRegionAvail().X - 125f - ImGui.GetStyle().ItemSpacing.X));
        ImGui.InputTextWithHint("##HairModNameFilter", "Filter by name", ref searchText, 256);
        ImGui.SameLine();
        TagUi.DrawTagFilters(plugin, "Mod:Hair", selectedTagFilters);
        ImGui.Separator();

        if (ImGui.BeginChild("HairModCardResults", Vector2.Zero, false))
            DrawModCardResults();
        ImGui.EndChild();
    }

    private void DrawModCardResults()
    {
        if (mods!.Count == 0)
        {
            ImGui.TextUnformatted("No mods were found.");
            return;
        }

        var visibleMods = mods
            .Where(mod => mod.Name.Contains(searchText, StringComparison.OrdinalIgnoreCase))
            .Where(mod => mod.HairItems.Any(MatchesCharacterOptions))
            .Where(mod =>
                selectedTagFilters.Count == 0 ||
                (plugin.ModTagStorage.TryGetTags(mod.Directory, out var tags) &&
                 TagUi.MatchesTagFilters(tags, selectedTagFilters)))
            .ToList();
        if (visibleMods.Count == 0)
        {
            ImGui.TextUnformatted("No mods match the current filters.");
            return;
        }

        var spacing = ImGui.GetStyle().ItemSpacing;
        var availableWidth = ImGui.GetContentRegionAvail().X;
        var columnCount = Math.Max(1, (int)((availableWidth + spacing.X) / (CardWidth + spacing.X)));
        var cardWidth = Math.Max(1f, (availableWidth - spacing.X * (columnCount - 1)) / columnCount);

        for (var index = 0; index < visibleMods.Count; index++)
        {
            var mod = visibleMods[index];
            DrawModCard(mod, cardWidth);
            if ((index + 1) % columnCount != 0 && index + 1 < visibleMods.Count)
                ImGui.SameLine();
        }
    }

    private void DrawModCard(HairMod mod, float width)
    {
        var imageWidth = width - 8f;
        var imageHeight = imageWidth / CoverAspectRatio;
        var size = new Vector2(width, imageHeight + 40f);
        var position = ImGui.GetCursorScreenPos();
        var clicked = ImGui.InvisibleButton($"HairModCard##{mod.Directory}", size);
        var hovered = ImGui.IsItemHovered();
        if (hovered)
            ImGui.SetTooltip(mod.Name);

        var selected = selectedModDirectory == mod.Directory;
        var drawList = ImGui.GetWindowDrawList();
        var cardMax = position + size;
        var cardColor = selected
            ? ImGui.GetColorU32(ImGuiCol.HeaderActive)
            : hovered
                ? ImGui.GetColorU32(ImGuiCol.FrameBgHovered)
                : ImGui.GetColorU32(ImGuiCol.FrameBg);

        drawList.AddRectFilled(position, cardMax, cardColor, 4f);
        drawList.AddRect(position, cardMax, ImGui.GetColorU32(selected ? ImGuiCol.ButtonActive : ImGuiCol.Border), 4f);

        var imageMin = position + new Vector2(4f, 4f);
        var imageMax = imageMin + new Vector2(imageWidth, imageHeight);
        drawList.AddRectFilled(imageMin, imageMax, ImGui.GetColorU32(ImGuiCol.FrameBg), 3f);

        if (!DrawCoverImage(GetModCoverPath(mod), imageMin, imageMax))
        {
            const string placeholder = "No image";
            var textSize = ImGui.CalcTextSize(placeholder);
            drawList.AddText(
                imageMin + (imageMax - imageMin - textSize) * 0.5f,
                ImGui.GetColorU32(ImGuiCol.TextDisabled),
                placeholder);
        }

        var textMin = new Vector2(position.X + 6f, imageMax.Y + 8f);
        var textMax = new Vector2(cardMax.X - 6f, cardMax.Y - 4f);
        ImGui.PushClipRect(textMin, textMax, true);
        drawList.AddText(textMin, ImGui.GetColorU32(ImGuiCol.Text), mod.Name);
        ImGui.PopClipRect();

        if (clicked)
        {
            selectedModDirectory = mod.Directory;
            LoadModSettings(mod);
        }
    }

    private void DrawModDetails()
    {
        var mod = mods!.FirstOrDefault(item => item.Directory == selectedModDirectory);
        if (mod == null)
        {
            ImGui.TextUnformatted("Select a mod to view its details.");
            return;
        }

        if (loadedTemporarySettingsOption != plugin.Configuration.ReadTemporaryModSettings)
            LoadModSettings(mod);

        ImGui.TextUnformatted(mod.Name);
        if (ImGui.IsItemHovered())
        {
            var details = new (string Label, string Value)[]
            {
                ("Author", mod.Author),
                ("Version", mod.Version),
                ("Website", mod.Website),
                ("Mod directory", mod.Directory),
                ("Path", mod.Path),
                ("Description", mod.Description),
                ("Hair items", string.Join(", ", mod.HairItems))
            };
            ImGui.SetTooltip(string.Join(
                "\n",
                details
                    .Where(detail => !string.IsNullOrWhiteSpace(detail.Value))
                    .Select(detail => $"{detail.Label}: {detail.Value}")));
        }

        DrawCoverPreview(GetModCoverPath(mod));
        if (IconButton.Draw("ArmouryX.Data.Pic.png", "##CaptureHairMod", "Capture screenshot") &&
            captureTask == null)
            BeginCoverCapture(mod);

        ImGui.SameLine();
        if (IconButton.Draw("ArmouryX.Data.Jump.png", "##OpenHairMod", "Open in Penumbra"))
        {
            var result = plugin.Penumbra.OpenMod(mod.Directory, mod.Name);
            ArmouryX.Log.Debug(result == PenumbraApiEc.Success
                ? $"Opened {mod.Name} in Penumbra."
                : $"Could not open {mod.Name} in Penumbra: {result}");
        }

        ImGui.SameLine();
        if (IconButton.Draw("ArmouryX.Data.Hide.png", "##HideHairMod", "Hide this mod card"))
        {
            HideMod(mod);
            return;
        }

        var tags = plugin.ModTagStorage.TryGetTags(mod.Directory, out var assignedTags)
            ? assignedTags
            : [];
        TagUi.DrawEntityTags(
            plugin,
            $"Mod:{mod.Directory}",
            tags,
            ref tagInput,
            name =>
            {
                var assignedTags = plugin.ModTagStorage.GetOrAddTags(mod.Directory);
                if (!assignedTags.Contains(name, StringComparer.OrdinalIgnoreCase))
                    assignedTags.Add(name);
                plugin.ModTagStorage.Save();
            },
            name =>
            {
                tags.RemoveAll(tag => string.Equals(tag, name, StringComparison.OrdinalIgnoreCase));
                if (tags.Count == 0)
                    plugin.ModTagStorage.RemoveIfEmpty(mod.Directory);
                plugin.ModTagStorage.Save();
            });

        DrawModSettings(mod);
        ImGui.Separator();
    }

    private void HideMod(HairMod mod)
    {
        if (!plugin.Configuration.HiddenMods.Any(hidden =>
                hidden.SlotName.Equals("Hair", StringComparison.OrdinalIgnoreCase) &&
                string.Equals(hidden.ModDirectory, mod.Directory, StringComparison.OrdinalIgnoreCase)))
        {
            plugin.Configuration.HiddenMods.Add(new HiddenModInfo
            {
                ModDirectory = mod.Directory,
                ModName = mod.Name,
                SlotId = (ECommons.ExcelServices.EquipSlotCategoryEnum)0,
                SlotName = "Hair"
            });
            plugin.Configuration.Save();
        }

        mods?.RemoveAll(item => string.Equals(item.Directory, mod.Directory, StringComparison.OrdinalIgnoreCase));
        selectedModDirectory = null;
        modSettings.Remove(mod.Directory);
    }

    private void DrawModSettings(HairMod mod)
    {
        ImGui.TextUnformatted("Penumbra settings");
        if (!modSettings.TryGetValue(mod.Directory, out var settings) || settings.Error != null)
            return;

        var enabled = settings.Enabled;
        if (ImGui.Checkbox($"Enabled##Hair{mod.Directory}", ref enabled))
        {
            var result = SetModEnabled(mod, settings, enabled);
            if (result is PenumbraApiEc.Success or PenumbraApiEc.NothingChanged)
            {
                settings.Enabled = enabled;
                settings.Inherited = false;
                settings.Temporary = plugin.Configuration.ReadTemporaryModSettings;
                ArmouryX.Log.Debug($"Enabled state updated for {mod.Name}.");
            }
            else if (result.HasValue)
                ArmouryX.Log.Debug($"Could not update enabled state for {mod.Name}: {result}");
        }

        var priority = settings.Priority;
        if (ImGui.InputInt(
                $"Priority##Hair{mod.Directory}",
                ref priority,
                1,
                10,
                flags: ImGuiInputTextFlags.CharsDecimal | ImGuiInputTextFlags.EnterReturnsTrue))
        {
            var result = SetModPriority(mod, settings, priority);
            if (result is PenumbraApiEc.Success or PenumbraApiEc.NothingChanged)
            {
                settings.Priority = priority;
                settings.Inherited = false;
                settings.Temporary = plugin.Configuration.ReadTemporaryModSettings;
                ArmouryX.Log.Debug($"Priority updated for {mod.Name}.");
            }
            else if (result.HasValue)
                ArmouryX.Log.Debug($"Could not update priority for {mod.Name}: {result}");
        }
    }

    private PenumbraApiEc? SetModEnabled(HairMod mod, ModSettingsState settings, bool enabled)
    {
        if (plugin.Configuration.ReadTemporaryModSettings)
            return SetTemporaryModSettings(mod, settings, enabled, settings.Priority);
        return plugin.Penumbra.SetModEnabled(settings.CollectionId, mod.Directory, mod.Name, enabled);
    }

    private PenumbraApiEc? SetModPriority(HairMod mod, ModSettingsState settings, int priority)
    {
        if (plugin.Configuration.ReadTemporaryModSettings)
            return SetTemporaryModSettings(mod, settings, settings.Enabled, priority);
        return plugin.Penumbra.SetModPriority(settings.CollectionId, mod.Directory, mod.Name, priority);
    }

    private PenumbraApiEc? SetTemporaryModSettings(
        HairMod mod,
        ModSettingsState settings,
        bool enabled,
        int priority)
    {
        var localPlayer = ArmouryX.ClientState.LocalPlayer;
        if (localPlayer == null)
        {
            ArmouryX.Log.Debug($"Your character is not currently available; temporary settings for {mod.Name} were not changed.");
            return null;
        }

        var options = settings.Options.ToDictionary(
            pair => pair.Key,
            pair => (IReadOnlyList<string>)pair.Value,
            StringComparer.OrdinalIgnoreCase);
        return plugin.Penumbra.SetTemporaryModSettingsPlayer(
            localPlayer.ObjectIndex,
            mod.Directory,
            mod.Name,
            enabled,
            priority,
            options,
            "ArmouryX hair mod details");
    }

    private void LoadModSettings(HairMod mod)
    {
        loadedTemporarySettingsOption = plugin.Configuration.ReadTemporaryModSettings;
        var localPlayer = ArmouryX.ClientState.LocalPlayer;
        if (localPlayer == null)
        {
            modSettings[mod.Directory] = new ModSettingsState("Local player is unavailable; mod settings could not be loaded.");
            return;
        }

        var (objectValid, _, effectiveCollection) =
            plugin.Penumbra.GetCollectionForObject(localPlayer.ObjectIndex);
        if (!objectValid)
        {
            modSettings[mod.Directory] = new ModSettingsState("Penumbra could not determine the current collection.");
            return;
        }

        if (!plugin.Penumbra.TryGetCurrentModSettingsWithTemp(
                effectiveCollection.Id,
                mod.Directory,
                mod.Name,
                plugin.Configuration.ReadTemporaryModSettings,
                out var result,
                out var settings))
        {
            modSettings[mod.Directory] = new ModSettingsState("Penumbra temporary mod settings IPC is unavailable.");
            return;
        }

        modSettings[mod.Directory] = result != PenumbraApiEc.Success || settings == null
            ? new ModSettingsState(effectiveCollection.Id, false, 0, false, [], false)
            : new ModSettingsState(
                effectiveCollection.Id,
                settings.Value.Enabled,
                settings.Value.Priority,
                settings.Value.Inherited,
                settings.Value.Settings ?? [],
                settings.Value.Temporary);
    }

    private void BeginCoverCapture(HairMod mod)
    {
        captureRequest = new CaptureRequest(mod.Directory, mod.Name, "Hair");
        captureCancellation = new CancellationTokenSource();
        captureTask = CoverCapture.CaptureAsync(
            ImGui.GetMainViewport().ID,
            600,
            900,
            "ArmouryX hair cover",
            captureCancellation.Token);
    }

    private void ProcessCoverCapture()
    {
        if (captureTask is not { IsCompleted: true } task)
            return;

        var request = captureRequest;
        captureTask = null;
        captureRequest = null;
        captureCancellation?.Dispose();
        captureCancellation = null;

        if (task.IsCanceled)
        {
            ArmouryX.Log.Debug("Cover capture was canceled.");
            return;
        }
        if (task.IsFaulted)
        {
            ArmouryX.Log.Error($"Could not capture screenshot: {task.Exception?.GetBaseException()}");
            return;
        }
        if (request == null)
        {
            ArmouryX.Log.Error("The hair screenshot request is missing.");
            return;
        }

        try
        {
            var coverDirectory = Path.Combine(
                ArmouryX.PluginInterface.ConfigDirectory.FullName,
                "Simple-cover",
                SanitizeDirectoryName(request.ModName),
                "Hair");
            Directory.CreateDirectory(coverDirectory);

            string destinationPath;
            do
            {
                var fileName =
                    $"{DateTime.Now.ToString("yyMMddHHmmss", System.Globalization.CultureInfo.InvariantCulture)}{Random.Shared.Next(10000):D4}.png";
                destinationPath = Path.Combine(coverDirectory, fileName);
            } while (File.Exists(destinationPath));

            File.WriteAllBytes(destinationPath, task.Result);
            coverPathCache[request.ModDirectory] = destinationPath;
            ArmouryX.Log.Information($"Screenshot saved as the hair mod card cover: {destinationPath}");
        }
        catch (IOException exception)
        {
            ArmouryX.Log.Error($"Could not save screenshot: {exception}");
        }
        catch (UnauthorizedAccessException exception)
        {
            ArmouryX.Log.Error($"Could not save screenshot: {exception}");
        }
        catch (ArgumentException exception)
        {
            ArmouryX.Log.Error($"Could not save screenshot: {exception}");
        }
    }

    private string? GetModCoverPath(HairMod mod)
    {
        if (coverPathCache.TryGetValue(mod.Directory, out var cachedCoverPath))
        {
            if (cachedCoverPath == null || File.Exists(cachedCoverPath))
                return cachedCoverPath ?? mod.ImagePath;
            coverPathCache.Remove(mod.Directory);
        }

        var modCoverDirectory = Path.Combine(
            ArmouryX.PluginInterface.ConfigDirectory.FullName,
            "Simple-cover",
            SanitizeDirectoryName(mod.Name),
            "Hair");
        var coverPath = Directory.Exists(modCoverDirectory)
            ? Directory.EnumerateFiles(modCoverDirectory)
                .Where(CoverCapture.IsImageFile)
                .OrderByDescending(File.GetLastWriteTimeUtc)
                .FirstOrDefault()
            : null;
        coverPathCache[mod.Directory] = coverPath;
        return coverPath ?? mod.ImagePath;
    }

    private static bool DrawCoverImage(string? imagePath, Vector2 imageMin, Vector2 imageMax)
    {
        if (string.IsNullOrWhiteSpace(imagePath) || !File.Exists(imagePath))
            return false;

        var texture = ArmouryX.TextureProvider.GetFromFileAbsolute(imagePath).GetWrapOrEmpty();
        if (texture.Handle == IntPtr.Zero || texture.Width <= 0 || texture.Height <= 0)
            return false;

        var targetAspect = (imageMax.X - imageMin.X) / (imageMax.Y - imageMin.Y);
        var textureAspect = (float)texture.Width / texture.Height;
        var uv0 = Vector2.Zero;
        var uv1 = Vector2.One;
        if (textureAspect > targetAspect)
        {
            var visibleWidth = targetAspect / textureAspect;
            uv0.X = (1f - visibleWidth) * 0.5f;
            uv1.X = uv0.X + visibleWidth;
        }
        else
        {
            var visibleHeight = textureAspect / targetAspect;
            uv0.Y = (1f - visibleHeight) * 0.5f;
            uv1.Y = uv0.Y + visibleHeight;
        }

        ImGui.GetWindowDrawList().AddImageRounded(texture.Handle, imageMin, imageMax, uv0, uv1, 0xFFFFFFFF, 3f);
        return true;
    }

    private void DrawCoverPreview(string? imagePath)
    {
        var availableWidth = ImGui.GetContentRegionAvail().X;
        var width = Math.Min(availableWidth, 405f);
        var size = new Vector2(width, width / CoverAspectRatio);
        ImGui.SetCursorPosX(ImGui.GetCursorPosX() + (availableWidth - size.X) * 0.5f);

        var imageMin = ImGui.GetCursorScreenPos();
        var imageMax = imageMin + size;
        var drawList = ImGui.GetWindowDrawList();
        drawList.AddRectFilled(imageMin, imageMax, ImGui.GetColorU32(ImGuiCol.FrameBg), 4f);
        if (!DrawCoverImage(imagePath, imageMin, imageMax))
        {
            const string placeholder = "No image";
            var textSize = ImGui.CalcTextSize(placeholder);
            drawList.AddText(
                imageMin + (imageMax - imageMin - textSize) * 0.5f,
                ImGui.GetColorU32(ImGuiCol.TextDisabled),
                placeholder);
        }
        ImGui.Dummy(size);
    }

    private static string SanitizeDirectoryName(string name)
    {
        var invalidCharacters = Path.GetInvalidFileNameChars();
        var safeName = string.Concat(name.Select(character =>
            invalidCharacters.Contains(character) ? '_' : character)).Trim().TrimEnd('.');
        if (safeName.Length == 0 || safeName is "." or "..")
            throw new ArgumentException("The mod or hair name cannot be used as a folder name.", nameof(name));

        var deviceName = safeName.Split('.')[0];
        if (deviceName.Equals("CON", StringComparison.OrdinalIgnoreCase) ||
            deviceName.Equals("PRN", StringComparison.OrdinalIgnoreCase) ||
            deviceName.Equals("AUX", StringComparison.OrdinalIgnoreCase) ||
            deviceName.Equals("NUL", StringComparison.OrdinalIgnoreCase) ||
            (deviceName.Length == 4 &&
             (deviceName.StartsWith("COM", StringComparison.OrdinalIgnoreCase) ||
              deviceName.StartsWith("LPT", StringComparison.OrdinalIgnoreCase)) &&
             deviceName[3] is >= '1' and <= '9'))
        {
            safeName = $"_{safeName}";
        }
        return safeName;
    }

    private sealed record HairMod(
        string Directory,
        string Name,
        string Author,
        string Description,
        string Version,
        string Website,
        string Path,
        string? ImagePath,
        List<string> HairItems);

    private sealed record CaptureRequest(string ModDirectory, string ModName, string ItemName);

    private sealed class ModSettingsState
    {
        public ModSettingsState(
            Guid collectionId,
            bool enabled,
            int priority,
            bool inherited,
            Dictionary<string, List<string>> options,
            bool temporary)
        {
            CollectionId = collectionId;
            Enabled = enabled;
            Priority = priority;
            Inherited = inherited;
            Options = options;
            Temporary = temporary;
        }

        public ModSettingsState(string error)
        {
            CollectionId = Guid.Empty;
            Error = error;
            Options = [];
            ArmouryX.Log.Debug(error);
        }

        public Guid CollectionId { get; }
        public bool Enabled { get; set; }
        public int Priority { get; set; }
        public bool Inherited { get; set; }
        public bool Temporary { get; set; }
        public string? Error { get; }
        public Dictionary<string, List<string>> Options { get; set; }
    }
}
