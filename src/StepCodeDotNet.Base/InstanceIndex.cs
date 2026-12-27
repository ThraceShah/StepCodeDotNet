using System.Buffers;

namespace StepCodeDotNet.Base;

// Store ordinal + 1 so zero means absent. Cap dense memory by input size,
// never by the largest (possibly adversarial) instance identifier.
internal sealed class InstanceIndex : IDisposable
{
    private readonly int[] ordinals;
    private Dictionary<int, int> sparse;

    public InstanceIndex(int bytes)
    {
        ordinals = ArrayPool<int>.Shared.Rent(Math.Clamp(bytes / 24, 64, 4_194_304));
        Array.Clear(ordinals);
    }

    public void Add(int id, int ordinal)
    {
        if (id < ordinals.Length)
        {
            if (ordinals[id] == 0)
            {
                ordinals[id] = ordinal + 1;
                return;
            }
        }
        else if ((sparse ??= []).TryAdd(id, ordinal + 1)) return;
        throw new FormatException($"Duplicate instance #{id}.");
    }

    public bool Contains(int id) => id < ordinals.Length ? ordinals[id] != 0 : sparse?.ContainsKey(id) == true;

    public int Find(int id)
    {
        int value = id < ordinals.Length ? ordinals[id] : sparse?.GetValueOrDefault(id) ?? 0;
        if (value == 0) throw new FormatException($"Unresolved reference #{id}.");
        return value - 1;
    }

    public void Dispose() => ArrayPool<int>.Shared.Return(ordinals);
}
