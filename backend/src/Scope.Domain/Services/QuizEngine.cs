using Scope.Domain.Entities;

namespace Scope.Domain.Services;

/// <summary>Server-authoritative quiz progression. Pure logic, easy to unit test.</summary>
public static class QuizEngine
{
    const int GraceSeconds = 2;

    /// Marks every expired question as unanswered (wrong) and advances. Returns true if state changed.
    public static bool Advance(QuizAttempt a, IReadOnlyList<Question> questions, DateTime now)
    {
        var changed = false;
        while (a.FinishedAt is null && a.CurrentIndex < questions.Count)
        {
            var q = questions[a.CurrentIndex];
            if (now <= a.QuestionStartedAt.AddSeconds(q.Seconds + GraceSeconds)) break;
            a.Answers.Add(new AttemptAnswer { QuestionId = q.Id, SelectedIndex = null, IsCorrect = false });
            a.CurrentIndex++;
            a.QuestionStartedAt = a.QuestionStartedAt.AddSeconds(q.Seconds + GraceSeconds);
            changed = true;
        }
        if (a.FinishedAt is null && a.CurrentIndex >= questions.Count)
        {
            a.FinishedAt = now; changed = true;
        }
        return changed;
    }

    /// Returns false if the answer is late or for the wrong question.
    public static bool Answer(QuizAttempt a, IReadOnlyList<Question> questions, int questionId, int? selected, DateTime now)
    {
        Advance(a, questions, now);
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
