using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using Newtonsoft.Json;

namespace AcManager.Tools.Helpers {
    public sealed class LiveContentListRequest {
        private static readonly Regex ContentId = new Regex(@"\A[a-zA-Z0-9_][a-zA-Z0-9_.-]{0,119}\z");

        public bool Tracks { get; }
        public IReadOnlyList<string> Ids { get; }
        public bool Select { get; }
        public string Action { get; }

        private LiveContentListRequest(bool tracks, List<string> ids, bool select, string action) {
            Tracks = tracks;
            Ids = ids.AsReadOnly();
            Select = select;
            Action = action;
        }

        public string Filter => string.Join(" | ", Ids.Select(id => "id:'" + id + "'"));

        // Only accept literal IDs. Never interpret a site-supplied filter or a path.
        public static LiveContentListRequest Parse(string kind, string json, bool select, string action) {
            if (kind != "car" && kind != "track" || string.IsNullOrEmpty(json) || json.Length > 16384 ||
                    action != null && (!select || !ContentId.IsMatch(action))) return null;

            var ids = new List<string>();
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            try {
                using (var reader = new JsonTextReader(new StringReader(json)) { DateParseHandling = DateParseHandling.None }) {
                    if (!reader.Read() || reader.TokenType != JsonToken.StartArray) return null;
                    while (reader.Read() && reader.TokenType == JsonToken.String) {
                        var id = (string)reader.Value;
                        if (ids.Count >= 96 || !ContentId.IsMatch(id) || !seen.Add(id)) return null;
                        ids.Add(id);
                    }
                    if (ids.Count == 0 || reader.TokenType != JsonToken.EndArray || reader.Read()) return null;
                }
            } catch (JsonException) {
                return null;
            }
            return new LiveContentListRequest(kind == "track", ids, select, action);
        }

        public static bool IsSameOrigin(string start, string current) {
            return Uri.TryCreate(start, UriKind.Absolute, out var a) && Uri.TryCreate(current, UriKind.Absolute, out var b)
                    && (a.Scheme == Uri.UriSchemeHttps || a.Scheme == Uri.UriSchemeHttp && a.IsLoopback)
                    && a.Scheme == b.Scheme && a.Host == b.Host && a.Port == b.Port;
        }

        // Use the existing CM action IDs, independent of the localized captions.
        public bool MatchesAction(string id) {
            if (Action == null) return false;
            var name = string.Equals(Action, "remove", StringComparison.OrdinalIgnoreCase) ? "Delete" : Action;
            return string.Equals(id, name, StringComparison.OrdinalIgnoreCase)
                    || string.Equals(id, "BatchAction_" + name, StringComparison.OrdinalIgnoreCase);
        }

        public bool MatchesSelection(IEnumerable<string> ids) {
            var remaining = new HashSet<string>(Ids, StringComparer.OrdinalIgnoreCase);
            return ids.All(remaining.Remove) && remaining.Count == 0;
        }
    }
}
