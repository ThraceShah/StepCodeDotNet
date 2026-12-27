using System.Buffers;

namespace StepCodeDotNet.Base;

public interface IStepSchema
{
    static abstract StepEntity Create(ReadOnlySpan<byte> keyword);
    static abstract void Bind(int kind, StepEntity entity, ref StepReader reader, scoped StepBinding binding);
}

public readonly ref struct StepBinding
{
    private readonly IStepObj[] instances;
    private readonly InstanceIndex index;

    internal StepBinding(IStepObj[] objects, InstanceIndex ids)
    {
        instances = objects;
        index = ids;
    }

    public T Resolve<T>(int id) where T : class
    {
        var obj = instances[index.Find(id)];
        if (obj is T direct) return direct;
        if (obj is StepComplex complex && complex.TryGetPart<T>(out var part)) return part;
        throw new FormatException($"#{id} does not match {typeof(T).Name}.");
    }
}

public static class StepMaterializer<T> where T : struct, IStepSchema
{
    private readonly record struct Row(IStepObj Object, int Start, int Length, int Body);

    public static IStepObj[] Resolve(string path) => StepInput.Load<IStepObj[]>(path, Resolve);

    public static IStepObj[] Resolve(ReadOnlySpan<byte> bytes)
    {
        using var ids = new InstanceIndex(bytes.Length);
        var statements = new Statements(bytes);
        var pool = ArrayPool<Row>.Shared;
        var rows = pool.Rent(Math.Clamp(bytes.Length / 64, 16, 262144));
        int count = 0;
        List<StepEntity> parts = null;
        try
        {
            // Only identify the records here. Argument decoding is deferred until
            // every forward reference (including every partial record) exists.
            while (statements.Next(out var reader))
            {
                int size = reader.rest.Length;
                int id = reader.Header();
                ids.Add(id, count);
                int body = size - reader.rest.Length;
                IStepObj obj;
                if (reader.Take('('))
                {
                    parts ??= new(8);
                    parts.Clear();
                    do
                    {
                        var part = Create(ref reader, id);
                        foreach (var other in parts)
                            if (other.Kind == part.Kind) throw reader.Expected("unique partial record");
                        parts.Add(part);
                        reader.SkipGroup();
                    } while (!reader.Take(')'));
                    reader.Require(';');
                    obj = new StepComplex(id, parts.ToArray());
                }
                else
                {
                    obj = Create(ref reader, id);
                    body = size - reader.rest.Length;
                }
                if (count == rows.Length)
                {
                    var next = pool.Rent(checked(count * 2));
                    rows.CopyTo(next, 0);
                    pool.Return(rows, true);
                    rows = next;
                }
                rows[count++] = new(obj, statements.Offset(bytes.Length), statements.Original.Length, body);
            }

            var result = new IStepObj[count];
            for (int i = 0; i < count; i++) result[i] = rows[i].Object;
            var binding = new StepBinding(result, ids);
            foreach (ref readonly var row in rows.AsSpan(0, count))
            {
                var input = statements.Normalize(bytes.Slice(row.Start, row.Length));
                var reader = new StepReader(input[row.Body..], row.Object.line_id);
                if (row.Object is StepComplex complex)
                {
                    reader.Require('(');
                    foreach (var part in complex.Parts)
                    {
                        reader.Name();
                        T.Bind(part.Kind, part, ref reader, binding);
                    }
                    reader.Require(')');
                }
                else
                {
                    var entity = (StepEntity)row.Object;
                    T.Bind(entity.Kind, entity, ref reader, binding);
                }
                reader.Require(';');
            }
            return result;
        }
        finally
        {
            pool.Return(rows, true);
            statements.Dispose();
        }
    }

    private static StepEntity Create(ref StepReader reader, int id)
    {
        var entity = T.Create(reader.Name());
        entity.line_id = id;
        return entity;
    }
}
