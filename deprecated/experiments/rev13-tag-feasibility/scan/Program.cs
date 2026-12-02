using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

var source = Path.GetFullPath(args[0]);
var managed = args[1];
var output = args[2];
var trees = Directory.GetFiles(source, "*.cs", SearchOption.AllDirectories)
    .OrderBy(x => x, StringComparer.Ordinal).Select(x => CSharpSyntaxTree.ParseText(File.ReadAllText(x), path:x)).ToArray();
var refs = new List<MetadataReference>();
foreach (var file in Directory.GetFiles(managed, "*.dll"))
    try { refs.Add(MetadataReference.CreateFromFile(file)); } catch (BadImageFormatException) { }
var compilation = CSharpCompilation.Create("Survey", trees, refs, new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary));
var names = new HashSet<string> { "IsTag","GetTag","GetTagReadonly","ModifyTag","EnableTag","DisableTag","ToggleTag","SetEnableDisableTag","IsOneOfTags","Create" };
using var writer = new StreamWriter(output);
int sites = 0, unbound = 0;
foreach (var tree in trees)
{
    var model = compilation.GetSemanticModel(tree,true);
    foreach (var call in tree.GetRoot().DescendantNodes().OfType<InvocationExpressionSyntax>())
    {
        var name = (call.Expression switch { MemberAccessExpressionSyntax m => m.Name, MemberBindingExpressionSyntax b => b.Name, SimpleNameSyntax n => n, _ => null })?.Identifier.ValueText;
        if (name == null || !names.Contains(name) || call.ArgumentList.Arguments.Count == 0) continue;
        var method = model.GetSymbolInfo(call).Symbol as IMethodSymbol;
        if (method == null) { if (name!="Create") unbound++; continue; }
        if (method.ContainingType?.ToDisplayString() is not ("GameItem" or "TagSystem" or "ItemStateModifier")) continue;
        if (name=="Create" && method.ContainingType.Name!="ItemStateModifier") continue;
        var arg = call.ArgumentList.Arguments.FirstOrDefault(a => a.NameColon?.Name.Identifier.ValueText == method.Parameters[0].Name)
            ?? call.ArgumentList.Arguments[0];
        var expr = arg.Expression;
        var value = model.GetConstantValue(expr);
        var type = model.GetTypeInfo(expr).Type;
        var mode = "expr";
        var key = string.Join(" ",expr.ToString().Split((char[])null,StringSplitOptions.RemoveEmptyEntries));
        if (value.HasValue && value.Value is string s) { key = s; mode = "string"; }
        else if (value.HasValue && value.Value != null && type?.TypeKind == TypeKind.Enum)
        { key = "TYPE-ENUM_" + type.Name + "_" + Convert.ToDecimal(value.Value).ToString("0",System.Globalization.CultureInfo.InvariantCulture); mode="enum"; }
        else if (value.HasValue && value.Value != null && method.Parameters[0].Type.SpecialType == SpecialType.System_Int64)
        { key = "TYPE-NUMBER_"+value.Value; mode="long"; }
        var location = Path.GetRelativePath(source,tree.FilePath).Replace('\\','/') + ":" + (expr.GetLocation().GetLineSpan().StartLinePosition.Line + 1);
        writer.WriteLine(string.Join("\t",mode,key,method.ContainingType.Name+"."+name,location));
        sites++;
    }
}
Console.WriteLine($"trees={trees.Length} bound sites={sites} same-name unresolved calls (excludes Create)={unbound}");
