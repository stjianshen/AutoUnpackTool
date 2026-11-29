# 根输出目录被扁平化后丢失解压节点标记，阶段4 把图片合并进父目录

## 现象

`002.gz`（实为 RAR5，内含 `002\002\[HuaYan花の颜] 2016.09.02 Vol.002 黄歆苑\`）解压完成后：

1. 阶段3 先把内层 `002` 扁平化，得到 `H:\3d\015-huayan\002\[HuaYan花の颜] ...`（这一步正确）。
2. 随后阶段3 又把**输出根目录** `H:\3d\015-huayan\002` 整个扁平化掉，内容被提升到
   `H:\3d\015-huayan\[HuaYan花の颜] ...`（根目录消失，内容升到父目录）。
3. 阶段4 判断 `H:\3d\015-huayan` 只剩 1 个子目录、且没有散落的非压缩包文件，
   于是把该子目录里的 41 张 jpg + `cover.jpg` 全部合并进 `H:\3d\015-huayan`，
   并删除空掉的 `[HuaYan花の颜] ...`。

最终图片直接散落在批量目录（root）里，且每个顶级 FileItem 的 `FinalOutputPath`
指向已被删除的 `H:\3d\015-huayan\002`。

日志中的对应证据：

- `[批量智能路径] 检测到可扁平化: 002 -> [HuaYan花の颜] ...`（第二次，源目录是根）
- `记录扁平化映射: H:\3d\015-huayan\002 -> H:\3d\015-huayan\[HuaYan花の颜] ...`
- `[阶段4] 归档父目录仅有1个子目录 '[HuaYan花の颜] ...' ... 将子目录内容合并入父目录`
- `[状态更新] [DEBUG] outputDir(计算值)=H:\3d\015-huayan\002, 存在=False`

## 根因

`SmartPathService.ExtractedDirectoryNodes` 只登记每个压缩包的**输出根目录**
（`ExtractionPipeline` 解压成功后 `TryAdd(outputDir)`），从不登记根目录下面的中间层/叶子目录。
它们只靠后序遍历的 `isInExtractedTree` 继承“属于解压树”这一状态。

`FlattenDirectory` 原本只把**子目录**（`childDir`）的标记迁移到提升后的最终路径：

```csharp
if (_extractedDirectoryNodes.ContainsKey(childDir)) { ... 迁移到 tempPath / finalPath ... }
```

而“根输出目录被整体提升”这一次，登记在册的是 `parentDir`（即 `...\002`），不是 `childDir`。
于是：

1. `parentDir` 被 `Directory.Delete` 删除时，它唯一的标记也被 `TryRemove` 掉；
2. 提升出来的 `H:\3d\015-huayan\[HuaYan花の颜] ...` 没有被登记。

阶段4 的守卫正是用这个集合判断“唯一子目录是不是阶段3 的产物”
（`ExtractionPipeline` 约 1232 行：`_extractedDirectoryNodes.ContainsKey(soleSubDir)`）。
标记丢了，守卫必然为 false，就把阶段3 的成果当成普通残留目录合并进了父目录。

注意：根目录“改名提升”本身是设计行为（`SMART_PATH_TESTING.md` 场景1 的
`test_content_folder`，以及阶段4 注释里“保留 [しゅにち関数...] 名字”都依赖它），
本次不改变该策略，只修复标记丢失。

## 修复

`Core/Services/SmartPathService.cs` → `FlattenDirectory`：

1. 进入时记录父目录是否是登记的解压节点：
   `bool parentWasExtractedNode = _extractedDirectoryNodes.ContainsKey(parentDir);`
2. 重命名成功后，若父目录是解压节点，则把最终路径登记进集合：

```csharp
if (parentWasExtractedNode && !_extractedDirectoryNodes.ContainsKey(finalPath))
    _extractedDirectoryNodes.TryAdd(finalPath, 0);
```

这样阶段4 的守卫能命中，保留 `[HuaYan花の颜] ...` 目录，不再把图片摊进
`H:\3d\015-huayan`；`FindFinalFlattenedPath` 也能通过扁平化映射返回仍然存在的最终路径。

## 验证

- `dotnet build .\AutoUnpackTool.sln -c Debug` 编译通过（0 error）。
- 临时控制台工程（`ProjectReference` 到 `Core`）复现日志结构：
  `015-huayan\002\002\[HuaYan...]\*.jpg`，只登记 `015-huayan\002`，调用
  `ProcessSmartPathBatchAsync`。修复后 5 项断言全部通过：
  - 内容提升到父目录且保留内容目录名；
  - 原输出根目录 `002` 已删除；
  - 最终路径带解压节点标记；
  - 扁平化映射指向最终路径；
  - 阶段4 的“1 个子目录 + 已登记”守卫成立（会跳过合并）。
