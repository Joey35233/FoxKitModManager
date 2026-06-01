using Fox;
using Fox.FileSystem;
using Path = Fox.FileSystem.Path;

namespace FoxKit.Unpacker
{
    static class Program
    {
        static void Main(string[] args)
        {
            // Setup
            if (args.Length < 1)
                return;

            string exePath = args[0];
            string exeName = System.IO.Path.GetFileName(exePath);
            if (exeName != "mgsvtpp.exe" || !File.Exists(exePath))
                return;

            string dictionaryPath = System.IO.Path.Combine("PathDictionary.txt");
            if (File.Exists(dictionaryPath))
                PathCodeResolver.LoadDictionary(File.ReadAllLines(dictionaryPath));

            Path.SetAssetRootPath("z:/", workingPathOverride: System.IO.Path.GetDirectoryName(exePath));
            
            FileLocationManager.ResetMediaRootName(exePath);

            // Equivalent to fox::fs::impl::FileLocater::CreateInstance — runs
            // LoadManifest then LoadPatch(true) then LoadPatch(false).
            FileLocater.CreateInstance();

            // Equivalent to fox::fs::FsModule::Init's call to
            // MountPoint::CreatePatchMountPoints(4, false, null, 0).
            // Mounts the base patch archives before CreateInstance runs.
            // handleCount=4 and the null output array are engine-only concerns.
            FileLocationManager.CreatePatchChunkMountPoints(false, null, 0);

            // Equivalent to the FsModule "initialized" callback that fires
            // after CreateInstance: mounts the asset and texture archives for
            // every DLC entry whose IsEmbed/IsUpdate flag is set.
            FileLocationManager.CreateDlcChunkMountPoints();
            FileLocationManager.CreatePatchTextureMountPoints(null, 0);
            FileLocationManager.CreateDlcTextureMountPoints();

            // Execute init.lua from the mounted archives to populate PathConfiguration
            // with target-directory and language-directory settings.
            Fox.LuaBootstrapper.Bootstrap();

            // Collect unique mount points mirroring fox::fs::FileStream::Open's
            // search order: SearchPatchFile (s_patchMountPoints then
            // s_dlcMountPoints) then SearchFile (s_mountPoints).
            // Highest-priority mounts go at the lowest indices so the
            // reverse-iteration dedup below makes them win (last writer wins).
            List<MountPoint> mountPoints = new List<MountPoint>();
            HashSet<MountPoint> seen = new HashSet<MountPoint>();
            foreach (MountPoint patchMount in FileSystem.PatchMountPoints)
            {
                if (seen.Add(patchMount))
                    mountPoints.Add(patchMount);
            }
            foreach (MountPoint dlcMount in FileSystem.DlcMountPoints.Values)
            {
                if (seen.Add(dlcMount))
                    mountPoints.Add(dlcMount);
            }
            foreach (MountPoint chunkMount in FileSystem.MountPoints.Values)
            {
                if (seen.Add(chunkMount))
                    mountPoints.Add(chunkMount);
            }

            Dictionary<PathCode, Fox.FileSystem.FileInfo> fileList = new Dictionary<PathCode, Fox.FileSystem.FileInfo>();
            for (uint i = (uint)mountPoints.Count - 1; i < mountPoints.Count; i--)
                mountPoints[(int)i].PopulateUniqueFileList(i, fileList);

            List<Fox.FileSystem.FileInfo>[] exportInfos = new List<Fox.FileSystem.FileInfo>[mountPoints.Count];
            for (uint i = 0; i < mountPoints.Count; i++)
                exportInfos[i] = new List<Fox.FileSystem.FileInfo>();

            foreach ((_, Fox.FileSystem.FileInfo info) in fileList)
                exportInfos[info.MountId].Add(info);

            Parallel.For(0, exportInfos.Length, i =>
            {
                MountPoint mountPoint = mountPoints[i];
                List<Fox.FileSystem.FileInfo> mountExportInfo = exportInfos[i];
            
                mountPoint.Export(mountExportInfo);
            });

            // Export standalone assets — loose files resolved by FileLocater::Locate
            // that live outside any archive. PatchStandAloneAssets override the
            // corresponding base StandAloneAssets entry for the same path code.
            HashSet<PathCode> patchedStandaloneFiles = new HashSet<PathCode>(MountPointLocater.PatchStandAloneAssets);

            Parallel.ForEach(MountPointLocater.PatchStandAloneAssets, code =>
            {
                string src = FileLocater.PatchFormatLocation(code);
                if (!File.Exists(src))
                    return;
                string dst = Fox.FileSystem.Path.Resolve(code);
                string? dstDir = System.IO.Path.GetDirectoryName(dst);
                if (!string.IsNullOrEmpty(dstDir))
                    Directory.CreateDirectory(dstDir);
                File.Copy(src, dst, overwrite: true);
            });

            Parallel.ForEach(MountPointLocater.StandAloneAssets, code =>
            {
                if (patchedStandaloneFiles.Contains(code))
                    return;
                string src = FileLocater.FormatLocation(code);
                if (!File.Exists(src))
                    return;
                string dst = Fox.FileSystem.Path.Resolve(code);
                string? dstDir = System.IO.Path.GetDirectoryName(dst);
                if (!string.IsNullOrEmpty(dstDir))
                    Directory.CreateDirectory(dstDir);
                File.Copy(src, dst, overwrite: true);
            });

            if (Fox.FileSystem.PathCodeResolver.GetExplicitDictionaryData() is string[] explicitDictionaryData)
                File.WriteAllLines("ExplicitPathDictionary.txt", explicitDictionaryData);

            return;
        }
    }
}
