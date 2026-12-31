# Part 21 复杂实例

解决方案和生成项目都使用 .NET 10。生成项目需要在空目录重新生成，旧创建器、AST 绑定接口和 `StepComplex.Expression` 已移除。生成器输出项目文件、`Schema.g.cs` 和与其配套的 Base 程序集。不同 EXPRESS 定义的标量拥有独立的值类型，可通过 `Value` 读取。

## 读取入口

以下入口都接受文件路径或 UTF-8 `ReadOnlySpan<byte>`。文件入口将整个文件读入池化缓冲区，调用结束时归还。

`StepParser.Validate(path)` 仅检查 DATA 实例语法、编号唯一性和局部记录重名，返回实例和复杂实例计数。引用是否存在及类型是否符合 schema 由物化器检查。

`StepParser.Parse(path)` 无需 schema。通过 `document[id].Body` 取得 `ComplexExpress`，其中 `Parts` 保存有序局部记录。`Args` 和 `ExpressList` 使用数组。字符串已解码，二进制值首位是填充位数。`SourceText` 记录原始实例文本快照，属性变更不会更新该快照。

`StepMaterializer<StepObjCreator>.Resolve(path)` 使用生成的 schema。每个编号对应一个顶层对象。以测试中的单位为例，调用方可使用以下代码。

```csharp
var objects = StepMaterializer<StepObjCreator>.Resolve(path);
foreach (var complex in objects.OfType<StepComplex>())
{
    if (complex.HasPart<ILength_unit>() && complex.TryGetPart<ISi_unit>(out var si))
        Console.WriteLine($"#{complex.line_id} {si.prefix} {si.name}");
}
```

- `StepComplex.Parts` 是按文件顺序排列的 `ReadOnlySpan<StepEntity>`。物化时，缺省与派生值均映射到目标类型的默认值，同时为写出保留 `$` 和 `*` 标记。可选标量和枚举使用可空类型。未计算 EXPRESS 派生公式。
- 内联聚合使用数组，命名聚合通过 `Items` 访问数组。纯实体 SELECT 使用接口。含值的 SELECT 属性为生成的只读结构体，实体成员通过 `Reference` 读取，值成员用 `Is_length_measure` 检查后读取 `As_length_measure.Value`。读取错误分支会抛出 `InvalidOperationException`。
- `StepMaterializer<T>` 先分配全部对象和局部实体，再绑定属性。前向引用和环引用复用同一对象。局部实体共享顶层编号，`StepEntity.Owner` 指向所属复杂实例。
- 普通实体按父类优先的顺序读取属性，公共祖先只出现一次。复杂实例只读取每条局部记录自己声明的属性，继承属性的读写转发到声明它的局部实体。
- 按实体接口查询优先返回精确声明的记录。多个局部实体都符合 SELECT 时返回文件顺序中的首个匹配项。每个聚合引用只产生一个元素。缺少匹配时，`TryGetPart` 返回 false，`GetPart` 抛出 `KeyNotFoundException`，文件引用绑定失败则抛出 `FormatException`。
- 未知实体、缺失父记录、参数数量错误、悬空或类型不匹配的引用会中止物化。仅需检查不完整或未知 schema 的文件时可直接使用语法入口。

## Part 21 写出

生成项目须用本版生成器和 Base 重新生成。实体基类构造、类型声明和 `StepReader.Missing(out char token)` 已更新。以下入口的第一个参数可用文件路径、可写 `Stream` 或 `IBufferWriter<byte>`。流由调用者关闭。路径会创建或截断目标文件，失败可能留下部分输出。

```csharp
var doc = StepParser.Parse("input.step");
StepWriter.Write("copy.step", doc);
StepWriter.Write(stream, doc, doc.Header with { Name = "修订版" });

var graph = StepMaterializer<StepObjCreator>.Resolve("input.step");
StepObjCreator.Write("graph.step", graph, doc.Header);
StepObjCreator.Write(buffer, [graph[0]], doc.Header,
    new StepWriteOptions(StepNumbering.Renumber, DiscoverReferences: true));
```

- 文档写出读取当前参数数组，保留三个标准 HEADER 记录、实例顺序、编号、局部顺序、参数类型和引用。输出为单 DATA 段，空白、注释、换行、转义写法及实数拼写重新生成。扩展 HEADER 记录不受支持。仅提供 DATA 时，默认头使用 UTC 时间与 `UNKNOWN`，实际交换时应指定 `StepHeader.Schemas`。生成入口省略整个头时使用 schema 名大写。强类型物化只返回对象，保留输入头需显式传入。
- 单条记录和参数可用 `new StepWriter(buffer)` 后调用 `Line` 或 `Parameter`，最后调用 `Flush()` 提交尾部。片段没有全局编号表。完整文档检查编号和引用，`StepDocument` 可用 `IEnumerable<LineExpress>` 构造。
- 强类型也可直接调用 `StepWriter.Write`。默认按给定顶层列表输出，拒绝指向表外对象的引用，即使其编号与表内对象相同。`DiscoverReferences: true` 按根、局部记录和字段顺序广度优先发现对象，以引用身份去重。指向局部实体的引用使用其 Owner。可通过 `StepComplex.Create(0, ...)` 组合未编号的独立局部实体，传入顺序即输出顺序。
- `Preserve` 预留正编号，按顺序为零编号分配最小可用正整数。`RequireExisting` 要求每个顶层对象已有唯一正编号。`Renumber` 从 1 重新编号。编号仅作用于本次输出。新实体可在初始化时设置 `line_id`。
- 生成代码按字段类型直接调用写出方法。标量 SELECT 保留类型标签，实体 SELECT 使用引用。属性赋值会清除读取时的缺失标记。数组标记按数组身份和下标弱关联，非默认值优先。若将缺失的数组项原位改成其类型默认值（例如 0），还需调用 `StepBuffer<REAL>.ClearMarker(array, index)`，或更换数组。写出不求值 EXPRESS 派生公式，也不验证完整 schema 约束。

## 验证范围

从仓库根目录执行。

```sh
dotnet build src -c Release
dotnet test src -c Release --no-build
dotnet run --project src/StepCodeDotNet.Editor.Test -- stepfiles/cube.STEP
```

`GeneratedSchemaTests` 使用手写的托管 schema 子集，调用生产生成器，在临时目录编译生成项目及强类型调用代码 `Consumer.cs`，再运行调用代码。测试读取 SolidWorks 完整文件的语法，并物化单位、上下文及不确定度相关记录。NIST 曲线摘录包含原始曲线和三个控制点，来源与原文件摘要见夹具注释。

使用 `dotnet run -c Release --project src/Exp2CSharp -- path/to/input.exp path/to/output` 直接生成，再用 `dotnet build path/to/output -c Release` 编译。纯托管前端读取单个长形式 SCHEMA，项目名和命名空间末段取声明名的小写形式。无需原生 express 库。父类有同名字段时通过各自声明接口访问。命名聚合在混合 SELECT 中作为值分支使用，`Reference` 只用于实体。

托管前端面向 Part 21 存储声明。SELF 限定重声明保留原声明槽位和类型，不额外验证类型收窄。聚合边界、UNIQUE、WHERE、函数和规则不求值。不支持跨 schema 导入。四份完整长形式和 404 个模型的独立验证见 [AP 验证报告](../docs/Ap4Verification.md)。

字符串指令和打印控制符的依据见 [ISO 10303-21 第 6.4.3 节和第 13 章](https://www.steptools.com/stds/step/IS_final_p21e3.html)。
