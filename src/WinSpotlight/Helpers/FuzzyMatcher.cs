using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;

namespace WinSpotlight.Helpers;

/// <summary>
/// High-throughput fuzzy string matcher featuring a 64-bit character bitmask pre-filter
/// and zero-allocation scoring pass (indices are computed only for final Top-K winners).
/// </summary>
public static class FuzzyMatcher
{
    /// <summary>
    /// Computes a 64-bit presence mask for ASCII letters (bits 0..25) and digits (bits 26..35).
    /// Enables O(1) bitwise rejection of 95%+ non-matching candidates before string scanning.
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static ulong ComputeCharMask(ReadOnlySpan<char> text)
    {
        ulong mask = 0;
        for (int i = 0; i < text.Length; i++)
        {
            char c = text[i];
            if ((uint)(c - 'a') <= 25u)
            {
                mask |= 1UL << (c - 'a');
            }
            else if ((uint)(c - 'A') <= 25u)
            {
                mask |= 1UL << (c - 'A');
            }
            else if ((uint)(c - '0') <= 9u)
            {
                mask |= 1UL << (26 + (c - '0'));
            }
        }

        return mask;
    }

    /// <summary>
    /// Ultra-fast allocation-free score-only match pass for scanning thousands of indexed items.
    /// </summary>
    public static bool TryScore(ReadOnlySpan<char> query, ulong queryMask, string target, ulong targetMask, out double score)
    {
        score = 0;
        if ((targetMask & queryMask) != queryMask)
        {
            return false;
        }

        ReadOnlySpan<char> tSpan = target.AsSpan();
        if (query.Length == 0 || tSpan.Length == 0)
        {
            return false;
        }

        // Exact case-insensitive match
        if (query.Equals(tSpan, StringComparison.OrdinalIgnoreCase))
        {
            score = 1000.0;
            return true;
        }

        // Direct prefix match
        if (tSpan.StartsWith(query, StringComparison.OrdinalIgnoreCase))
        {
            score = 800.0 - Math.Min(150.0, (tSpan.Length - query.Length) * 1.5);
            return true;
        }

        // Contiguous substring match
        int containsIdx = tSpan.IndexOf(query, StringComparison.OrdinalIgnoreCase);
        if (containsIdx >= 0)
        {
            bool atBoundary = containsIdx == 0 || IsWordBoundary(tSpan, containsIdx);
            double baseScore = atBoundary ? 680.0 : 560.0;
            score = baseScore - (containsIdx * 2.0) - Math.Min(120.0, (tSpan.Length - query.Length) * 0.8);
            return true;
        }

        // Acronym / word-boundary score-only check (zero heap allocations)
        if (TryScoreWordBoundaries(query, tSpan, out double acronymScore))
        {
            score = acronymScore;
            return true;
        }

        // Subsequence fuzzy score-only check (zero heap allocations)
        double fuzzyScore = 0;
        int qIdx = 0;
        int prevMatchIdx = -2;
        int consecutive = 0;
        int matchedChars = 0;

        for (int tIdx = 0; tIdx < tSpan.Length && qIdx < query.Length; tIdx++)
        {
            while (qIdx < query.Length && char.IsWhiteSpace(query[qIdx]))
            {
                qIdx++;
            }

            if (qIdx >= query.Length) break;

            if (CharsEqualIgnoreCase(query[qIdx], tSpan[tIdx]))
            {
                matchedChars++;
                double charScore = 16.0;

                if (tIdx == 0) charScore += 32.0;
                else if (IsWordBoundary(tSpan, tIdx)) charScore += 26.0;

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

        while (qIdx < query.Length && char.IsWhiteSpace(query[qIdx]))
        {
            qIdx++;
        }

        if (qIdx < query.Length || matchedChars == 0)
        {
            return false;
        }

        double lengthPenalty = Math.Min(80.0, (tSpan.Length - matchedChars) * 0.9);
        score = Math.Max(10.0, 220.0 + fuzzyScore - lengthPenalty);
        return true;
    }

    public static bool TryMatch(string query, string target, out double score)
    {
        if (string.IsNullOrWhiteSpace(query) || string.IsNullOrEmpty(target))
        {
            score = 0;
            return false;
        }

        ReadOnlySpan<char> qSpan = query.AsSpan().Trim();
        return TryScore(qSpan, ComputeCharMask(qSpan), target, ComputeCharMask(target.AsSpan()), out score);
    }

    /// <summary>
    /// Full match returning exact highlighted character indices (called only for winning Top-K results).
    /// </summary>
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

        if (qSpan.Equals(tSpan, StringComparison.OrdinalIgnoreCase))
        {
            score = 1000.0;
            matchedIndices = CreateRange(0, tSpan.Length);
            return true;
        }

        if (tSpan.StartsWith(qSpan, StringComparison.OrdinalIgnoreCase))
        {
            score = 800.0 - Math.Min(150.0, (tSpan.Length - qSpan.Length) * 1.5);
            matchedIndices = CreateRange(0, qSpan.Length);
            return true;
        }

        int containsIdx = tSpan.IndexOf(qSpan, StringComparison.OrdinalIgnoreCase);
        if (containsIdx >= 0)
        {
            bool atBoundary = containsIdx == 0 || IsWordBoundary(tSpan, containsIdx);
            double baseScore = atBoundary ? 680.0 : 560.0;
            score = baseScore - (containsIdx * 2.0) - Math.Min(120.0, (tSpan.Length - qSpan.Length) * 0.8);
            matchedIndices = CreateRange(containsIdx, qSpan.Length);
            return true;
        }

        if (TryMatchWordBoundaries(qSpan, tSpan, out double acronymScore, out int[] acronymIndices))
        {
            score = acronymScore;
            matchedIndices = acronymIndices;
            return true;
        }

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

            if (qIdx >= qSpan.Length) break;

            if (CharsEqualIgnoreCase(qSpan[qIdx], tSpan[tIdx]))
            {
                hits.Add(tIdx);
                double charScore = 16.0;

                if (tIdx == 0) charScore += 32.0;
                else if (IsWordBoundary(tSpan, tIdx)) charScore += 26.0;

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

    private static bool TryScoreWordBoundaries(ReadOnlySpan<char> query, ReadOnlySpan<char> target, out double score)
    {
        score = 0;
        int hits = 0;
        int qIdx = 0;

        for (int tIdx = 0; tIdx < target.Length && qIdx < query.Length; tIdx++)
        {
            while (qIdx < query.Length && char.IsWhiteSpace(query[qIdx]))
            {
                qIdx++;
            }

            if (qIdx >= query.Length) break;

            if ((tIdx == 0 || IsWordBoundary(target, tIdx)) && CharsEqualIgnoreCase(query[qIdx], target[tIdx]))
            {
                hits++;
                qIdx++;
            }
        }

        while (qIdx < query.Length && char.IsWhiteSpace(query[qIdx]))
        {
            qIdx++;
        }

        if (qIdx < query.Length || hits < 2)
        {
            return false;
        }

        double lengthPenalty = Math.Min(70.0, (target.Length - hits) * 0.7);
        score = 620.0 + (hits * 22.0) - lengthPenalty;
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

            if (qIdx >= query.Length) break;

            if ((tIdx == 0 || IsWordBoundary(target, tIdx)) && CharsEqualIgnoreCase(query[qIdx], target[tIdx]))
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

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static bool CharsEqualIgnoreCase(char a, char b)
    {
        if (a == b) return true;
        // Fast ASCII fold avoids Culture/Unicode overhead on 99% of filenames
        if (a < 128 && b < 128)
        {
            return (a | 0x20) == (b | 0x20) && (uint)((a | 0x20) - 'a') <= 25u;
        }

        return char.ToUpperInvariant(a) == char.ToUpperInvariant(b);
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

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static bool IsWordBoundary(ReadOnlySpan<char> text, int index)
    {
        if (index <= 0) return true;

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
            if (char.IsWhiteSpace(span[i])) count++;
        }

        return count;
    }
}
