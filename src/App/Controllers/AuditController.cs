using Microsoft.AspNetCore.Mvc;
using TavoSoft.App.Common.Results;
using TavoSoft.App.Common.Security;
using TavoSoft.App.Common.Ui;
using TavoSoft.App.Features.Audit;
using TavoSoft.App.ViewModels.Audit;
using TavoSoft.Contracts.Common;
using TavoSoft.Contracts.Features.Audit;

namespace TavoSoft.App.Controllers;

public sealed class AuditController : Controller
{
    [HttpGet("/admin/audit")]
    [RequirePermission(AuditPermissions.View)]
    public async Task<IActionResult> Index(
        [FromServices] ListAuditLogsHandler listAuditLogsHandler,
        int page = PagedRequest.DefaultPage,
        int pageSize = PagedRequest.DefaultPageSize,
        [FromQuery(Name = "Action")] string? actionFilter = null,
        string? entityType = null,
        string? clientIp = null,
        DateOnly? fromDate = null,
        DateOnly? toDate = null,
        CancellationToken cancellationToken = default)
    {
        AuditLogQueryRequest query = new()
        {
            Page = Math.Max(1, page),
            PageSize = Math.Clamp(pageSize, 1, PagedRequest.MaxPageSize),
            Action = actionFilter,
            EntityType = entityType,
            ClientIp = clientIp,
            FromDate = fromDate,
            ToDate = toDate
        };

        PagedResult<AuditLogItemDto> auditPage = new([], 0, query.Page, query.PageSize);
        if (ModelState.IsValid)
        {
            Result<PagedResult<AuditLogItemDto>> result = await listAuditLogsHandler.HandleAsync(query, cancellationToken);
            if (result.IsSuccess)
            {
                auditPage = result.Value;
            }
            else
            {
                ModelState.ApplyAppError(result.Error!, fieldPrefix: null);
                if (result.Error!.FieldErrors is { Count: > 0 }
                    && result.Error.FieldErrors.TryGetValue(nameof(AuditLogQueryRequest.Action), out string[]? actionErrors))
                {
                    ModelState.Remove(nameof(AuditLogQueryRequest.Action));
                    foreach (string msg in actionErrors)
                    {
                        ModelState.AddModelError(nameof(AuditIndexViewModel.ActionFilter), msg);
                    }
                }
            }
        }

        AuditIndexViewModel vm = new()
        {
            Page = query.Page,
            PageSize = query.PageSize,
            ActionFilter = actionFilter,
            EntityType = entityType,
            ClientIp = clientIp,
            FromDate = fromDate,
            ToDate = toDate,
            AuditPage = auditPage
        };

        if (Request.IsHtmxRequest()
            && string.Equals(Request.Headers["HX-Target"].ToString(), "audit-list-region", StringComparison.Ordinal))
        {
            return PartialView("_List", vm);
        }

        return View(vm);
    }

    [HttpGet("/admin/logs")]
    [RequirePermission(LogsPermissions.View)]
    public async Task<IActionResult> ErrorLogs(
        [FromServices] ListErrorLogsHandler listErrorLogsHandler,
        int page = PagedRequest.DefaultPage,
        int pageSize = PagedRequest.DefaultPageSize,
        string? requestId = null,
        string? pathContains = null,
        DateOnly? fromDate = null,
        DateOnly? toDate = null,
        CancellationToken cancellationToken = default)
    {
        ErrorLogQueryRequest query = new()
        {
            Page = Math.Max(1, page),
            PageSize = Math.Clamp(pageSize, 1, PagedRequest.MaxPageSize),
            RequestId = requestId,
            PathContains = pathContains,
            FromDate = fromDate,
            ToDate = toDate
        };

        PagedResult<ErrorLogItemDto> errorPage = new([], 0, query.Page, query.PageSize);
        if (ModelState.IsValid)
        {
            Result<PagedResult<ErrorLogItemDto>> result = await listErrorLogsHandler.HandleAsync(query, cancellationToken);
            if (result.IsSuccess)
            {
                errorPage = result.Value;
            }
            else
            {
                ModelState.ApplyAppError(result.Error!, fieldPrefix: null);
            }
        }

        ErrorLogsIndexViewModel vm = new()
        {
            Page = query.Page,
            PageSize = query.PageSize,
            RequestId = requestId,
            PathContains = pathContains,
            FromDate = fromDate,
            ToDate = toDate,
            ErrorPage = errorPage
        };

        if (Request.IsHtmxRequest()
            && string.Equals(Request.Headers["HX-Target"].ToString(), "logs-list-region", StringComparison.Ordinal))
        {
            return PartialView("_ErrorList", vm);
        }

        return View(vm);
    }

    [HttpGet("/admin/logs/{id:guid}")]
    [RequirePermission(LogsPermissions.View)]
    public async Task<IActionResult> ErrorLogDetail(
        Guid id,
        [FromServices] GetErrorLogDetailHandler detailHandler,
        CancellationToken cancellationToken)
    {
        Result<ErrorLogDetailDto> result = await detailHandler.HandleAsync(id, cancellationToken);
        if (result.IsFailure)
        {
            return NotFound();
        }

        return Request.IsHtmxRequest()
            ? PartialView("_ErrorLogDetail", result.Value)
            : View(result.Value);
    }
}
