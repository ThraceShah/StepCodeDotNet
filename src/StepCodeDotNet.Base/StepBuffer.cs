using System.Buffers;
using System.Runtime.CompilerServices;

namespace StepCodeDotNet.Base;

// Most point/vector aggregates fit inline. Long lists borrow space until the
// closing delimiter and keep only the exact-sized array in the object graph.
public ref struct StepBuffer<T>
{
    [InlineArray(4)]
    private struct Small { private T first; }

    private Small small;
    private T[] rented;
    private int count;

    public void Add(T value)
    {
        if (count < 4) { small[count++] = value; return; }
        if (rented == null)
        {
            rented = ArrayPool<T>.Shared.Rent(16);
            ((ReadOnlySpan<T>)small).CopyTo(rented);
        }
        else if (count == rented.Length)
        {
            var next = ArrayPool<T>.Shared.Rent(checked(count * 2));
            rented.CopyTo(next, 0);
            Return();
            rented = next;
        }
        rented[count++] = value;
    }

    public readonly T[] ToArray() => rented == null
        ? ((ReadOnlySpan<T>)small)[..count].ToArray() : rented.AsSpan(0, count).ToArray();

    private void Return() => ArrayPool<T>.Shared.Return(rented, RuntimeHelpers.IsReferenceOrContainsReferences<T>());

    public void Dispose()
    {
        if (rented != null) Return();
        this = default;
    }
}
