using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;

namespace MusicAlgo.Recs.Core;

public static class TextNormalizer
{
    public static string NormalizeTitle(string input) => NormalizeCore(input);

    public static string NormalizeArtist(string input) => NormalizeCore(input, removeFeaturing: true);

    public static IReadOnlyList<string> Tokenize(string input)
    {
        var normalized = NormalizeCore(input, removeFeaturing: true);
        return normalized.Split(' ', StringSplitOptions.RemoveEmptyEntries);
    }

    private static string NormalizeCore(string input, bool removeFeaturing = false)
    {
        if (string.IsNullOrWhiteSpace(input))
        {
            return string.Empty;
        }

        var working = input;
        if (removeFeaturing)
        {
            working = TruncateAtFeaturing(working);
        }

        working = StripBracketed(working);
        working = working.Replace("&", " and ");

        var builder = new StringBuilder();
        var lastWasSpace = false;
        foreach (var ch in working.ToLowerInvariant())
        {
            if (char.IsLetterOrDigit(ch))
            {
                builder.Append(ch);
                lastWasSpace = false;
                continue;
            }

            if (!lastWasSpace)
            {
                builder.Append(' ');
                lastWasSpace = true;
            }
        }

        return builder.ToString().Trim();
    }

    private static string StripBracketed(string input)
    {
        var builder = new StringBuilder();
        var depth = 0;
        foreach (var ch in input)
        {
            if (ch is '(' or '[' or '{')
            {
                depth++;
                continue;
            }

            if (ch is ')' or ']' or '}')
            {
                depth = Math.Max(0, depth - 1);
                continue;
            }

            if (depth == 0)
            {
                builder.Append(ch);
            }
        }

        return builder.ToString();
    }

    private static string TruncateAtFeaturing(string input)
    {
        var lowered = input.ToLowerInvariant();
        foreach (var marker in new[] { " feat ", " featuring ", " ft " })
        {
            var idx = lowered.IndexOf(marker, StringComparison.Ordinal);
            if (idx > 0)
            {
                return input[..idx];
            }
        }

        return input;
    }
}

public static class Similarity
{
    public static double CosineSimilarity(float[] left, float[] right)
    {
        if (left.Length == 0 || right.Length == 0 || left.Length != right.Length)
        {
            return 0d;
        }

        double dot = 0d;
        double leftNorm = 0d;
        double rightNorm = 0d;

        for (var i = 0; i < left.Length; i++)
        {
            dot += left[i] * right[i];
            leftNorm += left[i] * left[i];
            rightNorm += right[i] * right[i];
        }

        if (leftNorm <= 0d || rightNorm <= 0d)
        {
            return 0d;
        }

        return dot / (Math.Sqrt(leftNorm) * Math.Sqrt(rightNorm));
    }

    public static double TokenJaccard(IReadOnlyList<string> left, IReadOnlyList<string> right)
    {
        if (left.Count == 0 || right.Count == 0)
        {
            return 0d;
        }

        var leftSet = new HashSet<string>(left);
        var rightSet = new HashSet<string>(right);
        var intersection = leftSet.Intersect(rightSet).Count();
        var union = leftSet.Union(rightSet).Count();
        return union == 0 ? 0d : (double)intersection / union;
    }

    public static double NormalizedLevenshtein(string left, string right)
    {
        var distance = LevenshteinDistance(left, right);
        var maxLen = Math.Max(left.Length, right.Length);
        return maxLen == 0 ? 1d : 1d - (double)distance / maxLen;
    }

    public static int LevenshteinDistance(string left, string right)
    {
        var rows = left.Length + 1;
        var cols = right.Length + 1;
        var dp = new int[rows, cols];

        for (var i = 0; i < rows; i++)
        {
            dp[i, 0] = i;
        }

        for (var j = 0; j < cols; j++)
        {
            dp[0, j] = j;
        }

        for (var i = 1; i < rows; i++)
        {
            for (var j = 1; j < cols; j++)
            {
                var cost = left[i - 1] == right[j - 1] ? 0 : 1;
                dp[i, j] = Math.Min(
                    Math.Min(dp[i - 1, j] + 1, dp[i, j - 1] + 1),
                    dp[i - 1, j - 1] + cost);
            }
        }

        return dp[rows - 1, cols - 1];
    }

    public static double CompositeStringScore(string left, string right)
    {
        var leftTokens = TextNormalizer.Tokenize(left);
        var rightTokens = TextNormalizer.Tokenize(right);
        var jaccard = TokenJaccard(leftTokens, rightTokens);
        var normalizedLeft = string.Join(' ', leftTokens);
        var normalizedRight = string.Join(' ', rightTokens);
        var levenshtein = NormalizedLevenshtein(normalizedLeft, normalizedRight);
        return 0.7d * jaccard + 0.3d * levenshtein;
    }
}
