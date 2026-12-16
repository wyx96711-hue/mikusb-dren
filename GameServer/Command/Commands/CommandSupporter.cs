using MikuSB.Data;
using MikuSB.Database;
using MikuSB.Enums.Player;
using MikuSB.GameServer.Game.Support;
using MikuSB.Proto;

namespace MikuSB.GameServer.Command.Commands;

// 尘白禁区编辑器（support_editor.py / 尘白禁区编辑器.exe）的后勤词条页调用：
//   supporter set <后勤唯一ID> <槽位> <词条ID> <档位> [@uid]
// 存储与 CallGS 的 SupporterCard_* 请求共用 SupportAffixStateService：
//   card.Affixs 里每个逻辑槽占两个 uint（affixId, tier），槽位 1..MaxLogicalSlots。
// 写入后通过 NtfSyncAttr 把更新后的后勤卡推给客户端，并立即保存库存。
[CommandInfo("supporter", "Game.Command.Supporter.Desc", "Game.Command.Supporter.Usage", ["sup"], [PermEnum.Admin, PermEnum.Support])]
public class CommandSupporter : ICommands
{
    [CommandMethod("set")]
    public async ValueTask Set(CommandArg arg)
    {
        if (!await arg.CheckArgCnt(4)) return;
        if (!await arg.CheckOnlineTarget()) return;

        var uid = (uint)arg.GetInt(0);
        var slot = arg.GetInt(1);
        var affixId = (uint)arg.GetInt(2);
        var tier = (uint)arg.GetInt(3);
        var player = arg.Target!.Player!;

        if (slot < 1 || slot > SupportAffixStateService.MaxLogicalSlots)
        {
            await arg.SendMsg($"Invalid slot {slot}; expected 1..{SupportAffixStateService.MaxLogicalSlots}.");
            return;
        }

        var card = player.InventoryManager.GetSupportCardItem(uid);
        if (card == null)
        {
            await arg.SendMsg($"Support card {uid} not found for uid={player.Data.Uid}.");
            return;
        }

        SupportAffixStateService.SetAffix(card, slot, affixId, tier);

        var sync = new NtfSyncPlayer();
        sync.Items.Add(card.ToProto());
        await player.SendPacket(CmdIds.NtfSyncAttr, sync);

        DatabaseHelper.SaveDatabaseType(player.InventoryManager.InventoryData);

        await arg.SendMsg(
            $"Supporter {uid} slot {slot} = affix {affixId} tier {tier} for uid={player.Data.Uid}.");
    }

    [CommandMethod("get")]
    public async ValueTask Get(CommandArg arg)
    {
        if (!await arg.CheckArgCnt(1)) return;
        if (!await arg.CheckOnlineTarget()) return;

        var uid = (uint)arg.GetInt(0);
        var player = arg.Target!.Player!;
        var card = player.InventoryManager.GetSupportCardItem(uid);
        if (card == null)
        {
            await arg.SendMsg($"Support card {uid} not found for uid={player.Data.Uid}.");
            return;
        }

        var parts = new List<string>();
        for (var slot = 1; slot <= SupportAffixStateService.MaxLogicalSlots; slot++)
        {
            var (affixId, tier) = SupportAffixStateService.GetAffix(card, slot);
            if (affixId > 0 || tier > 0)
                parts.Add($"{slot}={affixId}/{tier}");
        }

        await arg.SendMsg(
            $"Supporter {uid}: {(parts.Count == 0 ? "(no affixes)" : string.Join(' ', parts))}");
    }

    [CommandMethod("max")]
    public async ValueTask Max(CommandArg arg)
    {
        if (!await arg.CheckArgCnt(1)) return;
        if (!await arg.CheckOnlineTarget()) return;

        var uid = (uint)arg.GetInt(0);
        var player = arg.Target!.Player!;
        var card = player.InventoryManager.GetSupportCardItem(uid);
        if (card == null)
        {
            await arg.SendMsg($"Support card {uid} not found for uid={player.Data.Uid}.");
            return;
        }

        // 客户端显示等级 = 存储等级 - 1（存 15 显示 +14），界面满级 +15 要存 16。
        const uint maxLevel = 16;
        card.Level = maxLevel;

        var sync = new NtfSyncPlayer();
        sync.Items.Add(card.ToProto());
        await player.SendPacket(CmdIds.NtfSyncAttr, sync);

        DatabaseHelper.SaveDatabaseType(player.InventoryManager.InventoryData);

        await arg.SendMsg($"Supporter {uid} level = {maxLevel} for uid={player.Data.Uid}.");
    }
}
