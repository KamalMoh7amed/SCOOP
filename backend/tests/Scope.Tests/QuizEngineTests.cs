using Scope.Domain.Entities;
using Scope.Domain.Services;

namespace Scope.Tests;

public class QuizEngineTests
{
    static List<Question> Qs() => new()
    {
        new() { Id = 1, Order = 0, CorrectIndex = 1, Seconds = 10 },
        new() { Id = 2, Order = 1, CorrectIndex = 0, Seconds = 10 },
    };

    [Fact]
    public void CorrectAnswerScores()
    {
        var t = DateTime.UtcNow; var a = new QuizAttempt { QuestionStartedAt = t };
        Assert.True(QuizEngine.Answer(a, Qs(), 1, 1, t.AddSeconds(3)));
        Assert.Equal(1, a.Score); Assert.Equal(1, a.CurrentIndex);
    }

    [Fact]
    public void QuestionWaitsNoMatterHowLongTheAttendeeTakes()
    {
        var t = DateTime.UtcNow; var a = new QuizAttempt { QuestionStartedAt = t };
        Assert.False(QuizEngine.Advance(a, Qs(), t.AddSeconds(13)));
        Assert.Equal(0, a.CurrentIndex);
        Assert.Empty(a.Answers);
        Assert.Null(a.FinishedAt);
    }

    [Fact]
    public void LateAnswerStillCounts()
    {
        var t = DateTime.UtcNow; var a = new QuizAttempt { QuestionStartedAt = t };
        var ok = QuizEngine.Answer(a, Qs(), 1, 1, t.AddSeconds(300));
        Assert.True(ok); Assert.Equal(1, a.Score);
        Assert.Equal(1, a.CurrentIndex);
        Assert.Null(a.FinishedAt);
    }

    [Fact]
    public void FinishesAfterLastQuestion()
    {
        var t = DateTime.UtcNow; var a = new QuizAttempt { QuestionStartedAt = t };
        QuizEngine.Answer(a, Qs(), 1, 1, t.AddSeconds(1));
        QuizEngine.Answer(a, Qs(), 2, 0, t.AddSeconds(2));
        Assert.NotNull(a.FinishedAt); Assert.Equal(2, a.Score);
    }

    [Fact]
    public void WrongQuestionIdIgnored()
    {
        var t = DateTime.UtcNow; var a = new QuizAttempt { QuestionStartedAt = t };
        Assert.False(QuizEngine.Answer(a, Qs(), 2, 0, t.AddSeconds(1)));
        Assert.Empty(a.Answers);
    }
}
