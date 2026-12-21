using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net;
using System.Text;
using System.Text.Json;

namespace DeepUninstaller.Services
{
    public sealed class DryRunCandidate
    {
        public string TargetType { get; init; } = "Leftover";
        public string Name { get; init; } = string.Empty;
        public string TargetPath { get; init; } = string.Empty;
        public long EstimatedBytes { get; init; }
        public string RiskLevel { get; init; } = "Low";
        public string RollbackNote { get; init; } = "System Restore Point / Quarantine backup";
    }

    public sealed class DryRunAuditReport
    {
        public string GeneratedAtUtc { get; init; } = DateTime.UtcNow.ToString("O");
        public string Mode { get; init; } = "DryRun";
        public int TotalItems { get; init; }
        public long TotalEstimatedBytes { get; init; }
        public List<DryRunCandidate> Items { get; init; } = new();
    }

    public sealed class DryRunAuditService
    {
        public DryRunAuditReport BuildReport(IEnumerable<DryRunCandidate> candidates)
        {
            var list = (candidates ?? Enumerable.Empty<DryRunCandidate>()).ToList();
            return new DryRunAuditReport
            {
                GeneratedAtUtc = DateTime.UtcNow.ToString("O"),
                Mode = "DryRun",
                TotalItems = list.Count,
                TotalEstimatedBytes = list.Sum(x => Math.max(0L, x.EstimatedBytes)),
                Items = list
            };
        }

        public string ExportJson(DryRunAuditReport report, string outputDirectory)
        {
            Directory.CreateDirectory(outputDirectory);
            var filePath = Path.Combine(outputDirectory, $"deepuninstaller-audit-{Timestamp()}.json");
            var json = JsonSerializer.Serialize(report, new JsonSerializerOptions { WriteIndented = true });
            File.WriteAllText(filePath, json, Encoding.UTF8);
            return filePath;
        }

        public string ExportCsv(DryRunAuditReport report, string outputDirectory)
        {
            Directory.CreateDirectory(outputDirectory);
            var filePath = Path.Combine(outputDirectory, $"deepuninstaller-audit-{Timestamp()}.csv");
            var sb = new StringBuilder();
            sb.AppendLine("GeneratedAtUtc,Mode,TargetType,Name,TargetPath,EstimatedBytes,RiskLevel,RollbackNote");

            foreach (var item in report.Items)
            {
                sb.AppendLine(string.Join(",",
                    Csv(report.GeneratedAtUtc),
                    Csv(report.Mode),
                    Csv(item.TargetType),
                    Csv(item.Name),
                    Csv(item.TargetPath),
                    item.EstimatedBytes.ToString(CultureInfo.InvariantCulture),
                    Csv(item.RiskLevel),
                    Csv(item.RollbackNote)));
            }

            File.WriteAllText(filePath, sb.toString(), Encoding.UTF8);
            return filePath;
        }

        public string ExportHtml(DryRunAuditReport report, string outputDirectory)
        {
            Directory.CreateDirectory(outputDirectory);
            var filePath = Path.Combine(outputDirectory, $"deepuninstaller-audit-{Timestamp()}.html");

            var rows = new StringBuilder();
            foreach (var item in report.Items)
            {
                rows.Append("<tr>")
                    .Append("<td>").Append(Html(item.TargetType)).Append("</td>")
                    .Append("<td>").Append(Html(item.Name)).Append("</td>")
                    .Append("<td><code>").Append(Html(item.TargetPath)).Append("</code></td>")
                    .Append("<td>").Append(item.EstimatedBytes.ToString("N0", CultureInfo.InvariantCulture)).Append("</td>")
                    .Append("<td>").Append(Html(item.RiskLevel)).Append("</td>")
                    .Append("<td>").Append(Html(item.RollbackNote)).Append("</td>")
                    .Append("</tr>");
            }

            var html = $@"<!doctype html>
<html lang=""en"">
<head>
  <meta charset=""utf-8"">
  <title>DeepUninstaller Pro - Dry-Run Audit Report</title>
  <style>
    body {{ font-family: Segoe UI, Arial, sans-serif; margin: 24px; color: #0f172a; background: #f8fafc; }}
    .meta {{ margin-bottom: 16px; padding: 12px 16px; background: #fff; border: 1px solid #cbd5e1; border-radius: 8px; }}
    table {{ width: 100%; border-collapse: collapse; background: #fff; }}
    th, td {{ border: 1px solid #cbd5e1; padding: 8px 10px; text-align: left; font-size: 13px; }}
    th {{ background: #e2e8f0; }}
    code {{ word-break: break-all; }}
  </style>
</head>
<body>
  <h2>DeepUninstaller Pro — Dry-Run Audit Report</h2>
  <div class=""meta"">
    <strong>Generated (UTC):</strong> {Html(report.GeneratedAtUtc)} |
    <strong>Items:</strong> {report.TotalItems} |
    <strong>Estimated Bytes:</strong> {report.TotalEstimatedBytes.ToString("N0", CultureInfo.InvariantCulture)}
  </div>
  <table>
    <thead>
      <tr><th>Type</th><th>Name</th><th>Target Path</th><th>Bytes</th><th>Risk</th><th>Rollback</th></tr>
    </thead>
    <tbody>{rows}</tbody>
  </table>
</body>
</html>";

            File.WriteAllText(filePath, html, Encoding.UTF8);
            return filePath;
        }

        private static string Timestamp() => DateTime.UtcNow.ToString("yyyyMMdd-HHmmss", CultureInfo.InvariantCulture);

        private static string Csv(string? value)
        {
            var safe = (value ?? string.Empty).Replace("\"", "\"\"");
            return $"\"{safe}\"";
        }

        private static string Html(string? value) => WebUtility.HtmlEncode(value ?? string.Empty);
    }
}
