using System.Diagnostics;
using System.Text.Json;
using MusicAlgo.Recs.Core;

namespace MusicAlgo.Recs.Core.Tests;

public class ModelEvaluationAndHealthTests
{
    [Fact]
    public void RecommendationQuality_DegradesFromEasyToHardSyntheticData()
    {
        var easy = EvaluateClusterPurityAt5(noise: 0.05, seed: 101);
        var medium = EvaluateClusterPurityAt5(noise: 0.20, seed: 202);
        var hard = EvaluateClusterPurityAt5(noise: 0.40, seed: 303);

        Assert.True(easy >= medium, $"Expected easy >= medium but got {easy:F3} < {medium:F3}");
        Assert.True(medium >= hard, $"Expected medium >= hard but got {medium:F3} < {hard:F3}");
        Assert.True(easy >= 0.50, $"Easy cluster purity is too low: {easy:F3}");
        Assert.True(hard >= 0.10, $"Hard cluster purity unexpectedly collapsed: {hard:F3}");
    }

    [Fact]
    public void TrainingScript_HealthCheck_CreatesExpectedModelArtifacts()
    {
        var repoRoot = FindRepoRoot();
        var outDir = Path.Combine(Path.GetTempPath(), $"music-algo-health-{Guid.NewGuid():N}");
        Directory.CreateDirectory(outDir);

        try
        {
            var psi = new ProcessStartInfo
            {
                FileName = "python3",
                Arguments = "tools/train_custom_model.py",
                WorkingDirectory = repoRoot,
                RedirectStandardOutput = true,
                RedirectStandardError = true
            };

            psi.Environment["TRAINING_TARGET_EVENTS"] = "1200";
            psi.Environment["TRAINING_OUTPUT_DIR"] = outDir;

            using var process = Process.Start(psi);
            Assert.NotNull(process);

            process!.WaitForExit(180000);
            var stdout = process.StandardOutput.ReadToEnd();
            var stderr = process.StandardError.ReadToEnd();

            Assert.Equal(0, process.ExitCode);

            var eventsPath = Path.Combine(outDir, "play_events_1200.json");
            var trackEmbPath = Path.Combine(outDir, "track_embeddings.json");
            var userEmbPath = Path.Combine(outDir, "user_embeddings.json");
            var itemSimPath = Path.Combine(outDir, "item_similarities.json");
            var statsPath = Path.Combine(outDir, "training_stats.json");

            Assert.True(File.Exists(eventsPath), $"Missing events file. stdout={stdout}\nstderr={stderr}");
            Assert.True(File.Exists(trackEmbPath), "Missing track embeddings file.");
            Assert.True(File.Exists(userEmbPath), "Missing user embeddings file.");
            Assert.True(File.Exists(itemSimPath), "Missing item similarities file.");
            Assert.True(File.Exists(statsPath), "Missing stats file.");

            using var statsDoc = JsonDocument.Parse(File.ReadAllText(statsPath));
            var root = statsDoc.RootElement;

            Assert.Equal(1200, root.GetProperty("eventCount").GetInt32());
            Assert.True(root.GetProperty("userCount").GetInt32() > 0);
            Assert.True(root.GetProperty("trackCount").GetInt32() > 0);
        }
        finally
        {
            try
            {
                if (Directory.Exists(outDir))
                {
                    Directory.Delete(outDir, recursive: true);
                }
            }
            catch
            {
                // Best-effort cleanup for temp artifacts.
            }
        }
    }

    private static double EvaluateClusterPurityAt5(double noise, int seed)
    {
        var rng = new Random(seed);
        var now = DateTimeOffset.UtcNow;

        var tracks = new List<TrackMetadata>();
        var embeddings = new Dictionary<string, float[]>();
        var events = new List<PlayEvent>();

        var clusterCenters = new[]
        {
            new float[] { 1f, 0f, 0f, 0f },
            new float[] { 0f, 1f, 0f, 0f },
            new float[] { 0f, 0f, 1f, 0f }
        };

        const int tracksPerCluster = 18;
        const int usersPerCluster = 7;

        for (var c = 0; c < clusterCenters.Length; c++)
        {
            for (var t = 0; t < tracksPerCluster; t++)
            {
                var id = $"c{c}-t{t}";
                tracks.Add(new TrackMetadata(
                    id,
                    $"Track {id}",
                    $"Artist {c}",
                    $"Album {c}",
                    $"album-{c}",
                    180,
                    now.AddYears(-1),
                    new[] { "genre" + c }));

                embeddings[id] = AddNoise(clusterCenters[c], noise, rng);
            }
        }

        for (var c = 0; c < clusterCenters.Length; c++)
        {
            for (var u = 0; u < usersPerCluster; u++)
            {
                var userId = $"u{c}-{u}";
                for (var i = 0; i < 40; i++)
                {
                    var sameCluster = rng.NextDouble() >= noise;
                    var chosenCluster = sameCluster ? c : rng.Next(clusterCenters.Length);
                    var trackIx = rng.Next(tracksPerCluster);
                    var trackId = $"c{chosenCluster}-t{trackIx}";

                    events.Add(new PlayEvent(
                        userId,
                        trackId,
                        now.AddMinutes(-(u * 50 + i)),
                        160,
                        180,
                        Completed: true,
                        Skipped: false));
                }
            }
        }

        var embeddingStore = new InMemoryEmbeddingStore(embeddings);
        var ann = new BruteForceAnnIndex(embeddingStore);
        var engine = new RecommendationEngine(
            new ContentBasedRecommender(embeddingStore, ann),
            new CollaborativeRecommender(),
            new UserEmbeddingUpdater(),
            new RecencyRanker(new FakeClock { UtcNow = now }),
            new InMemoryPlayEventStoreForTests(events),
            new InMemoryTrackLibraryForTests(tracks),
            embeddingStore);

        var sameClusterRecommendations = 0;
        var totalRecommendations = 0;

        for (var c = 0; c < clusterCenters.Length; c++)
        {
            for (var u = 0; u < usersPerCluster; u++)
            {
                var userId = $"u{c}-{u}";
                var seedTrack = $"c{c}-t0";
                var result = engine.Recommend(new RecommendationRequest(
                    userId,
                    RecommendationMode.NextTrack,
                    SeedTrackId: seedTrack,
                    SessionTrackIds: new[] { seedTrack },
                    CandidateCount: 25,
                    ResultCount: 5));

                foreach (var track in result.Tracks)
                {
                    if (track.TrackId.StartsWith($"c{c}-", StringComparison.Ordinal))
                    {
                        sameClusterRecommendations++;
                    }

                    totalRecommendations++;
                }
            }
        }

        return totalRecommendations == 0 ? 0d : (double)sameClusterRecommendations / totalRecommendations;
    }

    private static float[] AddNoise(float[] center, double noise, Random rng)
    {
        var next = new float[center.Length];
        for (var i = 0; i < center.Length; i++)
        {
            var jitter = (rng.NextDouble() * 2d - 1d) * noise;
            next[i] = (float)(center[i] + jitter);
        }

        return next;
    }

    private static string FindRepoRoot()
    {
        var current = new DirectoryInfo(AppContext.BaseDirectory);
        while (current is not null)
        {
            var sln = Path.Combine(current.FullName, "MusicAlgo.sln");
            if (File.Exists(sln))
            {
                return current.FullName;
            }

            current = current.Parent;
        }

        throw new DirectoryNotFoundException("Could not locate repository root (MusicAlgo.sln).");
    }
}
