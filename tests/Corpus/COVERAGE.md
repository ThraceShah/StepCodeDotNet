# 四版本 EXPRESS 与 Complex 覆盖率

基线为 `3d49133` 的 46 份文件。扩充后 **317 份不同 SHA-256**，共 98,359,679 字节，
1,290,651 条实例，含 8,221 条 Complex。新增 22,843,362 字节，保留上游原文。
跨 AP 的原始名称并集从 253 增至 365，至少在对应 AP 命中过一次声明的名称从 252 增至 356，
独立组合从 33 增至 56。各 AP 的新增组合有交集，不能直接相加。

| 版本 | 文件 | ENTITY 命中率（前） | ENTITY 命中率（后） | 缺口 | Complex 实例 | 部件名称 | 组合 |
|---|---:|---:|---:|---:|---:|---:|---:|
| AP203e1 | 3 → 11 | 50/254 (19.69%) | 93/254 (36.61%) | 161 | 31 → 65 | 10 → 13 | 6 → 7 |
| AP203e2 | 13 → 18 | 131/1006 (13.02%) | 131/1006 (13.02%) | 875 | 172 → 196 | 17 → 17 | 7 → 7 |
| AP214 | 12 → 225 | 77/915 (8.42%) | 236/915 (25.79%) | 679 | 172 → 5144 | 25 → 44 | 8 → 33 |
| AP242 | 18 → 63 | 229/2407 (9.51%) | 267/2407 (11.09%) | 2140 | 2170 → 2816 | 59 → 60 | 33 → 36 |

**分开看异常样本。** 129 份来自 dodgy-step-files 的文件专为暴露互操作缺陷而构造。
它们通过本库语法树往返，可能包含缺部件、错误继承或无效几何。排除这些文件的
`exports` 组（原库、公开 CAD 数据及普通测试件，含 STEPcode 的 styled item 单例）
有 188 份，293 个原始名称、38 种组合。各 AP 的文件数 / 命中 / 组合如下。

| AP203e1 | AP203e2 | AP214 | AP242 |
|---:|---:|---:|---:|
| 4 / 84 / 7 | 17 / 131 / 7 | 140 / 149 / 15 | 27 / 230 / 34 |

FreeCAD 的 `as1-ac-214_small.stp` 实际为 AP203e1，含 5 个装配使用关系。
AP214 新增引线、注释、文档标识与单位等。AP242 新增 38 个声明命中，其中 37 个仅由异常样本新增。
AP203e2 新增 D2MI 四件和 Lh052，未发现新的实体或组合。库外 STEP Tools 三个 AP203e2 文件也没有补齐此缺口。

## 统计口径

[审计入口与固定来源](audit/README.md)和[摘要](audit/schemas.json)可重现以下分母。
统计全部 ENTITY（含抽象声明）。ENUMERATION 和 SELECT 分别统计类型声明，不从未定型的
词法值猜测使用率。多继承按直接父类数大于一统计。SUPERTYPE 按实体头显式出现统计，两栏可重叠。

| 版本 | EXPRESS 快照 | ENTITY | ENUMERATION | SELECT | 多继承 | SUPERTYPE |
|---|---|---:|---:|---:|---:|---:|
| AP203e1 | N916，STEPcode 修改过一个条件分支 | 254 | 10 | 32 | 8 | 39 |
| AP203e2 | N2635 | 1006 | 23 | 143 | 92 | 117 |
| AP214 | AP214E3_2010 | 915 | 26 | 116 | 63 | 108 |
| AP242 | N11521 | 2407 | 76 | 325 | 248 | 287 |

按 FILE_SCHEMA 标识分类，AP214 含 217 个 AUTOMOTIVE_DESIGN、2 个 CC1 和 6 个 CC2。
同一 AP 不同修订使用同一固定分母。分子取简单实例名与 Complex 最外层部件名的并集，
再与声明求交。基线 AP203e1 的 59 个名称中有 9 个显示样式相关名称未声明，AP214 的
79 个中有 MECHANICAL_CONTEXT 和 PRODUCT_TYPE 未声明。原始名仍在报告中。
组合按部件名排序，排除嵌套的类型参数，计实际文本出现，不推断合法组合总数。
审计 JSON 的 definitions、files、baseline、exports 和 all 可查全部声明、来源文件、原始组合、
未知名称、未覆盖清单和语法缺口。这里的覆盖率不证明符合某个修订的全部规则。

## Part 21 语法

下表为含该特性的文件数，前 → 后。只统计 DATA 内的标记，头部块注释另列。
多行指井号至分号间有换行，嵌套聚合要求存在两层匿名聚合。多处出现只算一个文件。

| 版本 | `\S\` | `\X2\` | `\X4\` | 二进制 | 块注释 | 多行 | 嵌套聚合 | `*` | `$` | 头注释 |
|---|---:|---:|---:|---:|---:|---:|---:|---:|---:|---:|
| AP203e1 | 0→0 | 0→0 | 0→0 | 0→0 | 0→4 | 0→4 | 2→2 | 3→10 | 3→10 | 0→7 |
| AP203e2 | 0→0 | 0→0 | 0→0 | 0→0 | 0→1 | 11→15 | 4→4 | 13→18 | 13→17 | 0→5 |
| AP214 | 0→2 | 0→1 | 0→0 | 0→0 | 0→13 | 12→132 | 2→42 | 12→218 | 12→218 | 10→187 |
| AP242 | 0→0 | 6→6 | 0→0 | 0→0 | 0→5 | 16→26 | 18→30 | 18→63 | 18→63 | 3→47 |

公开样本仍缺有效 `\X4\` 和二进制往返。[独立边界测试](Part21BoundaryTests.cs)单测这些值，
包括补充平面字符。这些结果不合并到上表。原有 manifest 的 comments 计全文件开注释标记，口径不同。

## 筛选与复验

[来源和许可](data/SOURCES.md)逐项关联[清单](data/manifest.json)。
候选初筛按大小、来源、AP 和独立行号检查，再按来源分组调用[贪心选择](audit/greedy.py)。
每次选择后更新按 AP 的命中频次，新增实体、组合和语法分别给 1、5、4 分。
同分优先单位体积内稀有特性多的文件（频次倒数之和除以字节数平方根），饱和后也保留
多种导出器及规模。Adafruit 的 AP242 与 AP214 子池分别限 12 MB 和 9 MB，KiCad 限 6 MB。
异常样本单列，排除上游隔离目录。入库总增量约 21.8 MiB。未将来源许可不清的硬件供应商模型入库。

```sh
(cd tests/Corpus/audit && python3 -m unittest)
python3 tests/Corpus/audit/audit.py --out /tmp/coverage.json
dotnet test tests/Corpus/Corpus.csproj -c Release
tests/Corpus/audit/external/run.sh mfcad /tmp/step-mfcad
```

更多外部数据、许可条件和实测结果见[库外评测](audit/external/README.md)。
.NET SDK 10.0.302，Linux x64。初选 333 项失败 21，补选 318 项失败 1，测试均返回 1。
[失败明细](audit/rejected.tsv)保留候选摘要和实际错误。NIST 904 的 Materials 后是单反斜杠，
Schenkel 的 X2 使用小写十六进制。另有悬空引用、重复部件、额外括号和多参数 typed parameter，
见 [Part 21 表 2、表 3 及参数文法](https://www.steptools.com/stds/step/IS_final_p21e3.html)。
未确认需要修改 Parser 或 Writer 的缺陷。没有改写原文或降低断言。最终无筛选运行退出 0，
318/318 通过，无跳过。317 个模型均校验 SHA、实例编号和顺序、Validate 计数，
Parse → Write → Re-Parse 后逐字段比较头部，递归比较全部实例、Complex 部件、列表和浮点位模式。
另 1 项独立语法探针。没有执行几何或强类型语义验收。

## 每个 AP 新出现的 Complex 组合

下面按部件名列出新增组合，括号内为一份入库见证。优先列普通样本，`zellyn_` 表示仅见于异常样本。

### AP203e1（1）

- `REPRESENTATION_RELATIONSHIP+REPRESENTATION_RELATIONSHIP_WITH_TRANSFORMATION+SHAPE_REPRESENTATION_RELATIONSHIP` （`freecad_as1-ac-214_small.stp`）

### AP203e2（0）

无新增。

### AP214（25）

- `ANNOTATION_CURVE_OCCURRENCE+ANNOTATION_OCCURRENCE+DRAUGHTING_ANNOTATION_OCCURRENCE+GEOMETRIC_REPRESENTATION_ITEM+LEADER_CURVE+REPRESENTATION_ITEM+STYLED_ITEM` （`stepcode_io1-cm-214.stp`）
- `ANNOTATION_OCCURRENCE+ANNOTATION_SYMBOL_OCCURRENCE+DRAUGHTING_ANNOTATION_OCCURRENCE+GEOMETRIC_REPRESENTATION_ITEM+LEADER_TERMINATOR+REPRESENTATION_ITEM+STYLED_ITEM+TERMINATOR_SYMBOL` （`stepcode_io1-cm-214.stp`）
- `ANNOTATION_OCCURRENCE+ANNOTATION_TEXT_OCCURRENCE+DRAUGHTING_ANNOTATION_OCCURRENCE+GEOMETRIC_REPRESENTATION_ITEM+REPRESENTATION_ITEM+STYLED_ITEM` （`stepcode_io1-cm-214.stp`）
- `AREA_UNIT+NAMED_UNIT+SI_UNIT` （`zellyn_U020.stp`）
- `BEZIER_SURFACE+BOUNDED_SURFACE+B_SPLINE_SURFACE+B_SPLINE_SURFACE_WITH_KNOTS+GEOMETRIC_REPRESENTATION_ITEM+REPRESENTATION_ITEM+SURFACE` （`zellyn_Gn110.stp`）
- `BOUNDED_CURVE+B_SPLINE_CURVE+B_SPLINE_CURVE_WITH_KNOTS+CURVE+RATIONAL_B_SPLINE_CURVE+REPRESENTATION_ITEM` （`zellyn_Gn023.stp`）
- `B_SPLINE_CURVE+B_SPLINE_CURVE_WITH_KNOTS+RATIONAL_B_SPLINE_CURVE` （`zellyn_Gn099.stp`）
- `B_SPLINE_CURVE_WITH_KNOTS+RATIONAL_B_SPLINE_CURVE` （`zellyn_Ad059.stp`）
- `B_SPLINE_SURFACE+B_SPLINE_SURFACE_WITH_KNOTS+GEOMETRIC_REPRESENTATION_ITEM+RATIONAL_B_SPLINE_SURFACE+REPRESENTATION_ITEM` （`zellyn_Gn132.stp`）
- `B_SPLINE_SURFACE+B_SPLINE_SURFACE_WITH_KNOTS+GEOMETRIC_REPRESENTATION_ITEM+RATIONAL_B_SPLINE_SURFACE+REPRESENTATION_ITEM+SURFACE` （`zellyn_Gn117.stp`）
- `B_SPLINE_SURFACE+B_SPLINE_SURFACE_WITH_KNOTS+RATIONAL_B_SPLINE_SURFACE` （`zellyn_Gn176.stp`）
- `B_SPLINE_SURFACE+B_SPLINE_SURFACE_WITH_KNOTS+RATIONAL_B_SPLINE_SURFACE+REPRESENTATION_ITEM+SURFACE` （`zellyn_Gn164.stp`）
- `B_SPLINE_SURFACE+B_SPLINE_SURFACE_WITH_KNOTS+REPRESENTATION_ITEM+SURFACE` （`zellyn_Gn021.stp`）
- `CONVERSION_BASED_UNIT+LENGTH_UNIT+NAMED_UNIT` （`stepcode_dm1-id-214.stp`）
- `CONVERSION_BASED_UNIT+MASS_UNIT+NAMED_UNIT` （`stepcode_dm1-id-214.stp`）
- `CONVERSION_BASED_UNIT+NAMED_UNIT+PLANE_ANGLE_UNIT` （`stepcode_dm1-id-214.stp`）
- `DERIVED_UNIT+FORCE_UNIT+NAMED_UNIT` （`zellyn_U026.stp`）
- `DERIVED_UNIT_ELEMENT+NAMED_UNIT` （`zellyn_Ad026.stp`）
- `GEOMETRIC_REPRESENTATION_CONTEXT+GLOBAL_UNIT_ASSIGNED_CONTEXT+REPRESENTATION_CONTEXT` （`zellyn_N048.stp`）
- `GEOMETRIC_REPRESENTATION_CONTEXT+PARAMETRIC_REPRESENTATION_CONTEXT+REPRESENTATION_CONTEXT` （`stepcode_as1-oc-214.stp`）
- `GEOMETRIC_REPRESENTATION_CONTEXT+REPRESENTATION_CONTEXT` （`zellyn_A119.stp`）
- `GEOMETRIC_REPRESENTATION_ITEM+REPRESENTATION_ITEM+STYLED_ITEM` （`zellyn_Ad026.stp`）
- `NAMED_UNIT+SI_UNIT+THERMODYNAMIC_TEMPERATURE_UNIT` （`zellyn_U042.stp`）
- `NAMED_UNIT+SI_UNIT+TIME_UNIT` （`zellyn_U042.stp`）
- `NAMED_UNIT+SI_UNIT+VOLUME_UNIT` （`zellyn_U020.stp`）

### AP242（3）

- `GEOMETRIC_REPRESENTATION_CONTEXT+GLOBAL_UNIT_ASSIGNED_CONTEXT+REPRESENTATION_CONTEXT` （`stepcode_test_ap242_styled_item.stp`）
- `GEOMETRIC_REPRESENTATION_CONTEXT+PARAMETRIC_REPRESENTATION_CONTEXT+REPRESENTATION_CONTEXT` （`zellyn_Tsh250.stp`）
- `MEASURE_REPRESENTATION_ITEM+MEASURE_WITH_UNIT+REPRESENTATION_ITEM` （`zellyn_Pmi163.stp`）
