namespace Scope.Application.DTOs;

// mode: "first_n" (N = first N pending by time) | "field_equals" (Key, Value) | "all"
public record AcceptRule(string Mode, int? N, string? Key, string? Value);
