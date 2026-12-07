namespace TavoSoft.App.Common.Results;

public class Result
{
    protected Result(bool isSuccess, AppError? error)
    {
        if (isSuccess && error is not null)
        {
            throw new InvalidOperationException("A successful result cannot contain an error.");
        }

        if (!isSuccess && error is null)
        {
            throw new InvalidOperationException("A failed result must contain an error.");
        }

        IsSuccess = isSuccess;
        Error = error;
    }

    public bool IsSuccess { get; }
    public bool IsFailure => !IsSuccess;
    public AppError? Error { get; }

    public static Result Ok() => new(true, null);
    public static Result Fail(AppError error) => new(false, error);

    public static Result<T> Ok<T>(T value) => new(value, true, null);
    public static Result<T> Fail<T>(AppError error) => new(default, false, error);
}

public sealed class Result<T> : Result
{
    internal Result(T? value, bool isSuccess, AppError? error)
        : base(isSuccess, error)
    {
        _value = value;
    }

    private readonly T? _value;

    public T Value => IsSuccess
        ? _value!
        : throw new InvalidOperationException($"Cannot access Value on a failed result ({Error?.Code}).");
}
