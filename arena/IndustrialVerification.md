# Arena 阶段 1 实测

在 270 个正常模型中，兼容模式有 **261 个全部由生成类型完成往返（96.67%）**，比[旧版记录](../docs/Ap4Verification.md)的 227 个多 34 个，提高 12.59 个百分点。另有 6 个文件保留了未声明的记录，计入完整往返后为 **267/270（98.89%）**。严格模式为 224/270（82.96%）。三个数字对应不同的验收条件。

## 404 个原文件

| 组别 | 文件数 | 旧版往返 | Arena 严格 | 兼容且全部有生成类型 | 兼容含未知记录保留 |
|---|---:|---:|---:|---:|---:|
| 正常导出 | 270 | 227 | 224 | 261 | 267 |
| dodgy-step-files | 129 | 7 | 7 | 13 | 15 |
| stress | 5 | 2 | 2 | 4 | 4 |
| 总计 | 404 | 236 | 233 | 278 | 286 |
| 总通过率 | 100% | 58.42% | 57.67% | 68.81% | 70.79% |

[逐文件 TSV](results/industrial/models.tsv) 包含 808 行结果。两种模式中首次物化成功的文件全部通过后续检查。严格模式有 171 个文件、兼容模式有 118 个文件在 resolve 阶段失败。逐文件对照[历史结果](../docs/ap4/models.tsv)，旧版通过的 236 个文件在兼容模式下全部通过。没有重跑旧版，也没有从分母剔除失败模型。

### 正常文件与生成规模

| 固定长形式 | ENTITY | ENUMERATION | SELECT | 构建警告 / 错误 | 旧版 | 严格 | 兼容全类型 | 兼容总计 |
|---|---:|---:|---:|---:|---:|---:|---:|---:|
| AP203e1 | 254 | 10 | 32 | 0 / 0 | 13/21 | 13/21 | 17/21 | 21/21 |
| AP203e2 | 1006 | 23 | 143 | 0 / 0 | 10/23 | 10/23 | 23/23 | 23/23 |
| AP214 | 915 | 26 | 116 | 0 / 0 | 159/176 | 158/176 | 174/176 | 176/176 |
| AP242 | 2407 | 76 | 325 | 0 / 0 | 45/50 | 43/50 | 47/50 | 47/50 |

生成器按名称核对全部显式声明。枚举和 SELECT 别名不重复计数。每个实体生成扁平和局部布局，Complex 按记录组合。四个附加类型单独核对，未算入上表的固定声明。AP203e2 的 PRODUCT_CATEGORY_RELATIONSHIP 和 AP214 的 MECHANICAL_CONTEXT、DESIGN_CONTEXT 依据固定 AP203e1 声明。AP214 的 PRODUCT_TYPE 采用 [OCCT 7.8 的继承关系](https://github.com/Open-Cascade-SAS/OCCT/blob/V7_8_0/src/StepBasic/StepBasic_ProductType.hxx)，保留原实体名。仅允许兼容读写这些附加类型。

### 怎样解释通过

- 首次读取原文件，核对 FILE_SCHEMA 识别结果与审计归属，绑定所有顶层实例、局部记录和引用。写出后用同一词法器独立于生成字段布局对照原始 DATA，检查顺序、编号、参数嵌套、引用、字符串、二进制、枚举和标记。整数对整数按 Int64 比较，含 REAL 的数对按 double 位模式比较。允许名称大小写、短名展开、推断出的标签和显式别名解包，结构变化按解析通知队列核对。
- 在另一个 Arena 重读，比较头字段、顶层编号、种类及局部记录数。核对清单的实体和 Complex 总数，再写出要求字节完全一致。原文的注释、空白、转义写法与数字拼写允许规范化。
- 全类型列要求 stage 为 ok 且 opaque 为 0。兼容模式允许引用目标不满足声明类型，保留目标的真实类型和身份，调用者仍须用 TryAs 检查。267 个通过的正常模型中，15 个用到附加声明，1 个有短名，15 个放宽引用，10 个推断 SELECT，3 个报告收窄不符，1 个保留聚合内缺值，2 个解包别名。各类可能重叠。排除未知记录、放宽引用、收窄不符和聚合缺值后还有 **243/270**。推断标签不能证明原作者的语义意图。
- TSV 的各诊断列按首次解析事件计数，失败行只涵盖中止前的事件。opaque 包含未知局部记录。保留时解析其中的引用，重编号不会改动字符串和注释。6 个正常文件涉及 AP203e1 的颜色与样式、AP214 的 CC_DESIGN 和 AUTO_DESIGN 声明。
- 组合检查独立于读写，默认不开启阻断。完整通过文件中严格模式检查 8,660 条 Complex，兼容模式检查 11,143 条。各有 1 条违反组合规则，均为 conway_pcurve-basis-surfaces.stp 的 #70，PCURVE 与 SURFACE_CURVE 同时出现，违反固定 AP214 CURVE 的 ONEOF。TSV 的 violations 记录该结果。独立 SUBTYPE_CONSTRAINT 由测试 Schema 覆盖。
- 严格模式较旧版少通过的 3 个正常模型中，trj4_s1-ai-214 的 #729 在引用集合中含 $，pmix_tolerance_datum_basics 的 #36 和 bug33569 的 #54745 不满足子类收窄后的 items 类型。兼容模式均保留实际值并报告。

### 兼容模式剩余失败

| 正常文件 | 首个失败位置 |
|---|---|
| opencascade-dataset_bug32049_test.stp | #429 缺 DERIVED_UNIT 父记录 |
| FreeCAD-MBDWorkbench_MBDTest01_BL.stp | #1541 的 RUNOUT_ZONE_DEFINITION 只有两个参数，缺 orientation |
| opencascade-dataset_bug31685_2.stp | #3314 缺 ANNOTATION_OCCURRENCE 父记录 |

压力组 stepq_geometry.stp 的 #307 缺 GEOMETRIC_REPRESENTATION_ITEM。另有 114 个异常组文件失败，首个错误见 TSV。未补造父记录、字段或引用目标。

## 使用

```csharp
using var arena = new StepArena();
var ap = StepHeader.Read(path).ApplicationProtocol;
var notices = new List<ResolutionNotice>();
var graph = Part21<Model>.Resolve(arena, path, out var header,
    new StepResolveOptions(Compatible: true, Report: notices.Add));
header.Name = "subset.step";
var incoming = Part21<Model>.Referrers(graph, graph[0]);
var output = new System.Buffers.ArrayBufferWriter<byte>();
Part21<Model>.Write(output, [graph[0]], header,
    new StepWriteOptions(Renumber: true, IncludeReferences: true, Compatible: true));
```

示例假设文件有标准头、至少一个实体且已选定与 ap 匹配的生成 Model。默认保留原编号和输入顺序。闭包按根及字段顺序广度优先遍历，按地址去重，支持前向引用与环。自动编号从 1 开始，不修改对象。Referrers 可传第三个参数指定 INVERSE 名称，每次查询扫描图。Model.Inverses 和 Model.Redeclarations 可查元数据。组合可用 CombinationError 单独检查，也可通过读写选项 ValidateCombinations 拒绝不合法输入。

路径读取用只读文件映射和两遍扫描。输入文件在读取期间应保持稳定。无法直接映射的流以临时文件支撑第二遍，需足够磁盘空间，调用者保留流所有权。图、索引和顶层数组仍需随实例数增长。Reset 或 Dispose 后借用的 Visitor、引用和 Span 全部失效。单条记录及连续注释应能放进当前 Span 窗口，顶层编号为正 Int32。生成的 INTEGER 属性已改为 Int64，REAL 和 NUMBER 为有限 double。旧的 int 调用方需调整，生成源码和 Base 需一起重建。

覆盖范围为请求中的 [Part 21](https://www.steptools.com/stds/step/IS_final_p21e3.html) 实体交换和单份长形式。多 DATA 段读入同一图，写出合并为一段。没有覆盖外部引用、签名、全部 EXPRESS WHERE、派生公式求值、所有基数及必填性、几何有效性或任意精度数字。严格列表示默认类型绑定与词法检查，不能当作完整标准认证。

## 复现与证据

Linux x86-64，SDK 10.0.302，运行时 10.0.10。实现版本 `6311bd1`，验证程序 `a8dd8ce`。脚本复用项目的 [Schema 缓存与 SHA-256 校验](../tests/Corpus/audit/schemas.json)，逐文件验证清单散列，使用仓库外的新目录生成并以 -warnaserror 编译。实际使用已核对的本机缓存。原始 TSV 的 SHA-256 为 `df0603b61cb251548b41812b68f91ed7783a1f0eb4e830033a41d56853d78684`。

```sh
dotnet build arena/StepCodeDotNet.Arena.sln -c Release
dotnet test arena/StepCodeDotNet.Arena.sln -c Release
ARENA_LARGE_TEST=1 dotnet test arena/StepCodeDotNet.Arena.sln -c Release --no-build --filter FullyQualifiedName~WindowedMapping
python3 -B arena/Ap4/verify.py "$(mktemp -d)/run"
git diff --exit-code main -- src/ tests/ docs/
```

本次上述命令均退出 0。解决方案构建 0 警告、0 错误，21 项测试通过、0 跳过。单独大文件测试通过，5 段各 450 MiB 的稀疏注释跨越 2 GiB，验证 64 位偏移、跨窗口环引用和 Reset。该输入仅有 5 个节点，没有实测数千万实例的内存峰值。另运行现有 Arena 基准入口，65,536 个实例的校验与托管端交叉读写退出 0，未重新建立性能基线。四套 AP 验证命令退出 0 表示完成两种模式的全量统计，具体失败仍保留在表中。
