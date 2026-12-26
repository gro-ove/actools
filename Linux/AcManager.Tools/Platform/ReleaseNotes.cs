using System;
using System.Collections.Generic;
using System.Linq;
using AcManager.Internal;
using AcManager.Tools.Helpers.Api;

namespace AcManager.Tools.Platform {
    /// <summary>CM’s changelog, as its release notes page loads it (the UI doesn’t reference CM’s internal library).</summary>
    public static class ReleaseNotes {
        public sealed class Entry {
            public string Version;
            public DateTime Date;
            public string Changes;
        }

        public static IReadOnlyList<Entry> Load() {
            // CM’s library writes and reads back a date in the current culture’s format, which fails with some locales
            // (“30/10/2026 7:24:26 am” in en-AU): loading with the invariant culture, on this thread only.
            var culture = System.Globalization.CultureInfo.CurrentCulture;
            try {
                System.Globalization.CultureInfo.CurrentCulture = System.Globalization.CultureInfo.InvariantCulture;
                return InternalUtils.LoadChangelog(CmApiProvider.UserAgent, false)?
                        .Select(x => new Entry { Version = x.Version, Date = x.Date, Changes = x.Changes }).ToList() ?? new List<Entry>();
            } finally {
                System.Globalization.CultureInfo.CurrentCulture = culture;
            }
        }
    }
}
