// Decompiles the game into a project, exactly as `ilspycmd -p -o <out> -r <gameDir> <exe>` (9.1.0.7988) does,
// with one difference: the result never depends on what is installed on the PC.
//
// The port's patches are written against the decompiled text. ilspycmd looks up the game's references
// (Microsoft.Xna.Framework and friends) in the Global Assembly Cache too, so on a PC with Microsoft's XNA
// runtime installed it finds them and writes different code, and the patches no longer fit. This tool
// refuses the XNA assemblies, so everyone gets the output the patches were made against.
using ICSharpCode.Decompiler;
using ICSharpCode.Decompiler.CSharp;
using ICSharpCode.Decompiler.CSharp.ProjectDecompiler;
using ICSharpCode.Decompiler.Metadata;

if (args.Length < 3)
{
    Console.Error.WriteLine("usage: Decompile <assembly> <outputDir> <referenceDir> [--verbose]");
    return 2;
}
string assemblyFile = Path.GetFullPath(args[0]);
string outputDir = Path.GetFullPath(args[1]);
string referenceDir = Path.GetFullPath(args[2]);
bool verbose = args.Contains("--verbose");
// mscorlib comes from the .NET Framework 4 built into every Windows 10 and 11 PC, never from an
// optional extra such as .NET 3.5, so it is the same file everywhere. (--corlib=<path> or none for testing.)
string? corlibOverride = args.FirstOrDefault(a => a.StartsWith("--corlib="))?.Substring(9)
    ?? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), @"Microsoft.NET\Framework\v4.0.30319\mscorlib.dll");
if (corlibOverride != "none" && !File.Exists(corlibOverride))
{
    Console.Error.WriteLine("The .NET Framework 4 that comes with Windows is missing: " + corlibOverride);
    return 1;
}

var module = new PEFile(assemblyFile);
var inner = new UniversalAssemblyResolver(assemblyFile, throwOnError: false, module.Metadata.DetectTargetFrameworkId());
inner.AddSearchDirectory(referenceDir);
var resolver = new PinnedResolver(inner, verbose, corlibOverride);

var settings = new DecompilerSettings(LanguageVersion.Latest)
{
    ThrowOnAssemblyResolveErrors = false,
    RemoveDeadCode = false,
    RemoveDeadStores = false,
    UseSdkStyleProjectFormat = WholeProjectDecompiler.CanUseSdkStyleProjectFormat(module),
    UseNestedDirectoriesForNamespaces = false,
};

Directory.CreateDirectory(outputDir);
string projectFile = Path.Combine(outputDir, Path.GetFileNameWithoutExtension(assemblyFile) + ".csproj");
var decompiler = new WholeProjectDecompiler(settings, resolver, null, inner, null);
using (var writer = new StreamWriter(File.OpenWrite(projectFile)))
    decompiler.DecompileProject(module, outputDir, writer);
Console.WriteLine("decompiled " + Path.GetFileName(assemblyFile));
return 0;

sealed class PinnedResolver : IAssemblyResolver
{
    readonly UniversalAssemblyResolver inner;
    readonly bool verbose;
    readonly string? corlib;
    public PinnedResolver(UniversalAssemblyResolver inner, bool verbose, string? corlib) { this.inner = inner; this.verbose = verbose; this.corlib = corlib; }

    // XNA is never shipped with the game and is only found where Microsoft's XNA runtime is installed.
    static bool Refused(string name) => name.StartsWith("Microsoft.Xna.", StringComparison.OrdinalIgnoreCase);

    public MetadataFile? Resolve(IAssemblyReference reference)
    {
        MetadataFile? result;
        if (Refused(reference.Name)) result = null;
        else if (corlib != null && reference.Name == "mscorlib") result = corlib == "none" ? null : new PEFile(corlib);
        else result = inner.Resolve(reference);
        if (verbose) Console.WriteLine($"  {reference.Name} -> {(result?.FileName ?? "(not used)")}");
        return result;
    }

    public MetadataFile? ResolveModule(MetadataFile mainModule, string moduleName) => inner.ResolveModule(mainModule, moduleName);
    public Task<MetadataFile?> ResolveAsync(IAssemblyReference reference) => Task.FromResult(Resolve(reference));
    public Task<MetadataFile?> ResolveModuleAsync(MetadataFile mainModule, string moduleName) => Task.FromResult(ResolveModule(mainModule, moduleName));
}
