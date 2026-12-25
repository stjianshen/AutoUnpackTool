# 第三方声明

AutoUnpackTool 的源码以 MIT 许可发布，详见 [LICENSE](LICENSE)。

## NuGet 依赖

以下依赖随程序一起编译 / 分发，均为 MIT 许可（依据各 NuGet 包元数据中的 `license type="expression"` 字段）：

| 组件 | 版本 | 许可 | 项目主页 |
| --- | --- | --- | --- |
| WPF-UI | 4.3.0 | MIT | <https://github.com/lepoco/wpfui> |
| CommunityToolkit.Mvvm | 8.4.0 | MIT | <https://github.com/CommunityToolkit/dotnet> |
| Microsoft.Extensions.DependencyInjection | 10.0.0 | MIT | <https://github.com/dotnet/runtime> |
| System.Text.Encoding.CodePages | 10.0.5 | MIT | <https://github.com/dotnet/runtime> |

各项目的完整许可文本与版权声明以对应仓库 / NuGet 包为准。

## 7-Zip

本程序通过命令行调用用户自行安装的 **7-Zip**（`7z.exe`）。7-Zip 不随本仓库或任何发布资产分发。
7-Zip 的许可为 GNU LGPL（含 unRAR 限制），详见 <https://www.7-zip.org/license.txt>。
