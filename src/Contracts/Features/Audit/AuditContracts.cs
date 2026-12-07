using System.ComponentModel.DataAnnotations;
using TavoSoft.Contracts.Common;

namespace TavoSoft.Contracts.Features.Audit;

public sealed class AuditLogQueryRequest
{
    [Range(1, int.MaxValue, ErrorMessage = "Page must be at least 1.")]
    public int Page { get; init; } = PagedRequest.DefaultPage;

    [Range(1, PagedRequest.MaxPageSize, ErrorMessage = "Page size must be between 1 and 100.")]
    public int PageSize { get; init; } = PagedRequest.DefaultPageSize;

    [StringLength(100, ErrorMessage = "Action filter cannot exceed 100 characters.")]
    public string? Action { get; init; }

    public Guid? ActorUserId { get; init; }

    [StringLength(100, ErrorMessage = "Entity type filter cannot exceed 100 characters.")]
    public string? EntityType { get; init; }

    [StringLength(64, ErrorMessage = "Client IP filter cannot exceed 64 characters.")]
    public string? ClientIp { get; init; }

    public DateTimeOffset? FromUtc { get; init; }

    public DateTimeOffset? ToUtc { get; init; }

    public DateOnly? FromDate { get; init; }

    public DateOnly? ToDate { get; init; }

    public PagedRequest ToPagedRequest() => new() { Page = Page, PageSize = PageSize };
}

public sealed record AuditLogItemDto(
    Guid Id,
    DateTimeOffset OccurredAtUtc,
    Guid? ActorUserId,
    string ActorType,
    string Action,
    string EntityType,
    string EntityId,
    string? ClientIp,
    string RequestId,
    string Summary,
    string? ActorEmail = null);

public sealed class ErrorLogQueryRequest
{
    [Range(1, int.MaxValue, ErrorMessage = "Page must be at least 1.")]
    public int Page { get; init; } = PagedRequest.DefaultPage;

    [Range(1, PagedRequest.MaxPageSize, ErrorMessage = "Page size must be between 1 and 100.")]
    public int PageSize { get; init; } = PagedRequest.DefaultPageSize;

    [StringLength(128, ErrorMessage = "Request ID filter cannot exceed 128 characters.")]
    public string? RequestId { get; init; }

    [StringLength(200, ErrorMessage = "Path filter cannot exceed 200 characters.")]
    public string? PathContains { get; init; }

    public DateTimeOffset? FromUtc { get; init; }

    public DateTimeOffset? ToUtc { get; init; }

    public DateOnly? FromDate { get; init; }

    public DateOnly? ToDate { get; init; }

    public PagedRequest ToPagedRequest() => new() { Page = Page, PageSize = PageSize };
}

public sealed record ErrorLogItemDto(
    Guid Id,
    DateTimeOffset OccurredAtUtc,
    string RequestId,
    string HttpMethod,
    string RequestPath,
    string? QueryString,
    Guid? UserId,
    string? ClientIp,
    string ExceptionType,
    string Message,
    int StatusCode);

public sealed record ErrorLogDetailDto(
    Guid Id,
    DateTimeOffset OccurredAtUtc,
    string RequestId,
    string HttpMethod,
    string RequestPath,
    string? QueryString,
    Guid? UserId,
    string? ClientIp,
    string ExceptionType,
    string Message,
    string? StackTrace,
    int StatusCode);
