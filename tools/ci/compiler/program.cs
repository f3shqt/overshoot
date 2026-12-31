using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Sandbox;

const string AssemblyName = "overshoot", RootNamespace = "Overshoot";
// The engine adds exactly these. Anything else the game has to import itself.
string[] engineImports =
{
	"Microsoft.AspNetCore.Components", "Microsoft.AspNetCore.Components.Rendering", "static Sandbox.Internal.GlobalGameNamespace"
};

if ( args is not [var codeFolder, var outputPath] )
{
	Console.Error.WriteLine( "Usage: GameCompiler <code folder> <output dll>" );
	return 2;
}

var references = LoadReferences();
var generator = new CodeGenerator { AssemblyName = AssemblyName, RootNamespace = RootNamespace, GlobalUsings = engineImports };
foreach ( var reference in references ) generator.AddReference( reference );
foreach ( var path in SourceFilesIn( codeFolder ) ) generator.AddFile( Path.GetRelativePath( codeFolder, path ), File.ReadAllText( path ) );

var generated = await generator.GenerateAsync();
if ( HasErrors( generated.Diagnostics ) ) return 1;

var parseOptions = new CSharpParseOptions( LanguageVersion.CSharp15 );
var sources = generated.Files.Select( file => CSharpSyntaxTree.ParseText( file.Text, parseOptions, file.Path, System.Text.Encoding.UTF8 ) );
var compilation = CSharpCompilation.Create( AssemblyName, sources, references, new CSharpCompilationOptions( OutputKind.DynamicallyLinkedLibrary ) );
if ( HasErrors( compilation.Emit( outputPath ).Diagnostics ) ) return 1;

Console.WriteLine( $"Compiled {generated.Files.Length} files to {outputPath}" );
return 0;

static MetadataReference[] LoadReferences()
{
	var engineLibraries = Directory.GetFiles( AppContext.BaseDirectory, "*.dll" ).Where( IsManagedLibrary );
	var frameworkLibraries = Directory.GetFiles( Path.Combine( AppContext.BaseDirectory, "framework" ), "*.dll" );
	return frameworkLibraries.Concat( engineLibraries ).DistinctBy( Path.GetFileName )
		.Select( path => MetadataReference.CreateFromFile( path ) ).ToArray();
}

static bool IsManagedLibrary( string path )
{
	if ( Path.GetFileNameWithoutExtension( path ) == typeof( Program ).Assembly.GetName().Name ) return false;
	try { return System.Reflection.AssemblyName.GetAssemblyName( path ) != null; }
	catch ( BadImageFormatException ) { return false; }
}

static IEnumerable<string> SourceFilesIn( string folder ) =>
	Directory.EnumerateFiles( folder, "*", SearchOption.AllDirectories ).Where( path => Path.GetExtension( path ) is ".cs" or ".razor" );

static bool HasErrors( IEnumerable<Diagnostic> diagnostics )
{
	var errors = diagnostics.Where( diagnostic => diagnostic.Severity == DiagnosticSeverity.Error ).ToArray();
	foreach ( var error in errors ) Console.Error.WriteLine( error );
	return errors.Length > 0;
}
