# STEP 解析回归

从仓库根目录使用 .NET 10 SDK 运行。Corpus 只面向 `net10.0`，离线读取随项目复制的数据。
选用 Release，避免 Debug 构建逐个打印 token。

```sh
# 默认运行全部公开模型和独立边界测试
dotnet test tests/Corpus/Corpus.csproj -c Release

# 解决方案入口，日常快速回归
dotnet test src/StepCodeDotNet.sln -c Release --filter Category=Smoke

# 只跑公开模型并查看逐例耗时
dotnet test tests/Corpus/Corpus.csproj -c Release --filter Category=Full --logger "console;verbosity=normal"

# 只跑手写的 Part 21 语法探针
dotnet test tests/Corpus/Corpus.csproj -c Release --filter Category=Boundary
```

`Full` 包含 [清单](data/manifest.json) 全部条目。标有 `smoke: true` 的 5 项同时属于
`Smoke`，覆盖三个 AP、三种来源、装配、有理样条及 `\X2\`，共 20,800 个实体。
两组模型数据互斥分配给两个 Theory，无筛选时每个文件对应一个测试用例。

每例先校验原始字节的 SHA-256，再从物理行首提取赋值编号，核对清单实体数。
逐条比较 `StepParser.Parse` 返回的编号和顺序，按 `ComplexExpress` 核对复杂实例数量，
同时用 `StepParser.Validate` 校验两项计数。所有固定样本的赋值均从独立行开始，新增文件时须复核这个条件。
测试范围不含复杂子项语义、引用解析、生成类构造或几何正确性。

## 公开模型覆盖

[来源、许可和新增文件校验值](data/SOURCES.md)对应 NIST 33 个、Adafruit 9 个、KiCad 4 个。
共 46 个文件，75,516,317 字节，842,752 个实体，其中 2,545 个复杂实例。

- AP203 有 16 个，AP214 有 12 个，AP242 有 18 个。按十进制大小划分，低于 100 KB 的有 9 个，100 KB 至不足 1 MB 的有 15 个，至少 1 MB 的有 22 个。
- 43 个原样本只有两个 AP214 文件含 `NEXT_ASSEMBLY_USAGE_OCCURRENCE`，共 6 条。
  新增 AP214 支架、线缆和 AP242 电路板后共 192 条。AP203 仍缺装配样本。
- 新增 354 条复杂实例，其中 186 条含变换的表示关系、57 条有理 B 样条曲线、25 条有理 B 样条曲面。
  对复杂赋值按顺序提取后接左括号的大写名称，原集有 39 种文本组合，新样本复现其中 8 种。
- 39 个文件有多行赋值，13 个含头部注释，6 个含 `\X2\`。在这些模型的 DATA 段未找到
  `\S\`、二进制字面量或块注释。

## 边界与已知问题

[独立手写探针](Part21BoundaryTests.cs)只检查 `\S\D` 原文、跨行空注释和 `"01234"` 之后的
引用以及下一条实体。它不计入公开模型或实体总数。用当前 Base 实测检查参数时，
`\S\D` 仍为原文，空注释产生两个多余的 `AsteriskExpress`，二进制字段被读成整数 1234。
单独以 `"0ABCD",#2`、`/* note */ #2` 或 `'a;b',#2` 作为 PROBE 参数时均报
`Invalid entity`。边界测试通过只说明所检查的相邻字段保留，不代表这些语法已正确解析。

## .NET 10 Release 基线

2026-12-27，Linux x64，SDK 10.0.302，运行时 10.0.10。测试项目已加入
`src/StepCodeDotNet.sln`。本次未调整 Base 的目标框架或解析器源码。
解决方案还原仍提示 Editor.Test 缺少生成的 `ap203.csproj`，不影响 Corpus 运行，
未验证 Editor.Test 或整套解决方案的构建。

| 上述命令 | 退出码 | 通过 | 耗时 |
| --- | ---: | ---: | --- |
| Smoke | 0 | 5/5 | 测试 627 ms |
| Boundary | 0 | 1/1 | 测试 20 ms |
| Full | 0 | 46/46 | 测试运行 1.6965 分钟，墙钟 102.81 s |
| 默认，测试代码 `81399f6` | 0 | 47/47 | 测试 1 分 46 秒，墙钟 107.83 s |

以上各次均无失败或跳过。Full 在提取共享的 `CapturedModel` 前运行，
随后在最终测试代码上核对了 Full 发现的 46 项，并无筛选复跑了所有测试。
下表取自 Full 的逐例日志，包含文件读取、校验和断言，供同机比较，未做 CPU 或分配归因。

| 慢样本 | 单例耗时 | 最长 COORDINATES_LIST 赋值 | 原始字节数（含分号） |
| --- | ---: | ---: | ---: |
| `nist_ftc_08_asme1_ap242-e2.stp` | 37 s | #1454 | 1,445,168 |
| `nist_stc_10_asme1_ap242-e2.stp` | 22 s | #1829 | 1,206,405 |
| `nist_ftc_11_asme1_ap242-e2.stp` | 16 s | #427 | 935,337 |
| `nist_stc_08_asme1_ap242-e3.stp` | 11 s | #1324 | 854,528 |

同次运行中，新增 Metro 电路板（325,046 个实体）约 1 s，线缆 265 ms，支架 20 ms。
后续性能测试可以分别跟踪大量短实体与单条长坐标表。
