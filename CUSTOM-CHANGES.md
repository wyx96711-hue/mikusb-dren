# MikuSB v6.4.11 自定义改动说明

本仓库以 [dubstream3/MikuSB](https://github.com/dubstream3/MikuSB) v6.4.11（commit `62665e7`）为基线，包含当前的自定义修改、两个工具 EXE 和 9 个已构建的服务端文件。

## 主要改动

### 激浪联航（OnlineSea）服务端

- 新增 `Common/Data/Excel/OnlineSeaModExcel.cs` 及 `Common/Data/Excel/OnlineExcel.cs` 的 `CustomData`，加载 `online/Sea/onlinesea_mod.json`。
- 新增 `GameServer/Game/OnlineSea/OnlineSeaService.cs`，处理属性组 171 的编队位、解锁位与战备币。
- 新增 `GameServer/Server/CallGS/Handlers/OnlineSea/OnlineSea_Handlers.cs`：
  - `OnlineSea_BuyMod`
  - `OnlineSea_Equip`
  - `OnlineSea_UseFormation`
  - `OnlineSea_SetAutoBuy`
- 保留联机房间的 `AppliedLevels` 去重逻辑，避免重复下发进图通知。

### 客户端补丁（登录时由服务端下发）

- `OnlineMapFix` v2：
  - 激浪联航（9201）不再在原生进图后再用 `Map.Open` 重开；
  - Lua 层临时将 `UMapManager.GetCurrentID` 视为 9201，并按 9201 正常调用 `Map.Enter`；
  - `Map.Leave` 时以 9201 执行退出并还原；
  - 其他联机关卡仍沿用原来的重开路径，未改变其行为。
- `OnlineSeaModFix` v2：
  - 本地单机部署下 `AOnlineSeaMgr::GetPlayerModIds` 没有专用服务器数据；
  - 补丁从属性组 171 的当前编队位读取已装配战备，并包装 5 个 Lua 消费方法；
  - v2 修正了模块查找写法：使用 `sModName` 变量和 `package.loaded[sModName]`（`package.loaded[[...]]` 在 Lua 中会被解析为函数调用）。
- `SeaBattlePassFix`：
  - 开放联机战备通行证 Sea 第 19 期的时间窗口；
  - 结合存档中的进度，`GetCurLevel(10)` 返回 30/30，`15级解锁` 项可用。
- 以上补丁由 `HandlerReqLogin.PushClientPatches` 在登录时按顺序下发，客户端无需手动替换文件。

### 游戏内测试记录

- `tools/check_client_patches.py`：51 个客户端补丁 payload，0 个非法字符。
- 单次地图加载已在游戏内确认；退出后回到主地图正常。
- `OnlineSeaModFix` 第一版曾因 Lua 索引写法导致运行时失败；已改为 v2 并重新构建，当前源码与 `server-dlls/` 中均为修正版。

## 其他已完成功能（README 摘要）

- 激浪联航（OnlineSea）多人模式修复（见上）
- 后勤词条自定义词条并满级
- 屏蔽大厅所有弹窗
- 特别派遣精神拟境重置阵容不重置进度

## 仓库中的额外文件

- `startjioben/`：
  - `尘白禁区编辑器.exe`
  - `SnowbreakLauncher.exe`
  - 两个 EXE 为用户提供并明确允许提交；未包含同目录的 `.old` 备份和 `.cmd` 启动脚本。
- `server-dlls/`：
  - `MikuGameServer.dll`、`MikuSB.dll`、`MikuCommon.dll`、`MikuProto.dll`、`MikuSB.exe`、`SdkServer.dll`、`Proxy.dll`、`TcpSharp.dll`、`MikuSB.Loader.dll`
  - 由当前源码构建，并附 `SHA256SUMS.txt`。

## 运行环境补充

以下运行环境状态不在仓库中，部署时可按需设置：

- `Config/Config.json` 中 `OnlineRoomAutoStartSeconds` 设为 `0`：防止进入联机房间后 8 秒自动开始。
- 存档 `Miku.db` 的 `Player.Attrs`（`Uid=1`）：
  - 组 138、槽 101 = `19`（当前联机战备通行证期号）
  - 组 138、槽 102 = `30000`（Sea 经验值，对应 30 级）
- 仓库不包含玩家数据库、聊天或登录身份等个人数据。

## 构建说明

```powershell
pwsh -NoProfile -File build.ps1 -NoZip
```

- 该 Release 配置会在构建结束时以 `Dev diagnostics are missing from a dev build (MIKU_DEV not defined?).` 退出 1；`MikuGameServer.dll` 等产物在该检查之前已经生成。
- 详细的游戏服务端使用方式见仓库内上游 MikuSB README。

## 许可证

保留上游 MIT `LICENSE`；本仓库的自定义修改同样按该许可证提供。
