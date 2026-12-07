using System;

namespace WinSpotlight.Helpers;

/// <summary>
/// Fast, allocation-free fuzzy string matcher tailored for desktop launchers.
/// Rewards exact matches, prefixes, contiguous runs, acronym/word-boundary hits,
/// and shorter target strings.
/// </summary>
public static class FuzzyMatcher
{
    public static bool TryMatch(string query, string target, out double score)
    {
        score = 0;
        if (string.IsNullOrWhiteSpace(query) || string.IsNullOrEmpty(target))
        {
            return false;
        }

        ReadOnlySpan<char> qSpan = query.AsSpan().Trim();
        ReadOnlySpan<char> tSpan = target.AsSpan();

        if (qSpan.Length == 0 || qSpan.Length > tSpan.Length + CountSpaces(qSpan))
        {
            return false;
        }

        // Exact case-insensitive match
        if (qSpan.Equals(tSpan, StringComparison.OrdinalIgnoreCase))
        {
            score = 1000.0;
            return true;
        }

        // Direct prefix match
        if (tSpan.StartsWith(qSpan, StringComparison.OrdinalIgnoreCase))
        {
            score = 800.0 - Math.Min(150.0, (tSpan.Length - qSpan.Length) * 1.5);
            return true;
        }

        // Contiguous substring match
        int containsIdx = tSpan.IndexOf(qSpan, StringComparison.OrdinalIgnoreCase);
        if (containsIdx >= 0)
        {
            bool atBoundary = containsIdx == 0 || IsWordBoundary(tSpan, containsIdx);
            double baseScore = atBoundary ? 680.0 : 560.0;
            score = baseScore - (containsIdx * 2.0) - Math.Min(120.0, (tSpan.Length - qSpan.Length) * 0.8);
            return true;
        }

        // Subsequence fuzzy match (ignoring spaces in query for multi-word jumps like "vs code" -> "Visual Studio Code")
        double fuzzyScore = 0;
        int qIdx = 0;
        int prevMatchIdx = -2;
        int consecutive = 0;
        int matchedChars = 0;

        for (int tIdx = 0; tIdx < tSpan.Length && qIdx < qSpan.Length; tIdx++)
        {
            while (qIdx < qSpan.Length && char.IsWhiteSpace(qSpan[qIdx]))
            {
                qIdx++;
            }

            if (qIdx >= qSpan.Length)
            {
                break;
            }

            if (char.ToUpperInvariant(qSpan[qIdx]) == char.ToUpperInvariant(tSpan[tIdx]))
            {
                matchedChars++;
                double charScore = 16.0;

                if (tIdx == 0)
                {
                    charScore += 32.0;
                }
                else if (IsWordBoundary(tSpan, tIdx))
                {
                    charScore += 26.0;
                }

                if (tIdx == prevMatchIdx + 1)
                {
                    consecutive++;
                    charScore += 14.0 + Math.Min(24.0, consecutive * 4.0);
                }
                else
                {
                    consecutive = 0;
                    if (prevMatchIdx >= 0)
                    {
                        int gap = tIdx - prevMatchIdx - 1;
                        charScore -= Math.Min(12.0, gap * 1.2);
                    }
                }

                // Prefer matches appearing earlier in the string
                charScore -= Math.Min(10.0, tIdx * 0.25);

                fuzzyScore += charScore;
                prevMatchIdx = tIdx;
                qIdx++;
            }
        }

        while (qIdx < qSpan.Length && char.IsWhiteSpace(qSpan[qIdx]))
        {
            qIdx++;
        }

        if (qIdx < qSpan.Length || matchedChars == 0)
        {
            return false;
        }

        // Normalize and favor concise names slightly
        double lengthPenalty = Math.Min(80.0, (tSpan.Length - matchedChars) * 0.9);
        score = Math.Max(10.0, 220.0 + fuzzyScore - lengthPenalty);
        return true;
    }

    private static bool IsWordBoundary(ReadOnlySpan<char> text, int index)
    {
        if (index <= 0)
        {
            return true;
        }

        char prev = text[index - 1];
        char curr = text[index];

        if (prev is ' ' or '-' or '_' or '.' or '\\' or '/' or '(' or '[')
        {
            return true;
        }

        // CamelCase transition (e.g., "PowerShell" -> 'S', "OneNote" -> 'N')
        return char.IsLower(prev) && char.IsUpper(curr);
    }

    private static int CountSpaces(ReadOnlySpan<char> span)
    {
        int count = 0;
        for (int i = 0; i < span.Length; i++)
        {
            if (char.IsWhiteSpace(span[i]))
            {
                count++;
            }
        }

        return count;
    }
}
