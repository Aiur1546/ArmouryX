using System;
using System.Collections.Generic;
using ECommons.EzIpcManager;
using Penumbra.Api.Enums;
using Penumbra.Api.Wrappers;

namespace ArmouryX.IPC;

public sealed class PenumbraIpc
{
    [EzIPC("Penumbra.ApiVersion.V5", applyPrefix: false)]
    private Func<(int Breaking, int Features)> apiVersion = null!;

    [EzIPC("Penumbra.GetEnabledState", applyPrefix: false)]
    private Func<bool> getEnabledState = null!;

    [EzIPC("Penumbra.GetModList", applyPrefix: false)]
    private Func<Dictionary<string, string>> getModList = null!;

    [EzIPC("Penumbra.GetModListAdapter", applyPrefix: false)]
    private Func<IDisposable> getModListAdapter = null!;

    [EzIPC("Penumbra.GetChangedItemAdapterList", applyPrefix: false)]
    private Func<IReadOnlyList<(string ModDirectory, IReadOnlyDictionary<string, object?> ChangedItems)>> getChangedItemAdapterList = null!;

    [EzIPC("Penumbra.OpenMainWindow.V5", applyPrefix: false)]
    private Func<int, string, string, int> openMainWindow = null!;

    [EzIPC("Penumbra.GetCollectionForObject.V5", applyPrefix: false)]
    private Func<int, (bool ObjectValid, bool IndividualSet, (Guid Id, string Name) EffectiveCollection)> getCollectionForObject = null!;

    [EzIPC("Penumbra.GetCurrentModSettingsWithTemp", applyPrefix: false)]
    private Func<Guid, string, string, bool, bool, int, (int, (bool, int, Dictionary<string, List<string>>, bool, bool)?)> getCurrentModSettingsWithTemp = null!;

    [EzIPC("Penumbra.TrySetMod.V5", applyPrefix: false)]
    private Func<Guid, string, string, bool, int> trySetMod = null!;

    [EzIPC("Penumbra.TrySetModPriority.V5", applyPrefix: false)]
    private Func<Guid, string, string, int, int> trySetModPriority = null!;

    [EzIPC("Penumbra.SetTemporaryModSettingsPlayer.V5", applyPrefix: false)]
    private Func<int, string, string, (bool, bool, int, IReadOnlyDictionary<string, IReadOnlyList<string>>), string, int, int>
        setTemporaryModSettingsPlayer = null!;

    public PenumbraIpc()
    {
        EzIPC.Init(this);
    }

    public bool IsAvailable => apiVersion.TryInvoke(out _);

    public (int Breaking, int Features) GetApiVersion()
    {
        EnsureAvailable();
        return apiVersion();
    }

    public bool GetEnabledState()
    {
        EnsureAvailable();
        return getEnabledState();
    }

    public Dictionary<string, string> GetModList()
    {
        EnsureAvailable();
        return getModList();
    }

    public ModManagerWrapperOld GetModListAdapterOld()
    {
        EnsureAvailable();
        return new ModManagerWrapperOld(getModListAdapter());
    }

    public IReadOnlyList<(string ModDirectory, IReadOnlyDictionary<string, object?> ChangedItems)> GetChangedItemAdapterList()
    {
        EnsureAvailable();
        return getChangedItemAdapterList();
    }

    public PenumbraApiEc OpenMod(string modDirectory, string modName)
    {
        EnsureAvailable();
        return (PenumbraApiEc)openMainWindow((int)TabType.Mods, modDirectory, modName);
    }

    public (bool ObjectValid, bool IndividualSet, (Guid Id, string Name) EffectiveCollection) GetCollectionForObject(int objectIndex)
    {
        EnsureAvailable();
        return getCollectionForObject(objectIndex);
    }

    public bool TryGetCurrentModSettingsWithTemp(
        Guid collectionId,
        string modDirectory,
        string modName,
        bool includeTemporary,
        out PenumbraApiEc result,
        out (bool Enabled, int Priority, Dictionary<string, List<string>> Settings, bool Inherited, bool Temporary)? settings)
    {
        EnsureAvailable();
        if (!getCurrentModSettingsWithTemp.TryInvoke(
                collectionId,
                modDirectory,
                modName,
                false,
                !includeTemporary,
                0,
                out var response))
        {
            result = default;
            settings = null;
            return false;
        }

        result = (PenumbraApiEc)response.Item1;
        settings = response.Item2;
        return true;
    }

    public PenumbraApiEc SetModEnabled(Guid collectionId, string modDirectory, string modName, bool enabled)
    {
        EnsureAvailable();
        return (PenumbraApiEc)trySetMod(collectionId, modDirectory, modName, enabled);
    }

    public PenumbraApiEc SetModPriority(Guid collectionId, string modDirectory, string modName, int priority)
    {
        EnsureAvailable();
        return (PenumbraApiEc)trySetModPriority(collectionId, modDirectory, modName, priority);
    }

    public PenumbraApiEc SetTemporaryModSettingsPlayer(
        int objectIndex,
        string modDirectory,
        string modName,
        bool enabled,
        int priority,
        IReadOnlyDictionary<string, IReadOnlyList<string>> settings,
        string source)
    {
        EnsureAvailable();
        return (PenumbraApiEc)setTemporaryModSettingsPlayer(
            objectIndex,
            modDirectory,
            modName,
            (false, enabled, priority, settings),
            source,
            0);
    }

    private void EnsureAvailable()
    {
        if (!IsAvailable)
            throw new InvalidOperationException("Penumbra IPC is unavailable. Ensure Penumbra is installed and loaded.");
    }
}
