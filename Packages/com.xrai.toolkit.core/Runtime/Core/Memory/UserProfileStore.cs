using System;
using System.Collections.Generic;

namespace XRAI.Toolkit.Runtime.Memory
{
    [Serializable]
    public sealed class UserProfileRecord
    {
        public string UserId = string.Empty;
        public string DisplayName = string.Empty;
        public string PreferredLanguage = "en";
        public string ExpertiseLevel = "beginner";
        public Dictionary<string, string> Preferences = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
    }

    /// <summary>
    /// Isolated user profile store supporting per-user preferences and assistant context personalization (G05).
    /// </summary>
    public sealed class UserProfileStore
    {
        private readonly object _lock = new object();
        private readonly Dictionary<string, UserProfileRecord> _profiles =
            new Dictionary<string, UserProfileRecord>(StringComparer.Ordinal);

        public void Upsert(UserProfileRecord profile)
        {
            if (profile == null || string.IsNullOrWhiteSpace(profile.UserId))
                throw new ArgumentException("UserId is required.");
            lock (_lock) { _profiles[profile.UserId.Trim()] = profile; }
        }

        public bool TryGet(string userId, out UserProfileRecord profile)
        {
            profile = null;
            if (string.IsNullOrWhiteSpace(userId)) return false;
            lock (_lock) { return _profiles.TryGetValue(userId.Trim(), out profile); }
        }

        public bool Remove(string userId)
        {
            if (string.IsNullOrWhiteSpace(userId)) return false;
            lock (_lock) { return _profiles.Remove(userId.Trim()); }
        }
    }
}
