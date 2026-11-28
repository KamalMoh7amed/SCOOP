namespace Scope.Application.Common;

public enum ServiceStatus { Ok, NotFound, BadRequest, Unauthorized, Conflict, TooManyRequests }

public class ServiceResult
{
    public ServiceStatus Status { get; init; } = ServiceStatus.Ok;
    public string? Error { get; init; }

    public static ServiceResult Ok() => new();
    public static ServiceResult NotFound() => new() { Status = ServiceStatus.NotFound };
    public static ServiceResult BadRequest(string error) => new() { Status = ServiceStatus.BadRequest, Error = error };
    public static ServiceResult Conflict(string error) => new() { Status = ServiceStatus.Conflict, Error = error };
    public static ServiceResult Unauthorized(string error) => new() { Status = ServiceStatus.Unauthorized, Error = error };
}

public class ServiceResult<T> : ServiceResult
{
    public T? Value { get; init; }

    public static ServiceResult<T> Ok(T? value) => new() { Value = value };
    public new static ServiceResult<T> NotFound() => new() { Status = ServiceStatus.NotFound };
    public new static ServiceResult<T> BadRequest(string error) => new() { Status = ServiceStatus.BadRequest, Error = error };
    public new static ServiceResult<T> Conflict(string error) => new() { Status = ServiceStatus.Conflict, Error = error };
    public new static ServiceResult<T> Unauthorized(string error) => new() { Status = ServiceStatus.Unauthorized, Error = error };
    public static ServiceResult<T> TooManyRequests(string error) => new() { Status = ServiceStatus.TooManyRequests, Error = error };
}
