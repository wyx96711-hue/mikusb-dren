using System.Text.Json.Nodes;
using MikuSB.Data;
using MikuSB.Proto;
using MikuSB.Util;

namespace MikuSB.GameServer.Server.CallGS.Handlers.Online;

// 禁区协议 —— 装配智械到编队。
//
// 客户端（Launch/Online/Classes/OnlineForbidzone.lua 的 ReqEquip）只发：
//   OnlineForbidzone_Equip { nId }
// 不带槽位号，由服务端自己挑位置。
//
// 属性布局（从客户端 Lua 反编译确认）：
//   (140, 100 + nId)  = bagId | (level << 16)      拥有的智械及其等级
//   (140, 10 + i)     = itemId | (level << 16)     第 i 个编队槽装的东西（i = 1..Max_Formation_Num）
//
// 客户端 CheckWeaponEquiped(nId) 遍历所有编队槽：
//   local nGetId, nGetLevel = GetFormationIdAndLevel(i)
//   if nGetId == nId and nGetLevel > 0 then return true end
// 所以只要 (140, 10+i) 的低 16 位 = nId、高 16 位 > 0，客户端就认为"已装备"。
[CallGSApi("OnlineForbidzone_Equip")]
public class OnlineForbidzone_Equip : CallGSHandler
{
    private static readonly Logger Log = new(nameof(OnlineForbidzone_Equip));

    /// <summary>客户端 OnlineForbidzone.nBag_Start。</summary>
    private const uint BagStart = 100;

    /// <summary>装等槽位的起始 sid，第 i 个槽是 FormationStartSid + i。</summary>
    private const uint FormationStartSid = 10;

    /// <summary>客户端 OnlineForbidzone.Max_Formation_Num。</summary>
    private const uint MaxFormationNum = 3;

    /// <summary>
    /// 客户端点一次「装配/卸」可能连发两三个同名请求（UI 状态没立即更新时会重复触发），
    /// 每个请求都在 toggle，最终状态随机。这里按 (uid, itemId) 做时间窗去抖，
    /// 窗口内的重复请求直接回成功但不改数据。
    /// </summary>
    private static readonly System.Collections.Concurrent.ConcurrentDictionary<(int Uid, uint ItemId), long> LastRequest = new();

    private const long DuplicateWindowMs = 600;

    protected override Task<CallGSResult> HandleAsync(CallGSContext context, string param)
    {
        var player = context.Connection.Player!;
        var json = CallGSParam.Parse(param);
        var id = CallGSParam.ReadUint(json?["nId"]);

        if (id == 0)
        {
            Log.Warn($"Forbidzone Equip without nId (param='{param}') from uid={player.Uid}.");
            return Task.FromResult(CallGSParam.Failure("error.BadParam"));
        }

        var gid = AttrIds.Online.ForbidzoneGroupId;

        // 去抖：同一玩家对同一智械的重复点击只处理第一次。
        var now = Environment.TickCount64;
        var key = (player.Uid, id);
        if (LastRequest.TryGetValue(key, out var last) && now - last < DuplicateWindowMs)
        {
            Log.Info($"Forbidzone Equip uid={player.Uid} item={id} ignored (duplicate within {DuplicateWindowMs}ms).");
            return Task.FromResult(CallGSResult.Ok("{}"));
        }
        LastRequest[key] = now;

        // 必须先在 (140, 100+nId) 里有等级，否则是没解锁的智械。
        var owned = player.Attributes.Get(gid, BagStart + id)?.Val ?? 0;
        var ownedItem = owned & 0xFFFF;
        var ownedLevel = (owned >> 16) & 0xFFFF;
        if (ownedLevel == 0)
        {
            Log.Warn($"Forbidzone Equip rejected: item {id} not unlocked for uid={player.Uid} (attr={owned}).");
            return Task.FromResult(CallGSParam.Failure("ui.TxtNotOpen"));
        }

        var value = (ownedItem != 0 ? ownedItem : id) | (ownedLevel << 16);

        var sync = new NtfSyncPlayer();
        var slot = 0u;
        var changed = false;
        var unloading = false;

        for (uint i = 1; i <= MaxFormationNum; i++)
        {
            var sid = FormationStartSid + i;
            var cur = player.Attributes.Get(gid, sid)?.Val ?? 0;

            // 已经装在这个槽里：客户端的「卸」按钮发的也是 OnlineForbidzone_Equip（同一个 nId），
            // 所以这里按 toggle 处理 —— 再点一次就是卸下，把槽位清零让客户端重算 bFormation。
            if ((cur & 0xFFFF) == id && ((cur >> 16) & 0xFFFF) > 0)
            {
                var cleared = player.Attributes.Set(gid, sid, 0);
                player.Attributes.SyncTo(sync, cleared);
                slot = i;
                changed = true;
                unloading = true;
                break;
            }

            // 找第一个空槽。值为 0 或者等级位为 0（残留的无效 id）都算空，
            // 否则历史遗留的垃圾值会把槽位永久占住，客户端点装配只会收到"满了"。
            if (cur == 0 || ((cur >> 16) & 0xFFFF) == 0)
            {
                var written = player.Attributes.Set(gid, sid, value);
                player.Attributes.SyncTo(sync, written);
                slot = i;
                changed = true;
                break;
            }
        }

        if (slot == 0)
        {
            Log.Warn($"Forbidzone Equip: all {MaxFormationNum} formation slots are full for uid={player.Uid}.");
            return Task.FromResult(CallGSParam.Failure("ui.TxtBagFull"));
        }

        Log.Info(
            $"Forbidzone Equip uid={player.Uid} item={id} level={ownedLevel} -> slot {slot}" +
            (unloading
                ? $" (unloaded, attr {gid},{FormationStartSid + slot} cleared)"
                : changed
                    ? $" (attr {gid},{FormationStartSid + slot}=0x{value:X8})"
                    : " (already equipped)"));

        return Task.FromResult(CallGSResult.Ok("{}", sync));
    }
}
