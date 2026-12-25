using System;
using System.IO;
using System.Text;

namespace XRAI.Toolkit.Runtime.Memory
{
    /// <summary>
    /// Local JSON file storage adapter for session memory persistence (G10).
    /// </summary>
    public sealed class FileMemoryStorageAdapter
    {
        private readonly string _rootDirectory;

        public FileMemoryStorageAdapter(string rootDirectory)
        {
            if (string.IsNullOrWhiteSpace(rootDirectory))
                throw new ArgumentException("Root directory is required.");
            _rootDirectory = rootDirectory;
        }

        public string GetSessionFilePath(string sessionId)
        {
            string safe = SanitizeId(sessionId);
            return Path.Combine(_rootDirectory, $"{safe}.json");
        }

        public void SaveRawJson(string sessionId, string json)
        {
            Directory.CreateDirectory(_rootDirectory);
            File.WriteAllText(GetSessionFilePath(sessionId), json ?? "{}", Encoding.UTF8);
        }

        public bool TryLoadRawJson(string sessionId, out string json)
        {
            json = null;
            string path = GetSessionFilePath(sessionId);
            if (!File.Exists(path)) return false;
            json = File.ReadAllText(path, Encoding.UTF8);
            return true;
        }

        private static string SanitizeId(string id)
        {
            if (string.IsNullOrWhiteSpace(id)) return "default";
            foreach (char c in Path.GetInvalidFileNameChars())
                id = id.Replace(c, '_');
            return id.Trim();
        }
    }
}
