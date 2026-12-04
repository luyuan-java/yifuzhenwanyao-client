# 一符镇万妖 · Unity 全平台跨端客户端

> 隶属 `luyuan-java/yifuzhenwanyao` 主控仓的 Unity 客户端子模块，采用 **3 大运行时底座 + 1 层 `IPlatformService` 平台适配接口** 与 **WSS / HTTPS 无裸 TCP 网络层**，覆盖国内外全主流热门平台并预留主机移植能力。

## 1. 全平台覆盖矩阵（3 大底座 + 主机预留）

| 运行时底座 | 适配类 | 覆盖平台 | 交互与包体要点 |
|---|---|---|---|
| PC / 桌面端 | `PcDesktopPlatformService` | Steam（含 Steam Deck）、WeGame、Epic、TapTap PC、itch.io | 键鼠 + 手柄双输入、16:9/16:10 安全区、买断+DLC、**零广告** |
| 原生移动端 | `MobileNativePlatformService` | TapTap、好游快爆、B站游戏中心、4399、App Store、Google Play、华为/小米/OPPO/vivo/应用宝、HarmonyOS NEXT | 触控虚拟摇杆、`SafeAreaFitter` 刘海/折叠屏适配、ASTC 6x6 贴图压缩、合规广告编译宏默认关闭 |
| WebGL / WASM 小游戏与网页 | `WebGlMiniGamePlatformService` + `YifuWebSocketBridge.jslib` | 微信(`wx`)、抖音(`tt`)、快手(`ks`)、QQ、B站、支付宝、快游戏(华为/OPPO/vivo/小米)、Discord Activities、YouTube Playables、Poki、CrazyGames、Telegram Mini Apps | **零裸 TCP Socket**（统一 WSS/HTTPS + JS 桥接）、去重运行资源 + 远端分包策略、纯自愿激励 + 永久免广告特权卡 |
| 主机预留 | `ConsoleReservedPlatformService` | Nintendo Switch (Switch 2)、PS5、Xbox Series X\|S | 统一手柄映射 + `EventSystem` UI 焦点导航（不写死纯鼠标） |

## 2. 已贯通的核心玩法与美术资源

- **242 项正式运行图片 ID**（236 个像素无损瘦身 PNG + 6 组同像素别名去重，直省 5.91 MB 首包）与 **11 身份 44 帧动画预制体**（青云道童、清荷灵医、玄霆道人、6 种小妖、铜铃卫、玄坛石尊）。
- **完整多人联机与商业化闭环**（`YifuMultiplayerGameController`）：
  - 大厅选角、单人秒开 / 1~4 人开黑建房（含房码邀请、房间词缀、全队共享春节主题皮肤 0 数值横幅）；
  - 良心 0 数值纯外观商城、好友赠礼、一次性「永久免广告特权卡」、永不过期游历通行证；
  - 20Hz 独立多人战斗服实时同步渲染、升级三选一（重随 + 跳过回血加速）、倒地队友复活、联机奇遇祭坛、第 8 波首领击破「收官 / 无尽」选择、随时撤离与结算闭环。

## 3. 契约编译校验与 Unity 场景构建

```powershell
# 1. 运行客户端 C# 协议契约、0 数值守门、242 运行资源与 jslib 校验
dotnet run --project Tools/ClientContractCheck/ClientContractCheck.csproj -- .

# 2. 在 Unity 编辑器中打开本目录，执行菜单生成多人主场景（自动挂载 EventSystem 与主控脚本）：
#    一符镇万妖 -> 生成跨平台多人联机主场景 (MainGame)
#    或运行批处理：
#    <Unity.exe> -batchmode -quit -projectPath . -executeMethod YifuGame.Editor.YifuGameSceneBuilder.BuildMainGameScene -logFile IntegrationReports/main-scene-build.log
```
