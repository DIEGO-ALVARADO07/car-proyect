namespace Inventario.SharedKernel.Application;

public enum ErrorType
{
    Validation,
    NotFound,
    Conflict,
    Unauthorized,
    Forbidden,
}

/// <summary>Error de negocio esperado (no una excepción). La API lo traduce a ProblemDetails.</summary>
public sealed record AppError(string Code, string Message, ErrorType Type)
{
    public static AppError Validation(string code, string message) => new(code, message, ErrorType.Validation);
    public static AppError NotFound(string code, string message) => new(code, message, ErrorType.NotFound);
    public static AppError Conflict(string code, string message) => new(code, message, ErrorType.Conflict);
    public static AppError Unauthorized(string code, string message) => new(code, message, ErrorType.Unauthorized);
    public static AppError Forbidden(string code, string message) => new(code, message, ErrorType.Forbidden);
}

/// <summary>Resultado de un caso de uso: éxito o un <see cref="AppError"/>.</summary>
public class Result
{
    protected Result(AppError? error) => Error = error;

    public AppError? Error { get; }
    public bool IsSuccess => Error is null;

    public static Result Success() => new(null);
    public static Result Failure(AppError error) => new(error);
    public static Result<T> Success<T>(T value) => new(value, null);
    public static Result<T> Failure<T>(AppError error) => new(default, error);
}

public sealed class Result<T> : Result
{
    private readonly T? _value;

    internal Result(T? value, AppError? error) : base(error) => _value = value;

    public T Value => IsSuccess
        ? _value!
        : throw new InvalidOperationException("No hay valor: el resultado es un error.");
}
