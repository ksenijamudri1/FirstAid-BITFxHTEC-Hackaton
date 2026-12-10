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
            Subject = "MindCare - password reset",
            IsBodyHtml = false,
            Body = $"We received a request to reset the password for your MindCare account.\n\n" +
                   $"Open this link to set a new password (valid for 30 minutes):\n{resetUrl}\n\n" +
                   "If you did not request a password reset, please ignore this message. Your current password has not been sent by email."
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
