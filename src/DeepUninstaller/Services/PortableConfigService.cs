using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.Json;

namespace DeepUninstaller.Services
{
    public sealed class PortableProfileConfig
    {
        public string ThemeName { get; set; } = "MidnightSlate";
        public string LanguageCode { get; set; } = "en-US";
        public bool PortableModeEnabled { get; set; } = true;
        public List<string> ExclusionPaths { get; set; } = new();
        public List<string> ExclusionRegistryKeys { get; set; } = new();
        public string UpdatedAtUtc { get; set; } = DateTime.UtcNow.ToString("O");
    }

    public sealed class PortableConfigService
    {
        private const string ConfigFileName = "portable-config.json";

        public string GetConfigPath(string baseDirectory)
        {
            var root = string.IsNullOrWhiteSpace(baseDirectory)
                ? AppContext.BaseDirectory
                : baseDirectory.Trim();
            return Path.Combine(root, ConfigFileName);
        }

        public bool IsPortableMarkerPresent(string baseDirectory)
        {
            var root = string.IsNullOrWhiteSpace(baseDirectory)
                ? AppContext.BaseDirectory
                : baseDirectory.Trim();
            return File.Exists(Path.Combine(root, "portable.flag"))
                || File.Exists(Path.Combine(root, ConfigFileName));
        }

        public PortableProfileConfig LoadOrDefault(string baseDirectory)
        {
            var path = GetConfigPath(baseDirectory);
            if (!File.Exists(path))
            {
                return new PortableProfileConfig();
            }

            var json = File.ReadAllText(path, Encoding.UTF8);
            var parsed = JsonSerializer.Deserialize<PortableProfileConfig>(json);
            if (parsed == null)
            {
                return new PortableProfileConfig();
            }

            parsed.ThemeName = string.IsNullOrWhiteSpace(parsed.ThemeName) ? "MidnightSlate" : parsed.ThemeName.Trim();
            parsed.LanguageCode = string.IsNullOrWhiteSpace(parsed.LanguageCode) ? "en-US" : parsed.LanguageCode.Trim();
            parsed.ExclusionPaths = NormalizeDistinct(parsed.ExclusionPaths);
            parsed.ExclusionRegistryKeys = NormalizeDistinct(parsed.ExclusionRegistryKeys);
            return parsed;
        }

        public string Save(PortableProfileConfig config, string baseDirectory)
        {
            var path = GetConfigPath(baseDirectory);
            var dir = Path.GetDirectoryName(path);
            if (!string.IsNullOrWhiteSpace(dir))
            {
                Directory.CreateDirectory(dir);
            }

            var normalized = new PortableProfileConfig
            {
                ThemeName = string.IsNullOrWhiteSpace(config.ThemeName) ? "MidnightSlate" : config.ThemeName.Trim(),
                LanguageCode = string.IsNullOrWhiteSpace(config.LanguageCode) ? "en-US" : config.LanguageCode.Trim(),
                PortableModeEnabled = config.PortableModeEnabled,
                ExclusionPaths = NormalizeDistinct(config.ExclusionPaths),
                ExclusionRegistryKeys = NormalizeDistinct(config.ExclusionRegistryKeys),
                UpdatedAtUtc = DateTime.UtcNow.ToString("O")
            };

            var json = JsonSerializer.Serialize(normalized, new JsonSerializerOptions { WriteIndented = true });
            var tempPath = path + ".tmp";
            File.WriteAllText(tempPath, json, Encoding.UTF8);
            File.Move(tempPath, path, overwrite: true);
            return path;
        }

        private static List<string> NormalizeDistinct(IEnumerable<string>? items)
        {
            if (items == null)
            {
                return new List<string>();
            }

            return items
                .Where(x => !string.IsNullOrWhiteSpace(x))
                .Select(x => x.Trim())
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .OrderBy(x => x, StringComparer.OrdinalIgnoreCase)
                .ToList();
        }
    }
}
