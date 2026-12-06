namespace Freelance.Pages;

public static class RequestFields
{
    public static string? FormValue(this HttpRequest request, string key) =>
        request.HasFormContentType && request.Form.TryGetValue(key, out var value) ? value.ToString() : null;
}
