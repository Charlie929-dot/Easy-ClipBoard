# MSIX 打包与 Microsoft Store 提交

商店只使用 MSIX。仓库不再生成 per-machine 的 EXE 安装包，`installer.iss` 只负责普通桌面版（当前用户、`%LOCALAPPDATA%`）。

## 生成安装包

```bat
build-msix.bat              :: 发布到 dist-msix\，输出 release\Easy-ClipBoard_1.8.2.0_x64.msix
build-msix.bat 1.8.3.0      :: 指定版本
```

脚本会先 `dotnet publish` 出自包含单文件版本到 `dist-msix\`，再把 payload、`Assets\` 和清单复制到临时 `payload\`，调用 `makeappx pack`。
`makeappx.exe` / `signtool.exe` 来自 NuGet 包 `Microsoft.Windows.SDK.BuildTools`，本仓库放在 `..\.tools\msix\buildtools\bin\10.0.26100.0\x64\`；没有时会退回已安装的 Windows SDK。

## 提交到 Microsoft Store

1. 在 Partner Center 保留应用名称，取得 **Identity Name**、**Publisher**、**PublisherDisplayName**。
2. 用商店的值重新打包（清单里的值只是本地占位）：

   ```powershell
   msix\build-msix.ps1 -Version 1.8.2.0 `
       -IdentityName "12345Publisher.Easy-ClipBoard" `
       -Publisher "CN=xxxxxxxx-xxxx-xxxx-xxxx-xxxxxxxxxxxx"
   ```

   如果已经跑过 `build-msix.bat`，`dist-msix\` 可以直接复用，不必重新发布。

3. 在 Partner Center 上传 `release\Easy-ClipBoard_1.8.2.0_x64.msix`。商店会重新签名，无需自备代码签名证书。
4. 隐私政策必须是**公网可访问的 HTTPS 页面**。当前仓库为私有，`PRIVACY.md` 的 GitHub 链接无法公开访问；需要公开仓库、使用 GitHub Pages，或把声明托管到其他静态站点。

## 本地安装测试

自签名证书必须被系统信任（需要管理员）：

```powershell
Import-Certificate -FilePath msix\dev.cer -CertStoreLocation Cert:\LocalMachine\TrustedPeople
Add-AppxPackage -Path release\Easy-ClipBoard_1.8.2.0_x64.msix
```

`dev.cer` 由开发证书导出；重新生成证书后需要重新导入。不签名也能打包，只是本机 `Add-AppxPackage` 会拒绝安装，提交商店不受影响。

## MSIX 版行为差异

- 开机自启使用 `uap5:StartupTask`（TaskId `EasyClipBoardStartup`），不写注册表 Run 项。
- `%APPDATA%` 被重定向到 `%LOCALAPPDATA%\Packages\<包标识>\LocalCache\Roaming\Easy-ClipBoard\`。
- 首次启动时会把桌面版真实目录 `%USERPROFILE%\AppData\Roaming\Easy-ClipBoard` 的历史按哈希合并进包容器，并可从 `Win+V` 历史补一次；此后两个版本各自保存，互不覆盖。
- 卸载或重置应用时，包容器内的历史、图片和设置由 Windows 删除。
