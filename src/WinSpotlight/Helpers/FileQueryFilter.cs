using System;
using System.Collections.Generic;
using System.IO;
using WinSpotlight.Models;

namespace WinSpotlight.Helpers;

public enum FileTypeFilter
{
    Any,
    FileOnly,
    FolderOnly
}

/// <summary>
/// Parses structured inline file search filters such as:
///   ext:pdf  |  ext:jpg,png  |  folder:downloads  |  in:desktop  |  type:folder  |  content:invoice
/// Combinable freely with fuzzy file name queries (e.g. "ext:pdf folder:downloads rapor").
/// </summary>
public sealed class FileQueryFilter
{
    private static readonly Dictionary<string, string[]> FolderAliases = new(StringComparer.OrdinalIgnoreCase)
    {
        ["desktop"] = ["Desktop", "Masaüstü"],
        ["masaüstü"] = ["Desktop", "Masaüstü"],
        ["masaustu"] = ["Desktop", "Masaüstü"],
        ["documents"] = ["Documents", "Belgeler", "My Documents"],
        ["docs"] = ["Documents", "Belgeler"],
        ["belgeler"] = ["Documents", "Belgeler"],
        ["downloads"] = ["Downloads", "İndirilenler"],
        ["dl"] = ["Downloads", "İndirilenler"],
        ["indirilenler"] = ["Downloads", "İndirilenler"]
    };

    public HashSet<string> Extensions { get; } = new(StringComparer.OrdinalIgnoreCase);
    public List<string> FolderTerms { get; } = [];
    public List<string> ContentTerms { get; } = [];
    public FileTypeFilter TypeFilter { get; private set; } = FileTypeFilter.Any;
    public string RemainingQuery { get; private set; } = string.Empty;

    public bool HasAnyFilter =>
        Extensions.Count > 0 ||
        FolderTerms.Count > 0 ||
        ContentTerms.Count > 0 ||
        TypeFilter != FileTypeFilter.Any;

    public bool HasContentFilter => ContentTerms.Count > 0;

    public static FileQueryFilter Parse(string query)
    {
        var filter = new FileQueryFilter();
        if (string.IsNullOrWhiteSpace(query))
        {
            return filter;
        }

        List<string> tokens = Tokenize(query);
        var remaining = new List<string>(tokens.Count);

        foreach (string rawToken in tokens)
        {
            int colonIdx = rawToken.IndexOf(':');
            if (colonIdx <= 0 || colonIdx == rawToken.Length - 1)
            {
                remaining.Add(rawToken);
                continue;
            }

            string key = rawToken[..colonIdx].Trim().ToLowerInvariant();
            string value = rawToken[(colonIdx + 1)..].Trim().Trim('"');
            if (string.IsNullOrEmpty(value))
            {
                remaining.Add(rawToken);
                continue;
            }

            switch (key)
            {
                case "ext" or "uzanti" or "uzantı":
                    foreach (string part in value.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
                    {
                        string normalized = part.StartsWith('.') ? part.ToLowerInvariant() : "." + part.ToLowerInvariant();
                        filter.Extensions.Add(normalized);
                    }
                    break;

                case "folder" or "in" or "dir" or "klasor" or "klasör":
                    filter.FolderTerms.Add(value);
                    break;

                case "type" or "tip" or "tur" or "tür":
                    if (value.Equals("folder", StringComparison.OrdinalIgnoreCase) ||
                        value.Equals("dir", StringComparison.OrdinalIgnoreCase) ||
                        value.Equals("directory", StringComparison.OrdinalIgnoreCase) ||
                        value.Equals("klasör", StringComparison.OrdinalIgnoreCase) ||
                        value.Equals("klasor", StringComparison.OrdinalIgnoreCase))
                    {
                        filter.TypeFilter = FileTypeFilter.FolderOnly;
                    }
                    else if (value.Equals("file", StringComparison.OrdinalIgnoreCase) ||
                             value.Equals("dosya", StringComparison.OrdinalIgnoreCase))
                    {
                        filter.TypeFilter = FileTypeFilter.FileOnly;
                    }
                    else
                    {
                        remaining.Add(rawToken);
                    }
                    break;

                case "content" or "text" or "grep" or "icerik" or "içerik":
                    filter.ContentTerms.Add(value);
                    break;

                default:
                    remaining.Add(rawToken);
                    break;
            }
        }

        filter.RemainingQuery = string.Join(" ", remaining).Trim();
        return filter;
    }

    public bool MatchesMetadata(IndexedFile file)
    {
        if (TypeFilter == FileTypeFilter.FolderOnly && !file.IsDirectory)
        {
            return false;
        }

        if (TypeFilter == FileTypeFilter.FileOnly && file.IsDirectory)
        {
            return false;
        }

        if (Extensions.Count > 0)
        {
            if (file.IsDirectory || string.IsNullOrEmpty(file.Extension) || !Extensions.Contains(file.Extension))
            {
                return false;
            }
        }

        if (FolderTerms.Count > 0)
        {
            string haystack = file.IsDirectory ? file.FullPath : file.DirectoryName;
            foreach (string folderTerm in FolderTerms)
            {
                if (!MatchesFolderTerm(haystack, folderTerm))
                {
                    return false;
                }
            }
        }

        return true;
    }

    private static bool MatchesFolderTerm(string directoryPath, string term)
    {
        if (string.IsNullOrWhiteSpace(directoryPath))
        {
            return false;
        }

        if (directoryPath.Contains(term, StringComparison.OrdinalIgnoreCase))
        {
            return true;
        }

        if (FolderAliases.TryGetValue(term, out string[]? aliases))
        {
            foreach (string alias in aliases)
            {
                if (directoryPath.Contains(alias, StringComparison.OrdinalIgnoreCase))
                {
                    return true;
                }
            }

            // Also match resolved OS KnownFolder paths for localized Windows installs
            string? resolvedKnown = term.ToLowerInvariant() switch
            {
                "desktop" or "masaüstü" or "masaustu" => Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory),
                "documents" or "docs" or "belgeler" => Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments),
                "downloads" or "dl" or "indirilenler" => NativeMethods.GetDownloadsFolderPath(),
                _ => null
            };

            if (!string.IsNullOrWhiteSpace(resolvedKnown) &&
                directoryPath.StartsWith(resolvedKnown.TrimEnd(Path.DirectorySeparatorChar), StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }
        }

        return false;
    }

    private static List<string> Tokenize(string input)
    {
        var tokens = new List<string>();
        int i = 0;
        while (i < input.Length)
        {
            while (i < input.Length && char.IsWhiteSpace(input[i])) i++;
            if (i >= input.Length) break;

            int start = i;
            bool inQuotes = false;
            while (i < input.Length)
            {
                char ch = input[i];
                if (ch == '"')
                {
                    inQuotes = !inQuotes;
                    i++;
                    continue;
                }

                if (!inQuotes && char.IsWhiteSpace(ch))
                {
                    break;
                }

                i++;
            }

            tokens.Add(input[start..i]);
        }

        return tokens;
    }
}
