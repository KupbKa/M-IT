using SPTarkov.Server.Core.Models.Spt.Mod;

namespace MITMergeServer;

public sealed record ModMetadata : IModMetadata
{
    public string ModGuid { get; init; } = "com.spt.fastmenu.mergeserver";
    public string Name { get; init; } = "MITMergeServer";
    public string Author { get; init; } = "M&IT";
    public List<string>? Contributors { get; init; }
    public SemanticVersioning.Version Version { get; init; } = new("2.1.0");
    public SemanticVersioning.Range SptVersion { get; init; } = new("~4.1.0");
    public bool HasPrepatcher { get; init; } = false;
    public List<string>? Incompatibilities { get; init; }
    public Dictionary<string, SemanticVersioning.Range>? ModDependencies { get; init; }
    public string? Url { get; init; }
    public string License { get; init; } = "MIT";
}
