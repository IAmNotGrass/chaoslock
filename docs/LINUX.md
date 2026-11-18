# 在 Linux 服务器上开服

Chaoslock 的服务器版：一个程序文件 `chaoslock`，在 Linux 上运行 Deadlock 服务器（通过 Wine），用浏览器打开管理面板，界面和 Windows 版一样。适合放在云服务器上长期开着，朋友用直连 IP 或 Steam 中继加入。

> 目前是早期版本，只在 Arch Linux + Proton 的 Wine 上测过；Debian/Ubuntu 上还没实测过。遇到问题把面板「设置 → 保存日志」下载的日志发给开发者。

## 需要什么

- x86-64 的 Linux，建议 4 GB 以上内存（空服时服务器约占 2 GB），约 40 GB 硬盘。
- **Wine**（64 位）。Debian 13 / Ubuntu 24.04 及以后：`sudo apt install wine wine64`。桌面 Linux 上装了 Steam 的话，没装 Wine 时会自动用 Steam 里 Proton 自带的 Wine。
- **SteamCMD** 和一个库里有 Deadlock 的 Steam 账号（Deadlock 不能匿名下载，只用来下载游戏文件，随便哪个有 Deadlock 的号都行）。

## 1. 下载游戏

```bash
steamcmd +@sSteamCmdForcePlatformType windows +force_install_dir ~/deadlock +login 你的Steam用户名 +app_update 1422450 validate +quit
```

第一次会要密码和 Steam 令牌验证码。下的是 Windows 版（服务器只有 Windows 版，靠 Wine 运行）。游戏更新后再跑一次同样的命令。

Steam 组件（`steamclient64.dll`，服务器登录 Steam 用）不需要账号，Chaoslock 找到 SteamCMD 时会自动下载；没找到时它会在日志里给出要运行的命令。

## 2. 运行 Chaoslock

从 [Releases](https://github.com/IAmNotGrass/chaoslock/releases) 下载 `chaoslock-linux-x64`：

```bash
chmod +x chaoslock-linux-x64
./chaoslock-linux-x64
```

第一次运行会显示**面板密码**（只显示这一次，忘了用 `./chaoslock-linux-x64 password` 重新生成）。数据放在 `~/.local/share/chaoslock`（`--data 目录` 可以换），游戏目录只读不写。

它会自动找 `~/deadlock`、`~/Steam/steamapps/common/Deadlock` 等常见位置；放在别处的话，在面板「设置」里填 Deadlock 目录。

## 3. 打开面板

面板只监听本机（`127.0.0.1:8780`），而且只用 HTTP，**不要直接对公网开放**。在你自己的电脑上开一个 SSH 隧道：

```bash
ssh -L 8780:127.0.0.1:8780 用户@服务器IP
```

然后在浏览器打开 <http://127.0.0.1:8780>，输入面板密码。之后和 Windows 版一样：选玩法、开服，把顶部的加入命令发给朋友。

（想用域名直接访问，就放在 HTTPS 反向代理后面，例如 Caddy：`reverse_proxy 127.0.0.1:8780`。面板用 WebSocket，代理要支持。）

## 4. 防火墙

- **直连 IP**：放行游戏端口的 **UDP**（默认 27015，云服务器的安全组也要放行）。加入命令里的地址是服务器自己检测到的公网 IP。
- **Steam 中继**：不需要放行任何端口。
- **不要放行同一端口的 TCP**：服务器在那里提供远程控制台（RCON），只给 Chaoslock 自己用。

## 5. 开机自动运行（systemd）

`/etc/systemd/system/chaoslock.service`（把用户名和路径换成你的）：

```ini
[Unit]
Description=Chaoslock Deadlock server
After=network-online.target
Wants=network-online.target

[Service]
User=你的用户名
ExecStart=/home/你的用户名/chaoslock-linux-x64
Restart=on-failure

[Install]
WantedBy=multi-user.target
```

```bash
sudo systemctl enable --now chaoslock
journalctl -u chaoslock -f    # 看日志（第一次的面板密码也在这里）
```

停止服务时 Chaoslock 会先正常关闭游戏服务器。

## 更新

服务器版暂不自动更新：下载新的 `chaoslock-linux-x64` 替换旧文件，重启服务（`sudo systemctl restart chaoslock`）。Deadworks 和 .NET 运行时每次开服时自动检查更新。
