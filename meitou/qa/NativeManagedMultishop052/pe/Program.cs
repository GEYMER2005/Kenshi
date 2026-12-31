using System.Reflection.Metadata;
using System.Reflection.PortableExecutable;
if(args.Length!=2)throw new ArgumentException("enabled disabled");
for(int i=0;i<2;i++)
{
    using var p=new PEReader(File.OpenRead(args[i]));var m=p.GetMetadataReader();
    var names=m.TypeDefinitions.Select(h=>m.GetString(m.GetTypeDefinition(h).Name)).ToArray();
    var method=m.MethodDefinitions.Select(h=>m.GetString(m.GetMethodDefinition(h).Name)).ToArray();
    var expected=i==0;
    if(names.Contains("ManagedRestockQa")!=expected||names.Contains("Deposit")!=expected||method.Contains("TrySkip")!=expected||method.Contains("ProtectHomeFill")!=expected||method.Contains("ProtectEmptyHome")!=expected||method.Contains("NoteShopGeneration")!=expected||names.Contains("ManagedRegistry")!=expected)throw new Exception("compiled gate metadata "+args[i]);
    Console.WriteLine($"PASS PE {(expected?"enabled":"disabled")} exact type/primitive/seam absent={(!expected)}");
}
