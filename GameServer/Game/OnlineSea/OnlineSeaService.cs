using MikuSB.Data;
using MikuSB.Data.Excel;
using Newtonsoft.Json.Linq;

namespace MikuSB.GameServer.Game.OnlineSea;

/// <summary>
/// 激浪联航 (OnlineSea) player state. Everything the mode persists lives in attribute group 171
/// (Client: Script/Online/Classes/OnlineSea.lua, GroupId = 171):
///   sid 2      8 bits per formation  system-scheme id
///   sid 3      current formation id (1..3)
///   sid 5      auto-buy bit per formation (bit index = formation id)
///   sid 11..20 unlock bits, 30 mods per sid (bit index = mod id % 30)
///   sid 21..25 formation 1, 26..30 formation 2, 31..35 formation 3 (30 mods per sid)
/// </summary>
public static class OnlineSeaService
{
    public const uint AttrGroup = 171;
    public const uint UnlockSidStart = 11;
    public const uint UnlockSidEnd = 20;
    public const uint FormationSidStart = 21;
    public const uint FormationStep = 5;
    public const uint MaxFormation = 3;
    public const uint SysModeSid = 2;
    public const uint TakeModFormationSid = 3;
    public const uint AutoBuySid = 5;
    public const uint UnlockTypeBuy = 3;
    public const uint ModsPerSid = 30;
    public const uint ModsPerFormation = FormationStep * ModsPerSid;
    public const uint MaxUnlockModId = (UnlockSidEnd - UnlockSidStart + 1) * ModsPerSid - 1;
    public const uint OnlineSeaType = 10;

    public static bool TryGetUnlockSlot(uint modId, out uint sid, out int bit)
    {
        sid = 0;
        bit = 0;
        if (modId == 0 || modId > MaxUnlockModId)
            return false;

        sid = UnlockSidStart + modId / ModsPerSid;
        bit = (int)(modId % ModsPerSid);
        return sid is >= UnlockSidStart and <= UnlockSidEnd;
    }

    public static bool TryGetFormationSlot(uint formationId, uint modId, out uint sid, out int bit)
    {
        sid = 0;
        bit = 0;
        if (formationId < 1 || formationId > MaxFormation || modId >= ModsPerFormation)
            return false;

        var start = FormationSidStart + (formationId - 1) * FormationStep;
        sid = start + modId / ModsPerSid;
        bit = (int)(modId % ModsPerSid);
        return sid >= start && sid < start + FormationStep;
    }

    public static uint GetFormationStartSid(uint formationId) =>
        FormationSidStart + (formationId - 1) * FormationStep;

    public static bool GetBit(uint value, int bit) => bit is >= 0 and < 32 && (value & (1u << bit)) != 0;

    public static uint WithBit(uint value, int bit, bool set)
    {
        if (bit is < 0 or >= 32)
            return value;

        var mask = 1u << bit;
        return set ? value | mask : value & ~mask;
    }

    /// <summary>
    /// The activity row's CustomData[4] (1-based) is the moneyType its 战备 shop charges. Online 88
    /// (Type 10) carries 57 = ONLINESEAMODCASH; the client reaches the same value through
    /// OnlineSea.GetCashId -> Cash.GetMoneyCount.
    /// </summary>
    public static bool TryGetCashId(uint onlineId, out uint cashId)
    {
        cashId = 0;
        if (!GameData.OnlineData.TryGetValue(onlineId, out var online))
            return false;
        if (ReadUInt(online.Type) != OnlineSeaType)
            return false;
        if (online.CustomData is not JArray data || data.Count < 4)
            return false;

        cashId = ReadUInt(data[3]);
        return cashId != 0;
    }

    public static bool TryGetMod(uint modId, out OnlineSeaModExcel mod) =>
        GameData.OnlineSeaModData.TryGetValue(modId, out mod!);

    private static uint ReadUInt(JToken? token) => token?.Type switch
    {
        JTokenType.Integer => (uint)Math.Clamp(token.Value<long>(), 0, uint.MaxValue),
        JTokenType.Float => (uint)Math.Clamp((long)Math.Floor(token.Value<double>()), 0, uint.MaxValue),
        JTokenType.String when uint.TryParse(token.Value<string>()?.Trim(), out var v) => v,
        _ => 0
    };
}
