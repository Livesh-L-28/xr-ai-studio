using System;
using System.Collections.Generic;
using System.IO;

namespace XRAI.Toolkit.Runtime.Knowledge
{
    /// <summary>
    /// Enumerates supported document files across a folder tree for multi-file RAG ingestion (B02).
    /// </summary>
    public static class FolderDocumentEnumerator
    {
        private static readonly HashSet<string> SupportedExtensions =
            new HashSet<string>(StringComparer.OrdinalIgnoreCase)
            {
                ".txt", ".md", ".markdown", ".csv", ".json", ".html", ".htm", ".pdf", ".docx"
            };

        public static IReadOnlyList<string> EnumerateSupportedFiles(string rootDirectory, bool recursive = true)
        {
            if (string.IsNullOrWhiteSpace(rootDirectory) || !Directory.Exists(rootDirectory))
                return Array.Empty<string>();

            var option = recursive ? SearchOption.AllDirectories : SearchOption.TopDirectoryOnly;
            var results = new List<string>();
            foreach (string path in Directory.EnumerateFiles(rootDirectory, "*.*", option))
            {
                if (SupportedExtensions.Contains(Path.GetExtension(path)))
                    results.Add(path);
            }
            results.Sort(StringComparer.OrdinalIgnoreCase);
            return results;
        }
    }
}
