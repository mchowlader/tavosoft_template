using System.Globalization;
using System.Net;
using System.Text;

namespace TavoSoft.App.Common.Notifications;

/// <summary>
/// Builds clean, Graphite &amp; Paper corporate transactional emails (plain-text fallback + HTML with clickable CTA button).
/// Every interpolated field is HTML-encoded to prevent markup injection in email clients.
/// </summary>
public static class EmailTemplateBuilder
{
    public static EmailMessage BuildActionEmail(
        string toEmail,
        string subject,
        string greeting,
        string introLine,
        string actionLabel,
        string actionUrl,
        string expiryNote,
        string? manualToken = null,
        string? securityFooter = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(toEmail);
        ArgumentException.ThrowIfNullOrWhiteSpace(subject);
        ArgumentException.ThrowIfNullOrWhiteSpace(actionLabel);
        ArgumentException.ThrowIfNullOrWhiteSpace(actionUrl);

        StringBuilder plain = new();
        plain.AppendLine(greeting);
        plain.AppendLine();
        plain.AppendLine(introLine);
        plain.AppendLine();
        plain.Append(actionLabel).Append(": ").AppendLine(actionUrl);
        if (!string.IsNullOrWhiteSpace(expiryNote))
        {
            plain.AppendLine();
            plain.AppendLine(expiryNote);
        }

        if (!string.IsNullOrWhiteSpace(securityFooter))
        {
            plain.AppendLine();
            plain.AppendLine(securityFooter);
        }

        if (!string.IsNullOrWhiteSpace(manualToken))
        {
            plain.AppendLine();
            // Keep the final "token: <value>" segment stable for automated test extraction.
            plain.Append("If the link does not open, paste this token on the page: ").Append(manualToken);
        }

        StringBuilder bodyHtml = new();
        bodyHtml.Append("""
                        <p style="margin:0 0 12px 0;font-size:15px;line-height:1.55;color:#161615;font-weight:600;">
                        """).Append(WebUtility.HtmlEncode(greeting)).AppendLine("</p>");

        bodyHtml.Append("""
                        <p style="margin:0 0 20px 0;font-size:14px;line-height:1.6;color:#444440;">
                        """).Append(WebUtility.HtmlEncode(introLine)).AppendLine("</p>");

        string safeUrl = WebUtility.HtmlEncode(actionUrl);
        string safeLabel = WebUtility.HtmlEncode(actionLabel);
        bodyHtml.Append(CultureInfo.InvariantCulture, $"""
                        <table role="presentation" cellspacing="0" cellpadding="0" border="0" style="margin:0 0 20px 0;">
                          <tr>
                            <td style="border-radius:6px;background-color:#18181B;">
                              <a href="{safeUrl}" target="_blank" rel="noopener noreferrer" style="display:inline-block;padding:12px 22px;font-size:14px;font-weight:600;line-height:1.2;color:#FFFFFF;text-decoration:none;border-radius:6px;">{safeLabel}</a>
                            </td>
                          </tr>
                        </table>
                        """).AppendLine();

        if (!string.IsNullOrWhiteSpace(expiryNote))
        {
            bodyHtml.Append("""
                            <p style="margin:0 0 16px 0;font-size:13px;line-height:1.5;color:#575753;">
                            """).Append(WebUtility.HtmlEncode(expiryNote)).AppendLine("</p>");
        }

        bodyHtml.Append(CultureInfo.InvariantCulture, $"""
                        <div style="margin:0 0 16px 0;padding:12px 14px;background-color:#F1F1EF;border:1px solid #E2E2DF;border-radius:6px;">
                          <p style="margin:0 0 4px 0;font-size:11px;font-weight:600;letter-spacing:0.04em;text-transform:uppercase;color:#575753;">Direct Link</p>
                          <p style="margin:0;font-size:12px;line-height:1.5;word-break:break-all;"><a href="{safeUrl}" target="_blank" rel="noopener noreferrer" style="color:#0F6B5F;text-decoration:underline;">{safeUrl}</a></p>
                        </div>
                        """).AppendLine();

        if (!string.IsNullOrWhiteSpace(manualToken))
        {
            bodyHtml.Append(CultureInfo.InvariantCulture, $"""
                            <div style="margin:0 0 16px 0;padding:12px 14px;background-color:#F7F7F6;border:1px solid #E2E2DF;border-radius:6px;">
                              <p style="margin:0 0 4px 0;font-size:11px;font-weight:600;letter-spacing:0.04em;text-transform:uppercase;color:#575753;">Manual Verification Token</p>
                              <p style="margin:0;font-family:ui-monospace,SFMono-Regular,Menlo,Monaco,Consolas,monospace;font-size:12px;line-height:1.5;color:#161615;word-break:break-all;">{WebUtility.HtmlEncode(manualToken)}</p>
                            </div>
                            """).AppendLine();
        }

        string htmlBody = WrapLayout(subject, bodyHtml.ToString(), securityFooter);
        return new EmailMessage(toEmail, subject, plain.ToString().TrimEnd(), htmlBody);
    }

    public static EmailMessage BuildNotificationEmail(
        string toEmail,
        string subject,
        string greeting,
        string bodyLine,
        string? securityFooter = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(toEmail);
        ArgumentException.ThrowIfNullOrWhiteSpace(subject);

        StringBuilder plain = new();
        plain.AppendLine(greeting);
        plain.AppendLine();
        plain.AppendLine(bodyLine);
        if (!string.IsNullOrWhiteSpace(securityFooter))
        {
            plain.AppendLine();
            plain.AppendLine(securityFooter);
        }

        StringBuilder bodyHtml = new();
        bodyHtml.Append("""
                        <p style="margin:0 0 12px 0;font-size:15px;line-height:1.55;color:#161615;font-weight:600;">
                        """).Append(WebUtility.HtmlEncode(greeting)).AppendLine("</p>");

        bodyHtml.Append("""
                        <p style="margin:0 0 8px 0;font-size:14px;line-height:1.6;color:#444440;">
                        """).Append(WebUtility.HtmlEncode(bodyLine)).AppendLine("</p>");

        string htmlBody = WrapLayout(subject, bodyHtml.ToString(), securityFooter);
        return new EmailMessage(toEmail, subject, plain.ToString().TrimEnd(), htmlBody);
    }

    private static string WrapLayout(string subject, string innerHtml, string? securityFooter)
    {
        string safeSubject = WebUtility.HtmlEncode(subject);
        string footerText = string.IsNullOrWhiteSpace(securityFooter)
            ? "This is an automated security notification from TavoSoft. Do not share this message or any token with anyone."
            : securityFooter;
        string safeFooter = WebUtility.HtmlEncode(footerText);

        return $$"""
               <!DOCTYPE html>
               <html lang="en">
               <head>
                 <meta charset="utf-8" />
                 <meta name="viewport" content="width=device-width, initial-scale=1.0" />
                 <title>{{safeSubject}}</title>
               </head>
               <body style="margin:0;padding:0;background-color:#F7F7F6;color:#161615;font-family:-apple-system,BlinkMacSystemFont,'Segoe UI',Roboto,'Noto Sans Bengali',sans-serif;">
                 <table role="presentation" width="100%" cellspacing="0" cellpadding="0" border="0" style="background-color:#F7F7F6;padding:24px 12px;">
                   <tr>
                     <td align="center">
                       <table role="presentation" width="100%" cellspacing="0" cellpadding="0" border="0" style="max-width:560px;background-color:#FFFFFF;border:1px solid #E2E2DF;border-radius:8px;overflow:hidden;">
                         <tr>
                           <td style="padding:18px 24px;border-bottom:1px solid #E2E2DF;background-color:#FFFFFF;">
                             <table role="presentation" cellspacing="0" cellpadding="0" border="0">
                               <tr>
                                 <td style="width:28px;height:28px;border-radius:6px;background-color:#18181B;color:#FFFFFF;font-size:13px;font-weight:700;text-align:center;vertical-align:middle;">T</td>
                                 <td style="padding-left:10px;font-size:15px;font-weight:700;color:#161615;letter-spacing:-0.01em;">TavoSoft</td>
                               </tr>
                             </table>
                           </td>
                         </tr>
                         <tr>
                           <td style="padding:24px;">
                             <h1 style="margin:0 0 16px 0;font-size:18px;font-weight:700;line-height:1.35;color:#161615;">{{safeSubject}}</h1>
                             {{innerHtml}}
                           </td>
                         </tr>
                         <tr>
                           <td style="padding:16px 24px;border-top:1px solid #E2E2DF;background-color:#F7F7F6;">
                             <p style="margin:0;font-size:12px;line-height:1.5;color:#575753;">{{safeFooter}}</p>
                           </td>
                         </tr>
                       </table>
                     </td>
                   </tr>
                 </table>
               </body>
               </html>
               """;
    }
}
