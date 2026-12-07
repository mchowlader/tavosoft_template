namespace TavoSoft.App.Common.Results;

public sealed record AppError(
    string Code,
    string Message,
    ErrorKind Kind,
    IReadOnlyDictionary<string, string[]>? FieldErrors = null)
{
    public static AppError Validation(string message, IReadOnlyDictionary<string, string[]>? fieldErrors = null) =>
        new("validation.failed", message, ErrorKind.Validation, fieldErrors);

    public static AppError Validation(IReadOnlyDictionary<string, string[]> fieldErrors) =>
        new("validation.failed", "One or more validation errors occurred.", ErrorKind.Validation, fieldErrors);

    public static AppError NotFound(string code, string message) =>
        new(code, message, ErrorKind.NotFound);

    public static AppError Conflict(string code, string message) =>
        new(code, message, ErrorKind.Conflict);

    public static AppError Unauthorized(string code, string message) =>
        new(code, message, ErrorKind.Unauthorized);

    public static AppError Forbidden(string code, string message) =>
        new(code, message, ErrorKind.Forbidden);

    public static AppError Unexpected(string code, string message) =>
        new(code, message, ErrorKind.Unexpected);
}
