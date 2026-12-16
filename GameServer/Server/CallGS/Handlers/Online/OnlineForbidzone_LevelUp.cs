using System.Text.Json.Nodes;
using MikuSB.Data;
using MikuSB.Proto;
using MikuSB.Util;

namespace MikuSB.GameServer.Server.CallGS.Handlers.Online;

// 禁区协议（OnlineForbidzone）—— 智械支援 / 激活解锁。
//
// ── 客户端的数据模型（从客户端 Lua 反编译确认）────────────────────────────
//
// Launch/Online/Classes/OnlineForbidzone.lua 里：
//
//   OnlineForbidzone.nBag_Start = 100
//   OnlineForbidzone.nBag_End   = 1000
//
//   function GetBagIdAndLevel(nTaskId)
//       nTaskId    = nTaskId + nBag_Start                     -- 100 + 智械 id
//       nTaskValue = GetForbidzoneAttribute(nTaskId)          -- 读属性 (140, nTaskId)
//       if not nTaskValue or nTaskValue == 0 then return 0,0 end
//       nId = GetBits(nTaskValue, 0, 15)                      -- 低 16 位 = bagId
//       lv  = GetBits(nTaskValue, 16, 31)                     -- 高 16 位 = 等级
//       return nId, lv
//   end
//
// 而 umg_forbidzone_buff.lua 的 RefreshPanelList：
//
//   local bagId, lv = OnlineForbidzone.GetBagIdAndLevel(item.nId)
//   if bagId and bagId > 0 and lv and lv > 0 then
//       item.nLevel = self:GetShowLevel(cfg, lv)
//   end
//   item.bLocked = (item.nLevel == nil or item.nLevel <= 0)
//
// 也就是说 **解锁条件就是属性 (140, 100 + 智械id) 的值里，高 16 位（等级）> 0**。
// 低 16 位是客户端用来匹配背包物品的 bag id，只要非 0 即可。
//
// ── 请求 ────────────────────────────────────────────────────────────────
// 客户端点「智械激活」发：
//   OnlineForbidzone_LevelUp { nId, nOldLevel, nSelectLevel }
// 注意客户端 CallGS 的回调是 nil（不等响应），所以必须靠属性同步让 UI 自行刷新。
[CallGSApi("OnlineForbidzone_LevelUp")]
public class OnlineForbidzone_LevelUp : CallGSHandler
{
    private static readonly Logger Log = new(nameof(OnlineForbidzone_LevelUp));

    /// <summary>客户端 OnlineForbidzone.nBag_Start，属性 sid = 该值 + 智械 id。</summary>
    private const uint BagStart = 100;

    /// <summary>客户端 OnlineForbidzone.nBag_End，越界直接拒绝。</summary>
    private const uint BagEnd = 1000;

    protected override Task<CallGSResult> HandleAsync(CallGSContext context, string param)
    {
        var player = context.Connection.Player!;
        var json = CallGSParam.Parse(param);

        uint id = CallGSParam.ReadUint(json?["nId"]);
        uint oldLevel = CallGSParam.ReadUint(json?["nOldLevel"]);
        uint selectLevel = CallGSParam.ReadUint(json?["nSelectLevel"]);

        var sid = BagStart + id;
        if (id == 0 || sid >= BagEnd)
        {
            Log.Warn($"Forbidzone LevelUp with bad nId={id} (param='{param}') from uid={player.Uid}.");
            return Task.FromResult(CallGSParam.Failure("error.BadParam"));
        }

        var attr = player.Attributes.Get(AttrIds.Online.ForbidzoneGroupId, sid);
        var current = attr?.Val ?? 0;
        var bagId = current & 0xFFFF;
        var level = (current >> 16) & 0xFFFF;

        // 等级编码（客户端 nBranchLevel = 2, MAX_NORMAL_LEVEL = 3）：
        //   level = 分支索引 * (MAX_NORMAL_LEVEL + 1) + 普通等级
        //   分支 0 -> 1..3，分支 1 -> 4..6
        // 「效果切换」按钮发的也是 OnlineForbidzone_LevelUp，只是 nSelectLevel 落在另一个分支
        // （例如 3 -> 4），所以这里必须直接采用客户端给的目标值，不能只升不降，
        // 否则切过去就再也回不来。
        var newLevel = selectLevel;
        // bag id 必须非 0，客户端才认这条记录是"已获得"；用没有值时退回智械 id 本身。
        if (bagId == 0)
            bagId = id;

        var value = bagId | (newLevel << 16);

        var sync = new NtfSyncPlayer();
        var written = player.Attributes.Set(AttrIds.Online.ForbidzoneGroupId, sid, value);
        player.Attributes.SyncTo(sync, written);

        Log.Info(
            $"Forbidzone LevelUp uid={player.Uid} id={id} old={oldLevel} select={selectLevel} " +
            $"-> level={newLevel} bag={bagId} attr({AttrIds.Online.ForbidzoneGroupId},{sid})=0x{value:X8}");

        var data = new JsonObject
        {
            ["nId"] = id,
            ["nLevel"] = newLevel,
            ["nNewLevel"] = newLevel,
            ["nOldLevel"] = newLevel,
            ["bSuccess"] = true,
        };

        return Task.FromResult(CallGSResult.Ok(data, sync));
    }
}
