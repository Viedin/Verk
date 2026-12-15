using System.Net;
using System.Net.Mail;
using System.Net.Mime;
using System.Text;

namespace Verk.Client;

public sealed partial class Job
{
    private const string LocalSmtpPrefix = "VERK_SMTP_";

    private const int ImplicitTlsPort = 465;

    public async Task SendEmailAsync(string to, string subject, string html)
    {
        var server = payload is null ? LocalSmtpServer() : payload.Smtp
            ?? throw new InvalidOperationException("Email isn't set up on this Verk host. Set up the mail server on the Settings page, then run the job again.");

        if (server.Port == ImplicitTlsPort)
        {
            throw new NotSupportedException("SMTP port 465 (implicit TLS) isn't supported. Use port 587, which uses STARTTLS.");
        }

        using var message = new MailMessage(server.From, to, subject, Html.ToMarkdown(html))
        {
            SubjectEncoding = Encoding.UTF8,
            BodyEncoding = Encoding.UTF8,
        };
        message.AlternateViews.Add(AlternateView.CreateAlternateViewFromString(html, Encoding.UTF8, MediaTypeNames.Text.Html));

        using var smtp = new SmtpClient(server.Host, server.Port)
        {
            EnableSsl = true,
            Credentials = server.Username is { Length: > 0 } username ? new NetworkCredential(username, server.Password) : null,
        };

        await smtp.SendMailAsync(message);
    }

    private static SmtpServer LocalSmtpServer()
    {
        static string? Local(string name) => Environment.GetEnvironmentVariable(LocalSmtpPrefix + name) is { Length: > 0 } value ? value : null;
        static string Required(string name) => Local(name)
            ?? throw new KeyNotFoundException($"The mail server isn't set. Set the {LocalSmtpPrefix}HOST, {LocalSmtpPrefix}PORT, {LocalSmtpPrefix}FROM, and optionally {LocalSmtpPrefix}USERNAME and {LocalSmtpPrefix}PASSWORD environment variables to send email locally.");

        return new SmtpServer(
            Required("HOST"),
            int.TryParse(Required("PORT"), out var port) ? port : throw new FormatException($"{LocalSmtpPrefix}PORT must be a port number, like 587."),
            Local("USERNAME"),
            Local("PASSWORD"),
            Required("FROM"));
    }
}
