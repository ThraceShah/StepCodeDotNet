# 路线 A 的图访问、物化与写出

本机 65,536 实例环图上，路线 A 纯遍历用时从 5.066 降到 1.847 ms，约为原吞吐的 **2.74 倍**。写出为 **1.53 倍**。文件物化加遍历的中位耗时只降低 **5.2%**，两组区间重叠（托管 55.797–84.816 ms，Arena 58.541–60.986 ms）。五轮样本不足以断言加载有稳定优势。重复读取同一张图的场景更值得继续验证。

## 计时结果

基线源码为 main `f7296d7`，实验代码为 `6786da2126dcf6d5aa443577a730a055a0e74792`。两条路线均在同机 Linux x86-64、Ryzen 7 7840HS、.NET SDK 10.0.302、Microsoft.NETCore.App 10.0.10、Release、关闭分层编译下执行。托管先跑，Arena 后跑，各自启动独立进程，退出码均为 0。未锁频、未绑定核。

| 阶段 | 实现 | ms | MB/s | 实例/s | 线程分配 B | 进程托管分配 B | GC 0/1/2 |
|---|---|---:|---:|---:|---:|---:|---:|
| 文件物化加遍历 | 托管 | 62.294 | 83.57 | 1,052,044 | 21,758,584 | 21,759,928 | 16/15/4 |
| 文件物化加遍历 | Arena | 59.052 | 88.16 | 1,109,805 | 1,574,808 | 1,574,808 | 0/0/0 |
| 纯遍历 | 托管 | 5.066 | 1,027.68 | 12,936,950 | 0 | 0 | 0/0/0 |
| 纯遍历 | Arena | 1.847 | 2,817.88 | 35,472,801 | 0 | 0 | 0/0/0 |
| 写出 | 托管 | 14.454 | 353.40 | 4,534,265 | 80 | 80 | 0/0/0 |
| 写出 | Arena | 9.468 | 539.51 | 6,922,061 | 32 | 32 | 0/0/0 |

[托管逐轮 CSV](results/pooled/managed.csv) 和 [Arena 逐轮 CSV](results/pooled/arena.csv) 中，各指标独立取中位数，GC 使用五轮增量之和。每项预热两次、强制完整 GC 一次、连续测五次。线程和进程分别取 GC.GetAllocatedBytesForCurrentThread 和 GC.GetTotalAllocatedBytes(true) 增量。MB 按十进制，遍历用原输入字节折算，写出用实际编码长度。进程托管分配在物化加遍历阶段减少 92.8%，仍包含顶层引用数组、构建列表、页目录等。

## 同一张图存活时的内存

| 实现 | 托管堆 B | Arena 已用 B | Arena 页容量 B | 堆加页容量 B | 工作集 B | 私有内存 B |
|---|---:|---:|---:|---:|---:|---:|
| [托管](results/pooled/managed.memory) | 34,418,016 | 0 | 0 | 34,418,016 | 100,237,312 | 133,251,072 |
| [Arena](results/pooled/arena.memory) | 11,080,096 | 13,107,200 | 13,369,344 | 24,449,440 | 90,734,592 | 125,296,640 |

在物化计时完成后另读一张图，纯遍历前调用 GC.GetTotalMemory(true)，再读取 WorkingSet64 与 PrivateMemorySize64。原始 memory 行依次为路线、输入字节、托管堆、UsedBytes、AllocatedBytes、工作集、私有内存。UsedBytes 含 8 字节对齐，页容量为实际向 AlignedAlloc 请求的总字节数，未计原生分配器内部开销。页内剩余 262,144 B。堆加页容量低 29.0%，工作集低 9.5%，私有内存低 6.0%。后两者是整体进程快照，包含运行时、代码和池等影响，不能相互叠加或当成峰值。

首轮 `86ebd53` 的 [托管](results/managed.csv) 和 [Arena](results/arena.csv) 数据及其 [托管快照](results/managed.memory)、[Arena 快照](results/arena.memory) 保留原字节。首轮直接构建 Release 基准项目，两进程均退出 0。Arena 每次写出分配 2,112,200 B。最终版改用按输入规模限制的池化原生地址数组，超大编号使用稀疏字典，保留重复编号、悬空引用与表外引用检查。池保留会增加存活堆，不能把分配降幅等同于内存降幅。

## 负载和校验

[基准程序](StepCodeDotNet.Arena.Benchmarks/Program.cs) 复用 [Workload.cs](../tests/Benchmarks/Workload.cs) 的图构造、托管遍历和计时逻辑。两套生成器读取同一个 [perf EXPRESS](StepCodeDotNet.Arena.Benchmarks/schema.exp)，含 ITEM、SHAPE、MESH、TAG 和 256 个 FEATURE 子类。每对实例含一个普通实体和一个四部件 Complex，共 32,768 对，末端指回首对。两个进程分别按同一公式生成 5,206,040 B 的文件。

- 物化计时包含热缓存文件读取、分配、引用绑定和遍历。Arena 每轮新建并在计时内 Dispose，托管回收由 GC 调度。纯遍历每轮重新绑定 Visitor，未缓存槽位指针数组。
- 两侧检查父部件、链接身份、环、颜色及数值和。所有物化和遍历轮次校验和均为 1,074,462,720。
- 写出复用 ArrayBufferWriter，核对长度。托管写出 5,107,922 B，Arena 写出 5,107,893 B。两侧各自重读并交叉物化、遍历，均在计时外。Arena 输出由托管端重写，从 DATA 到文件末尾逐字节一致。HEADER 元数据不同。
- 同一解决方案构建中曾发现外部引用被 MSBuild 选成 Debug，已在基准项目传递配置。最终工作树和从实验提交提取的干净源码目录均执行下列构建和测试，退出码均为 0，构建 0 警告、0 错误，测试 12 通过、0 跳过。两处基准输出目录的托管 Base DLL 均与对应 Release 产物通过 cmp 比对。

## 复现

在仓库根目录执行，输出写到新临时目录。构建会把生成源码放在各项目 obj 目录。

```sh
set -e
dotnet build arena/StepCodeDotNet.Arena.sln -c Release
dotnet test arena/StepCodeDotNet.Arena.sln -c Release
out=$(mktemp -d)
bin=arena/StepCodeDotNet.Arena.Benchmarks/bin/Release/net10.0
cmp "$bin/StepCodeDotNet.Base.dll" src/StepCodeDotNet.Base/bin/Release/net10.0/StepCodeDotNet.Base.dll
for route in managed arena; do
  DOTNET_TieredCompilation=0 dotnet "$bin/StepCodeDotNet.Arena.Benchmarks.dll" "$route" \
    >"$out/$route.csv" 2>"$out/$route.memory"
done
echo "$out"
git diff --exit-code main -- src/ tests/ docs/
```

## 实现与使用边界

[生成器](Exp2CSharp.Arena/Emitter.cs) 独立演进仓库的 EXPRESS 前端，[读写器](StepCodeDotNet.Arena.Base/Part21.cs) 复用了原 UTF-8 词法与数字格式化逻辑。以 `dotnet run -c Release --project arena/Exp2CSharp.Arena -- input.exp output.g.cs` 生成源文件，在允许 unsafe 的 net10.0 项目中引用 Arena.Base 编译。生成的 Model 用静态分派，Part21&lt;Model&gt;.Resolve 先分配实体与有序部件，再绑定参数和引用。

普通实体将父类优先、共同祖先去重后的槽位展开。Complex 根保留有序局部指针表，每个局部只存本地槽位。实体 Visitor 是可复制的普通只读结构体，Raw 指向根，其他 N 个指针指向值。绑定时按 Kind 和声明部件定位，访问时直接解引用，写入同时清除字段的缺失标记。SELECT 持有实体根或带类型标签的值地址。以下代码使用测试 schema。

```csharp
using var arena = new StepArena();
var graph = Part21<Model>.Resolve(arena, "NistCurve.step");
var knots = graph[0].As<B_spline_curve_with_knotsVisitor>();
int degree = knots.degree;
var measure = arena.Make<Length_measureVisitor>();
measure.Value = 7.5;
var choice = new Measure_valueVisitor(measure);
Part21<Model>.Write(output, graph); // output 为 IBufferWriter<byte>
```

- Arena 由单线程显式持有并释放。Reset 或 Dispose 后所有副本、指针及嵌套切片立即失效，跨函数或 LINQ 使用须保证所有者仍存活。无逐对象回收和悬空指针保护。宽实体的 Visitor 复制成本随字段数增加。
- [测试](StepCodeDotNet.Arena.Tests/GraphTests.cs) 读取 SolidWorks cube 的五条单位与上下文相关记录，以及仓库 NIST 曲线摘录的全部四条记录。另测菱形继承、环与前向引用、嵌套聚合、SELECT、字符串与 Unicode 转义、构造、共享字段修改、稀疏编号、错误输入、二次写出字节一致。未整文件物化 cube，未跑四份大型 AP 生成编译、全语料、峰值内存或并发测试。
- 实验实现面向单 DATA 段和正编号，写出使用固定 HEADER 模板。未实现输入头保留、自动编号、引用闭包发现、完整 EXPRESS 约束、派生公式、聚合元素级缺失标记或全部字符页指令。现有托管 API 在这些功能中的覆盖面及生命周期便利性仍有优势。此负载不能推断大型 AP 中生成代码体积、JIT 开销或整文件性能。
