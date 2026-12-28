// Writes the type forwards of a facade assembly: one line per public top-level type that the engine assembly holds
// outside its own RecursiveAI.OneEngine namespaces.
//   dotnet run tools/api/forwards.cs -- <engine assembly.dll> <output.cs>
// Needed only when a facade is first made or a type that shipped in it moves; a type that is new to the engine
// needs no forward.
using System.Reflection.Metadata;
using System.Reflection.PortableExecutable;
using System.Text;

using FileStream stream = File.OpenRead(args[0]);
using var pe = new PEReader(stream);
MetadataReader reader = pe.GetMetadataReader();
var names = new List<string>();
foreach (TypeDefinitionHandle handle in reader.TypeDefinitions)
{
    TypeDefinition type = reader.GetTypeDefinition(handle);
    if ((type.Attributes & System.Reflection.TypeAttributes.VisibilityMask) != System.Reflection.TypeAttributes.Public)
    {
        continue;
    }

    string ns = reader.GetString(type.Namespace);
    if (ns == "RecursiveAI.OneEngine" || ns.StartsWith("RecursiveAI.OneEngine.", StringComparison.Ordinal))
    {
        continue;
    }

    string name = reader.GetString(type.Name);
    int tick = name.IndexOf('`');
    if (tick >= 0)
    {
        name = name[..tick] + "<" + new string(',', int.Parse(name[(tick + 1)..]) - 1) + ">";
    }

    names.Add(ns + "." + name);
}

names.Sort(StringComparer.Ordinal);
var text = new StringBuilder("// Written by tools/api/forwards.cs.\nusing System.Runtime.CompilerServices;\n\n");
foreach (string name in names)
{
    text.Append("[assembly: TypeForwardedTo(typeof(global::").Append(name).Append("))]\n");
}

File.WriteAllText(args[1], text.ToString());
Console.WriteLine($"{names.Count} types forwarded to {Path.GetFileName(args[0])}");
