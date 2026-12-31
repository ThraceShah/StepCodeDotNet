using System.Buffers;

namespace StepCodeDotNet.Arena;

// Bound the dense table by input size, never by an untrusted line id.
// Entries are borrowed addresses only during a single read or write.
internal sealed unsafe class EntityIndex : IDisposable
{
    private readonly nint[] dense;
    private Dictionary<int, nint> sparse;

    internal EntityIndex(int estimate)
    {
        dense = ArrayPool<nint>.Shared.Rent(Math.Clamp(estimate, 64, 4_194_304));
        Array.Clear(dense);
    }

    internal bool TryAdd(int id, StepEntityRef entity)
    {
        if (id >= dense.Length) return (sparse ??= []).TryAdd(id, (nint)entity.Raw);
        if (id <= 0 || dense[id] != 0) return false;
        dense[id] = (nint)entity.Raw;
        return true;
    }

    internal bool TryGetValue(int id, out StepEntityRef entity)
    {
        nint address = (uint)id < dense.Length ? dense[id] : sparse?.GetValueOrDefault(id) ?? 0;
        entity = new((void*)address);
        return address != 0;
    }

    public void Dispose() => ArrayPool<nint>.Shared.Return(dense, clearArray:true);
}
