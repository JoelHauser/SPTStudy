// Rewrites Unity value-type math (Mathf, Vector2/3/4, Color, Color32, Rect, Bounds) in a mod's source to the
// managed copies in templates/UMath.cs. On IL2CPP each of those Unity members is an il2cpp_runtime_invoke with
// a boxed result; UMath reads the structs' fields directly.
//
//   dotnet run --project tools/managedmath -c Release -- <mod.csproj> <ModNamespace> [--write]
//
// Uses the project's real compile items and references (from MSBuild), so only calls the compiler binds to the
// Unity members are touched. Every rewritten call is checked afterwards: it must bind to the UMath overload with
// exactly the original parameter types, and the project must still compile. Without --write it only reports.
using System.Diagnostics;
using System.Text;
using System.Text.Json;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Operations;
using static Microsoft.CodeAnalysis.CSharp.SyntaxFactory;

if (args.Length < 2)
{
    Console.Error.WriteLine("usage: managedmath <mod.csproj> <ModNamespace> [--write]");
    return 2;
}
string project = Path.GetFullPath(args[0]);
string ns = args[1];
bool write = args.Contains("--write");
string spt = Environment.GetEnvironmentVariable("SPT5_PATH") ?? throw new InvalidOperationException("Set SPT5_PATH to your SPT 5 folder.");
string templatePath = Path.Combine(AppContext.BaseDirectory, "UMath.cs");
if (!File.Exists(templatePath)) templatePath = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", "..", "templates", "UMath.cs"));

// ---- the project as MSBuild sees it ------------------------------------------------------------
// ResolveReferences, not build: an up-to-date build reports no ReferencePath items.
var psi = new ProcessStartInfo("dotnet", $"msbuild \"{project}\" -restore -t:ResolveReferences -p:Configuration=Release -p:SPTPath=\"{spt}\" -getItem:Compile -getItem:ReferencePath -getProperty:DefineConstants")
{ RedirectStandardOutput = true, RedirectStandardError = true };
using var proc = Process.Start(psi)!;
string json = proc.StandardOutput.ReadToEnd();
proc.WaitForExit();
int brace = json.IndexOf('{');
if (proc.ExitCode != 0 || brace < 0) { Console.Error.WriteLine("build failed:\n" + json); return 1; }
using var doc = JsonDocument.Parse(json[brace..]);
var items = doc.RootElement.GetProperty("Items");
var sources = items.GetProperty("Compile").EnumerateArray().Select(e => e.GetProperty("FullPath").GetString()).ToList();
// Sources a target writes just before compiling (a ModVersion.g.cs, say) aren't Compile items yet at this
// point: take the last build's copies.
string obj = Path.Combine(Path.GetDirectoryName(project)!, "obj", "Release");
if (Directory.Exists(obj))
{
    foreach (var g in Directory.GetFiles(obj, "*.g.cs", SearchOption.AllDirectories).GroupBy(Path.GetFileName).Select(x => x.First()))
    {
        if (!sources.Any(s => Path.GetFileName(s) == Path.GetFileName(g))) sources.Add(g);
    }
}
var refs = items.GetProperty("ReferencePath").EnumerateArray().Select(e => e.GetProperty("FullPath").GetString()).ToList();
var defines = (doc.RootElement.GetProperty("Properties").GetProperty("DefineConstants").GetString() ?? "")
    .Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
var parse = new CSharpParseOptions(LanguageVersion.Preview, preprocessorSymbols: defines);

string umathText = File.ReadAllText(templatePath).Replace("@NAMESPACE@", ns);
bool hasUMath = sources.Any(s => Path.GetFileName(s) == "UMath.cs");
var trees = sources.Select(s => CSharpSyntaxTree.ParseText(File.ReadAllText(s), parse, s, Encoding.UTF8)).ToList();
if (!hasUMath) trees.Add(CSharpSyntaxTree.ParseText(umathText, parse, "UMath.cs", Encoding.UTF8));
var options = new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary, allowUnsafe: true);
var compilation = CSharpCompilation.Create("check", trees, refs.Select(r => MetadataReference.CreateFromFile(r)), options);

var before = compilation.GetDiagnostics().Where(d => d.Severity == DiagnosticSeverity.Error).ToList();
if (before.Count > 0)
{
    Console.Error.WriteLine($"{before.Count} compile errors before rewriting (references incomplete?):");
    foreach (var d in before.Take(10)) Console.Error.WriteLine("  " + d);
    return 1;
}
var umath = compilation.GetTypeByMetadataName(ns + ".UMath") ?? throw new InvalidOperationException(ns + ".UMath not found");

// ---- rewrite -----------------------------------------------------------------------------------
var report = new Dictionary<string, int>();
var skipped = new Dictionary<string, int>();
var changed = new Dictionary<SyntaxTree, SyntaxNode>();
foreach (var tree in trees)
{
    if (Path.GetFileName(tree.FilePath) == "UMath.cs") continue;
    var model = compilation.GetSemanticModel(tree);
    var plan = new Planner(model, umath, report, skipped).Plan(tree.GetRoot());
    if (plan.Count == 0) continue;
    var root = new Rewriter(plan).Visit(tree.GetRoot());
    changed[tree] = root;
}

// ---- verify ------------------------------------------------------------------------------------
var newTrees = trees.Select(t => changed.TryGetValue(t, out var r) ? CSharpSyntaxTree.Create((CSharpSyntaxNode)r, parse, t.FilePath, Encoding.UTF8) : t).ToList();
var after = compilation.RemoveAllSyntaxTrees().AddSyntaxTrees(newTrees);
var errors = after.GetDiagnostics().Where(d => d.Severity == DiagnosticSeverity.Error).ToList();
int mismatches = 0;
foreach (var t in newTrees)
{
    var model = after.GetSemanticModel(t);
    foreach (var n in t.GetRoot().GetAnnotatedNodes(Rewriter.Kind))
    {
        string expected = n.GetAnnotations(Rewriter.Kind).First().Data;
        var sym = model.GetSymbolInfo(n).Symbol;
        string actual = sym?.ToDisplayString() ?? "(unbound)";
        if (actual != expected)
        {
            mismatches++;
            if (mismatches <= 10) Console.Error.WriteLine($"  MISMATCH {t.FilePath}({n.GetLocation().GetLineSpan().StartLinePosition.Line + 1}): {n} -> {actual}, expected {expected}");
        }
    }
}

Console.WriteLine($"{Path.GetFileName(project)}: {report.Values.Sum()} rewritten in {changed.Count} files; {errors.Count} errors after; {mismatches} binding mismatches");
foreach (var kv in report.OrderByDescending(k => k.Value).Take(25)) Console.WriteLine($"  {kv.Value,5}  {kv.Key}");
if (skipped.Count > 0)
{
    Console.WriteLine("  left native (no managed copy, or not safe to rewrite):");
    foreach (var kv in skipped.OrderByDescending(k => k.Value).Take(15)) Console.WriteLine($"  {kv.Value,5}  {kv.Key}");
}
foreach (var d in errors.Take(10)) Console.Error.WriteLine("  " + d);
if (errors.Count > 0 || mismatches > 0) { Console.Error.WriteLine("not written: fix the above first"); return 1; }

if (write)
{
    foreach (var (tree, root) in changed)
    {
        var bytes = File.ReadAllBytes(tree.FilePath);
        bool bom = bytes.Length >= 3 && bytes[0] == 0xEF && bytes[1] == 0xBB && bytes[2] == 0xBF;
        File.WriteAllText(tree.FilePath, root.ToFullString(), new UTF8Encoding(bom));
    }
    if (!hasUMath && changed.Count > 0)
    {
        string dest = Path.Combine(Path.GetDirectoryName(project)!, "UMath.cs");
        File.WriteAllText(dest, umathText, new UTF8Encoding(false));
        Console.WriteLine("  added " + dest);
    }
    Console.WriteLine("  written");
}
return 0;

// ================================================================================================

/// <summary>What to do to one syntax node: replace it with a UMath member, given the node's rewritten children.</summary>
sealed record Edit(string Kind, ISymbol Target, Func<SyntaxNode, ISymbol, ExpressionSyntax> Apply);

sealed class Planner(SemanticModel model, INamedTypeSymbol umath, Dictionary<string, int> report, Dictionary<string, int> skipped)
{
    static readonly HashSet<string> MathTypes = ["Mathf", "Vector2", "Vector3", "Vector4", "Color", "Color32", "Rect", "Bounds", "Quaternion", "Matrix4x4"];
    static readonly Dictionary<string, string> Ops = new()
    {
        ["op_Addition"] = "Add", ["op_Subtraction"] = "Sub", ["op_Multiply"] = "Mul", ["op_Division"] = "Div",
        ["op_Equality"] = "Eq", ["op_Inequality"] = "Neq", ["op_UnaryNegation"] = "Neg",
    };
    static readonly Dictionary<string, string> StaticRenames = new() { ["Normalize"] = "Normalized" };

    readonly Dictionary<SyntaxNode, List<Edit>> plan = new();

    static bool IsMath(ITypeSymbol t) => t != null && t.ContainingNamespace?.ToDisplayString() == "UnityEngine" && MathTypes.Contains(t.Name);

    static string Pascal(string s) => char.ToUpperInvariant(s[0]) + s[1..];

    IMethodSymbol Method(string name, IEnumerable<ITypeSymbol> parameters)
    {
        var ps = parameters.ToList();
        return umath.GetMembers(name).OfType<IMethodSymbol>().FirstOrDefault(m =>
            m.Parameters.Length == ps.Count && m.Parameters.Select(p => p.Type).Zip(ps).All(z => SymbolEqualityComparer.Default.Equals(z.First, z.Second)));
    }

    void Add(SyntaxNode node, Edit e)
    {
        if (!plan.TryGetValue(node, out var list)) plan[node] = list = [];
        list.Add(e);
        report[e.Kind] = report.GetValueOrDefault(e.Kind) + 1;
    }

    void Skip(string what) => skipped[what] = skipped.GetValueOrDefault(what) + 1;

    static bool InNameofOrAttribute(SyntaxNode n) =>
        n.Ancestors().Any(a => a is AttributeSyntax ||
            (a is InvocationExpressionSyntax inv && inv.Expression is IdentifierNameSyntax { Identifier.Text: "nameof" }));

    /// <summary>Something that can be read twice without effects, for x += y => x = UMath.Add(x, y).</summary>
    static bool Simple(ExpressionSyntax e) => e switch
    {
        IdentifierNameSyntax => true,
        ThisExpressionSyntax => true,
        MemberAccessExpressionSyntax m => Simple(m.Expression),
        ElementAccessExpressionSyntax el => Simple(el.Expression) && el.ArgumentList.Arguments.All(a => a.Expression is IdentifierNameSyntax or LiteralExpressionSyntax),
        _ => false,
    };

    public Dictionary<SyntaxNode, List<Edit>> Plan(SyntaxNode root)
    {
        var seen = new HashSet<IOperation>();
        foreach (var node in root.DescendantNodes())
        {
            var op = model.GetOperation(node);
            while (op?.Parent != null) op = op.Parent;
            if (op == null || !seen.Add(op)) continue;
            foreach (var o in op.DescendantsAndSelf()) Consider(o);
        }
        return plan;
    }

    void Consider(IOperation o)
    {
        if (o.Syntax == null || InNameofOrAttribute(o.Syntax)) return;
        switch (o)
        {
            case IBinaryOperation { OperatorMethod: { } m } b when IsMath(m.ContainingType) && b.Syntax is BinaryExpressionSyntax && !b.IsLifted:
            {
                var target = Ops.TryGetValue(m.Name, out var n) ? Method(n, m.Parameters.Select(p => p.Type)) : null;
                if (target == null) { Skip(m.ContainingType.Name + "." + m.Name); return; }
                Add(b.Syntax, new Edit("operator " + m.ContainingType.Name + "." + m.Name, target, (rn, t) =>
                {
                    var be = (BinaryExpressionSyntax)rn;
                    return Rewriter.Call(t, be.Left, be.Right);
                }));
                return;
            }
            case IUnaryOperation { OperatorMethod: { } m } u when IsMath(m.ContainingType) && u.Syntax is PrefixUnaryExpressionSyntax && !u.IsLifted:
            {
                var target = Ops.TryGetValue(m.Name, out var n) ? Method(n, m.Parameters.Select(p => p.Type)) : null;
                if (target == null) { Skip(m.ContainingType.Name + "." + m.Name); return; }
                Add(u.Syntax, new Edit("operator " + m.ContainingType.Name + "." + m.Name, target, (rn, t) => Rewriter.Call(t, ((PrefixUnaryExpressionSyntax)rn).Operand)));
                return;
            }
            case ICompoundAssignmentOperation { OperatorMethod: { } m } c when IsMath(m.ContainingType) && c.Syntax is AssignmentExpressionSyntax a && !c.IsLifted:
            {
                var target = Ops.TryGetValue(m.Name, out var n) ? Method(n, m.Parameters.Select(p => p.Type)) : null;
                if (target == null || !Simple(a.Left) || c.InConversion.IsUserDefined || c.OutConversion.IsUserDefined) { Skip(m.ContainingType.Name + "." + m.Name + " (compound)"); return; }
                Add(a, new Edit("compound " + m.ContainingType.Name + "." + m.Name, target, (rn, t) =>
                {
                    var ae = (AssignmentExpressionSyntax)rn;
                    return AssignmentExpression(SyntaxKind.SimpleAssignmentExpression, ae.Left.WithoutTrailingTrivia().WithTrailingTrivia(Space),
                        Token(SyntaxKind.EqualsToken).WithTrailingTrivia(Space), Rewriter.Call(t, ae.Left, ae.Right));
                }));
                return;
            }
            case IConversionOperation { OperatorMethod: { } m } cv when IsMath(m.ContainingType) && !cv.Conversion.IsNullable:
            {
                var to = cv.Type;
                var target = Method("To" + to.Name, [cv.Operand.Type]);
                if (target == null) { Skip($"{cv.Operand.Type?.Name} -> {to.Name}"); return; }
                if (cv.IsImplicit)
                {
                    // An implicit conversion shares its operand's syntax: wrap whatever the operand became.
                    Add(cv.Operand.Syntax, new Edit($"conversion {cv.Operand.Type.Name} -> {to.Name}", target, (rn, t) => Rewriter.Call(t, (ExpressionSyntax)rn)));
                }
                else if (cv.Syntax is CastExpressionSyntax)
                {
                    Add(cv.Syntax, new Edit($"conversion {cv.Operand.Type.Name} -> {to.Name}", target, (rn, t) => Rewriter.Call(t, ((CastExpressionSyntax)rn).Expression)));
                }
                else Skip($"{cv.Operand.Type?.Name} -> {to.Name} (explicit, not a cast)");
                return;
            }
            case IInvocationOperation { TargetMethod: { } m } inv when IsMath(m.ContainingType) && inv.Syntax is InvocationExpressionSyntax ie:
            {
                if (m.MethodKind != MethodKind.Ordinary) return;
                if (m.Parameters.Any(p => p.RefKind != RefKind.None) || ie.ArgumentList.Arguments.Any(a => a.NameColon != null || a.RefKindKeyword.RawKind != 0))
                { Skip(m.ContainingType.Name + "." + m.Name + " (ref/named)"); return; }
                string name = m.IsStatic && StaticRenames.TryGetValue(m.Name, out var rename) ? rename : m.Name;
                var ps = m.Parameters.Select(p => p.Type).ToList();
                if (!m.IsStatic) ps.Insert(0, m.ContainingType);
                var target = Method(name, ps);
                if (target == null) { Skip(m.ContainingType.Name + "." + m.Name); return; }
                Add(ie, new Edit("call " + m.ContainingType.Name + "." + m.Name, target, (rn, t) =>
                {
                    var call = (InvocationExpressionSyntax)rn;
                    var args = call.ArgumentList.Arguments.Select(a => a.Expression).ToList();
                    if (!t.IsStatic) throw new InvalidOperationException();
                    if (!m.IsStatic) args.Insert(0, ((MemberAccessExpressionSyntax)call.Expression).Expression);
                    return Rewriter.Call(t, args.ToArray());
                }));
                return;
            }
            case IPropertyReferenceOperation { Property: { } p } pr when IsMath(p.ContainingType) && p.Parameters.Length == 0:
            {
                // Reads only: a write goes through the setter, which stays as it is.
                var parent = pr.Parent;
                if (parent is IAssignmentOperation asg && asg.Target == pr) return;
                if (parent is IIncrementOrDecrementOperation) return;
                if (parent is IArgumentOperation { Parameter.RefKind: not RefKind.None }) return;
                if (p.IsStatic)
                {
                    var field = umath.GetMembers(p.ContainingType.Name + Pascal(p.Name)).OfType<IFieldSymbol>().FirstOrDefault();
                    if (field == null || !SymbolEqualityComparer.Default.Equals(field.Type, p.Type)) { Skip(p.ContainingType.Name + "." + p.Name); return; }
                    Add(pr.Syntax, new Edit("static " + p.ContainingType.Name + "." + p.Name, field, (rn, t) => Rewriter.Field(t)));
                }
                else
                {
                    var target = Method(Pascal(p.Name), [p.ContainingType]);
                    if (target == null || pr.Syntax is not MemberAccessExpressionSyntax) { Skip(p.ContainingType.Name + "." + p.Name); return; }
                    Add(pr.Syntax, new Edit("property " + p.ContainingType.Name + "." + p.Name, target, (rn, t) => Rewriter.Call(t, ((MemberAccessExpressionSyntax)rn).Expression)));
                }
                return;
            }
        }
    }
}

sealed class Rewriter(Dictionary<SyntaxNode, List<Edit>> plan) : CSharpSyntaxRewriter
{
    public const string Kind = "umath";

    public override SyntaxNode Visit(SyntaxNode node)
    {
        if (node == null) return null;
        var rn = base.Visit(node);
        if (plan.TryGetValue(node, out var edits))
        {
            // The node's own operator/call/property first; an implicit conversion of its result wraps that.
            foreach (var e in edits.OrderBy(e => e.Kind.StartsWith("conversion") ? 1 : 0))
            {
                var leading = rn.GetLeadingTrivia();
                var trailing = rn.GetTrailingTrivia();
                var replaced = e.Apply(rn, e.Target);
                // The expected binding, checked after the rewrite: the invocation, or the field access.
                var check = replaced is AssignmentExpressionSyntax asg ? asg.Right : replaced;
                replaced = replaced.ReplaceNode(check, check.WithAdditionalAnnotations(new SyntaxAnnotation(Kind, e.Target.ToDisplayString())));
                rn = replaced.WithLeadingTrivia(leading).WithTrailingTrivia(trailing);
            }
        }
        return rn;
    }

    static ExpressionSyntax Clean(ExpressionSyntax e)
    {
        // Keep comments and line breaks, drop the plain spaces that sat around an operator.
        bool Plain(SyntaxTriviaList l) => l.All(t => t.IsKind(SyntaxKind.WhitespaceTrivia));
        if (Plain(e.GetLeadingTrivia())) e = e.WithoutLeadingTrivia();
        if (Plain(e.GetTrailingTrivia())) e = e.WithoutTrailingTrivia();
        return e;
    }

    public static ExpressionSyntax Call(ISymbol target, params ExpressionSyntax[] args)
    {
        var list = SeparatedList(args.Select(a => Argument(Clean(a))),
            Enumerable.Repeat(Token(SyntaxKind.CommaToken).WithTrailingTrivia(Space), Math.Max(0, args.Length - 1)));
        return InvocationExpression(
            MemberAccessExpression(SyntaxKind.SimpleMemberAccessExpression, IdentifierName("UMath"), IdentifierName(target.Name)),
            ArgumentList(list));
    }

    public static ExpressionSyntax Field(ISymbol target) =>
        MemberAccessExpression(SyntaxKind.SimpleMemberAccessExpression, IdentifierName("UMath"), IdentifierName(target.Name));
}
