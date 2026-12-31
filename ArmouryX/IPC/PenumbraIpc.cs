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

    private void EnsureAvailable()
    {
        if (!IsAvailable)
            throw new InvalidOperationException("Penumbra IPC is unavailable. Ensure Penumbra is installed and loaded.");
    }
}
