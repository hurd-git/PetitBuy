<p align="center">
  <img src="assets/PetitBuy.png" width="112" height="112" alt="PetitBuy 的小羊图标">
</p>

<h1 align="center">PetitBuy</h1>

<p align="center"><strong>《星布谷地》梗力收购文案发送小助手</strong></p>

<p align="center">
  <img src="https://img.shields.io/badge/version-1.0.3-54a3ff?style=flat-square" alt="版本 1.0.3">
  <img src="https://img.shields.io/badge/platform-Windows%2010%20%7C%2011%20x64-24292f?style=flat-square" alt="平台 Windows 10 和 11（64 位）">
  <a href="https://dotnet.microsoft.com/zh-cn/download/dotnet-framework/net48"><img src="https://img.shields.io/badge/.NET-Framework%204.8-512bd4?style=flat-square&amp;logo=dotnet" alt=".NET Framework 4.8"></a>
  <a href="LICENSE"><img src="https://img.shields.io/badge/license-GPL%203.0-44b549?style=flat-square" alt="许可证 GNU GPL 3.0"></a>
</p>

## 使用教程

1. [下载 PetitBuy.exe](https://github.com/hurd-git/PetitBuy/releases/latest/download/PetitBuy.exe)，双击打开。
2. 把整篇故事粘贴到 PetitBuy 里。
3. 点右下角的 ▶，在 **3 秒**内切回游戏，点一下聊天输入框。也可以先点好游戏聊天框，再按 **F9**，这样只需等 **1.5 秒**。

倒计时结束后，PetitBuy 会粘贴第一条，等 0.5 秒再按回车。默认每 3 秒发一条。

粘贴后只会在原窗口按回车。发送时如果焦点短暂切走，程序会在 100 毫秒内重试，切回来就能接着发。连续失败会自动暂停，进度会保留。

切回 PetitBuy 或打开设置时，发送会立即暂停。按 **F9** 从原处继续。想重新编辑，就点 **■** 或按 **F8**，文案还在，进度回到开头。

> **切到其他应用前，先按暂停。** 下一条消息可能会发到你切换过去的窗口。发送时也会替换剪贴板里的内容。

<p align="center">
  <img src="assets/PetitBuy-preview.png" width="720" alt="PetitBuy 浅色主题界面，展示分段文案、发送进度和播放按钮">
</p>

## 可能遇到的问题

**Q：每一段文字长度有限制吗？**

A：有，一条最多写 50 个汉字，中文标点也算。只写英文字母和数字时，最多写 199 个。自己打字时，如果写不下了，按回车另起一行就好。

**Q：我想调节发送间隔怎么办？**

A：点右上角的齿轮，把「消息间隔」调到 1500～7000 毫秒之间。右键点击这一行可以恢复默认的 3 秒。

**Q：快捷键怎么调整呀？**

A：点右上角的齿轮，点一下要改的快捷键，再按新键。按 **Del** 可以解绑，右键点这一行可以恢复默认。新键被占用时，这一行会显示“未绑定”，你还可以用鼠标点按钮。

**Q：可不可以更换窗口主题？**

A：可以的，点左上角的小星星可以换主题。下次打开时，主题和设置都会保留。

**Q：双击后打不开程序怎么办？**

A：请用 64 位的 Windows 10 或 11。如果电脑提示缺少 .NET Framework，去[微软下载页](https://dotnet.microsoft.com/zh-cn/download/dotnet-framework/net48)选「运行时」（Runtime），装好后再打开 PetitBuy。

## 开源许可

PetitBuy 的源代码采用 [GNU 通用公共许可证第 3 版](LICENSE)（`GPL-3.0-only`），字体授权不包含在这份开源许可里。

## 关于字体

原版游戏字体汉仪元隆黑90W无分发授权，改用了开源字体[未来荧黑Heavy](https://github.com/welai/glow-sans/releases/tag/v0.93)，字体开源协议见 [SIL Open Font License 1.1](assets/fonts/OFL.txt)。
