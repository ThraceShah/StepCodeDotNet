using System.Buffers;

namespace StepCodeDotNet.Base;

public enum StepNumbering { Preserve, RequireExisting, Renumber }
public readonly record struct StepWriteOptions(StepNumbering Numbering = StepNumbering.Preserve,
    bool DiscoverReferences = false);

public ref partial struct StepWriter
{
    public readonly bool Discovering => output == null;

    public static void Write(string path, IReadOnlyList<IStepObj> objects, StepHeader header = null,
        StepWriteOptions options = default)
    {
        using var file = File.Create(path);
        Write(file, objects, header, options);
    }

    public static void Write(Stream target, IReadOnlyList<IStepObj> objects, StepHeader header = null,
        StepWriteOptions options = default)
    {
        using var sink = new StreamSink(target);
        Write(sink, objects, header, options);
    }

    public static void Write(IBufferWriter<byte> target, IReadOnlyList<IStepObj> objects, StepHeader header = null,
        StepWriteOptions options = default)
    {
        using var index = new InstanceIndex(Math.Min(objects.Count, 4_194_303) * 24 + 24);
        var map = new Graph(objects, index, options);
        var w = new StepWriter(target) { graph = map };
        w.Begin(header ?? new());
        for (int i = 0; i < map.Rows.Count; i++)
        {
            var row = map.Rows[i];
            w.StartLine(map.Id(row));
            w.Body(row);
            w.Raw(";\n"u8);
        }
        w.End();
    }

    private void Body(IStepObj row)
    {
        if (row is StepComplex complex)
        {
            Raw("("u8);
            foreach (var part in complex.Parts) part.WriteRecord(ref this);
            Raw(")"u8);
        }
        else ((StepEntity)row).WriteRecord(ref this);
    }

    public void Reference(IStepObj value)
    {
        if (value == null) { Raw("$"u8); return; }
        var row = Graph.Top(value);
        if (Discovering) graph.Enqueue(row);
        else
        {
            Byte((byte)'#');
            Integer(graph.Id(row));
        }
    }

    // Existing numbered lists need only the pooled ordinal index. Pay for an
    // identity map when discovering the closure or assigning new numbers.
    private sealed class Graph
    {
        public readonly IReadOnlyList<IStepObj> Rows;
        private readonly InstanceIndex index;
        private readonly Dictionary<IStepObj, int> assigned;
        private readonly List<IStepObj> queue;

        public static IStepObj Top(IStepObj obj) => obj switch
        {
            StepEntity { Owner: { } owner } => owner,
            StepComplex or StepEntity => obj,
            _ => throw new FormatException("Expected a generated entity or complex.")
        };

        public void Enqueue(IStepObj row)
        {
            if (assigned.TryAdd(row, 0)) queue.Add(row);
        }

        public Graph(IReadOnlyList<IStepObj> roots, InstanceIndex index, StepWriteOptions options)
        {
            this.index = index;
            if (options.Numbering is < StepNumbering.Preserve or > StepNumbering.Renumber)
                throw new ArgumentOutOfRangeException(nameof(options));
            if (options.DiscoverReferences)
            {
                assigned = new(roots.Count, ReferenceEqualityComparer.Instance);
                queue = new(roots.Count);
                for (int i = 0; i < roots.Count; i++) Enqueue(Top(roots[i]));
                var visitor = new StepWriter { graph = this };
                for (int i = 0; i < queue.Count; i++) visitor.Body(queue[i]);
                Rows = queue;
            }
            else Rows = roots;

            bool renumber = options.Numbering == StepNumbering.Renumber;
            bool needsIds = renumber;
            for (int i = 0; i < Rows.Count; i++)
            {
                var row = Rows[i];
                if (!ReferenceEquals(row, Top(row))) throw new FormatException("List must contain the owning complex.");
                if (renumber) continue;
                if (row.line_id > 0) index.Add(row.line_id, i);
                else if (row.line_id < 0 || options.Numbering == StepNumbering.RequireExisting)
                    throw new FormatException($"Missing positive instance number at row {i}.");
                else needsIds = true;
            }
            if (!needsIds) { assigned = null; return; }

            assigned ??= new(Rows.Count, ReferenceEqualityComparer.Instance);
            int next = 1;
            for (int i = 0; i < Rows.Count; i++)
            {
                var row = Rows[i];
                int id = row.line_id;
                if (renumber || id == 0)
                {
                    while (index.Contains(next)) next++;
                    id = next++;
                }
                if (assigned.GetValueOrDefault(row) != 0) throw new FormatException($"Repeated object at row {i}.");
                assigned[row] = id;
            }
        }

        public int Id(IStepObj row)
        {
            if (assigned == null)
            {
                int id = row.line_id;
                if (id > 0 && ReferenceEquals(Rows[index.Find(id)], row)) return id;
            }
            else if (assigned.TryGetValue(row, out int number)) return number;
            throw new FormatException($"Reference outside output set (source #{row.line_id}).");
        }
    }
}
