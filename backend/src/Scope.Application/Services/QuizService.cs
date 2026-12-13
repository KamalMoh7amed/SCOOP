using System.Globalization;
using System.Text;
using System.Text.Json;
using Scope.Application.Common;
using Scope.Application.DTOs;
using Scope.Application.Interfaces;
using Scope.Domain.Entities;
using Scope.Domain.Services;

namespace Scope.Application.Services;

public class QuizService(IQuizRepository quizzes, IEventRepository events, IRegistrationRepository registrations)
{
    static readonly string[] CsvHeaders = ["Rank", "Name", "Email", "State", "Score", "Total", "Percent", "Time (s)", "Left at", "Exits"];

    // ---- Admin ----
    public async Task<List<AdminQuizDto>> AdminList(int eventId)
    {
        var list = await quizzes.ListByEventReadOnlyAsync(eventId);
        var attempts = await quizzes.ListAttemptsByEventAsync(eventId);
        return list.Select(q => new AdminQuizDto(q.Id, q.Title, q.IsOpen, attempts.Any(a => a.QuizId == q.Id), q.ResultsPublished,
            q.Questions.OrderBy(x => x.Order)
                .Select(x => new AdminQuestionDto(x.Id, x.Text, JsonSerializer.Deserialize<List<string>>(x.OptionsJson), x.CorrectIndex, x.Seconds, x.ImageUrl)).ToList(), q.PublicCode, q.RequiresEmail)).ToList();
    }

    static string? Validate(QuizDto dto)
    {
        if (string.IsNullOrWhiteSpace(dto.Title) || dto.Title.Length > 120) return "Quiz needs a title";
        for (var i = 0; i < dto.Questions.Count; i++)
        {
            var q = dto.Questions[i];
            if (string.IsNullOrWhiteSpace(q.Text) || q.Options.Count < 2 || q.CorrectIndex < 0 || q.CorrectIndex >= q.Options.Count || q.Seconds < 5)
                return $"Question {i + 1} is invalid (need text, 2+ options, valid correct answer, 5+ seconds)";
        }
        return null;
    }

    static string? CleanImageUrl(string? url)
    {
        if (string.IsNullOrWhiteSpace(url)) return null;
        url = url.Trim();
        return url.StartsWith("/uploads/", StringComparison.Ordinal) || url.StartsWith("https://", StringComparison.Ordinal) ? url : null;
    }

    static void Fill(Quiz quiz, QuizDto dto)
    {
        quiz.Title = dto.Title.Trim();
        quiz.Questions.Clear();
        quiz.Questions.AddRange(dto.Questions.Select((q, i) => new Question
        { Order = i, Text = q.Text, OptionsJson = JsonSerializer.Serialize(q.Options), CorrectIndex = q.CorrectIndex, Seconds = q.Seconds, ImageUrl = CleanImageUrl(q.ImageUrl) }));
    }

    public async Task<ServiceResult<IdDto>> Create(int eventId, QuizDto dto)
    {
        if (!await events.ExistsAsync(eventId)) return ServiceResult<IdDto>.NotFound();
        var bad = Validate(dto);
        if (bad is not null) return ServiceResult<IdDto>.BadRequest(bad);
        var quiz = new Quiz { EventId = eventId, IsOpen = false, PublicCode = PublicCode.New() };
        Fill(quiz, dto);
        quizzes.Add(quiz);
        await quizzes.SaveChangesAsync();
        return ServiceResult<IdDto>.Ok(new IdDto(quiz.Id));
    }

    public async Task<ServiceResult<IdDto>> Update(int quizId, QuizDto dto)
    {
        var bad = Validate(dto);
        if (bad is not null) return ServiceResult<IdDto>.BadRequest(bad);
        var quiz = await quizzes.FindAsync(quizId);
        if (quiz is null) return ServiceResult<IdDto>.NotFound();
        if (await quizzes.HasAttemptsAsync(quizId)) return ServiceResult<IdDto>.Conflict("Quiz already has attempts and can't be changed");
        Fill(quiz, dto);
        await quizzes.SaveChangesAsync();
        return ServiceResult<IdDto>.Ok(new IdDto(quiz.Id));
    }

    public async Task<ServiceResult> Remove(int quizId)
    {
        var quiz = await quizzes.FindAsync(quizId);
        if (quiz is not null)
        {
            quizzes.Remove(quiz);
            await quizzes.SaveChangesAsync();
        }
        return ServiceResult.Ok();
    }

    public async Task<ServiceResult<OpenDto>> SetOpen(int quizId, bool open)
    {
        var quiz = await quizzes.FindAsync(quizId);
        if (quiz is null) return ServiceResult<OpenDto>.NotFound();
        if (open && quiz.Questions.Count == 0) return ServiceResult<OpenDto>.BadRequest("Add questions before opening the quiz");
        quiz.IsOpen = open;
        await quizzes.SaveChangesAsync();
        // Closing the quiz ends the round: whoever is still in the middle of it is recorded as having left.
        if (!open) await quizzes.MarkUnfinishedAsLeftAsync(quizId, DateTime.UtcNow);
        return ServiceResult<OpenDto>.Ok(new OpenDto(quiz.IsOpen));
    }

    public async Task<ServiceResult<ImageUrlDto>> SetQuestionImage(int questionId, string imageUrl)
    {
        var q = await quizzes.FindQuestionAsync(questionId);
        if (q is null) return ServiceResult<ImageUrlDto>.NotFound();
        q.ImageUrl = imageUrl;
        await quizzes.SaveChangesAsync();
        return ServiceResult<ImageUrlDto>.Ok(new ImageUrlDto(imageUrl));
    }

    /// Fresh public code: the old link and any printed QR stop working.
    public async Task<ServiceResult<PublicCodeDto>> RotatePublicCode(int quizId)
    {
        var quiz = await quizzes.FindAsync(quizId);
        if (quiz is null) return ServiceResult<PublicCodeDto>.NotFound();
        quiz.PublicCode = PublicCode.New();
        await quizzes.SaveChangesAsync();
        return ServiceResult<PublicCodeDto>.Ok(new PublicCodeDto(quiz.PublicCode));
    }

    public async Task<ServiceResult<List<PublicEntryLogDto>>> EntryLogs(int quizId, int take)
    {
        var logs = await quizzes.ListEntryLogsAsync(quizId, take <= 0 ? 200 : Math.Min(take, 1000));
        return ServiceResult<List<PublicEntryLogDto>>.Ok(logs.Select(x => new PublicEntryLogDto(x.Email, x.Outcome, x.Detail, x.At)).ToList());
    }

    public async Task<ServiceResult<PublishDto>> SetPublish(int quizId, bool publish)
    {
        var quiz = await quizzes.FindAsync(quizId);
        if (quiz is null) return ServiceResult<PublishDto>.NotFound();
        quiz.ResultsPublished = publish;
        await quizzes.SaveChangesAsync();
        return ServiceResult<PublishDto>.Ok(new PublishDto(quiz.ResultsPublished));
    }

    // ---- Results & ranking ----

    /// Rank among finished attempts: percentage (which already carries the speed bonus), then the faster
    /// finisher, then name. Returns null when the attempt is not a finished one.
    static (int Rank, int Participants)? RankOf(QuizAttempt mine, IReadOnlyCollection<QuizAttempt> all, IReadOnlyList<Question> questions)
    {
        if (mine.FinishedAt is null) return null;
        var max = QuizScoring.MaxSeconds(questions);
        var done = all.Where(a => a.FinishedAt is not null)
            .Select(a => new
            {
                a.Id,
                Percent = QuizScoring.Percent(a.Score, questions.Count, QuizScoring.DurationSeconds(a), max),
                Seconds = QuizScoring.DurationSeconds(a) ?? int.MaxValue,
            })
            .OrderByDescending(x => x.Percent).ThenBy(x => x.Seconds).ThenBy(x => x.Id)
            .ToList();
        var at = done.FindIndex(x => x.Id == mine.Id);
        return at < 0 ? null : (at + 1, done.Count);
    }

    async Task<(int Rank, int Participants)?> RankInfo(Quiz quiz, QuizAttempt mine)
    {
        var all = await quizzes.ListAttemptsByQuizAsync(quiz.Id);
        return RankOf(mine, all, quiz.Questions.OrderBy(q => q.Order).ToList());
    }

    async Task<QuizResultsDto?> BuildResults(int quizId)
    {
        var quiz = await quizzes.FindAsync(quizId);
        if (quiz is null) return null;
        var regs = await registrations.ListByEventAsync(quiz.EventId, RegistrationStatus.Accepted);
        var attempts = await quizzes.ListAttemptsByQuizAsync(quizId);
        var qs = quiz.Questions.OrderBy(q => q.Order).ToList();
        var total = qs.Count;
        var max = QuizScoring.MaxSeconds(qs);

        var rows = regs.Select(r =>
        {
            var a = attempts.FirstOrDefault(x => x.RegistrationId == r.Id || (r.UserId is not null && x.UserId == r.UserId));
            if (a is null) return new QuizResultRowDto(r.Name, r.Email, "NotTaken", null, null, total, null, null, null, 0);
            var secs = QuizScoring.DurationSeconds(a);
            if (a.FinishedAt is null && a.LeftAt is not null)
                return new QuizResultRowDto(r.Name, r.Email, "Exited", null, a.Score, total, null, secs, a.LeftAt, a.ExitCount);
            if (a.FinishedAt is null)
                return new QuizResultRowDto(r.Name, r.Email, "InProgress", null, a.Score, total, null, null, null, a.ExitCount);
            return new QuizResultRowDto(r.Name, r.Email, "Finished", null, a.Score, total,
                QuizScoring.Percent(a.Score, total, secs, max), secs, null, a.ExitCount);
        }).ToList();

        // Rank only the people who actually finished, best first.
        var ranked = rows.Where(x => x.State == "Finished")
            .OrderByDescending(x => x.Percent ?? 0).ThenBy(x => x.SecondsTaken ?? int.MaxValue)
            .ThenBy(x => x.Name, StringComparer.OrdinalIgnoreCase)
            .Select((x, i) => x with { Rank = i + 1 })
            .ToList();

        // Everyone else follows: who left mid-way, then who is still in it, then who never started.
        var rest = rows.Where(x => x.State != "Finished")
            .OrderBy(x => x.State switch { "Exited" => 0, "InProgress" => 1, _ => 2 })
            .ThenByDescending(x => x.LeftAt).ThenBy(x => x.Name, StringComparer.OrdinalIgnoreCase).ToList();

        var all = ranked.Concat(rest).ToList();
        return new QuizResultsDto(quiz.Id, quiz.Title, quiz.IsOpen, quiz.ResultsPublished, total, ranked.Count, all);
    }

    public async Task<ServiceResult<QuizResultsDto>> Results(int quizId)
    {
        var r = await BuildResults(quizId);
        return r is null ? ServiceResult<QuizResultsDto>.NotFound() : ServiceResult<QuizResultsDto>.Ok(r);
    }

    public async Task<ServiceResult<FileContentDto>> ResultsCsv(int quizId)
    {
        var r = await BuildResults(quizId);
        if (r is null) return ServiceResult<FileContentDto>.NotFound();
        static string Q(string? v)
        {
            v ??= ""; if (v.Length > 0 && "=+-@\t\r".Contains(v[0])) v = "'" + v;
            return "\"" + v.Replace("\"", "\"\"") + "\"";
        }
        static string Secs(int? s) => s is null ? "" : $"{s.Value / 60}:{s.Value % 60:00}";
        var sb = new StringBuilder("\uFEFF");
        sb.AppendLine(string.Join(",", CsvHeaders.Select(Q)));
        foreach (var x in r.Rows)
            sb.AppendLine(string.Join(",", new[]
            {
                x.Rank?.ToString(CultureInfo.InvariantCulture), x.Name, x.Email, x.State,
                x.Score?.ToString(CultureInfo.InvariantCulture), x.Total.ToString(CultureInfo.InvariantCulture),
                x.Percent?.ToString("0.0", CultureInfo.InvariantCulture), Secs(x.SecondsTaken),
                x.LeftAt?.ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture), x.ExitCount.ToString(CultureInfo.InvariantCulture),
            }.Select(Q)));
        return ServiceResult<FileContentDto>.Ok(new FileContentDto(Encoding.UTF8.GetBytes(sb.ToString()), $"quiz-{quizId}-results.csv"));
    }

    // ---- Participant ----
    public async Task<List<MyEventDto>> MyEvents(int userId)
    {
        var regs = await registrations.ListByUserAsync(userId);
        var accepted = regs.Where(r => r.Status == RegistrationStatus.Accepted).Select(r => r.EventId).ToList();
        var all = await quizzes.ListByEventsReadOnlyAsync(accepted);
        var attempts = await quizzes.ListAttemptsByUserAsync(userId);
        var results = new List<MyEventDto>();
        foreach (var r in regs)
        {
            var qs = new List<MyQuizDto>();
            if (r.Status == RegistrationStatus.Accepted)
            {
                foreach (var q in all.Where(x => x.EventId == r.EventId)
                             .Where(x => x.IsOpen || x.ResultsPublished || attempts.Any(y => y.QuizId == x.Id)).OrderBy(x => x.Id))
                {
                    var a = attempts.FirstOrDefault(x => x.QuizId == q.Id);
                    int? score = null, rank = null, participants = null; double? percent = null;
                    var state = a is null ? "New" : a.FinishedAt is not null ? "Finished" : a.LeftAt is not null ? "Exited" : "InProgress";
                    if (a?.FinishedAt is not null && q.ResultsPublished && q.Questions.Count > 0)
                    {
                        var ordered = q.Questions.OrderBy(x => x.Order).ToList();
                        score = a.Score;
                        percent = QuizScoring.Percent(a.Score, ordered.Count, QuizScoring.DurationSeconds(a), QuizScoring.MaxSeconds(ordered));
                        var info = await RankInfo(q, a);
                        rank = info?.Rank; participants = info?.Participants;
                    }
                    qs.Add(new MyQuizDto(q.Id, q.Title, state, score, percent, rank, participants));
                }
            }
            var pkg = r.PackageId is int pid ? r.Event?.Packages.FirstOrDefault(p => p.Id == pid) : null;
            results.Add(new MyEventDto(r.EventId, r.Event?.Name ?? "", r.Event?.Description, r.Event?.LogoUrl, r.Status.ToString(), r.TicketCode,
                r.InfoDate, r.InfoPlace, r.InfoMessage, r.PaymentStatus.ToString(), pkg?.Price ?? 0,
                pkg?.Name, pkg?.Description, r.Event?.TicketEnabled ?? false, qs));
        }
        return results;
    }

    async Task<(Quiz? quiz, Registration? reg)> Context(int quizId, int userId)
    {
        var quiz = await quizzes.FindAsync(quizId);
        if (quiz is null) return (null, null);
        var reg = await registrations.FindAcceptedAsync(quiz.EventId, userId);
        return (quiz, reg);
    }

    public async Task<ServiceResult<QuizStateDto>> Start(int quizId, int userId)
    {
        var (quiz, reg) = await Context(quizId, userId);
        if (quiz is null || reg is null || !quiz.IsOpen || quiz.Questions.Count == 0) return ServiceResult<QuizStateDto>.NotFound();
        var ordered = quiz.Questions.OrderBy(q => q.Order).ToList();
        var a = await quizzes.FindAttemptAsync(quiz.Id, userId);
        if (a is null)
        {
            a = new QuizAttempt { QuizId = quiz.Id, UserId = userId, RegistrationId = reg.Id };
            quizzes.Add(a);
        }
        a.LeftAt = null; // coming back into the quiz clears the "left" mark
        QuizEngine.Advance(a, ordered, DateTime.UtcNow);
        await quizzes.SaveChangesAsync();
        return ServiceResult<QuizStateDto>.Ok(await State(a, quiz, DateTime.UtcNow));
    }

    public async Task<ServiceResult<QuizStateDto>> GetState(int quizId, int userId)
    {
        var (quiz, reg) = await Context(quizId, userId);
        if (quiz is null || reg is null) return ServiceResult<QuizStateDto>.NotFound();
        var a = await quizzes.FindAttemptAsync(quiz.Id, userId);
        if (a is null) return ServiceResult<QuizStateDto>.NotFound();
        if (!quiz.IsOpen && a.FinishedAt is null) return ServiceResult<QuizStateDto>.NotFound();
        if (a.FinishedAt is null && a.LeftAt is not null) return ServiceResult<QuizStateDto>.Ok(ExitedState(a, quiz));
        if (QuizEngine.Advance(a, quiz.Questions.OrderBy(q => q.Order).ToList(), DateTime.UtcNow)) await quizzes.SaveChangesAsync();
        return ServiceResult<QuizStateDto>.Ok(await State(a, quiz, DateTime.UtcNow));
    }

    public async Task<ServiceResult<QuizStateDto>> Answer(int quizId, int userId, AnswerDto dto)
    {
        var (quiz, reg) = await Context(quizId, userId);
        if (quiz is null || reg is null || !quiz.IsOpen) return ServiceResult<QuizStateDto>.NotFound();
        var a = await quizzes.FindAttemptAsync(quiz.Id, userId);
        if (a is null) return ServiceResult<QuizStateDto>.NotFound();
        var target = quiz.Questions.FirstOrDefault(q => q.Id == dto.QuestionId);
        if (target is not null && dto.SelectedIndex is int sel && (sel < 0 || sel >= JsonSerializer.Deserialize<List<string>>(target.OptionsJson)!.Count))
            return ServiceResult<QuizStateDto>.BadRequest("Invalid option");
        if (a.FinishedAt is null) a.LeftAt = null; // answering means they are back in the quiz
        QuizEngine.Answer(a, quiz.Questions.OrderBy(q => q.Order).ToList(), dto.QuestionId, dto.SelectedIndex, DateTime.UtcNow);
        await quizzes.SaveChangesAsync();
        return ServiceResult<QuizStateDto>.Ok(await State(a, quiz, DateTime.UtcNow));
    }

    /// Counts one full-screen/tab exit (anti-cheat counter shown to the admin).
    public async Task<ServiceResult<ExitResultDto>> Exit(int quizId, int userId)
    {
        var (quiz, reg) = await Context(quizId, userId);
        if (quiz is null || reg is null) return ServiceResult<ExitResultDto>.NotFound();
        var recorded = await quizzes.IncrementExitCountAsync(quiz.Id, userId);
        return ServiceResult<ExitResultDto>.Ok(new ExitResultDto(recorded));
    }

    /// Records that the participant left the quiz before finishing: the attempt is marked Exited with the
    /// time they left and is no longer treated as a submission.
    public async Task<ServiceResult<ExitResultDto>> Leave(int quizId, int userId)
    {
        var (quiz, reg) = await Context(quizId, userId);
        if (quiz is null || reg is null) return ServiceResult<ExitResultDto>.NotFound();
        var a = await quizzes.FindAttemptAsync(quiz.Id, userId);
        if (a is null || a.FinishedAt is not null) return ServiceResult<ExitResultDto>.Ok(new ExitResultDto(false));
        if (a.LeftAt is null)
        {
            a.LeftAt = DateTime.UtcNow;
            await quizzes.SaveChangesAsync();
        }
        return ServiceResult<ExitResultDto>.Ok(new ExitResultDto(true));
    }

    public static QuizStateDto ExitedState(QuizAttempt a, Quiz quiz) => new()
    {
        Finished = false, Exited = true, LeftAt = a.LeftAt, Total = quiz.Questions.Count, ExitCount = a.ExitCount,
    };

    public async Task<QuizStateDto> State(QuizAttempt a, Quiz quiz, DateTime now)
    {
        var qs = quiz.Questions.OrderBy(q => q.Order).ToList();
        if (a.FinishedAt is not null || a.CurrentIndex >= qs.Count)
        {
            var unanswered = a.Answers.Count(x => x.SelectedIndex is null) + Math.Max(0, qs.Count - a.Answers.Count);
            var correct = a.Score;
            var secs = QuizScoring.DurationSeconds(a);
            var max = QuizScoring.MaxSeconds(qs);
            var rank = quiz.ResultsPublished ? await RankInfo(quiz, a) : null;
            return new QuizStateDto
            {
                Finished = true, Score = correct, Total = qs.Count, Correct = correct, Unanswered = unanswered,
                Wrong = qs.Count - correct - unanswered,
                Percent = QuizScoring.Percent(correct, qs.Count, secs, max), SecondsTaken = secs, MaxSeconds = max,
                Rank = rank?.Rank, Participants = rank?.Participants,
                ExitCount = a.ExitCount,
            };
        }
        var q = qs[a.CurrentIndex];
        var left = Math.Max(0, (int)Math.Ceiling((a.QuestionStartedAt.AddSeconds(q.Seconds) - now).TotalSeconds));
        return new QuizStateDto
        {
            Finished = false, Index = a.CurrentIndex, Total = qs.Count, SecondsLeft = left, ExitCount = a.ExitCount,
            Question = new CurrentQuestionDto(q.Id, q.Text, JsonSerializer.Deserialize<List<string>>(q.OptionsJson), q.Seconds, q.ImageUrl),
        };
    }
}
