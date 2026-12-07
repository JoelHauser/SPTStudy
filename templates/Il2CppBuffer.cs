using System;
using Il2CppInterop.Runtime.InteropTypes.Arrays;

namespace @NAMESPACE@
{
    /// <summary>
    /// A growable list kept in an IL2CPP array, for mesh data rebuilt every frame. On IL2CPP the
    /// Mesh setters take Il2CppStructArray, and converting a C# List each frame would allocate a new
    /// IL2CPP array every time; this one is reused, written in place through its indexer (a direct
    /// memory write, no native call).
    ///
    /// Careful with the hand-over on Unity 6000.5: the ranged Mesh.SetVertices / SetColors / SetNormals /
    /// SetTangents (array, start, length) wrappers have invalid IL and throw InvalidProgramException
    /// (docs/04, trap 27). Ranged SetUVs and SetTriangles work. For vertices and colours, use the
    /// property setters (mesh.vertices / mesh.colors32). Those upload the whole backing array, so start the
    /// capacity small (it doubles as needed) rather than at a worst case: unused tail slots are never indexed
    /// and draw nothing, but they are uploaded every time. Grow the vertex, colour and UV buffers in step
    /// (same starting capacity, same number of Adds) so their lengths always match.
    /// </summary>
    internal sealed class Il2CppBuffer<T> where T : unmanaged
    {
        public Il2CppStructArray<T> Array { get; private set; }

        public int Count { get; private set; }

        public Il2CppBuffer(int capacity)
        {
            Array = new Il2CppStructArray<T>(Math.Max(4, capacity));
        }

        public T this[int index]
        {
            get => Array[index];
            set => Array[index] = value;
        }

        public void Clear() => Count = 0;

        public void Add(T value)
        {
            if (Count == Array.Length)
            {
                var bigger = new Il2CppStructArray<T>(Array.Length * 2);
                for (int i = 0; i < Count; i++)
                {
                    bigger[i] = Array[i];
                }
                Array = bigger;
            }
            Array[Count++] = value;
        }
    }
}
