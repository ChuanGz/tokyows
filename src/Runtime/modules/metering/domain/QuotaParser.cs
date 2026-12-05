using System.Globalization;
using System.Text.RegularExpressions;
using TokyoWS.Runtime.Contract;

namespace TokyoWS.Runtime.Modules.Metering.Domain;

internal static partial class QuotaParser
{
    [GeneratedRegex(@"\x1B\[[0-9;?]*[ -/]*[@-~]")]
    private static partial Regex Ansi();

    [GeneratedRegex(@"(?<value>\d{1,3}(?:\.\d+)?)\s*%\s*(?<kind>used|left|remaining)", RegexOptions.IgnoreCase)]
    private static partial Regex Percent();

    [GeneratedRegex(@"resets?\s*(?:at|on|in)?\s*(?<text>[^)\r\n]+)", RegexOptions.IgnoreCase)]
    private static partial Regex Reset();

    [GeneratedRegex(@"(?<hour>\d{1,2})(?::(?<minute>\d{2}))?\s*(?<ampm>am|pm)?", RegexOptions.IgnoreCase)]
    private static partial Regex Time();

    [GeneratedRegex(@"(?:(?<month>[A-Za-z]{3,9})\.?\s+(?<day>\d{1,2})\b|\b(?<day>\d{1,2})\s+(?<month>[A-Za-z]{3,9}))")]
    private static partial Regex Date();

    public static (QuotaWindow? FiveHour, QuotaWindow? Weekly) Parse(string text, DateTimeOffset now, string? group = null)
    {
        if (ParseLimitTable(text, group) is { } table)
        {
            return table;
        }

        var lines = Ansi().Replace(text, string.Empty).Split('\n').Select(line => line.Trim()).ToList();
        return (Window(lines, now, IsFiveHourHeading), Window(lines, now, IsWeeklyHeading));
    }

    private static bool IsFiveHourHeading(string line) =>
        line.Contains("5h", StringComparison.OrdinalIgnoreCase)
        || line.Contains("5-hour", StringComparison.OrdinalIgnoreCase)
        || line.Contains("current session", StringComparison.OrdinalIgnoreCase);

    private static bool IsWeeklyHeading(string line) =>
    (line.Contains("week", StringComparison.OrdinalIgnoreCase)
        && !line.Contains("opus", StringComparison.OrdinalIgnoreCase)
        && !line.Contains("sonnet", StringComparison.OrdinalIgnoreCase))
    || line.Contains("7d", StringComparison.OrdinalIgnoreCase);

    private static QuotaWindow? Window(List<string> lines, DateTimeOffset now, Func<string, bool> heading)
    {
        var start = lines.FindIndex(line => heading(line));
        if (start < 0)
        {
            return null;
        }

        var block = new List<string> { lines[start] };
        for (var index = start + 1; index < lines.Count && index <= start + 4; index++)
        {
            if (IsFiveHourHeading(lines[index]) || IsWeeklyHeading(lines[index]))
            {
                break;
            }

            block.Add(lines[index]);
        }

        var joined = string.Join("\n", block);
        decimal? used = null;
        if (Percent().Match(joined) is { Success: true } percent)
        {
            var value = decimal.Parse(percent.Groups["value"].Value, CultureInfo.InvariantCulture);
            used = Math.Clamp(percent.Groups["kind"].Value.Equals("used", StringComparison.OrdinalIgnoreCase) ? value : 100 - value, 0, 100);
        }

        var resets = Reset().Match(joined) is { Success: true } reset ? ParseReset(reset.Groups["text"].Value, now) : null;
        return used is null && resets is null ? null : new QuotaWindow(used, resets);
    }

    internal static (QuotaWindow? FiveHour, QuotaWindow? Weekly)? ParseLimitTable(string text, string? group)
    {
        var rows = text.Split('\n')
            .Select(line => line.Trim().Split('\t'))
            .Where(cells => cells.Length >= 4 && cells[1].Contains("Limit Remaining", StringComparison.OrdinalIgnoreCase))
            .Where(cells => group is null || cells[0].Trim().Equals(group, StringComparison.OrdinalIgnoreCase))
            .ToList();
        if (rows.Count == 0)
        {
            return null;
        }

        QuotaWindow? Row(string window)
        {
            var cells = rows.FirstOrDefault(row => row[1].Contains(window, StringComparison.OrdinalIgnoreCase));
            if (cells is null || !decimal.TryParse(cells[2].Trim().TrimEnd('%'), NumberStyles.Number, CultureInfo.InvariantCulture, out var remaining))
            {
                return null;
            }

            DateTimeOffset? resets = DateTimeOffset.TryParse(cells[3].Trim(), CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal, out var at) && at.ToUnixTimeSeconds() > 0 ? at : null;
            return new QuotaWindow(Math.Clamp(100 - remaining, 0, 100), resets);
        }

        return (Row("Five Hour"), Row("Weekly"));
    }

    internal static DateTimeOffset? ParseReset(string text, DateTimeOffset now)
    {
        var cleaned = text.Split('(')[0].Trim().TrimEnd('.', ',');
        var dateMatch = Date().Match(cleaned);
        var timeText = dateMatch.Success ? cleaned.Remove(dateMatch.Index, dateMatch.Length) : cleaned;
        var timeMatch = Time().Matches(timeText).FirstOrDefault(match => match.Groups["minute"].Success || match.Groups["ampm"].Success);
        if (timeMatch is null && !dateMatch.Success)
        {
            return null;
        }

        var hour = 0;
        var minute = 0;
        if (timeMatch is not null)
        {
            hour = int.Parse(timeMatch.Groups["hour"].Value, CultureInfo.InvariantCulture);
            minute = timeMatch.Groups["minute"].Success ? int.Parse(timeMatch.Groups["minute"].Value, CultureInfo.InvariantCulture) : 0;
            var ampm = timeMatch.Groups["ampm"].Value.ToLowerInvariant();
            if (ampm == "pm" && hour < 12)
            {
                hour += 12;
            }
            else if (ampm == "am" && hour == 12)
            {
                hour = 0;
            }

            if (hour > 23 || minute > 59)
            {
                return null;
            }
        }

        if (dateMatch.Success)
        {
            var month = Month(dateMatch.Groups["month"].Value);
            var day = int.Parse(dateMatch.Groups["day"].Value, CultureInfo.InvariantCulture);
            if (month is null || day < 1 || day > DateTime.DaysInMonth(now.Year, month.Value))
            {
                return null;
            }

            var candidate = new DateTimeOffset(now.Year, month.Value, day, hour, minute, 0, now.Offset);
            return candidate < now ? candidate.AddYears(1) : candidate;
        }

        var today = new DateTimeOffset(now.Year, now.Month, now.Day, hour, minute, 0, now.Offset);
        return today < now ? today.AddDays(1) : today;
    }

    private static int? Month(string name)
    {
        var formats = CultureInfo.InvariantCulture.DateTimeFormat;
        for (var month = 1; month <= 12; month++)
        {
            if (name.StartsWith(formats.GetAbbreviatedMonthName(month), StringComparison.OrdinalIgnoreCase))
            {
                return month;
            }
        }

        return null;
    }
}
