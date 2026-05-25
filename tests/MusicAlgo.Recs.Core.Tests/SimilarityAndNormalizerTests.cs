using MusicAlgo.Recs.Core;

namespace MusicAlgo.Recs.Core.Tests;

public class SimilarityAndNormalizerTests
{
    [Fact]
    public void CosineSimilarity_ReturnsOne_ForIdenticalVectors()
    {
        var left = new float[] { 1f, 2f, 3f };
        var right = new float[] { 1f, 2f, 3f };

        var score = Similarity.CosineSimilarity(left, right);

        Assert.Equal(1d, score, 6);
    }

    [Fact]
    public void CompositeStringScore_IgnoresFeaturingAndPunctuation()
    {
        var score = Similarity.CompositeStringScore(
            "Midnight City (Radio Edit)",
            "Midnight City feat Someone");

        Assert.True(score > 0.60d);
    }

    [Fact]
    public void NormalizeArtist_RemovesFeaturingSection()
    {
        var normalized = TextNormalizer.NormalizeArtist("Artist Name feat Guest");

        Assert.Equal("artist name", normalized);
    }
}
