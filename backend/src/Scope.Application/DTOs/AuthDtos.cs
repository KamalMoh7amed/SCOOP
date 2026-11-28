namespace Scope.Application.DTOs;

public record LoginDto(string Email, string Password);
public record SetPasswordDto(string Token, string Password);
public record ForgotDto(string Email);
