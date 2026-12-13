namespace Scope.Domain.Entities;

/// <summary>Where a registration stands with money. NotRequired when the event takes no payment.</summary>
public enum PaymentStatus { NotRequired, Unpaid, Submitted, Confirmed, Rejected, CashAtDoor }
