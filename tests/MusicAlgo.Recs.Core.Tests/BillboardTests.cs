using MusicAlgo.Recs.Core;

namespace MusicAlgo.Recs.Core.Tests;

public class BillboardTests
{
    [Fact]
    public void BillboardMatcher_MatchesClosestTrack_WhenAboveThreshold()
    {
        var entries = new[]
        {
            new BillboardEntry(new DateTime(2025, 1, 1), 1, "Blinding Lights", "The Weeknd")
        };

        var library = new[]
        {
            new TrackMetadata("t1", "Blinding Lights", "The Weeknd", "After Hours", "a1", 200, null, new[] { "pop" }),
            new TrackMetadata("t2", "Something Else", "Another Artist", "Album", "a2", 210, null, new[] { "rock" })
        };

        var matcher = new BillboardMatcher();
        var result = matcher.MatchEntries(entries, library, threshold: 0.80d);

        Assert.Single(result);
        Assert.Equal("t1", result[0].TrackId);
    }

    [Fact]
    public void BillboardIngestor_LoadFromCsv_FiltersByYearRange()
    {
        var csv = string.Join('\n',
            "chart_date,rank,title,artist",
            "2024-06-01,1,Song A,Artist A",
            "2022-06-01,1,Song B,Artist B",
            "2025-01-01,2,Song C,Artist C");

        var path = Path.GetTempFileName();
        try
        {
            File.WriteAllText(path, csv);

            var ingestor = new BillboardIngestor();
            var entries = ingestor.LoadFromCsv(path, 2024, 2025);

            Assert.Equal(2, entries.Count);
            Assert.All(entries, e => Assert.InRange(e.ChartDate.Year, 2024, 2025));
        }
        finally
        {
            File.Delete(path);
        }
    }
}
