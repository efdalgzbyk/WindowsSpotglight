using System;
using System.Collections.Generic;

namespace WinSpotlight.Helpers;

/// <summary>
/// Fast fuzzy string matcher returning both ranking score and exact matched character indices for UI highlighting.
/// </summary>
public static class FuzzyMatcher
{
    public static bool TryMatch(string query, string target, out double score)
    {
        return TryMatch(query, target, out score, out _);
    }

    public static bool TryMatch(string query, string target, out double score, out int[] matchedIndices)
    {
        score = 0;
        matchedIndices = [];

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
            matchedIndices = CreateRange(0, tSpan.Length);
            return true;
        }

        // Direct prefix match
        if (tSpan.StartsWith(qSpan, StringComparison.OrdinalIgnoreCase))
        {
            score = 800.0 - Math.Min(150.0, (tSpan.Length - qSpan.Length) * 1.5);
            matchedIndices = CreateRange(0, qSpan.Length);
            return true;
        }

        // Contiguous substring match
        int containsIdx = tSpan.IndexOf(qSpan, StringComparison.OrdinalIgnoreCase);
        if (containsIdx >= 0)
        {
            bool atBoundary = containsIdx == 0 || IsWordBoundary(tSpan, containsIdx);
            double baseScore = atBoundary ? 680.0 : 560.0;
            score = baseScore - (containsIdx * 2.0) - Math.Min(120.0, (tSpan.Length - qSpan.Length) * 0.8);
            matchedIndices = CreateRange(containsIdx, qSpan.Length);
            return true;
        }

        // Acronym / word-boundary match (e.g. "vsc" -> "Visual Studio Code", "wt" -> "Windows Terminal")
        if (TryMatchWordBoundaries(qSpan, tSpan, out double acronymScore, out int[] acronymIndices))
        {
            score = acronymScore;
            matchedIndices = acronymIndices;
            return true;
        }

        // Subsequence fuzzy match
        var hits = new List<int>(qSpan.Length);
        double fuzzyScore = 0;
        int qIdx = 0;
        int prevMatchIdx = -2;
        int consecutive = 0;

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
                hits.Add(tIdx);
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

        if (qIdx < qSpan.Length || hits.Count == 0)
        {
            return false;
        }

        double lengthPenalty = Math.Min(80.0, (tSpan.Length - hits.Count) * 0.9);
        score = Math.Max(10.0, 220.0 + fuzzyScore - lengthPenalty);
        matchedIndices = hits.ToArray();
        return true;
    }

    private static bool TryMatchWordBoundaries(
        ReadOnlySpan<char> query,
        ReadOnlySpan<char> target,
        out double score,
        out int[] matchedIndices)
    {
        score = 0;
        matchedIndices = [];

        var hits = new List<int>(query.Length);
        int qIdx = 0;

        for (int tIdx = 0; tIdx < target.Length && qIdx < query.Length; tIdx++)
        {
            while (qIdx < query.Length && char.IsWhiteSpace(query[qIdx]))
            {
                qIdx++;
            }

            if (qIdx >= query.Length)
            {
                break;
            }

            if ((tIdx == 0 || IsWordBoundary(target, tIdx)) &&
                char.ToUpperInvariant(query[qIdx]) == char.ToUpperInvariant(target[tIdx]))
            {
                hits.Add(tIdx);
                qIdx++;
            }
        }

        while (qIdx < query.Length && char.IsWhiteSpace(query[qIdx]))
        {
            qIdx++;
        }

        if (qIdx < query.Length || hits.Count < 2)
        {
            return false;
        }

        double lengthPenalty = Math.Min(70.0, (target.Length - hits.Count) * 0.7);
        score = 620.0 + (hits.Count * 22.0) - lengthPenalty;
        matchedIndices = hits.ToArray();
        return true;
    }

    private static int[] CreateRange(int start, int length)
    {
        var arr = new int[length];
        for (int i = 0; i < length; i++)
        {
            arr[i] = start + i;
        }

        return arr;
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
