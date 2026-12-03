# MSIX 打包与 Microsoft Store 提交

## 生成安装包

```powershell
build-installer.bat                          :: 先生成 dist-installer\
msix\build-msix.ps1 -Version 1.6.1.0         :: 输出 release\Easy-ClipBoard_1.6.1.0_x64.msix
```

脚本会复制 `dist-installer\`、`Assets\` 和清单到临时 `payload\`，调用 `makeappx pack`。
`makeappx.exe` / `signtool.exe` 来自 NuGet 包 `Microsoft.Windows.SDK.BuildTools`，
默认路径为 `..\.tools\msix\buildtools\bin\10.0.28000.0\x64\`。

## 提交到 Microsoft Store

1. 在 Partner Center 保留应用名称，取得 **Identity Name**、**Publisher**、**PublisherDisplayName**。
2. 用商店的值重新打包（清单里的值只是本地占位）：

   ```powershell
   msix\build-msix.ps1 -Version 1.6.1.0 `
       -IdentityName "12345Publisher.Easy-ClipBoard" `
       -Publisher "CN=xxxxxxxx-xxxx-xxxx-xxxx-xxxxxxxxxxxx"
   ```

3. 在 Partner Center 上传 `release\Easy-ClipBoard_1.6.1.0_x64.msix`。商店会重新签名，无需自备代码签名证书。
4. 隐私政策必须是**公网可访问的 HTTPS 页面**。当前仓库为私有，`PRIVACY.md` 的 GitHub 链接无法公开访问；需要公开仓库、使用 GitHub Pages，或把声明托管到其他静态站点。

## 本地安装测试

自签名证书必须被系统信任（需要管理员）：

```powershell
Import-Certificate -FilePath msix\dev.cer -CertStoreLocation Cert:\LocalMachine\TrustedPeople
Add-AppxPackage -Path release\Easy-ClipBoard_1.6.1.0_x64.msix
```

`dev.cer` 由开发证书导出；重新生成证书后需要重新导入。

## MSIX 版行为差异

- 开机自启使用 `uap5:StartupTask`（TaskId `EasyClipBoardStartup`），不写注册表 Run 项。
- `%APPDATA%` 被重定向到 `%LOCALAPPDATA%\Packages\<包标识>\LocalCache\Roaming\Easy-ClipBoard\`。
- 卸载或重置应用时，包容器内的历史、图片和设置由 Windows 删除。
