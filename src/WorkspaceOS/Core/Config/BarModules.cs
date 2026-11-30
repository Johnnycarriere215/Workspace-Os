using System;
using System.Collections.Generic;

namespace WorkspaceOS.Core.Config
{
    /// <summary>
    /// The bar's module tokens. Matching is case-insensitive, so a list typed as
    /// "cpu, gpu" in Settings draws the same chips as "CPU, GPU"; a saved list
    /// keeps the canonical spelling so the config file and the Settings box read
    /// the same. Unknown tokens are kept as typed and simply have no sensor.
    /// </summary>
    public static class BarModules
    {
        public static readonly IReadOnlyList<string> Known = new[]
        {
            "CPU", "RAM", "GPU", "Disk", "Temp", "Net", "NetUp", "NetDown",
            "Battery", "Volume", "Brightness", "Power", "Bluetooth", "Quick",
            "Status", "Update"
        };

        /// <summary>Canonical spelling for one token, or the trimmed token when unknown.</summary>
        public static string Canonical(string token)
        {
            if (string.IsNullOrWhiteSpace(token)) return "";
            token = token.Trim();
            foreach (var known in Known)
            {
                if (string.Equals(known, token, StringComparison.OrdinalIgnoreCase))
                    return known;
            }

            return token;
        }

        /// <summary>Canonical list, de-duplicated (case-insensitively), order preserved.</summary>
        public static List<string> Canonicalize(IEnumerable<string> tokens)
        {
            var list = new List<string>();
            if (tokens == null) return list;

            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var token in tokens)
            {
                string name = Canonical(token);
                if (name.Length == 0 || !seen.Add(name)) continue;
                list.Add(name);
            }
            return list;
        }
    }
}
