namespace Fox.AssetSystem;

// Port of fox::as namespace utilities used by the path-resolution pipeline.
public static class AssetSystem
{
    // Port of as::s_projectPathMap.
    // Maps project names (e.g. "tpp") to their root-path components.
    // Empty by default: GetProjectRootPath returns the project name itself.
    public static readonly Dictionary<string, string> ProjectPathMap = new(StringComparer.Ordinal);

    // Port of fox::as::SetProjectRootPath.
    public static void SetProjectRootPath(string project, string root)
    {
        ProjectPathMap[project] = root;
    }

    // Port of fox::as::GetProjectRootPath.
    // Looks up the project name in s_projectPathMap; returns the name itself
    // when no mapping exists (the default case for "tpp", "fox", etc.).
    public static string GetProjectRootPath(string project)
    {
        return ProjectPathMap.TryGetValue(project, out string? root) ? root : project;
    }
    
    // Port of fox::as::`anonymous_namespace'::s_rootDirectoryName.
    private static string RootDirectoryName = "Z:/";

    // Port of fox::as::SetRootDirectoryName.
    public static void SetRootDirectoryName(string name)
    {
        if (name.Length != 0)
            RootDirectoryName = name;
    }
    
    // Port of fox::as::GetRootDirectoryName.
    public static string GetRootDirectoryName() => RootDirectoryName;
}
