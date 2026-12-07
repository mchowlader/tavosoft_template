using System.Net;
using System.Net.Mail;
using System.Net.Mime;
using System.Text;
using Microsoft.Extensions.Options;
using TavoSoft.App.Common.Options;

namespace TavoSoft.App.Common.Notifications;

/// <summary>
/// Transmits transactional email through a configured SMTP server. Delivery failures are logged and never leak
/// credentials or token bodies into logs.
/// </summary>
public sealed partial class SmtpEmailSender(
    IOptions<EmailOptions> options,
    ILogger<SmtpEmailSender> logger) : IEmailSender
{
    [LoggerMessage(
        EventId = 2003,
        Level = LogLevel.Information,
        Message = "Email sent via SMTP. Subject: {Subject}")]
    private static partial void LogSent(ILogger logger, string subject);

    [LoggerMessage(
        EventId = 2004,
        Level = LogLevel.Error,
        Message = "SMTP delivery failed for subject '{Subject}'.")]
    private static partial void LogFailed(ILogger logger, Exception exception, string subject);

    public async Task SendAsync(EmailMessage message, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(message);

        EmailOptions config = options.Value;

        try
        {
            using MailMessage mail = new()
            {
                From = new MailAddress(config.FromAddress, config.FromName),
                Subject = message.Subject,
                SubjectEncoding = Encoding.UTF8
            };
            mail.To.Add(new MailAddress(message.ToEmail));

            if (!string.IsNullOrWhiteSpace(message.HtmlBody))
            {
                mail.AlternateViews.Add(
                    AlternateView.CreateAlternateViewFromString(message.Body, Encoding.UTF8, MediaTypeNames.Text.Plain));
                mail.AlternateViews.Add(
                    AlternateView.CreateAlternateViewFromString(message.HtmlBody, Encoding.UTF8, MediaTypeNames.Text.Html));
            }
            else
            {
                mail.Body = message.Body;
                mail.BodyEncoding = Encoding.UTF8;
                mail.IsBodyHtml = false;
            }

            using SmtpClient client = new(config.Host, config.Port)
            {
                EnableSsl = config.UseSsl,
                DeliveryMethod = SmtpDeliveryMethod.Network
            };

            if (!string.IsNullOrWhiteSpace(config.UserName))
            {
                client.Credentials = new NetworkCredential(config.UserName, config.Password);
            }

            await client.SendMailAsync(mail, cancellationToken);
            LogSent(logger, message.Subject);
        }
        catch (FormatException ex)
        {
            LogFailed(logger, ex, message.Subject);
        }
        catch (SmtpException ex)
        {
            LogFailed(logger, ex, message.Subject);
        }
        catch (InvalidOperationException ex)
        {
            LogFailed(logger, ex, message.Subject);
        }
    }
}
