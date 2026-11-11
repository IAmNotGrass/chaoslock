## 一键开服

只装了 Deadlock 的话，下载 **ChaosServer.exe** 双击运行，点「启动服务器」即可：它会自动找到游戏，下载 Deadworks 和 .NET 运行时，在独立目录里搭好服务器并启动，然后显示朋友要输入的 `connect [A:1:...]`。不会修改你的游戏目录。界面里可以看服务器日志、发命令、一键触发各个事件。

首次运行时 Windows SmartScreen 可能拦截（程序没有代码签名），点「更多信息 → 仍要运行」。

## 已有 Deadworks 服务器

下载 **ChaosEventsPlugin.zip**，把 `plugins/ChaosEventsPlugin.dll` 放进 `game/bin/win64/managed/plugins/`，把 `configs/` 合并到 `game/bin/win64/configs/`。
