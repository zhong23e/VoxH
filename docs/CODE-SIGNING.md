# 代码签名策略 · Code signing policy

> 状态：正在准备申请 SignPath Foundation 免费开源签名。获批并完成配置之前，发布包仍未签名。
>
> Status: preparing an application to SignPath Foundation. Release packages remain unsigned until it is approved and configured.

获批后：Free code signing provided by [SignPath.io](https://about.signpath.io), certificate by [SignPath Foundation](https://signpath.org).

## 签名范围 · What is signed

- 只签名本仓库源码经 GitHub Actions 自动构建出的 VoxH 程序和安装包，不签名第三方上游二进制文件。
- 每次发布都需要审批人手动批准签名。
- Only VoxH binaries and packages built by GitHub Actions from this repository are signed. Upstream third-party binaries are not signed with this certificate. Every release requires manual approval.

## 团队角色 · Team roles

| 角色 / Role | 成员 / Members |
| :--- | :--- |
| 提交者与审查者 / Committers and reviewers | [zhong23e](https://github.com/zhong23e) |
| 审批人 / Approvers | [zhong23e](https://github.com/zhong23e) |

外部贡献者的每个拉取请求都须经上述成员审查后才能合并。所有成员的 GitHub 和 SignPath 账号均启用多因素认证。

Every pull request from outside contributors is reviewed by a team member before merging. All members use multi-factor authentication for GitHub and SignPath.

## 隐私 · Privacy policy

This program will not transfer any information to other networked systems unless specifically requested by the user or the person installing or operating it.

除非用户主动选择，VoxH 不向其他网络系统发送信息：

- 仅本地模式下，音频只在本机处理。
- 云端模式只把音频发送给用户自己选择并填写密钥的识别服务（千问、豆包、Deepgram 或自定义服务），各服务的数据处理遵循其自身隐私政策。
- 备用云端、千问热词上传、GitHub 更新检查均默认关闭，可随时在设置中关闭。

详见 [隐私与安全](../SECURITY.md)。Details: [Privacy and security](../SECURITY.md).

## 卸载 · Uninstall

安装版通过 Windows「已安装的应用」卸载；便携版退出后删除程序文件夹即可。详见 [升级、卸载与恢复](INSTALL.md)。

Installed builds are removed from Windows **Installed apps**. Portable builds can be removed by deleting the folder after exiting. See [Upgrade, remove and restore](INSTALL.md).
