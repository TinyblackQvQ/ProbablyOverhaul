using System.Xml.Linq;

string package = Path.GetFullPath(args[0]);
var manifest = XElement.Load(Path.Combine(package, "manifest.xml"));
var assemblies = manifest.Element("Assemblies").Elements("Assembly").Select(entry => entry.Value).ToArray();
if (assemblies.Length == 0) throw new InvalidDataException("Package manifest has no assemblies.");
var paths = assemblies.Select(name => Path.Combine(package, name)).ToArray();
foreach (string path in paths)
    if (!File.Exists(path)) throw new FileNotFoundException("Missing packaged assembly.", path);

// The offline scanner runs outside Unity. Supply the game reference set from the selected CI
// installation, plus the .NET Standard facade that Unity ships with both supported versions.
var platform = System.IO.Directory.EnumerateFiles(args[1], "*.dll").Select(Path.GetFileNameWithoutExtension);
var references = assemblies.Select(Path.GetFileNameWithoutExtension).Concat(platform).Append("netstandard");
var scan = ModScanner.Scan(paths, references, package, localFolder: true);
var declared = (manifest.Element("Capabilities")?.Elements("Capability") ?? Enumerable.Empty<XElement>())
    .Select(entry => entry.Value);
var undeclared = scan.Capabilities.Except(declared, StringComparer.OrdinalIgnoreCase).ToHashSet();
Console.WriteLine($"Scanned {scan.MethodsScanned} methods. Detected capabilities [{string.Join(", ", scan.Capabilities)}].");
if (scan.Refused || scan.MethodsScanned == 0 || undeclared.Count != 0)
{
    if (scan.Error != null) Console.Error.WriteLine(scan.Error);
    if (undeclared.Count != 0) Console.Error.WriteLine("Undeclared capabilities: " + string.Join(", ", undeclared));
    foreach (var finding in scan.HardFlags.Concat(scan.Findings.Where(f => undeclared.Contains(f.Kind))))
        Console.Error.WriteLine(finding);
    return 1;
}
return 0;
