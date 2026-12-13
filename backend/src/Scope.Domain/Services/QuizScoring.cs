using Scope.Domain.Entities;

namespace Scope.Domain.Services;

/// <summary>
/// Turns an attempt into the numbers shown everywhere (results table, CSV, attendee screen, ranking).
/// Score = correct answers. Speed adds up to half a question, and the percentage divides by
/// (questions + 0.5), so:
///   * a faster finisher always scores higher than a slower one with the same answers,
///   * one extra correct answer always beats any speed bonus,
///   * a perfect run finished instantly is exactly 100%.
/// Pure and deterministic: the same attempt always yields the same value on every screen.
/// </summary>
public static class QuizScoring
{
    public const double MaxSpeedBonus = 0.5;

    /// Total time allowed for the quiz (sum of the question limits).
    public static int MaxSeconds(IEnumerable<Question> questions) => questions.Sum(q => Math.Max(q.Seconds, 0));

    /// <param name="secondsTaken">Start-to-finish time; null when the attempt never finished.</param>
    public static double Percent(int correct, int total, int? secondsTaken, int maxSeconds)
    {
        if (total <= 0) return 0;
        var saved = secondsTaken is int s && maxSeconds > 0 ? 1.0 - (double)s / maxSeconds : 0;
        saved = Math.Clamp(saved, 0, 1);
        return Math.Round(100.0 * (correct + MaxSpeedBonus * saved) / (total + MaxSpeedBonus), 1);
    }

    public static int? DurationSeconds(QuizAttempt a) =>
        a.FinishedAt is DateTime f && f >= a.StartedAt ? (int)Math.Round((f - a.StartedAt).TotalSeconds) : null;
}
