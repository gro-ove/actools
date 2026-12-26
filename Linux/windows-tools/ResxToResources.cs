// Compiles .resx files to .resources for the Windows tools built on Linux (see gen_projects.py), without the
// BinaryFormatter that .NET's own resource generator would need for .NET Framework targets.
//   dotnet run ResxToResources.cs -- <input.resx> <output.resources> [...more pairs]
// Strings stay strings; files referenced as byte[] are embedded as byte[]. Files referenced as other types (a Bitmap in
// AcTools, the AC app logo) are embedded as byte[] too: nothing the showroom uses reads them.
using System;
using System.IO;
using System.Resources;
using System.Xml.Linq;

for (var i = 0; i + 1 < args.Length; i += 2) {
    var input = args[i];
    var dir = Path.GetDirectoryName(Path.GetFullPath(input))!;
    Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(args[i + 1]))!);
    using var writer = new ResourceWriter(args[i + 1]);
    var count = 0;
    foreach (var data in XDocument.Load(input).Root!.Elements("data")) {
        var name = (string)data.Attribute("name")!;
        string type = (string)data.Attribute("type");
        var value = (string)data.Element("value") ?? "";
        if (type != null && type.StartsWith("System.Resources.ResXFileRef")) {
            var file = value.Split(';')[0].Replace('\\', Path.DirectorySeparatorChar);
            var path = Path.Combine(dir, file);
            if (!File.Exists(path)) {
                // Windows paths are case-insensitive: find the file whatever its case.
                var folder = Path.GetDirectoryName(path)!;
                path = Directory.Exists(folder)
                        ? Array.Find(Directory.GetFiles(folder), x => string.Equals(Path.GetFileName(x), Path.GetFileName(path),
                                StringComparison.OrdinalIgnoreCase)) ?? path
                        : path;
            }
            writer.AddResource(name, File.ReadAllBytes(path));
        } else if (type == null) {
            writer.AddResource(name, value);
        } else {
            Console.Error.WriteLine($"{input}: {name} ({type}) left out");
            continue;
        }
        count++;
    }
    Console.WriteLine($"{Path.GetFileName(input)}: {count} resources");
}
