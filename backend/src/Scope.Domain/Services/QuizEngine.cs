using Scope.Domain.Entities;

namespace Scope.Domain.Services;

/// <summary>Server-authoritative quiz progression. Pure logic, easy to unit test.</summary>
public static class QuizEngine
{
    /// Finishes the attempt once every question has been answered. Nothing is timed: a question waits
    /// for the attendee, so no answer is ever filled in for them and nothing advances on a clock.
    public static bool Advance(QuizAttempt a, IReadOnlyList<Question> questions, DateTime now)
    {
        if (a.FinishedAt is null && a.CurrentIndex >= questions.Count)
        {
            a.FinishedAt = now;
            return true;
        }
        return false;
    }

    /// Records the answer to the current question and moves on. Returns false for a finished attempt or a stale question.
    public static bool Answer(QuizAttempt a, IReadOnlyList<Question> questions, int questionId, int? selected, DateTime now)
    {
        if (a.FinishedAt is not null || a.CurrentIndex >= questions.Count) return false;
        var q = questions[a.CurrentIndex];
        if (q.Id != questionId) return false;
        var correct = selected == q.CorrectIndex;
        a.Answers.Add(new AttemptAnswer { QuestionId = q.Id, SelectedIndex = selected, IsCorrect = correct });
        if (correct) a.Score++;
        a.CurrentIndex++;
        a.QuestionStartedAt = now;
        if (a.CurrentIndex >= questions.Count) a.FinishedAt = now;
        return true;
    }
}
