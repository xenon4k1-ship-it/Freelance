using System.Net;
using System.Net.Mail;

namespace Freelance.Authentication;

public sealed class PasswordResetMail(IConfiguration configuration, IWebHostEnvironment environment)
{
    private readonly IConfigurationSection settings = configuration.GetSection("PasswordReset");

    public Uri? BuildLink(string token)
    {
        var host = settings["Smtp:Host"];
        if (string.IsNullOrWhiteSpace(host) && !environment.IsDevelopment())
            return null;
        if (!string.IsNullOrWhiteSpace(host) && !MailAddress.TryCreate(settings["Smtp:From"], out _))
            return null;

        var origin = settings["BaseUrl"] ?? (environment.IsDevelopment() ? "http://localhost:5080" : null);
        if (!Uri.TryCreate(origin, UriKind.Absolute, out var baseUri) || baseUri.UserInfo.Length != 0 ||
            (baseUri.Scheme != Uri.UriSchemeHttps &&
                !(environment.IsDevelopment() && baseUri.IsLoopback && baseUri.Scheme == Uri.UriSchemeHttp)))
            return null;

        return new Uri(baseUri, $"/reset-password.html#token={token}");
    }

    public async Task SendAsync(string recipient, Uri link, CancellationToken cancellationToken)
    {
        var body = $"Чтобы задать новый пароль, откройте ссылку в течение 15 минут.\n\n{link}\n";
        var smtpHost = settings["Smtp:Host"];
        if (string.IsNullOrWhiteSpace(smtpHost))
        {
            if (!environment.IsDevelopment())
                throw new InvalidOperationException("Password reset email requires SMTP.");

            var destination = settings["PickupPath"] ?? Path.Combine(environment.ContentRootPath, "..", ".local", "mail");
            Directory.CreateDirectory(destination);
            await File.WriteAllTextAsync(
                Path.Combine(destination, $"password-reset-{Guid.NewGuid():N}.txt"),
                $"Кому: {recipient}\n\n{body}", cancellationToken);
            return;
        }

        using var message = new MailMessage(settings["Smtp:From"]!, recipient, "Сброс пароля во Фрилансе", body);
        using var client = new SmtpClient(smtpHost, settings.GetValue("Smtp:Port", 587)) { EnableSsl = true };
        if (settings["Smtp:User"] is { Length: > 0 } user)
            client.Credentials = new NetworkCredential(user, settings["Smtp:Password"]);

        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeout.CancelAfter(TimeSpan.FromSeconds(7));
        await client.SendMailAsync(message, timeout.Token);
    }
}
