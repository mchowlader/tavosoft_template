using System.Security.Claims;
using System.Text.Json;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.ModelBinding;
using TavoSoft.App.Common.Results;
using TavoSoft.App.Common.Security;
using TavoSoft.App.Data.Entities;

namespace TavoSoft.App.Common.Ui;

public static class ControllerExtensions
{
    public static void SetFlashSuccess(this Controller controller, string message) =>
        SetFlash(controller, "success", message);

    public static void SetFlashError(this Controller controller, string message) =>
        SetFlash(controller, "error", message);

    public static void SetFlashWarning(this Controller controller, string message) =>
        SetFlash(controller, "warning", message);

    private static void SetFlash(Controller controller, string kind, string message)
    {
        ArgumentNullException.ThrowIfNull(controller);
        controller.TempData[FlashTempDataKeys.Kind] = kind;
        controller.TempData[FlashTempDataKeys.Message] = message;
    }

    public static void ApplyAppError(
        this ModelStateDictionary modelState,
        AppError error,
        string? fieldPrefix = "Input")
    {
        ArgumentNullException.ThrowIfNull(modelState);
        ArgumentNullException.ThrowIfNull(error);

        if (error.FieldErrors is { Count: > 0 })
        {
            foreach (KeyValuePair<string, string[]> entry in error.FieldErrors)
            {
                string key = string.IsNullOrWhiteSpace(entry.Key)
                    ? string.Empty
                    : string.IsNullOrWhiteSpace(fieldPrefix)
                        ? entry.Key
                        : $"{fieldPrefix}.{entry.Key}";

                foreach (string msg in entry.Value)
                {
                    modelState.AddModelError(key, msg);
                }
            }

            return;
        }

        modelState.AddModelError(string.Empty, error.Message);
    }

    public static string? ExtractSummaryError(this AppError error)
    {
        ArgumentNullException.ThrowIfNull(error);

        if (error.FieldErrors is { Count: > 0 }
            && error.FieldErrors.TryGetValue(string.Empty, out string[]? rootErrors)
            && rootErrors.Length > 0)
        {
            return string.Join(" ", rootErrors);
        }

        if (error.FieldErrors is null or { Count: 0 })
        {
            return error.Message;
        }

        return null;
    }

    public static bool IsHtmxRequest(this HttpRequest request)
    {
        ArgumentNullException.ThrowIfNull(request);
        return request.Headers.ContainsKey("HX-Request");
    }

    public static void TriggerModalCloseAndRedirect(this HttpResponse response, string redirectUrl)
    {
        ArgumentNullException.ThrowIfNull(response);
        response.Headers["HX-Trigger"] = JsonSerializer.Serialize(new { closeModal = true });
        response.Headers["HX-Redirect"] = redirectUrl;
    }

    public static string SafeLocalReturnUrl(this IUrlHelper urlHelper, string? returnUrl, string fallback)
    {
        ArgumentNullException.ThrowIfNull(urlHelper);

        if (string.IsNullOrWhiteSpace(returnUrl))
        {
            return fallback;
        }

        string trimmed = returnUrl.Trim();
        if (trimmed.Contains('\\', StringComparison.Ordinal)
            || trimmed.StartsWith("//", StringComparison.Ordinal)
            || trimmed.StartsWith("/\\", StringComparison.Ordinal))
        {
            return fallback;
        }

        return urlHelper.IsLocalUrl(trimmed) ? trimmed : fallback;
    }

    public static Guid GetCurrentUserId(this ClaimsPrincipal user)
    {
        ArgumentNullException.ThrowIfNull(user);
        string? raw = user.FindFirstValue(ClaimTypes.NameIdentifier);
        return Guid.TryParse(raw, out Guid id) ? id : Guid.Empty;
    }

    public static bool IsStaffUser(this ClaimsPrincipal user)
    {
        ArgumentNullException.ThrowIfNull(user);
        string? userType = user.FindFirstValue(TavoSoftClaimTypes.UserType);
        return string.Equals(userType, nameof(UserType.Staff), StringComparison.Ordinal);
    }
}
