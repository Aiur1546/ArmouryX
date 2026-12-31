using System;
using System.Collections.Generic;
using ECommons.EzIpcManager;
using Glamourer.Api.Enums;
using Newtonsoft.Json.Linq;

namespace ArmouryX.IPC;

public sealed class GlamourerIpc
{
    private const ulong DefaultDesignFlags = (ulong)ApplyFlagEx.DesignDefault;
    private const ulong DefaultRevertFlags = (ulong)ApplyFlagEx.RevertDefault;

    [EzIPC("Glamourer.ApiVersion.V2", applyPrefix: false)]
    private Func<(int Major, int Minor)> apiVersion = null!;

    [EzIPC("Glamourer.GetDesignList.V2", applyPrefix: false)]
    private Func<Dictionary<Guid, string>> getDesignList = null!;

    [EzIPC("Glamourer.GetDesignListExtended", applyPrefix: false)]
    private Func<Dictionary<Guid, (string DisplayName, string FullPath, uint DisplayColor, bool ShownInQdb)>> getDesignListExtended = null!;

    [EzIPC("Glamourer.GetDesignJObject", applyPrefix: false)]
    private Func<Guid, JObject?> getDesignJObject = null!;

    [EzIPC("Glamourer.OpenDesign", applyPrefix: false)]
    private Action<Guid> openDesign = null!;

    [EzIPC("Glamourer.GetState", applyPrefix: false)]
    private Func<int, uint, (int ErrorCode, JObject? State)> getState = null!;

    [EzIPC("Glamourer.SetItem.V3", applyPrefix: false)]
    private Func<int, byte, ulong, IReadOnlyList<byte>, uint, ulong, int> setItem = null!;

    [EzIPC("Glamourer.ApplyDesign", applyPrefix: false)]
    private Func<Guid, int, uint, ulong, int> applyDesign = null!;

    [EzIPC("Glamourer.RevertState", applyPrefix: false)]
    private Func<int, uint, ulong, int> revertState = null!;

    public GlamourerIpc()
    {
        EzIPC.Init(this);
    }

    public bool IsAvailable => apiVersion.TryInvoke(out _);

    public (int Major, int Minor) GetApiVersion()
    {
        EnsureAvailable();
        return apiVersion();
    }

    public Dictionary<Guid, string> GetDesignList()
    {
        EnsureAvailable();
        return getDesignList();
    }

    public bool TryGetDesignListExtended(
        out Dictionary<Guid, (string DisplayName, string FullPath, uint DisplayColor, bool ShownInQdb)>? designs)
    {
        EnsureAvailable();
        return getDesignListExtended.TryInvoke(out designs);
    }

    public bool TryGetDesignJObject(Guid designId, out JObject? design)
    {
        EnsureAvailable();
        return getDesignJObject.TryInvoke(designId, out design);
    }

    public void OpenDesign(Guid designId)
    {
        EnsureAvailable();
        openDesign(designId);
    }

    public (int ErrorCode, JObject? State) GetState(int objectIndex, uint key = 0)
    {
        EnsureAvailable();
        return getState(objectIndex, key);
    }

    public bool TrySetItem(
        int objectIndex,
        ApiEquipSlot slot,
        ulong itemId,
        IReadOnlyList<byte> stains,
        out GlamourerApiEc result,
        uint key = 0,
        ApplyFlag flags = ApplyFlag.Once)
    {
        EnsureAvailable();
        if (!setItem.TryInvoke(objectIndex, (byte)slot, itemId, stains, key, (ulong)flags, out var errorCode))
        {
            result = GlamourerApiEc.UnknownError;
            return false;
        }

        result = (GlamourerApiEc)errorCode;
        return true;
    }

    public int ApplyDesign(Guid designId, int objectIndex, uint key = 0, ulong flags = DefaultDesignFlags)
    {
        EnsureAvailable();
        return applyDesign(designId, objectIndex, key, flags);
    }

    public int RevertState(int objectIndex, uint key = 0, ulong flags = DefaultRevertFlags)
    {
        EnsureAvailable();
        return revertState(objectIndex, key, flags);
    }

    private void EnsureAvailable()
    {
        if (!IsAvailable)
            throw new InvalidOperationException("Glamourer IPC is unavailable. Ensure Glamourer is installed and loaded.");
    }
}
