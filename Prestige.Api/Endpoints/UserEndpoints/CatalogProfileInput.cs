namespace Prestige.Api.Endpoints.UserEndpoints;

internal static class CatalogProfileInput
{
    public static string NickName(string value)
    {
        if (value.Any(char.IsControl))
            throw new Exceptions.ArgumentException(400, "Display name must contain 1–20 printable characters.");
        var normalized = value.Trim();
        if (normalized.Length is < 1 or > 20)
            throw new Exceptions.ArgumentException(400, "Display name must contain 1–20 printable characters.");
        return normalized;
    }

    public static string? Bio(string? value)
    {
        if (value is null) return null;
        var normalized = value.Replace("\r\n", "\n").Replace('\r', '\n');
        if (normalized.Any(c => char.IsControl(c) && c != '\n'))
            throw new Exceptions.ArgumentException(400, "Bio must contain at most 500 printable characters or line breaks.");
        normalized = normalized.Trim();
        if (normalized.Length > 500)
            throw new Exceptions.ArgumentException(400, "Bio must contain at most 500 printable characters or line breaks.");
        return normalized.Length == 0 ? null : normalized;
    }
}
