using System.Reflection.Metadata;
using System.Reflection.Metadata.Ecma335;
using System.Reflection.PortableExecutable;
// Which methods an interop method's body calls, to tell a native trampoline (IL2CPP.il2cpp_runtime_invoke,
// or a calli through a function pointer) from plain managed code. On IL2CPP even Unity math can be native.
//   dotnet run callees.cs -- <Assembly> <Type> [methodRegex]     e.g. UnityEngine.CoreModule Vector2 ^op_
// An interop assembly by name, or any DLL by path (a built plugin, to see what one of its methods calls).
var path = File.Exists(args[0]) ? args[0] : Path.Combine(Spt.Root, "BepInEx", "interop", args[0] + ".dll");
using var fs = File.OpenRead(path);
using var pe = new PEReader(fs);
var md = pe.GetMetadataReader();
var rx = new System.Text.RegularExpressions.Regex(args.Length > 2 ? args[2] : ".");

string Name(EntityHandle h)
{
    switch (h.Kind)
    {
        case HandleKind.MethodDefinition:
            var d = md.GetMethodDefinition((MethodDefinitionHandle)h);
            return md.GetString(md.GetTypeDefinition(d.GetDeclaringType()).Name) + "." + md.GetString(d.Name);
        case HandleKind.MemberReference:
            var r = md.GetMemberReference((MemberReferenceHandle)h);
            string parent = r.Parent.Kind switch
            {
                HandleKind.TypeReference => md.GetString(md.GetTypeReference((TypeReferenceHandle)r.Parent).Name),
                HandleKind.TypeDefinition => md.GetString(md.GetTypeDefinition((TypeDefinitionHandle)r.Parent).Name),
                _ => "?",
            };
            return parent + "." + md.GetString(r.Name);
        case HandleKind.MethodSpecification:
            return Name(md.GetMethodSpecification((MethodSpecificationHandle)h).Method);
        default:
            return "?";
    }
}

foreach (var th in md.TypeDefinitions)
{
    var t = md.GetTypeDefinition(th);
    if (md.GetString(t.Name) != args[1]) continue;
    foreach (var mh in t.GetMethods())
    {
        var m = md.GetMethodDefinition(mh);
        var name = md.GetString(m.Name);
        if (!rx.IsMatch(name) || m.RelativeVirtualAddress == 0) continue;
        var il = pe.GetMethodBody(m.RelativeVirtualAddress).GetILReader();
        var calls = new List<string>();
        bool calli = false;
        while (il.RemainingBytes > 0)
        {
            int op = il.ReadByte();
            if (op == 0xFE)
            {
                int op2 = il.ReadByte();
                int skip = op2 switch { 0x06 or 0x07 or 0x15 or 0x16 or 0x1C => 4, 0x09 or 0x0A or 0x0B or 0x0C or 0x0D or 0x0E => 2, 0x12 or 0x19 => 1, _ => 0 };
                if (op2 is 0x06 or 0x07) calls.Add("&" + Name(MetadataTokens.EntityHandle(il.ReadInt32())));
                else for (int s = 0; s < skip; s++) il.ReadByte();
                continue;
            }
            if (op is 0x28 or 0x6F or 0x73)                 // call, callvirt, newobj
            {
                calls.Add(Name(MetadataTokens.EntityHandle(il.ReadInt32())));
                continue;
            }
            if (op == 0x29) { calli = true; il.ReadInt32(); continue; }
            if (op == 0x45) { int n = il.ReadInt32(); for (int s = 0; s < n; s++) il.ReadInt32(); continue; }   // switch
            int size = op switch
            {
                >= 0x0E and <= 0x13 => 1, 0x1F => 1, 0x20 or 0x22 => 4, 0x21 or 0x23 => 8, 0x27 => 4,
                >= 0x2B and <= 0x37 => 1, >= 0x38 and <= 0x44 => 4, 0xDE => 1, 0xDD => 4,
                >= 0x70 and <= 0x75 => 4, 0x79 or 0x7B or 0x7C or 0x7D or 0x7E or 0x7F or 0x80 or 0x81 => 4,
                0x8C or 0x8D or 0x8F or 0xA3 or 0xA4 or 0xA5 or 0xC2 or 0xC6 or 0xD0 => 4,
                _ => 0,
            };
            for (int s = 0; s < size; s++) il.ReadByte();
        }
        bool native = calli || calls.Any(c => c.Contains("il2cpp_runtime_invoke") || c.Contains("il2cpp_"));
        Console.WriteLine($"{(native ? "NATIVE" : "managed"),-8} {name}  -> {string.Join(" ", calls.Distinct().Take(5))}");
    }
}

static class Spt { public static string Root => Environment.GetEnvironmentVariable("SPT5_PATH") ?? throw new InvalidOperationException("Set SPT5_PATH to your SPT 5 folder."); }
