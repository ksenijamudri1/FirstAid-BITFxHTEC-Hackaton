using System.Net;
using System.Net.Mail;

namespace MindCare.Api.Services;

public sealed class PasswordResetEmailSender(IConfiguration config)
{
    public bool IsConfigured =>
        !string.IsNullOrWhiteSpace(config["Email:SmtpHost"]) &&
        !string.IsNullOrWhiteSpace(config["Email:From"]) &&
        int.TryParse(config["Email:SmtpPort"], out var port) && port is >= 1 and <= 65535;

    public async Task SendAsync(string recipient, string resetUrl, CancellationToken ct)
    {
        var host = config["Email:SmtpHost"];
        var from = config["Email:From"];
        if (string.IsNullOrWhiteSpace(host) || string.IsNullOrWhiteSpace(from))
            throw new InvalidOperationException("Email:SmtpHost and Email:From must be configured.");

        if (!int.TryParse(config["Email:SmtpPort"], out var port) || port is < 1 or > 65535)
            throw new InvalidOperationException("Email:SmtpPort must be a valid TCP port.");

        using var message = new MailMessage(from, recipient)
        {
            Subject = "MindCare - promena lozinke",
            IsBodyHtml = false,
            Body = $"Primili smo zahtev za promenu lozinke za vaš MindCare nalog.\n\n" +
                   $"Otvorite ovaj link da postavite novu lozinku (važi 30 minuta):\n{resetUrl}\n\n" +
                   "Ako niste tražili promenu lozinke, zanemarite ovu poruku. Vaša trenutna lozinka nije poslata emailom."
        };

        using var client = new SmtpClient(host, port)
        {
            EnableSsl = config.GetValue("Email:EnableSsl", true),
            UseDefaultCredentials = false
        };

        var username = config["Email:Username"];
        var password = config["Email:Password"];
        if (!string.IsNullOrWhiteSpace(username))
            client.Credentials = new NetworkCredential(username, password ?? "");

        await client.SendMailAsync(message, ct);
    }
}
