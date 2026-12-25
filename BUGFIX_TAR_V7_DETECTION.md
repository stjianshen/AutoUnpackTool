# 拖入的 .tar 不被识别：V7 tar 没有 ustar 签名

## 现象

把 `课件_061.tar` 拖进窗口，列表里没有任何条目，日志只有「未检测到压缩文件」；
但同一个文件用 7-Zip 能正常打开（内含 `课件_061.7z`），解压也正常。
`课件_062.tar`、`课件_063.tar` 同样不被识别，而 `课件_068.tar`、`课件_090.tar`
等其它 tar 却能正常加入队列。

## 根因

`ArchiveDetector.IsArchiveFileByMagicNumber` 的 TAR 分支只认偏移 257 处的 `ustar` 签名。
`课件_061/062/063.tar` 是 **V7 tar**（老 tar 格式，magic 区为 0），没有 ustar 签名，
于是被判定成非压缩包。

实测三个文件的头部：

```
课件_061.tar | 偏移 257 = 00 00 00 00 00 | 校验和字段 = 0010014（八进制）= 4108
```

4108 正好等于整个 512 字节头的字节和（校验和字段按空格计）——是完全合法的 tar，
只是不带 ustar 签名。

历史上这里有过「扩展名是 .tar 且文件 ≥16 字节就放行」的宽松分支
（`git show 8d736b6^:MainWindow.xaml.cs` 里还留着注释「很多 TAR 文件不是标准的 ustar 格式，
所以扩展名匹配就放行」）。后来判定统一收口时把它删掉了，改成「不再仅凭扩展名+长度放行」。
这个方向是对的（改后缀的任意文件不该被当成压缩包），但把合法的 V7 tar 一起判死了。

## 修复

`Core/Services/ArchiveDetector.cs`：

- 对 `.tar` 扩展名的文件，ustar 签名不命中时，再验证 512 字节头自带的校验和：
  1. 名称字段（0..99）至少有一个非 0 字节（排除空 tar 的结束块）；
  2. 148..155 的八进制校验和可解析；
  3. 校验和等于整块 512 字节之和（校验和字段按 8 个空格计）；
     部分老实现按有符号字节求和，两种都接受，避免把合法包判死；
  4. 类型标志是合法值（NUL / 空格 / 数字 / 字母）。
- 校验和通过才算真 tar，因此没有退回「扩展名放行」的宽松判定：
  随机字节、纯文本、过小文件、全 0 文件即使命名成 `.tar` 仍然是 false。
- 同步更新了方法头注释与 `EXTENSION_MATCHING.md`、`QUICK_START_EXTENSION_MATCHING.md`
  里的 TAR 魔术数说明。

临时绕过办法（修复版本生效前）：勾选主界面的「强制解压模式(跳过检测)」，
拖入的文件会跳过检测直接进解压队列。

## 验证

用真实文件 + 构造用例跑 `IsArchiveFile`（临时控制台工程，`ProjectReference` 到 Core）：

| 文件 | 修复前 | 修复后 |
| --- | --- | --- |
| `课件_061.tar` / `062` / `063`（V7，无 ustar） | False | **True** |
| `课件_068/085/090/091.tar`（ustar） | True | True |
| bsdtar `--format v7` 生成的小 tar | False | **True** |
| bsdtar `--format ustar` / `--format gnutar` | True | True |
| 随机字节 / 纯文本 / 3 字节 / 全 0（都命名 `.tar`） | False | False |

7-Zip 对 V7 tar 的列表与解压此前就正常（`7z l 课件_062.tar` 能看到 `课件_062.7z`），
问题只在「判定」这一步，修复不涉及解压路径。

构建：`dotnet build .\AutoUnpackTool.sln -c Debug` 已成功生成，0 warning / 0 error；
新版本已生成到 `bin\Debug\net10.0-windows\AutoUnpackTool.exe`。
