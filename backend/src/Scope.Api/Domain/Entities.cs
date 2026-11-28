namespace Scope.Api.Domain;

public enum Role { Admin, User }
public enum RegistrationStatus { Pending, Accepted, Rejected }

public class AppUser
{
    public int Id { get; set; }
    public string Email { get; set; } = "";
    public string? PasswordHash { get; set; }
    public Role Role { get; set; } = Role.User;
    public string? SetupToken { get; set; }
    public DateTime? SetupTokenExpiresAt { get; set; }
    public int FailedLogins { get; set; }
    public DateTime? LockedUntil { get; set; }
}

public class Event
{
    public int Id { get; set; }
    public string Name { get; set; } = "";
    public string? Description { get; set; }
    public string? LogoUrl { get; set; }
    public bool IsOpen { get; set; } = true;
    public DateTime? RegistrationDeadline { get; set; }
    public int? Capacity { get; set; }
    public string AcceptanceSubject { get; set; } = "You are accepted";
    public string AcceptanceBody { get; set; } = "Congratulations, you were accepted.";
    public List<FormField> Fields { get; set; } = new();
    public List<Package> Packages { get; set; } = new();
    public Quiz? Quiz { get; set; }
}

public class FormField
{
    public int Id { get; set; }
    public int EventId { get; set; }
    public string Key { get; set; } = "";
    public string Label { get; set; } = "";
    // text, email, phone, number, select, file, image, checkbox
    public string Type { get; set; } = "text";
    public string? Options { get; set; } // comma separated for select
    public bool Required { get; set; } = true;
    public int Order { get; set; }
}

public class Package
{
    public int Id { get; set; }
    public int EventId { get; set; }
    public string Name { get; set; } = "";
    public string? Description { get; set; }
    public decimal Price { get; set; }
}

public class Registration
{
    public int Id { get; set; }
    public int EventId { get; set; }
    public Event? Event { get; set; }
    public string Name { get; set; } = "";
    public string Email { get; set; } = "";
    public string DataJson { get; set; } = "{}";
    public int? PackageId { get; set; }
    public string? PaymentMethod { get; set; }
    public RegistrationStatus Status { get; set; } = RegistrationStatus.Pending;
    public int? UserId { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public DateTime? DecidedAt { get; set; }
    public DateTime? EmailSentAt { get; set; }
    public string? EmailError { get; set; }
}

public class Quiz
{
    public int Id { get; set; }
    public int EventId { get; set; }
    public string Title { get; set; } = "";
    public List<Question> Questions { get; set; } = new();
}

public class Question
{
    public int Id { get; set; }
    public int QuizId { get; set; }
    public int Order { get; set; }
    public string Text { get; set; } = "";
    public string OptionsJson { get; set; } = "[]"; // string[]
    public int CorrectIndex { get; set; }
    public int Seconds { get; set; } = 30;
}

public class QuizAttempt
{
    public int Id { get; set; }
    public int QuizId { get; set; }
    public int UserId { get; set; }
    public int RegistrationId { get; set; }
    public DateTime StartedAt { get; set; } = DateTime.UtcNow;
    public DateTime? FinishedAt { get; set; }
    public int ExitCount { get; set; }
    public int CurrentIndex { get; set; }
    public DateTime QuestionStartedAt { get; set; } = DateTime.UtcNow;
    public int Score { get; set; }
    public List<AttemptAnswer> Answers { get; set; } = new();
}

public class AttemptAnswer
{
    public int Id { get; set; }
    public int AttemptId { get; set; }
    public int QuestionId { get; set; }
    public int? SelectedIndex { get; set; } // null = unanswered
    public bool IsCorrect { get; set; }
}
