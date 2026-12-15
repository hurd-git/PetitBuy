# PetitBuy 测试

在项目根目录分别执行 `& .\tests\Run.ps1` 和 `& .\tests\Run.ps1 -Motion`。需要 Windows x64、.NET Framework 4.8 和可用的桌面会话。正式版与测试版共用[目标框架声明](../src/AssemblyInfo.cs)和[清单](../PetitBuy.manifest)中的 DPI 设置，测试进程以当前权限运行。

正式版和测试版都将 [PetitBuy UI](../assets/fonts/PetitBuyUI.ttf) 编译为私有资源，运行目录无需 TTF。该字体由未来荧黑 Heavy 转换而来，见[字体许可证](../assets/fonts/OFL.txt)。测试会核对 GDI+ 的字体族和原生编辑器在不同缩放比例下实际选用的 GDI 字体。

[Run.ps1](Run.ps1) 先在临时目录编译正式版，再用相同源码构建独立的测试进程。测试进程不链接正式入口或 [WindowsDesktop](../src/Windows/WindowsDesktop.cs)。[Regression.cs](Regression.cs) 用模拟桌面和时钟替代真实的前台窗口、剪贴板、全局热键和按键事件。测试配置仅写入新建的临时目录。构建失败或断言失败时脚本抛出异常。

## 内嵌字体

项目已带有子集字体，正常编译不需要 Python。只有更新字表时才需要 [uv](https://docs.astral.sh/uv/) 和 Git 标签 `1.0.0`。在项目根目录运行下面的命令即可重建和核对字体。

```powershell
uv run --python 3.13 tools/subset_font.py
uv run --python 3.13 tools/subset_font.py --check
```

没有本地标签时，可在命令后加 `--source 完整字体路径`，传入 1.0.0 版的 `PetitBuyUI.ttf`。脚本会检查原文件 SHA-256、生成后的字符覆盖、字体族和内嵌许可。`--check` 只做比较，不会写入文件。

[汉字表](../tools/font-han.txt) 合并了汉仪元隆黑 90W 的汉字码位、[通用规范汉字表](https://www.unicode.org/reports/tr38/#kTGH)、GB 2312 汉字及[星布谷地 WIKI](https://wiki.biligame.com/xbgd/条目索引) 的部分条目标题、友邻、物品和星屿用字。只保留去重后的字符，字形全部来自开源的 PetitBuy UI。新增专名可直接将缺少的汉字追加到字表。工具也会扫描源码和示例中的汉字，并保留原字体所有非统一汉字码位，包括标点和符号。缺字交由 Windows 回退，显示效果取决于本机字体。

## GitHub Actions

[Windows 兼容性检查](../.github/workflows/windows.yml) 在 Windows Server 2022、Server 2025 和 Windows 11 Arm 上运行 x64 程序的测试。Arm 节点验证 x64 兼容运行。它们不能代替 Windows 10 和 11 x64 桌面实测。

CI 用 MSBuild 和 .NET Framework 4.8 目标包编译正式版，使用与本机相同的内置字体。要在本机复现，运行 `./tests/Run.ps1 -UseMSBuild`。

主分支通过检查后，Actions 保留该提交的源码压缩包和校验和 14 天。源码包内含字体和许可证。

## 功能回归

Windows 11 x64 功能回归共 553 项，实际执行数量以测试输出为准。

| 组 | 断言数 | 重点 |
| --- | ---: | --- |
| DocumentCases | 4 | 混合换行、重复段、空白、x64 输入结构 |
| ConfigCases | 13 | 默认配置、旧版迁移、单项回退、冲突与未绑定状态重载 |
| InputCases | 177 | 手动输入、粘贴、段落合并、代理对、150 组固定种子的随机文案 |
| EditorUndoCases | 10 | 合并空行和拒绝超限合段后的撤销、光标与选区 |
| EmojiCases | 10 | 旗帜、肤色、组合符号、零宽连接符及超长序列 |
| ImeCases | 13 | 组词和上屏无高亮、取消后恢复选区、连续上屏、光标定位、整词撤销、超限和英文输入 |
| SettingsCases | 19 | 快捷键冲突与改绑、间隔边界 |
| ThemeCases | 14 | 三套主题及持久化 |
| PlaybackCases | 61 | 按钮 3 秒、快捷键 1.5 秒倒计时、粘贴后等待 500 毫秒、两次回车间隔、暂停、继续、停止 |
| TargetCases | 16 | 切换前台、保留草稿、回车释放 |
| TransientInputCases | 17 | 瞬时失焦、换窗确认、修饰键和剪贴板恢复、手动暂停优先 |
| DisplayCases | 50 | 运行时版本边界、内嵌字体、系统指针、小屏幕适配、模拟 100% 至 250% 缩放、原生行高、选区和播放状态 |
| MinimizeCases | 22 | 最小化、恢复、尺寸和状态保持 |
| UiCases | 57 | 居中跟随、滚动和设置弹窗 |
| ExtendedCases | 20 | Del 解绑、旧按键消息、右键重置、写入失败、1,200 段、100 次换肤与跳转 |
| ReentrancyCases | 5 | 写剪贴板时重启、暂停、修饰键变化、嵌套计时回调 |
| AutoPauseCases | 12 | 激活窗体、设置弹窗、保留草稿、停止后回到编辑、配置写入失败 |
| FaultCases | 33 | 粘贴部分执行、按键释放失败及重试、剪贴板占用 |

[动效测试](Motion.md) 单独运行，共 175 项。测试程序采用正式版相同的编译优化，模拟 13 组分辨率和缩放比例，检查弹窗文字稳定性、点击区域、输入状态及缓存释放。测量的是离屏绘制和调度，结果会受机器负载影响。未验证真实游戏送达、中文输入法全覆盖、多屏 DPI 切换或 Windows 10 实机。前台检查与模拟按键之间仍存在极短的切换窗口时间差。
