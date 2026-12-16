using MikuSB.Enums.Player;
using MikuSB.GameServer.Game.BossPvp;
using MikuSB.Proto;

namespace MikuSB.GameServer.Command.Commands;

[CommandInfo("bosspvp", "Game.Command.BossPvp.Desc", "Game.Command.BossPvp.Usage", ["boss"], [PermEnum.Admin, PermEnum.Support])]
public class CommandBossPvp : ICommands
{
    [CommandMethod("reset")]
    public async ValueTask Reset(CommandArg arg)
    {
        if (!await arg.CheckOnlineTarget()) return;

        var player = arg.Target!.Player!;
        var sync = BossPvpService.Reset(player);
        await player.SendPacket(CmdIds.NtfSyncAttr, sync);
        await arg.SendMsg($"BossPvp reset for uid={player.Data.Uid}.");
    }

    // 只把"最佳测评阵容快照"清成空快照并立即推送客户端：
    // 解除队员/武器/后勤锁定，但保留挑战次数、积分、用时等记录。
    [CommandMethod("clear")]
    public async ValueTask Clear(CommandArg arg)
    {
        if (!await arg.CheckOnlineTarget()) return;

        var player = arg.Target!.Player!;
        var sync = BossPvpService.ClearSnapshots(player);
        await player.SendPacket(CmdIds.NtfSyncAttr, sync);
        await arg.SendMsg($"BossPvp role snapshots cleared for uid={player.Data.Uid}.");
    }
}
