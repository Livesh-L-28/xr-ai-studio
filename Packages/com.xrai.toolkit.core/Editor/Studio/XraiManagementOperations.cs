using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Newtonsoft.Json;
using XRAI.Toolkit.Runtime;
using XRAI.Toolkit.Runtime.Memory;
using XRAI.Toolkit.Runtime.Providers;

namespace XRAI.Toolkit.Studio.Editor
{
    public sealed class XraiMemoryInspection
    {
        public string SessionId;
        public string Storage;
        public bool Exists;
        public string Summary;
        public List<StoredTurn> Turns = new List<StoredTurn>();
    }

    public sealed class XraiProviderDiscoveryCheck
    {
        public bool DiscoverySucceeded;
        public bool SelectedModelAvailable;
        public string Message;
        public IReadOnlyList<string> Models = Array.Empty<string>();
    }

    /// <summary>Management operations use the same stores and provider adapters as application runtime.</summary>
    public static class XraiManagementOperations
    {
        public static string DefaultPersistentMemoryPath => Path.Combine(UnityEngine.Application.persistentDataPath, "xrai_persistent_memory.json");

        private static string RequireSession(string sessionId)
        {
            if (string.IsNullOrWhiteSpace(sessionId)) throw new ArgumentException("Enter the session ID used by the application.", nameof(sessionId));
            return sessionId;
        }

        private static string PersistentPath(string overridePath) => Path.GetFullPath(string.IsNullOrWhiteSpace(overridePath) ? DefaultPersistentMemoryPath : overridePath);

        private static void ValidatePersistentFile(string path)
        {
            // The runtime loader tolerates corrupt files. Management must never report such a file
            // as empty or overwrite it when the user requests deletion of a single session.
            if (!File.Exists(path)) return;
            try
            {
                var records = JsonConvert.DeserializeObject<Dictionary<string, PersistentSessionRecord>>(File.ReadAllText(path));
                if (records == null) throw new JsonSerializationException("Expected a session record dictionary.");
                if (records.Any(pair => pair.Value == null))
                    throw new JsonSerializationException("Persistent sessions must contain record objects.");
            }
            catch (JsonException ex)
            {
                throw new InvalidDataException("Persistent memory is malformed. The file was preserved; restore or repair it before managing sessions.", ex);
            }
        }

        public static XraiMemoryInspection InspectMemory(string sessionId, bool persistent, string overridePath = null)
        {
            string session = RequireSession(sessionId);
            var snapshot = new XraiMemoryInspection { SessionId = session, Storage = persistent ? "persistent" : "session", Summary = string.Empty };
            if (persistent)
            {
                string path = PersistentPath(overridePath);
                ValidatePersistentFile(path);
                var record = PersistentMemoryStore.LoadSession(session, path);
                snapshot.Exists = record != null;
                snapshot.Summary = ToolkitDiagnosticRegistry.RedactSensitive(record?.Summary);
                snapshot.Turns = (record?.Turns ?? new List<StoredTurn>()).Where(t => t != null).Select(t => new StoredTurn
                {
                    Role = ToolkitDiagnosticRegistry.RedactSensitive(t.Role),
                    Content = ToolkitDiagnosticRegistry.RedactSensitive(t.Content),
                    TimestampUtc = t.TimestampUtc
                }).ToList();
            }
            else
            {
                var turns = SessionMemoryStore.GetTurns(session);
                snapshot.Exists = turns.Count > 0;
                snapshot.Turns = turns.Select(t => new StoredTurn
                {
                    Role = ToolkitDiagnosticRegistry.RedactSensitive(t.Role),
                    Content = ToolkitDiagnosticRegistry.RedactSensitive(t.Content),
                    TimestampUtc = t.TimestampUtc
                }).ToList();
            }
            return snapshot;
        }

        public static bool EditMemoryTurn(string sessionId, bool persistent, int index, DateTime expectedTimestampUtc,
            string replacement, string overridePath = null)
        {
            string session = RequireSession(sessionId);
            if (persistent)
            {
                string path = PersistentPath(overridePath);
                ValidatePersistentFile(path);
                return PersistentMemoryStore.TryEditTurn(session, index, expectedTimestampUtc, replacement, path);
            }
            return SessionMemoryStore.TryEditTurn(session, index, expectedTimestampUtc, replacement);
        }

        public static bool ClearMemory(string sessionId, bool persistent, string overridePath = null)
        {
            string session = RequireSession(sessionId);
            if (persistent)
            {
                string path = PersistentPath(overridePath);
                ValidatePersistentFile(path);
                return PersistentMemoryStore.DeleteSession(session, path);
            }
            bool existed = SessionMemoryStore.GetTurns(session).Count > 0;
            SessionMemoryStore.ClearSession(session);
            return existed;
        }

        public static int ExportMemory(string sessionId, bool persistent, string outputPath, string overridePath = null)
        {
            if (string.IsNullOrWhiteSpace(outputPath)) throw new ArgumentException("Select a JSON export file.", nameof(outputPath));
            string destination = Path.GetFullPath(outputPath);
            if (string.Equals(destination, PersistentPath(overridePath), StringComparison.OrdinalIgnoreCase)
                || string.Equals(destination, Path.GetFullPath(DefaultPersistentMemoryPath), StringComparison.OrdinalIgnoreCase))
                throw new ArgumentException("Choose an export file different from the persistent memory store.", nameof(outputPath));
            var snapshot = InspectMemory(sessionId, persistent, overridePath);
            File.WriteAllText(destination, JsonConvert.SerializeObject(snapshot, Formatting.Indented), new UTF8Encoding(false));
            return snapshot.Turns.Count;
        }

        private sealed class EnvironmentCredential : ICredentialProvider
        {
            private readonly string _variable;
            public EnvironmentCredential(string variable) { _variable = variable; }
            public string GetBearerToken() => string.IsNullOrWhiteSpace(_variable) ? null : Environment.GetEnvironmentVariable(_variable);
        }

        public static async Task<XraiProviderDiscoveryCheck> DiscoverProviderModelsAsync(LlmGenerationOptions options, CancellationToken cancellationToken)
        {
            if (options == null) throw new ArgumentNullException(nameof(options));
            ILlmModelDiscoveryProvider discovery;
            switch (options.ProviderKind)
            {
                case LlmProviderKind.Ollama: discovery = new OllamaLlmProvider(options); break;
                case LlmProviderKind.OpenAiCompatible: discovery = new OpenAiCompatibleLlmProvider(options, new EnvironmentCredential(options.BearerEnvVarName)); break;
                case LlmProviderKind.Gemini: discovery = new GeminiLlmProvider(options, new EnvironmentCredential(options.BearerEnvVarName)); break;
                case LlmProviderKind.Claude: discovery = new ClaudeLlmProvider(options, new EnvironmentCredential(options.BearerEnvVarName)); break;
                case LlmProviderKind.Mock:
                    return new XraiProviderDiscoveryCheck { Message = "Mock provider selected. Live provider connectivity and model inference remain unverified." };
                default:
                    return new XraiProviderDiscoveryCheck { Message = "Model discovery is not supported for this provider profile. Connectivity and inference remain unverified; run a real request in the Playground." };
            }
            try
            {
                cancellationToken.ThrowIfCancellationRequested();
                var result = await discovery.DiscoverModelsAsync(cancellationToken);
                cancellationToken.ThrowIfCancellationRequested();
                if (result == null || !result.Success)
                    return new XraiProviderDiscoveryCheck { Message = "Model discovery failed: " + ToolkitDiagnosticRegistry.RedactSensitive(result?.ErrorMessage ?? "No provider response.") };
                var models = (result.Models ?? new List<string>()).Where(m => !string.IsNullOrWhiteSpace(m)).Distinct(StringComparer.Ordinal).ToArray();
                bool available = models.Contains(options.Model, StringComparer.Ordinal)
                    || (options.ProviderKind == LlmProviderKind.Ollama && !string.IsNullOrWhiteSpace(options.Model) && models.Contains(options.Model + ":latest", StringComparer.Ordinal));
                string state = available ? "Configured model is listed" : "Configured model was not listed";
                return new XraiProviderDiscoveryCheck
                {
                    DiscoverySucceeded = true,
                    SelectedModelAvailable = available,
                    Models = models,
                    Message = $"Discovery succeeded: {models.Length} model(s). {state}. Inference remains unverified until a real request succeeds."
                };
            }
            catch (OperationCanceledException) { return new XraiProviderDiscoveryCheck { Message = "Model discovery cancelled or timed out. Connectivity and inference remain unverified." }; }
            catch (Exception ex) { return new XraiProviderDiscoveryCheck { Message = "Model discovery failed: " + ToolkitDiagnosticRegistry.RedactSensitive(ex.Message) }; }
        }
    }
}
