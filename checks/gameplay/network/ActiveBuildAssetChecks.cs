using System;
using System.IO;
using ProbablyOverhaul.Adapters.Vanilla;

internal static class ActiveBuildAssetChecks
{
    internal static void Run()
    {
        var root = Path.Combine(Path.GetTempPath(), "po-package-" + Guid.NewGuid().ToString("N"));
        try
        {
            var common = Path.Combine(root, "data");
            var active = Path.Combine(root, "active", "data");
            System.IO.Directory.CreateDirectory(common);
            System.IO.Directory.CreateDirectory(active);
            File.WriteAllText(Path.Combine(common, "items.tsv"), "common");
            File.WriteAllText(Path.Combine(active, "items.tsv"), "active");
            File.WriteAllText(Path.Combine(common, "default.tsv"), "shared");
            File.WriteAllText(Path.Combine(active, "only.tsv"), "build only");
            var secondPackage = Path.Combine(root, "second");
            System.IO.Directory.CreateDirectory(Path.Combine(secondPackage, "data"));
            File.WriteAllText(Path.Combine(secondPackage, "data", "items.tsv"), "second");
            Expect("active", "data/items.tsv", "active");
            Expect("active", "data/only.tsv", "build only");
            Expect("active", "data/items.tsv", "second", secondPackage);
            Expect("active", "data/default.tsv", "shared");
            Expect("different", "data/items.tsv", "common");
            Expect(null, "data/items.tsv", "common");
        }
        finally { if (System.IO.Directory.Exists(root)) System.IO.Directory.Delete(root, recursive: true); }

        void Expect(string build, string file, string expected, string package = null)
        {
            using var reader = new StreamReader(VanillaAssets.OpenPackageFile(package ?? root, build, file)());
            if (reader.ReadToEnd() != expected)
                throw new InvalidOperationException($"Unexpected package asset for {build}/{file}.");
        }
    }
}
