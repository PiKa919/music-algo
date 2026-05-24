using MediaBrowser.Model.Plugins;

namespace MusicAlgo.Jellyfin.Plugin;

public sealed class PluginConfiguration : BasePluginConfiguration
{
    public string EmbeddingPath { get; set; } = "data/embeddings.json";

    public string BillboardPath { get; set; } = "data/billboard/hot_100_2024_2025.json";

    public int CandidateCount { get; set; } = 80;

    public int ResultCount { get; set; } = 20;

    public double BillboardMatchThreshold { get; set; } = 0.82d;

    public int DailyRefreshHourLocal { get; set; } = 2;
}
