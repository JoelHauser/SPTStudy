using System.Reflection.Metadata;
using System.Reflection.Metadata.Ecma335;
using System.Reflection.PortableExecutable;
// Counts, per method of a built plugin, the call sites into Unity value-type math (Mathf, Vector2/3/4, Color,
// Color32, Quaternion, Matrix4x4, Rect). On IL2CPP each of these is an il2cpp_runtime_invoke with a boxed
// result (see callees.cs): cheap on Mono, expensive in a loop here.
//   dotnet run unitymath.cs -- <plugin.dll> [top]
var types = new HashSet<string> { "Mathf", "Vector2", "Vector3", "Vector4", "Vector2Int", "Vector3Int", "Color", "Color32", "Quaternion", "Matrix4x4", "Rect", "Bounds" };
// Members that are plain field access or constants in the interop: not calls.
int top = args.Length > 1 ? int.Parse(args[1]) : 25;
using var fs = File.OpenRead(args[0]);
using var pe = new PEReader(fs);
var md = pe.GetMetadataReader();

(string type, string member)? Target(EntityHandle h)
{
    if (h.Kind == HandleKind.MethodSpecification) h = md.GetMethodSpecification((MethodSpecificationHandle)h).Method;
    if (h.Kind != HandleKind.MemberReference) return null;
    var r = md.GetMemberReference((MemberReferenceHandle)h);
    if (r.Parent.Kind != HandleKind.TypeReference) return null;
    var tr = md.GetTypeReference((TypeReferenceHandle)r.Parent);
    if (md.GetString(tr.Namespace) != "UnityEngine") return null;
    var tn = md.GetString(tr.Name);
    return types.Contains(tn) ? (tn, md.GetString(r.Name)) : null;
}

var perMethod = new List<(string method, int count)>();
var perTarget = new Dictionary<string, int>();
foreach (var th in md.TypeDefinitions)
{
    var t = md.GetTypeDefinition(th);
    string tname = md.GetString(t.Name);
    if (!t.GetDeclaringType().IsNil) tname = md.GetString(md.GetTypeDefinition(t.GetDeclaringType()).Name) + "." + tname;
    foreach (var mh in t.GetMethods())
    {
        var m = md.GetMethodDefinition(mh);
        if (m.RelativeVirtualAddress == 0) continue;
        var il = pe.GetMethodBody(m.RelativeVirtualAddress).GetILReader();
        int count = 0;
        while (il.RemainingBytes > 0)
        {
            int op = il.ReadByte();
            if (op == 0xFE)
            {
                int op2 = il.ReadByte();
                int skip2 = op2 switch { 0x06 or 0x07 or 0x15 or 0x16 or 0x1C => 4, 0x09 or 0x0A or 0x0B or 0x0C or 0x0D or 0x0E => 2, 0x12 or 0x19 => 1, _ => 0 };
                for (int s = 0; s < skip2; s++) il.ReadByte();
                continue;
            }
            if (op is 0x28 or 0x6F or 0x73)
            {
                var tg = Target(MetadataTokens.EntityHandle(il.ReadInt32()));
                if (tg is { } x && x.member != ".ctor")   // constructors: see structctors.py
                {
                    count++;
                    var key = x.type + "." + x.member;
                    perTarget[key] = perTarget.GetValueOrDefault(key) + 1;
                }
                continue;
            }
            if (op == 0x45) { int n = il.ReadInt32(); for (int s = 0; s < n; s++) il.ReadInt32(); continue; }
            int size = op switch
            {
                >= 0x0E and <= 0x13 => 1, 0x1F => 1, 0x20 or 0x22 => 4, 0x21 or 0x23 => 8, 0x27 or 0x29 => 4,
                >= 0x2B and <= 0x37 => 1, >= 0x38 and <= 0x44 => 4, 0xDE => 1, 0xDD => 4,
                >= 0x70 and <= 0x75 => 4, 0x79 or 0x7B or 0x7C or 0x7D or 0x7E or 0x7F or 0x80 or 0x81 => 4,
                0x8C or 0x8D or 0x8F or 0xA3 or 0xA4 or 0xA5 or 0xC2 or 0xC6 or 0xD0 => 4,
                _ => 0,
            };
            for (int s = 0; s < size; s++) il.ReadByte();
        }
        if (count > 0) perMethod.Add((tname + "." + md.GetString(m.Name), count));
    }
}
Console.WriteLine($"{perMethod.Sum(p => p.count)} Unity math call sites in {perMethod.Count} methods");
foreach (var p in perMethod.OrderByDescending(p => p.count).Take(top)) Console.WriteLine($"  {p.count,4}  {p.method}");
Console.WriteLine("  by target: " + string.Join(", ", perTarget.OrderByDescending(p => p.Value).Take(14).Select(p => $"{p.Key} {p.Value}")));
