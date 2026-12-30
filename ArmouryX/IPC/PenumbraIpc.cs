using System;
using System.Collections.Generic;
using ECommons.EzIpcManager;

namespace ArmouryX.IPC;

public sealed class PenumbraIpc
{
    [EzIPC("Penumbra.ApiVersion.V5", applyPrefix: false)]
    private Func<(int Breaking, int Features)> apiVersion = null!;

    [EzIPC("Penumbra.GetEnabledState", applyPrefix: false)]
    private Func<bool> getEnabledState = null!;

    [EzIPC("Penumbra.GetModList", applyPrefix: false)]
    private Func<Dictionary<string, string>> getModList = null!;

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
