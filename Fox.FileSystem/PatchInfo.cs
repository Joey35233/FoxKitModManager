namespace Fox.FileSystem;

// Mirrors fox::fs::impl::FileLocater::PatchInfo / DlcInfo. Populated from
// foxpatch.dat during FileLocater.LoadPatch(true). Most fields aren't
// consulted by the unpacker — they exist so the layout matches the engine
// and downstream tooling can read them.
public class PatchInfo
{
    public string PatchGUID = "";
    public int PatchVersion;
    public List<DlcInfo> DlcInfo = new List<DlcInfo>();
    public List<DlcInfo> DlcUpdateInfo = new List<DlcInfo>();
}

public class DlcInfo
{
    public string ContentId = "";
    public string Name = "";
    public string OfferId = "";
    public string PublisherOfferingId = "";
    public bool IsEmbed;
    public bool IsUpdate;
}
