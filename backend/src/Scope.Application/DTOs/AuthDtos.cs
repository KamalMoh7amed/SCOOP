namespace Scope.Application.DTOs;

public record LoginDto(string Email, string Password);
public record SetPasswordDto(string Token, string Password);
public record ForgotDto(string Email);
public record AuthTokenDto(string Token, string Role, string Email);
public record MessageDto(string Message);
