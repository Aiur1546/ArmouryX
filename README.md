# ArmouryX

ArmouryX 是一个 Dalamud 插件，用于浏览 Penumbra 装备 Mod 和 Glamourer 外观设计。

## 功能

- 管理发型和装备 Mod，查看和调整 Mod 设置，并试穿。
- Mod 封面读取配置目录下 `Simple-cover/<Mod名称>/<修改物品名称>` 中最新的图片；Design 封面读取 `Design-cover/<设计GUID>` 中最新的图片。
- 隐藏不需要的 Mod 卡片，并在 Hidden 页面恢复。
- 按 Glamourer 组筛选 Design。
- 为 Design 和 Mod 添加标签，并在 Tags 页面调整标签颜色、清理未使用标签。

## 使用

安装并启动 Penumbra 和 Glamourer 后，在游戏中输入 `/pax` 打开 ArmouryX。

## 构建

需要已安装 Dalamud SDK 和 .NET SDK。在仓库根目录运行：

```powershell
dotnet build ArmouryX\ArmouryX.csproj
```
