using System.Text;
using InstaFleet.Core.Models;
using InstaFleet.Core.Security;

namespace InstaFleet.Core.Services;

public sealed class CsvImportRowError
{
    public int LineNumber { get; init; }
    public string Message { get; init; } = string.Empty;
}

public sealed class CsvImportResult
{
    public List<InstagramAccount> Accounts { get; init; } = [];
    public List<CsvImportRowError> Errors { get; init; } = [];
    public int TotalDataRows { get; init; }
}

public static class CsvAccountService
{
    public const string SampleTemplate =
        "ig_user_id,username,access_token,auth_provider,group,display_name,notes\r\n" +
        "17841400000000001,my_brand_us,EAAB...replace_with_token,facebook,Brands,My Brand US,Authorized Business account\r\n" +
        "17841400000000002,my_brand_eu,IGAA...replace_with_token,instagram,Regional,My Brand EU,Instagram Login account\r\n";

    public static CsvImportResult ParseAndValidate(
        string csvContent,
        ISecretProtector protector,
        IEnumerable<string> existingIgUserIds)
    {
        var rows = ParseRfc4180(csvContent);
        var result = new CsvImportResult();
        if (rows.Count == 0)
        {
            result.Errors.Add(new CsvImportRowError { LineNumber = 1, Message = "CSV content is empty." });
            return result;
        }

        var header = rows[0].Select(h => h.Trim().ToLowerInvariant()).ToList();
        var colMap = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        for (var i = 0; i < header.Count; i++)
            colMap[header[i]] = i;

        string[] required = ["ig_user_id", "username", "access_token"];
        foreach (var req in required)
        {
            if (!colMap.ContainsKey(req))
                result.Errors.Add(new CsvImportRowError { LineNumber = 1, Message = $"Missing required column '{req}'." });
        }
        if (result.Errors.Count > 0) return result;

        var seenIds = new HashSet<string>(existingIgUserIds, StringComparer.OrdinalIgnoreCase);
        var dataRows = 0;

        for (var r = 1; r < rows.Count; r++)
        {
            var row = rows[r];
            var lineNum = r + 1;
            if (row.All(string.IsNullOrWhiteSpace)) continue;
            dataRows++;

            var igUserId = GetCell(row, colMap, "ig_user_id").Trim();
            var username = GetCell(row, colMap, "username").Trim().TrimStart('@');
            var token = GetCell(row, colMap, "access_token").Trim();
            var providerRaw = GetCell(row, colMap, "auth_provider").Trim();
            var group = GetCell(row, colMap, "group").Trim();
            var displayName = GetCell(row, colMap, "display_name").Trim();
            var notes = GetCell(row, colMap, "notes").Trim();

            if (string.IsNullOrWhiteSpace(igUserId) || !igUserId.All(char.IsDigit))
            {
                result.Errors.Add(new CsvImportRowError { LineNumber = lineNum, Message = $"Invalid ig_user_id '{igUserId}' (must be numeric)." });
                continue;
            }
            if (string.IsNullOrWhiteSpace(username))
            {
                result.Errors.Add(new CsvImportRowError { LineNumber = lineNum, Message = "Username is required." });
                continue;
            }
            if (string.IsNullOrWhiteSpace(token) || token.Length < 10)
            {
                result.Errors.Add(new CsvImportRowError { LineNumber = lineNum, Message = $"Access token for @{username} is missing or too short." });
                continue;
            }
            if (!seenIds.Add(igUserId))
            {
                result.Errors.Add(new CsvImportRowError { LineNumber = lineNum, Message = $"Duplicate ig_user_id '{igUserId}' (@{username})." });
                continue;
            }

            var provider = providerRaw.StartsWith("ig", StringComparison.OrdinalIgnoreCase)
                           || providerRaw.StartsWith("instagram", StringComparison.OrdinalIgnoreCase)
                ? AuthProvider.InstagramLoginGraph
                : AuthProvider.FacebookBusinessGraph;

            result.Accounts.Add(new InstagramAccount
            {
                IgUserId = igUserId,
                Username = username,
                DisplayName = string.IsNullOrWhiteSpace(displayName) ? username : displayName,
                Group = string.IsNullOrWhiteSpace(group) ? "Default" : group,
                Mode = AccountMode.Live,
                AuthProvider = provider,
                EncryptedAccessToken = protector.Protect(token),
                Health = AccountHealth.Unknown,
                Notes = notes
            });
        }

        return new CsvImportResult
        {
            Accounts = result.Accounts,
            Errors = result.Errors,
            TotalDataRows = dataRows
        };
    }

    /// <summary>
    /// Exports account analytics summary WITHOUT access tokens.
    /// </summary>
    public static string ExportAccountsCsv(IEnumerable<InstagramAccount> accounts)
    {
        var sb = new StringBuilder();
        sb.AppendLine("ig_user_id,username,display_name,group,mode,auth_provider,health,followers,total_views,total_reach,total_likes,total_comments,total_shares,total_saves,avg_engagement_pct,quota_used,quota_total,token_status,last_synced_utc,last_post_status");
        foreach (var a in accounts)
        {
            sb.Append(Escape(a.IgUserId)).Append(',')
              .Append(Escape(a.Username)).Append(',')
              .Append(Escape(a.DisplayName)).Append(',')
              .Append(Escape(a.Group)).Append(',')
              .Append(Escape(a.Mode.ToString())).Append(',')
              .Append(Escape(a.AuthProvider.ToString())).Append(',')
              .Append(Escape(a.Health.ToString())).Append(',')
              .Append(a.FollowersCount).Append(',')
              .Append(a.TotalViews).Append(',')
              .Append(a.TotalReach).Append(',')
              .Append(a.TotalLikes).Append(',')
              .Append(a.TotalComments).Append(',')
              .Append(a.TotalShares).Append(',')
              .Append(a.TotalSaves).Append(',')
              .Append(a.AvgEngagementRate.ToString("0.00", System.Globalization.CultureInfo.InvariantCulture)).Append(',')
              .Append(a.QuotaUsed).Append(',')
              .Append(a.QuotaTotal).Append(',')
              .Append(Escape(a.TokenStatusDisplay)).Append(',')
              .Append(Escape(a.LastSyncedAt?.UtcDateTime.ToString("o") ?? "")).Append(',')
              .Append(Escape(a.LastPostStatus))
              .AppendLine();
        }
        return sb.ToString();
    }

    public static string ExportCampaignJobsCsv(PublishCampaign campaign)
    {
        var sb = new StringBuilder();
        sb.AppendLine("campaign_id,campaign_name,job_id,account_username,account_group,mode,status,progress_pct,attempts,quota_before,quota_total,container_id,published_media_id,permalink,http_status,meta_error_code,meta_error_subcode,error_message,started_utc,completed_utc");
        foreach (var j in campaign.Jobs)
        {
            sb.Append(Escape(campaign.Id)).Append(',')
              .Append(Escape(campaign.Name)).Append(',')
              .Append(Escape(j.Id)).Append(',')
              .Append(Escape(j.AccountUsername)).Append(',')
              .Append(Escape(j.AccountGroup)).Append(',')
              .Append(Escape(j.AccountMode.ToString())).Append(',')
              .Append(Escape(j.Status.ToString())).Append(',')
              .Append(j.ProgressPercent).Append(',')
              .Append(j.Attempts).Append(',')
              .Append(j.QuotaBeforeRun).Append(',')
              .Append(j.QuotaTotal).Append(',')
              .Append(Escape(j.ContainerId)).Append(',')
              .Append(Escape(j.PublishedMediaId)).Append(',')
              .Append(Escape(j.Permalink)).Append(',')
              .Append(j.HttpStatusCode?.ToString() ?? "").Append(',')
              .Append(j.MetaErrorCode?.ToString() ?? "").Append(',')
              .Append(j.MetaErrorSubcode?.ToString() ?? "").Append(',')
              .Append(Escape(j.ErrorMessage)).Append(',')
              .Append(Escape(j.StartedAt?.UtcDateTime.ToString("o") ?? "")).Append(',')
              .Append(Escape(j.CompletedAt?.UtcDateTime.ToString("o") ?? ""))
              .AppendLine();
        }
        return sb.ToString();
    }

    public static List<List<string>> ParseRfc4180(string content)
    {
        var rows = new List<List<string>>();
        if (string.IsNullOrEmpty(content)) return rows;

        // Strip UTF-8 BOM if present.
        if (content[0] == '\uFEFF') content = content[1..];

        var row = new List<string>();
        var field = new StringBuilder();
        var inQuotes = false;

        for (var i = 0; i < content.Length; i++)
        {
            var c = content[i];
            if (inQuotes)
            {
                if (c == '"')
                {
                    if (i + 1 < content.Length && content[i + 1] == '"')
                    {
                        field.Append('"');
                        i++;
                    }
                    else
                    {
                        inQuotes = false;
                    }
                }
                else
                {
                    field.Append(c);
                }
            }
            else
            {
                if (c == '"')
                {
                    inQuotes = true;
                }
                else if (c == ',')
                {
                    row.Add(field.ToString());
                    field.Clear();
                }
                else if (c == '\r')
                {
                    if (i + 1 < content.Length && content[i + 1] == '\n') i++;
                    row.Add(field.ToString());
                    field.Clear();
                    rows.Add(row);
                    row = [];
                }
                else if (c == '\n')
                {
                    row.Add(field.ToString());
                    field.Clear();
                    rows.Add(row);
                    row = [];
                }
                else
                {
                    field.Append(c);
                }
            }
        }

        if (field.Length > 0 || row.Count > 0)
        {
            row.Add(field.ToString());
            rows.Add(row);
        }

        return rows;
    }

    private static string GetCell(List<string> row, Dictionary<string, int> colMap, string key) =>
        colMap.TryGetValue(key, out var idx) && idx < row.Count ? row[idx] : string.Empty;

    private static string Escape(string? value)
    {
        if (string.IsNullOrEmpty(value)) return "";
        // Always neutralize spreadsheet formula injection BEFORE quoting/escaping.
        var neutralized = value[0] is '=' or '+' or '-' or '@' or '\t' or '\r'
            ? "'" + value
            : value;
        if (neutralized != value || neutralized.Contains('"') || neutralized.Contains(',') || neutralized.Contains('\n') || neutralized.Contains('\r'))
            return $"\"{neutralized.Replace("\"", "\"\"")}\"";
        return neutralized;
    }
}
