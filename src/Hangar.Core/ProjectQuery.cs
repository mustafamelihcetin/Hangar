namespace Hangar.Core;

/// <summary>The search box: plain words match the name, "#word" matches a tag. Every term must match.</summary>
public static class ProjectQuery
{
    public static bool Matches(string name, IReadOnlyCollection<string> tags, string query)
    {
        foreach (var term in query.Split(' ', StringSplitOptions.RemoveEmptyEntries))
        {
            bool ok = term.StartsWith('#') && term.Length > 1
                ? tags.Any(t => t.StartsWith(term[1..], StringComparison.CurrentCultureIgnoreCase))
                : name.Contains(term, StringComparison.CurrentCultureIgnoreCase);
            if (!ok) return false;
        }
        return true;
    }

    /// <summary>"web, Work ,web" → ["web", "Work"]: trimmed, no '#', no duplicates.</summary>
    public static List<string> ParseTags(string text) =>
        [.. text.Split([',', ' '], StringSplitOptions.RemoveEmptyEntries)
            .Select(t => t.Trim().TrimStart('#'))
            .Where(t => t.Length > 0)
            .Distinct(StringComparer.CurrentCultureIgnoreCase)];
}
