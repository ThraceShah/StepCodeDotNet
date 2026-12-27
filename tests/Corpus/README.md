# STEP 实体计数回归测试

从仓库根目录运行独立测试项目。使用 Release 可以避免解析器在 Debug 下逐个打印 token。

```sh
dotnet test tests/Corpus/Corpus.csproj -c Release --logger "console;verbosity=normal"
```

每个 [清单](data/manifest.json) 条目生成一个 xUnit 用例。先校验原始文件的 SHA-256，再从全文按
`#[0-9]+\s*=` 独立计数，与 `StepParser.Resolve` 传给 `IStepObjCreator.CreateStepObjs` 的
`LineExpress` 数量比较。解析异常直接导致测试失败。当前样本的全文计数与行首赋值计数一致。
新增样本要检查字符串或注释中是否有形似赋值的文本。测试离线读取数据，不运行模型中的任何内容。

## 覆盖范围

- [来源与许可](data/SOURCES.md)包括 NIST 33 个、Adafruit 6 个、KiCad 4 个。
- AP203 共 16 个，AP214 共 10 个，AP242 共 17 个。
- 按十进制划分，小于 100 KB 的 9 个，100 KB 至不足 1 MB 的 14 个，至少 1 MB 的 20 个。最大 6,109,836 字节。
- FILE_NAME 中 Autodesk Translation Framework 有 6 个版本各 1 个，FreeCAD 和 kicad StepUp 各 2 个。NIST 的 33 个字段为空。
- 全部 43 个文件含复杂实例，共 2,191 条。36 个含多行实体，10 个含注释（包括头部），6 个含 `\X2\` 编码。未覆盖 `\S\`。

## 基线核查

解析器版本 e017bdd，SDK 10.0.302。本机只有 .NET 10.0.10 运行时，因此测试 net9.0 时显式设置了进程级运行时跨主版本选项。

```sh
dotnet test src/StepCodeDotNet.sln -c Release -p:NuGetAudit=false
DOTNET_ROLL_FORWARD=Major dotnet run --project src/StepCodeDotNet.Editor.Test -c Release --no-restore
cd tests/Corpus
dotnet build -c Release -p:NuGetAudit=false
DOTNET_ROLL_FORWARD=Major timeout 120 dotnet test -c Release --no-restore --logger "console;verbosity=normal"
```

原解决方案命令退出 0，仅还原项目，没有测试结果。Editor.Test 是硬编码 Windows 路径的控制台示例，
缺少 StepCodeDotNet.Gen/ap203/ap203.csproj，编译报 CS0234，退出 1，未进入解析。独立测试项目构建成功。

计数测试不验证复杂实例各子项、字符串解码、引用解析、几何或生成类构造。

语料测试退出 0，耗时 1.8570 分钟。通过清单为 [manifest.json](data/manifest.json) 的全部 43 项，
合计 441,723 个实体，失败 0，跳过 0，无已知计数失败。上面的 timeout 仅记录本次运行，慢机器可以直接使用文首命令。

耗时最长的是 `nist_ftc_08_asme1_ap242-e2.stp`（51 秒）和 `nist_stc_10_asme1_ap242-e2.stp`（23 秒）。
两者分别在 #1454 和 #1829 包含超过 1 MB 的 COORDINATES_LIST。
静态检查发现 GetNumberToken 每次匹配数字都对剩余字符调用 ToString()，长列表可能产生大量复制。
本次没有做分配采样，尚未确认耗时归因。
