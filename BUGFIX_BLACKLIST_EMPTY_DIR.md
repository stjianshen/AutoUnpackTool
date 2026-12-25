# 黑名单删掉文件后残留空目录，产物停在双层嵌套里

## 现象

拖入一个文件夹扫描时，命中黑名单规则的文件会被删除；但装着这些文件的目录（目录名同样命中规则，
例如解压残留的空壳 / 推广目录）在文件删光以后仍作为空目录留在原地。
随后智能路径扁平化要求「只有一个子目录且其中没有其它内容」，这个空目录会破坏条件，
最终产物可能一直停在多出一层的嵌套目录里，而不是被提升到顶层。

## 根因

`FileCollector.ScanDirectoryForArchives` 扫描拖入的文件夹时，对每个命中黑名单的**文件**调用
`BlacklistService.DeleteBlacklistedFile`，但没有清理因此变空的目录。`BlacklistService` 也缺少
「只删空目录」的入口。如果直接复用递归删除命中目录的方法（`DeleteBlacklistedFilesUnderDirectory`），
又会把用户自己素材目录里恰好重名、但仍有内容的文件夹整棵删掉，风险不可接受。

## 修复

- `Core/Services/BlacklistService.cs` 新增 `DeleteBlacklistedEmptyDirectories(string rootDir)`：
  - 黑名单总开关 `SkipBlacklist` 打开或没有启用规则时直接返回 0；
  - 只枚举 `rootDir` 的子孙目录，根目录自身不参与判删；
  - 从最深的目录开始处理（子目录先删，命中的父目录才可能变空）；
  - 仅当目录名命中规则**且**目录为空时才调用 `TryDeleteEmptyDirectory`；
    命中但仍有内容的目录保留并记入日志；
  - 日志分别汇报删除 / 保留数量。
- `Core/Services/FileCollector.cs` 在候选文件筛选（黑名单删除）之后调用该方法：
  先删文件、再清空目录，顺序不能反过来。

## 验证

- `dotnet build .\AutoUnpackTool.sln -c Debug`：0 warning、0 error。
- 临时断言工程（`obj\verify-release`，跑完已删除）共 28 条断言全部通过，其中黑名单部分验证：
  - 空且命中通配符的目录被删除；命中但仍有内容的目录保持原样；
  - 嵌套的空命中目录由深到浅删除（子目录、父目录都被清理）；
  - 未命中的空目录、停用规则命中的目录、根目录自身均不删除；
  - `SkipBlacklist=true` 时整轮清理不执行。
