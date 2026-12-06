# dsh-cursor-whale · 跟随鼠标的鲸鱼

把 [dsh-mini](https://www.npmjs.com/package/dsh-mini) 的小窗收成一只**跟着鼠标走的透明鲸鱼**：平时它是一张贴在光标右下的小鲸鱼，按鼠标前进键就变回真正的 DSH 小窗。

Windows only · 需要 DSH 桌面端 + dsh-mini

![小窗、鲸鱼与光标](docs/preview.svg)

## 它做什么

- dsh-mini 的小窗不挡桌面时，收成 96×55 的透明鲸鱼，跟着光标走（16ms 刷新）；
- 鼠标**前进键**一键切回小窗，再按一次收回鲸鱼；
- 鼠标**后退键**切换主窗 ⇄ 小窗；
- 鼠标**移出小窗**自动收成鲸鱼；
- 全部是系统级热键，DSH 最小化/被遮挡时也能用。

## 安装

在 DSH 里让 Agent 安装：

```
plugin_manager → install_bundle → target: "dsh-cursor-whale@0.2.1"
```

或命令行：

```sh
dsh plugin --profile desktop add dsh-cursor-whale
```

安装后插件会：

1. 把 `app/DSH-Hotkey.exe` 和鲸鱼图复制到 `%LOCALAPPDATA%\DSH-Hotkey`（不覆盖已有的 `hotkey.ini`）；
2. 启动这个托盘助手；
3. 插件被禁用/卸载时把助手一起退出。

## 使用

| 操作 | 行为 |
| --- | --- |
| 鼠标**后退键** | 主窗 ⇄ 小窗 |
| 鼠标**前进键** | 鲸鱼 ⇄ 小窗 |
| 鼠标移出小窗 | 收成鲸鱼跟随光标 |
| `Ctrl+Alt+\`` | 手动切换鲸鱼/小窗 |
| `Ctrl+Alt+Shift+Q` | 退出助手 |

## 配置

`%LOCALAPPDATA%\DSH-Hotkey\hotkey.ini`，保存后约 2 秒生效：

```ini
toggle = XButton1      # 主窗 ⇄ 小窗
openMini = XButton2    # 鲸鱼 ⇄ 小窗
follow = Ctrl+Alt+`    # 手动切换
quit = Ctrl+Alt+Shift+Q

whaleScale = 3         # 鲸鱼宽度 = 系统指针宽度 × 该倍数
whaleOffsetX = 16      # 相对光标的偏移
whaleOffsetY = 16
whaleImage = whale-alpha.png
```

## 要求

- Windows 10/11 **x64**；
- 已安装 **dsh-mini** 插件（小窗与 `/dsh-mini/open` 接口由它提供）；
- **DSH 桌面端**（网页版没有可折叠的小窗）。

## 已知限制

- 助手是**未签名**的 exe，首次运行可能被 SmartScreen 拦一次；
- 小窗第一次打开需 2~4 秒（WebView2 现起窗口），之后切换是毫秒级；
- 自动拉起的小窗落在首页（接口不带会话 id），点小窗标题栏的 `▯` 才是当前会话；
- 只认进程名 `DeepSeek Harness` / `DSH小窗`，第三方壳或纯网页版不适用。

## 从源码构建

托盘助手是 C#（.NET Framework 4.x），插件半边是普通 ESM：

```powershell
./build.ps1     # 用系统自带 csc 编译 src/DshHudHotkey.cs → app/DSH-Hotkey.exe
```

编译后重启 DSH（或禁用再启用插件）即可加载新 exe。

## 目录结构

```
├── app/                 # 运行资源（exe、鲸鱼图、默认配置）
├── src/DshHudHotkey.cs  # 托盘助手源码（全局热键、窗口控制、鲸鱼渲染）
├── lib/index.js         # DSH 插件 Host 半边（复制资源 + 启停助手）
├── locale/              # 插件页显示名与描述（zh/en）
├── docs/                # 插件详情页与预览图
├── cordis.patch.yml     # 插件挂载声明
└── build.ps1            # 重新编译助手
```

## License

[MIT](LICENSE)
