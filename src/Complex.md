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

- `StepComplex.Parts` 是按文件顺序排列的 `ReadOnlySpan<StepEntity>`。只有语法树保留 `$` 与 `*` 的区别。物化时，缺省与派生值均映射到目标类型的默认值。可选标量和枚举使用可空类型。未计算 EXPRESS 派生公式。
- 内联聚合使用数组，命名聚合通过 `Items` 访问数组。纯实体 SELECT 使用接口。含值的 SELECT 属性为生成的只读结构体，实体成员通过 `Reference` 读取，值成员用 `Is_length_measure` 检查后读取 `As_length_measure.Value`。读取错误分支会抛出 `InvalidOperationException`。
- `StepMaterializer<T>` 先分配全部对象和局部实体，再绑定属性。前向引用和环引用复用同一对象。局部实体共享顶层编号，`StepEntity.Owner` 指向所属复杂实例。
- 普通实体按父类优先的顺序读取属性，公共祖先只出现一次。复杂实例只读取每条局部记录自己声明的属性，继承属性的读写转发到声明它的局部实体。
- 按实体接口查询优先返回精确声明的记录。多个局部实体都符合 SELECT 时返回文件顺序中的首个匹配项。每个聚合引用只产生一个元素。缺少匹配时，`TryGetPart` 返回 false，`GetPart` 抛出 `KeyNotFoundException`，文件引用绑定失败则抛出 `FormatException`。
- 未知实体、缺失父记录、参数数量错误、悬空或类型不匹配的引用会中止物化。仅需检查不完整或未知 schema 的文件时可直接使用语法入口。

## 验证范围

从仓库根目录执行。

```sh
dotnet build src -c Release
dotnet test src -c Release --no-build
dotnet run --project src/StepCodeDotNet.Editor.Test -- stepfiles/cube.STEP
```

`GeneratedSchemaTests` 使用手写的托管 schema 子集，调用生产生成器，在临时目录编译生成项目及强类型调用代码 `Consumer.cs`，再运行调用代码。测试读取 SolidWorks 完整文件的语法，并物化单位、上下文及不确定度相关记录。NIST 曲线摘录包含原始曲线和三个控制点，来源与原文件摘要见夹具注释。

实际从 EXPRESS 文件生成还需要与主机匹配的原生 express 库。仓库中的 Windows x64 DLL 无法在 Linux 上直接加载。托管测试不验证原生解析、完整 AP schema 的生成或 EXPRESS 约束求值。

字符串指令和打印控制符的依据见 [ISO 10303-21 第 6.4.3 节和第 13 章](https://www.steptools.com/stds/step/IS_final_p21e3.html)。
