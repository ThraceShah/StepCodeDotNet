namespace StepCodeDotNet.Base;

public abstract class StepMaterializer : IStepObjCreator
{
    public abstract StepEntity Create(string keyword);
    public abstract object ReadScalar(Type target, IExpress value);
    public abstract object ReadTyped(EntityExpress value, StepBinding binding);

    public IStepObj[] CreateStepObjs(List<LineExpress> lines)
    {
        var map = new Dictionary<int, IStepObj>(lines.Count);
        var result = new IStepObj[lines.Count];
        // Allocate every part before binding any reference, including cycles.
        for (int i = 0; i < lines.Count; i++)
        {
            var (id, body) = lines[i];
            if (body is ComplexExpress complex)
                result[i] = new StepComplex(id, complex, this);
            else
            {
                var entity = Create(((EntityExpress)body).EntityName);
                entity.line_id = id;
                result[i] = entity;
            }
            if (!map.TryAdd(id, result[i])) throw new FormatException($"Duplicate instance #{id}.");
        }

        var binding = new StepBinding(this, map);
        for (int i = 0; i < lines.Count; i++)
        {
            if (result[i] is StepComplex complex)
            {
                for (int j = 0; j < complex.Parts.Count; j++)
                    complex.Parts[j].Bind(complex.Expression.Parts[j], binding);
            }
            else ((StepEntity)result[i]).Bind((EntityExpress)lines[i].Body, binding);
        }
        return result;
    }
}

public sealed class StepBinding(StepMaterializer schema, IReadOnlyDictionary<int, IStepObj> instances)
{
    public T Read<T>(IExpress value)
    {
        if (value is DollarExpress or AsteriskExpress) return default;
        if (value is RefExpress reference)
        {
            int id = reference.RefLineNumber;
            if (!instances.TryGetValue(id, out var obj))
                throw new FormatException($"Unresolved reference #{id}.");
            if (obj is T direct) return direct;
            if (obj is StepComplex complex && complex.TryGetPart<T>(out var part)) return part;
            throw new FormatException($"#{id} does not match {typeof(T).Name}.");
        }

        var type = Nullable.GetUnderlyingType(typeof(T)) ?? typeof(T);
        object result = value switch
        {
            EntityExpress typed => schema.ReadTyped(typed, this),
            EnumExpress("U") when type == typeof(LOGICAL) => LOGICAL.UNKNOWN,
            BooleanExpress b when type == typeof(LOGICAL) => b.Value ? LOGICAL.TRUE : LOGICAL.FALSE,
            EnumExpress e when type.IsEnum && Enum.TryParse(type, e.Value, true, out var item) => item,
            _ => schema.ReadScalar(type, value)
        };
        if (result is T match) return match;
        throw new FormatException($"Cannot bind {value} to {typeof(T).Name}.");
    }

    public static List<T> ReadList<T>(IExpress value, Func<IExpress, T> read) => value switch
    {
        DollarExpress or AsteriskExpress => null,
        ListExpress list => list.ExpressList.ConvertAll(x => read(x)),
        _ => throw new FormatException($"Expected list of {typeof(T).Name}, got {value}.")
    };
}
