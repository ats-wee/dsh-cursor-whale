# 构建记录 / Build record

本仓库在 npm 包内附带预编译的 Windows 助手 `app/DSH-Hotkey.exe`。本文件把该二进制与源码、工具链绑定，便于核对发布包。

## 对应版本

- npm：`dsh-cursor-whale@0.2.2`
- 源码：`src/DshHudHotkey.cs`
  SHA-256 `f156c588acff12671c5a8e971ecbd67145e7a388ad1bca21a1d80123002c9adf`
- 发布包内二进制：`app/DSH-Hotkey.exe`
  SHA-256 `c925500e2d763c6f1486429c880a40cf4232e4209e7f5a5fe361470fb83c0bce`
  大小 39,424 字节

## 工具链

- Windows 11 x64
- .NET Framework 4.x 自带编译器：`C:\Windows\Microsoft.NET\Framework64\v4.0.30319\csc.exe`，版本 `14.8.10001.0`
- 无 NuGet 依赖；除系统程序集外只引用 `System.Windows.Forms.dll` 与 `System.Drawing.dll`
- 不执行任何安装脚本

## 构建命令

即仓库根目录的 `build.ps1`：

```
csc /nologo /target:winexe /r:System.Windows.Forms.dll /r:System.Drawing.dll /out:app\DSH-Hotkey.exe src\DshHudHotkey.cs
```

## 复核方法

1. 检出对应提交，确认 `src/DshHudHotkey.cs` 的 SHA-256 与上面一致；
2. 运行 `./build.ps1`；
3. 将新产物与发布包内 `app/DSH-Hotkey.exe` 对比。

注意：该 Framework 版 `csc` 不支持 `/deterministic`，PE 头时间戳与模块 MVID 每次构建都会变化。实测同一份源码连续两次构建，在 39,424 字节中仅 47 字节不同，且全部落在时间戳/MVID 区域，其余字节一致。因此请按"除这两处外逐字节一致"来判断，而不是比较整个文件的哈希。
