using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Localization;
using Microsoft.Extensions.Options;
using TavoSoft.App.Common.Notifications;
using TavoSoft.App.Common.Options;
using TavoSoft.App.Common.Results;
using TavoSoft.App.Common.Security;
using TavoSoft.App.Common.Ui;
using TavoSoft.App.Features.Audit;
using TavoSoft.App.Features.Settings;
using TavoSoft.App.Resources;
using TavoSoft.App.ViewModels.Audit;
using TavoSoft.Contracts.Common;
using TavoSoft.Contracts.Features.Audit;

namespace TavoSoft.App.Controllers;

public sealed class ThirdPartyApiLogsController(IStringLocalizer<SharedResource> localizer) : Controller
{
    [HttpGet("/admin/api-logs")]
    [RequirePermission(LogsPermissions.View)]
    public async Task<IActionResult> Index(
        [FromServices] ListThirdPartyApiLogsHandler listHandler,
        [FromServices] IPermissionService permissionService,
        [FromServices] IOptions<SmsOptions> smsOptions,
        int page = PagedRequest.DefaultPage,
        int pageSize = PagedRequest.DefaultPageSize,
        string? apiName = null,
        string? direction = null,
        bool? isSuccess = null,
        string? search = null,
        DateOnly? fromDate = null,
        DateOnly? toDate = null,
        CancellationToken cancellationToken = default)
    {
        Guid actorId = User.GetCurrentUserId();
        IReadOnlySet<string> perms = await permissionService.GetEffectivePermissionsAsync(actorId, cancellationToken);

        ThirdPartyApiLogQueryRequest query = new()
        {
            Page = Math.Max(1, page),
            PageSize = Math.Clamp(pageSize, 1, PagedRequest.MaxPageSize),
            ApiName = apiName,
            Direction = direction,
            IsSuccess = isSuccess,
            Search = search,
            FromDate = fromDate,
            ToDate = toDate
        };

        PagedResult<ThirdPartyApiLogItemDto> logPage = new([], 0, query.Page, query.PageSize);
        if (ModelState.IsValid)
        {
            Result<PagedResult<ThirdPartyApiLogItemDto>> result = await listHandler.HandleAsync(query, cancellationToken);
            if (result.IsSuccess)
            {
                logPage = result.Value;
            }
            else
            {
                ModelState.ApplyAppError(result.Error!, fieldPrefix: null);
            }
        }

        string activeProvider = string.IsNullOrWhiteSpace(smsOptions.Value.Provider)
            ? SmsOptions.DefaultProvider
            : smsOptions.Value.Provider.Trim();

        ThirdPartyApiLogsIndexViewModel vm = new()
        {
            Page = query.Page,
            PageSize = query.PageSize,
            ApiName = apiName,
            Direction = direction,
            IsSuccess = isSuccess,
            Search = search,
            FromDate = fromDate,
            ToDate = toDate,
            CanSendTestSms = perms.Contains(SettingsPermissions.Edit),
            ActiveSmsProvider = activeProvider,
            LogPage = logPage
        };

        if (Request.IsHtmxRequest()
            && string.Equals(Request.Headers["HX-Target"].ToString(), "api-logs-list-region", StringComparison.Ordinal))
        {
            return PartialView("_List", vm);
        }

        return View(vm);
    }

    [HttpGet("/admin/api-logs/{id:guid}")]
    [RequirePermission(LogsPermissions.View)]
    public async Task<IActionResult> Detail(
        Guid id,
        [FromServices] GetThirdPartyApiLogDetailHandler detailHandler,
        CancellationToken cancellationToken)
    {
        Result<ThirdPartyApiLogDetailDto> result = await detailHandler.HandleAsync(id, cancellationToken);
        if (result.IsFailure)
        {
            return NotFound();
        }

        return Request.IsHtmxRequest()
            ? PartialView("_Detail", result.Value)
            : View(result.Value);
    }

    [HttpGet("/admin/api-logs/test-sms")]
    [RequirePermission(SettingsPermissions.Edit)]
    public IActionResult TestSms([FromServices] IOptions<SmsOptions> smsOptions)
    {
        string activeProvider = string.IsNullOrWhiteSpace(smsOptions.Value.Provider)
            ? SmsOptions.DefaultProvider
            : smsOptions.Value.Provider.Trim();

        TestSmsFormViewModel vm = new()
        {
            ActiveSmsProvider = activeProvider,
            Input = new TestSmsFormInput
            {
                Message = "TavoSoft OTP test: 482910"
            }
        };

        return Request.IsHtmxRequest()
            ? PartialView("_TestSmsForm", vm)
            : View(vm);
    }

    [HttpPost("/admin/api-logs/test-sms")]
    [RequirePermission(SettingsPermissions.Edit)]
    public async Task<IActionResult> TestSms(
        [Bind(Prefix = nameof(TestSmsFormViewModel.Input))] TestSmsFormInput input,
        [FromServices] SendTestSmsHandler sendTestSmsHandler,
        [FromServices] IOptions<SmsOptions> smsOptions,
        CancellationToken cancellationToken)
    {
        string activeProvider = string.IsNullOrWhiteSpace(smsOptions.Value.Provider)
            ? SmsOptions.DefaultProvider
            : smsOptions.Value.Provider.Trim();

        if (!ModelState.IsValid)
        {
            TestSmsFormViewModel invalidVm = new() { ActiveSmsProvider = activeProvider, Input = input };
            return Request.IsHtmxRequest() ? PartialView("_TestSmsForm", invalidVm) : View(invalidVm);
        }

        Result<SmsSendResult> result = await sendTestSmsHandler.HandleAsync(
            new SendTestSmsRequest
            {
                PhoneNumber = input.PhoneNumber,
                Message = input.Message
            },
            cancellationToken);

        if (result.IsFailure)
        {
            if (result.Error?.Kind == ErrorKind.Validation)
            {
                ModelState.ApplyAppError(result.Error);
                TestSmsFormViewModel failedVm = new() { ActiveSmsProvider = activeProvider, Input = input };
                return Request.IsHtmxRequest() ? PartialView("_TestSmsForm", failedVm) : View(failedVm);
            }

            // Gateway-level failures are already persisted in third_party_api_logs; redirect so the operator can inspect the logged response.
            this.SetFlashError($"{localizer["TestSmsFailed"]}: {result.Error?.Message}");
            if (Request.IsHtmxRequest())
            {
                Response.TriggerModalCloseAndRedirect("/admin/api-logs");
                return new EmptyResult();
            }

            return Redirect("/admin/api-logs");
        }

        this.SetFlashSuccess($"{localizer["TestSmsDispatched"]} ({result.Value.ProviderName}, Ref: {result.Value.ExternalReferenceId ?? "-"}).");
        if (Request.IsHtmxRequest())
        {
            Response.TriggerModalCloseAndRedirect("/admin/api-logs");
            return new EmptyResult();
        }

        return Redirect("/admin/api-logs");
    }
}
