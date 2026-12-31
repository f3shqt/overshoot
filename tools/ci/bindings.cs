#:project ../../.ci/engine/engine/Tools/InteropGen/InteropGen.csproj

string engineSource = args[0];
bool succeeded = Facepunch.InteropGen.Program.ProcessManifest( engineSource, skipNative: true );
return succeeded ? 0 : 1;
