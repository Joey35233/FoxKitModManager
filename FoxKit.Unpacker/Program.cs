using FoxKit.Unpacker;
if (args.Length < 3)
{
    Console.Error.WriteLine("Usage: FoxKit.Unpacker <mgsvtpp.exe or game folder> <output root> <qar_dictionary.txt> [more dictionaries ...]");
    return 2;
}
string game = Path.GetFullPath(args[0]);
if (File.Exists(game)) game = Path.GetDirectoryName(game)!;
string root = Path.GetFullPath(args[1]);
var dictionaries = new List<string> { args[2] };
string workspace = Path.GetDirectoryName(Path.GetFullPath(args[2]))!;
foreach (string file in new[] { "MTAR/MGO/combined_gani_paths.txt", "CAAR/combined_cani_paths.txt", "CAAR/combined_uia_paths.txt",
                               "MTAR/search_runs/intermediate/log_gani.txt" })
{
    string path = Path.Combine(workspace, file);
    if (File.Exists(path)) dictionaries.Add(path);
}
dictionaries.AddRange(args.Skip(3));
string fallback = Path.Combine(AppContext.BaseDirectory, "PathDictionary.txt");
if (File.Exists(fallback)) dictionaries.Add(fallback);
var names = new Names(dictionaries);
var inputs = GameFiles.Export(game, root, names);
var registry = new Fox.Archives.ArchiveRegistry();
Fox.Archives.PackExporter.Register(registry);
Fox.Anim.AnimationExporter.Register(registry);
Fox.Gr.GraphicsExporter.Register(registry);
return new ExportSession(root, names, registry).Run(inputs) ? 0 : 1;
