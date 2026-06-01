namespace Fox.FileSystem;

// Maps PathCode hashes to vpath strings and known file extensions.
// Call LoadDictionary at startup before any Resolve calls.
public static class PathCodeResolver
{
    public static string[] Extensions = new[]
    {
        ".1.ftexs",
        ".2.ftexs",
        ".3.ftexs",
        ".4.ftexs",
        ".5.ftexs",
        ".6.ftexs",
        ".ag.evf",
        ".aia",
        ".aib",
        ".aibc",
        ".aig",
        ".aigc",
        ".ladb",
        ".aim",
        ".aip",
        ".ait",
        ".atsh",
        ".bnd",
        ".cc.evf",
        ".clo",
        ".des",
        ".ese",
        ".evb",
        ".evf",
        ".fag",
        ".fage",
        ".fago",
        ".fagp",
        ".fagx",
        ".fclo",
        ".fcnp",
        ".fcnpx",
        ".fdes",
        ".fdmg",
        ".fmdl",
        ".fnt",
        ".fova",
        ".fox",
        ".fox2",
        ".fpk",
        ".fpkd",
        ".fpkl",
        ".frdv",
        ".frig",
        ".frt",
        ".fsd",
        ".fsm",
        ".fsml",
        ".fstb",
        ".ftex",
        ".fx.evf",
        ".fxp",
        ".gani",
        ".geom",
        ".gpfp",
        ".grxla",
        ".grxoc",
        ".gskl",
        ".htre",
        ".json",
        ".lad",
        ".lani",
        ".las",
        ".lba",
        ".lng",
        ".eng.lng",
        ".jpn.lng",
        ".fre.lng",
        ".ita.lng",
        ".ger.lng",
        ".spa.lng",
        ".por.lng",
        ".rus.lng",
        ".lpsh",
        ".lua",
        ".mas",
        ".mog",
        ".mtar",
        ".mtl",
        ".nav2",
        ".obr",
        ".obrb",
        ".parts",
        ".path",
        ".pftxs",
        ".ph",
        ".phep",
        ".phsd",
        ".rbs",
        ".rdb",
        ".rdf",
        ".sad",
        ".sani",
        ".sbp",
        ".spch",
        ".sd.evf",
        ".sdf",
        ".sim",
        ".simep",
        ".sub",
        ".subp",
        ".tgt",
        ".tre2",
        ".txt",
        ".uia",
        ".uif",
        ".uig",
        ".uigb",
        ".uil",
        ".uilb",
        ".utxl",
        ".veh",
        ".vfx",
        ".vfxbin",
        ".vfxdb",
        ".vo.evf",
        ".wem",
        ".xml",
        ".ffnt",
        ".fsop",
        ".fv2",
        ".1.nav2",
        ".csnav",
        ".vnav",
        ".dnav",
        ".snav",
        ".rnav",
        ".info",
        ".fmdlb",
        ".dnav2",
        ".mbl",
        ".sand",
        ".qar",
        ".nta",

        // s_userExts
        "vpc",
        "twss",
        "tmss",
        "adm",
        "tetl",
        "tmsl",
        // "tlsp",
        "tmsu",
        "tmsf",
        "twpf",
        "cani",

        // Other
        ".bnk",
        ".fmtt",
        ".wmv",
    };

    private static Dictionary<uint, string> ExtensionMap = new Dictionary<uint, string>(Extensions.Length);

    private static Dictionary<ulong, string> PathMap = new Dictionary<ulong, string>();

    static PathCodeResolver()
    {
        foreach (string extension in Extensions)
        {
            uint code = Fox.Hashing.ExtensionCode(extension);
            if (!ExtensionMap.TryAdd(code, extension))
                Console.WriteLine($"PathCodeResolver: failed to add extension {extension}");
        }
    }

    public static void LoadDictionary(string[] paths, bool useTracker = false)
    {
        foreach (string path in paths)
        {
            ulong codeData = HashingBitConverter.PathCodeToUInt64(new PathCode(path));
            if (!PathMap.TryAdd(codeData & Hashing.PATH_CODE_BASE_MASK, path))
                Console.WriteLine($"PathCodeResolver: failed to add path {path}");
        }
        
        if (useTracker)
            ExplicitResolvedTracker = new System.Collections.Concurrent.ConcurrentDictionary<PathCode, string>();
    }

    private static System.Collections.Concurrent.ConcurrentDictionary<PathCode, string>? ExplicitResolvedTracker = null;

    public static string Resolve(PathCode code)
    {
        ulong codeData = HashingBitConverter.PathCodeToUInt64(code);
        string resolved;
        if (PathMap.TryGetValue(codeData & Hashing.PATH_CODE_BASE_MASK, out string path))
        {
            uint extCodeData = code.ExtCode;
            if (!ExtensionMap.TryGetValue(extCodeData, out string extension))
                Console.WriteLine($"PathCodeResolver: failed to find extension for {extCodeData}");

            resolved = path + extension;
        }
        else
        {
            resolved = code.ToString()[2..] + ".dat";
        }
        
        ExplicitResolvedTracker?[code] = resolved;

        return resolved;
    }

    public static string[]? GetExplicitDictionaryData()
    {
        if (ExplicitResolvedTracker == null)
            return null;
        
        KeyValuePair<PathCode, string>[] pairs = ExplicitResolvedTracker.ToArray();
        string[] result = new string[pairs.LongLength];
        for (uint i = 0; i < result.LongLength; i++)
            result[i] = $"{pairs[i].Key}\t{pairs[i].Value}";

        return result;
    }
    
    private static Dictionary<PathCode, string> ExplicitPathMap = new Dictionary<PathCode, string>();

    public static void LoadExplicitDictionary(string[] paths)
    {
        foreach (string path in paths)
        {
            string[] comps = path.Split("\t");
            if (comps.Length == 2)
            {
                if (!ExplicitPathMap.TryAdd(new PathCode(comps[0]), comps[1]))
                    Console.WriteLine($"PathCodeResolver: failed to add explicit path {path}");
            }
            else
            {
                Console.WriteLine("PathCodeResolver: invalid explicit dictionary data {path}");
            }
        }
    }

    public static string? ExplicitResolve(PathCode code)
    {
        return ExplicitPathMap.GetValueOrDefault(code);
    }
}
