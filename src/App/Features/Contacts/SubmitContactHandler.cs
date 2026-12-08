using System.Net;
using TavoSoft.App.Common.Notifications;
using TavoSoft.App.Common.Request;
using TavoSoft.App.Common.Results;
using TavoSoft.App.Data;
using TavoSoft.App.Data.Entities;
using TavoSoft.App.Features.Audit;
using TavoSoft.App.Features.Settings;
using TavoSoft.Contracts.Common.Validation;
using TavoSoft.Contracts.Features.Contacts;
using TavoSoft.Contracts.Features.Settings;

namespace TavoSoft.App.Features.Contacts;

public sealed class SubmitContactHandler(
    AppDbContext dbContext,
    GetSiteSettingsHandler siteSettingsHandler,
    IEmailSender emailSender,
    IAuditWriter auditWriter,
    IRequestContext requestContext)
{
    public async Task<Result<Guid>> HandleAsync(
        SubmitContactRequest request,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);

        if (!string.IsNullOrWhiteSpace(request.Website))
        {
            return Result.Ok(Guid.Empty);
        }

        IReadOnlyDictionary<string, string[]> errors = DtoValidator.Validate(request);
        if (errors.Count > 0)
        {
            return Result.Fail<Guid>(AppError.Validation(errors));
        }

        string trimmedName = request.Name.Trim();
        string trimmedEmail = request.Email.Trim();

        ContactMessage entity = new()
        {
            Id = Guid.CreateVersion7(),
            Name = trimmedName,
            Email = trimmedEmail,
            Phone = string.IsNullOrWhiteSpace(request.Phone) ? null : request.Phone.Trim(),
            Message = request.Message.Trim(),
            ClientIp = requestContext.ClientIp?.ToString()
        };

        dbContext.ContactMessages.Add(entity);
        await dbContext.SaveChangesAsync(cancellationToken);

        SiteSettingsDto site = await siteSettingsHandler.HandleAsync(cancellationToken);
        string safeName = WebUtility.HtmlEncode(trimmedName);
        string safeBrand = WebUtility.HtmlEncode(site.BusinessName);

        bool welcomeEmailSent = true;
        try
        {
            await emailSender.SendAsync(
                new EmailMessage(
                    ToEmail: trimmedEmail,
                    Subject: $"Thank you for contacting {site.BusinessName}",
                    Body: $"Dear {trimmedName},\n\nThank you for reaching out to {site.BusinessName}. We have received your message and a representative will contact you shortly.\n\nBest regards,\n{site.BusinessName}",
                    HtmlBody: $"<p>Dear {safeName},</p><p>Thank you for reaching out to <strong>{safeBrand}</strong>. We have received your message and a representative will contact you shortly.</p><p>Best regards,<br/>{safeBrand}</p>"),
                cancellationToken);
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            welcomeEmailSent = false;
        }

        await auditWriter.WriteAsync(
            action: welcomeEmailSent ? "contact.submitted" : "contact.submitted_email_failed",
            entityType: "ContactMessage",
            entityId: entity.Id.ToString("D"),
            summary: welcomeEmailSent
                ? $"Contact inquiry submitted by {trimmedEmail}."
                : $"Contact inquiry submitted by {trimmedEmail} (auto-reply SMTP delivery failed).",
            cancellationToken: CancellationToken.None);

        return Result.Ok(entity.Id);
    }
}
