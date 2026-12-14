# Kean TOTP 离线版

原作者：方木金 fangmujin。适用于 Windows 10/11，运行需 .NET Framework 4.8 或更新版本。

解压后双击 `KeanTOTP-Offline.exe`。点击“设置种子”，输入组织允许使用的标准 Base32 TOTP 种子。验证码每 30 秒更新，按登录页面提示手动输入当前六位码。如果登录失败，先检查 Windows 时间是否自动同步。

本程序采用 SHA-1，支持标准 Base32 手动配置、窗口置顶，以及设置、替换和清除单个种子。种子使用 Windows DPAPI 加密，保存在当前用户的 `%LOCALAPPDATA%\KeanTotpOffline\seed.dpapi`。更换电脑或 Windows 用户需要重新配置。清除操作只删除本地种子记录。

若组织的 Okta 策略允许标准第三方 TOTP，并提供兼容的 Base32 种子，可使用本程序计算验证码。Okta Verify 推送、FastPass 和设备注册请使用组织指定的认证器。旧版程序的数据文件需要保留时请留在原目录；本版本首次启动使用独立配置。

- [原始项目](https://github.com/Fangmujin/kean-okta-verify)
- [RFC 6238](https://datatracker.ietf.org/doc/html/rfc6238)
- [Okta 第三方 TOTP 认证器文档](https://help.okta.com/oie/en-us/content/topics/identity-engine/authenticators/google-authenticator.htm)

## 源码构建

从分支根目录用 PowerShell 执行 `./offline/build.ps1`。脚本使用 Windows 自带的 .NET Framework 编译器，运行 RFC 测试、存储回归检查和窗体启动检查，再在 `artifacts` 生成 ZIP 和 SHA-256 校验文件。
