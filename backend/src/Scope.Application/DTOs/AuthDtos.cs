namespace Scope.Application.DTOs;

public record LoginDto(string Email, string Password);
public record SetPasswordDto(string Token, string Password);
public record ForgotDto(string Email);
public record SetupInfoDto(string Name, string Email);
public record SignupDto(string Name, string Email, string Password);
public record AuthTokenDto(string Token, string Role, string Email, string Name = "");
public record InfoDto(string? Date, string? Place, string? Message);
public record MessageDto(string Message);
public record ProfileDto(string Name, string Email);
public record UpdateProfileDto(string Name, string Email);
public record ChangePasswordDto(string CurrentPassword, string NewPassword);
