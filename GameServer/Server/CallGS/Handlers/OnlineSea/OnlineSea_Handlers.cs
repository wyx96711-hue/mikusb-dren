using MikuSB.Database;
using MikuSB.GameServer.Game.OnlineSea;
using MikuSB.GameServer.Game.Player;
using MikuSB.Proto;
using MikuSB.Util;
using System.Text.Json.Nodes;

namespace MikuSB.GameServer.Server.CallGS.Handlers.OnlineSea;

// Client side (Script/Online/Classes/OnlineSea.lua + umg_onlinesea_buffformation.lua):
//   ReqBuyMod       -> OnlineSea_BuyMod       { nOnlineId, nModId }
//   DoSaveFormation -> OnlineSea_Equip        { nFormationId, nOnlineId, tbEquipList[, nSysModIndx, bFormation] }
//   ClickBtnUse     -> OnlineSea_UseFormation { nOnlineId, nFormationId, nSysModIndx, bUse }
//   ReqSetAutoBuy   -> OnlineSea_SetAutoBuy   { nFormationId, bAutoBuy, nOnlineId }
// A missing handler made the router answer sErr=ui.TxtNotOpen, which is the "暂未开放" toast the
// 联航战备 screen showed on 购买解锁 / 应用方案. The combat/equipment state itself is all attribute
// group 171 (see OnlineSeaService); the client re-reads it through GetUnlockFlag/GetFormationFlag.

[CallGSApi("OnlineSea_BuyMod")]
public class OnlineSea_BuyMod : CallGSHandler
{
    private static readonly Logger Log = new(nameof(OnlineSea_BuyMod));

    protected override Task<CallGSResult> HandleAsync(CallGSContext context, string param)
    {
        var player = context.Connection.Player!;
        var request = OnlineSeaRequest.Parse(param);
        var modId = OnlineSeaRequest.UInt(request, "nModId");
        var onlineId = OnlineSeaRequest.UInt(request, "nOnlineId");

        if (!OnlineSeaService.TryGetMod(modId, out var mod) ||
            mod.UnlockKind != OnlineSeaService.UnlockTypeBuy ||
            !OnlineSeaService.TryGetUnlockSlot(modId, out var sid, out var bit))
        {
            Log.Warn($"uid={player.Uid} OnlineSea_BuyMod rejected mod={modId} online={onlineId} (unknown or not buyable).");
            return Task.FromResult(CallGSResult.Error("error.BadParam"));
        }

        var unlockValue = player.Attributes.GetValue(OnlineSeaService.AttrGroup, sid);
        var payload = new JsonObject { ["bBuy"] = true, ["nModId"] = modId };
        if (OnlineSeaService.GetBit(unlockValue, bit))
            return Task.FromResult(CallGSResult.Ok(payload));

        if (!OnlineSeaService.TryGetCashId(onlineId, out var cashId))
        {
            Log.Warn($"uid={player.Uid} OnlineSea_BuyMod has no 战备币 id for online={onlineId}.");
            return Task.FromResult(CallGSResult.Error("error.BadParam"));
        }

        var cost = mod.UnlockValue;
        var sync = new NtfSyncPlayer();
        if (cost > 0 && !CurrencyService.TrySpend(player, cashId, cost, sync, out var spendError))
        {
            Log.Warn($"uid={player.Uid} OnlineSea_BuyMod cannot afford mod={modId} " +
                     $"cost={cost} moneyType={cashId} ({spendError}).");
            return Task.FromResult(CallGSResult.Error("onlinesea.ModUnlockBuyFail"));
        }

        var attr = player.Attributes.Set(OnlineSeaService.AttrGroup, sid,
            OnlineSeaService.WithBit(unlockValue, bit, true));
        player.Attributes.SyncTo(sync, attr);
        CurrencyService.Persist(player);

        Log.Info($"uid={player.Uid} bought online sea mod {modId} for {cost}x moneyType={cashId} " +
                 $"(unlock sid={sid} bit={bit}).");
        return Task.FromResult(CallGSResult.Ok(payload, sync));
    }
}

[CallGSApi("OnlineSea_Equip")]
public class OnlineSea_Equip : CallGSHandler
{
    private static readonly Logger Log = new(nameof(OnlineSea_Equip));

    protected override Task<CallGSResult> HandleAsync(CallGSContext context, string param)
    {
        var player = context.Connection.Player!;
        var request = OnlineSeaRequest.Parse(param);
        var formationId = OnlineSeaRequest.UInt(request, "nFormationId");
        if (formationId < 1 || formationId > OnlineSeaService.MaxFormation)
            return Task.FromResult(CallGSResult.Error("error.BadParam"));

        var equipList = OnlineSeaRequest.UIntArray(request, "tbEquipList");
        var startSid = OnlineSeaService.GetFormationStartSid(formationId);
        var values = new uint[OnlineSeaService.FormationStep];
        foreach (var modId in equipList)
        {
            if (!OnlineSeaService.TryGetFormationSlot(formationId, modId, out var sid, out var bit))
                continue;

            values[sid - startSid] |= 1u << bit;
        }

        var sync = new NtfSyncPlayer();
        var changed = 0;
        for (uint offset = 0; offset < OnlineSeaService.FormationStep; offset++)
        {
            var sid = startSid + offset;
            var oldValue = player.Attributes.GetValue(OnlineSeaService.AttrGroup, sid);
            if (oldValue == values[offset])
                continue;

            var attr = player.Attributes.Set(OnlineSeaService.AttrGroup, sid, values[offset]);
            player.Attributes.SyncTo(sync, attr);
            changed++;
        }

        if (changed > 0)
        {
            DatabaseHelper.SaveDatabaseType(player.Data);
            Log.Info($"uid={player.Uid} saved online sea formation {formationId} " +
                     $"({equipList.Count} mod entries, {changed} attribute(s) changed).");
        }

        return Task.FromResult(CallGSResult.Ok(new JsonObject { ["bBuy"] = false }, sync));
    }
}

[CallGSApi("OnlineSea_UseFormation")]
public class OnlineSea_UseFormation : CallGSHandler
{
    private static readonly Logger Log = new(nameof(OnlineSea_UseFormation));

    protected override Task<CallGSResult> HandleAsync(CallGSContext context, string param)
    {
        var player = context.Connection.Player!;
        var request = OnlineSeaRequest.Parse(param);
        var formationId = OnlineSeaRequest.UInt(request, "nFormationId");
        if (formationId < 1 || formationId > OnlineSeaService.MaxFormation)
            return Task.FromResult(CallGSResult.Error("error.BadParam"));

        var use = OnlineSeaRequest.Bool(request, "bUse");
        var sync = new NtfSyncPlayer();
        var attr = player.Attributes.Set(OnlineSeaService.AttrGroup, OnlineSeaService.TakeModFormationSid,
            use ? formationId : 0u);
        player.Attributes.SyncTo(sync, attr);
        DatabaseHelper.SaveDatabaseType(player.Data);
        Log.Info($"uid={player.Uid} {(use ? "uses" : "clears")} online sea formation {formationId}.");
        return Task.FromResult(CallGSResult.Ok(new JsonObject { ["bBuy"] = false }, sync));
    }
}

[CallGSApi("OnlineSea_SetAutoBuy")]
public class OnlineSea_SetAutoBuy : CallGSHandler
{
    private static readonly Logger Log = new(nameof(OnlineSea_SetAutoBuy));

    protected override Task<CallGSResult> HandleAsync(CallGSContext context, string param)
    {
        var player = context.Connection.Player!;
        var request = OnlineSeaRequest.Parse(param);
        var formationId = OnlineSeaRequest.UInt(request, "nFormationId");
        if (formationId < 1 || formationId > OnlineSeaService.MaxFormation)
            return Task.FromResult(CallGSResult.Error("error.BadParam"));

        // OnlineSea.IsAutoBuy reads bit nFormationId (1..3) of attribute sid 5.
        var oldValue = player.Attributes.GetValue(OnlineSeaService.AttrGroup, OnlineSeaService.AutoBuySid);
        var newValue = OnlineSeaService.WithBit(oldValue, (int)formationId,
            OnlineSeaRequest.Bool(request, "bAutoBuy"));
        var sync = new NtfSyncPlayer();
        if (newValue != oldValue)
        {
            var attr = player.Attributes.Set(OnlineSeaService.AttrGroup, OnlineSeaService.AutoBuySid, newValue);
            player.Attributes.SyncTo(sync, attr);
            DatabaseHelper.SaveDatabaseType(player.Data);
            Log.Info($"uid={player.Uid} online sea auto-buy formation {formationId} = " +
                     $"{OnlineSeaService.GetBit(newValue, (int)formationId)}.");
        }

        return Task.FromResult(CallGSResult.Ok(new JsonObject { ["bBuy"] = false }, sync));
    }
}

internal static class OnlineSeaRequest
{
    public static JsonObject Parse(string param)
    {
        if (string.IsNullOrWhiteSpace(param))
            return new JsonObject();

        try
        {
            return JsonNode.Parse(param) as JsonObject ?? new JsonObject();
        }
        catch
        {
            return new JsonObject();
        }
    }

    public static uint UInt(JsonObject request, string name)
    {
        if (request[name] is not JsonValue value)
            return 0;

        if (value.TryGetValue<uint>(out var unsigned))
            return unsigned;
        if (value.TryGetValue<long>(out var signed))
            return signed <= 0 ? 0u : (uint)Math.Min(signed, uint.MaxValue);
        if (value.TryGetValue<double>(out var number))
            return number <= 0 ? 0u : (uint)Math.Min(Math.Floor(number), uint.MaxValue);
        if (value.TryGetValue<string>(out var text) && uint.TryParse(text, out var parsed))
            return parsed;
        return 0;
    }

    public static bool Bool(JsonObject request, string name)
    {
        if (request[name] is not JsonValue value)
            return false;
        if (value.TryGetValue<bool>(out var flag))
            return flag;
        if (value.TryGetValue<int>(out var number))
            return number != 0;
        return false;
    }

    public static List<uint> UIntArray(JsonObject request, string name)
    {
        var result = new List<uint>();
        if (request[name] is not JsonArray array)
            return result;

        foreach (var node in array)
        {
            if (node is not JsonValue value)
                continue;

            if (value.TryGetValue<uint>(out var unsigned))
                result.Add(unsigned);
            else if (value.TryGetValue<long>(out var signed) && signed > 0)
                result.Add((uint)Math.Min(signed, uint.MaxValue));
            else if (value.TryGetValue<double>(out var number) && number > 0)
                result.Add((uint)Math.Min(Math.Floor(number), uint.MaxValue));
            else if (value.TryGetValue<string>(out var text) && uint.TryParse(text, out var parsed))
                result.Add(parsed);
        }

        return result;
    }
}
