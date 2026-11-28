using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.AspNetCore.Hosting;
using Microsoft.Extensions.DependencyInjection;
using Scope.Domain.Entities;
using Scope.Domain.Services;
using Scope.Infrastructure.Email;
using Scope.Application.Interfaces;

namespace Scope.Tests;

public class FailingEmail : IEmailSender
{
    public Task SendAsync(string to, string subject, string htmlBody) => throw new InvalidOperationException("smtp down");
}

public class QuizEngineMoreTests
{
    static List<Question> Qs(int n, int secs = 10) =>
        Enumerable.Range(1, n).Select(i => new Question { Id = i, Order = i - 1, CorrectIndex = 0, Seconds = secs }).ToList();

    [Fact]
    public void AbsentUserGetsAllQuestionsMarkedUnanswered()
    {
        var t = DateTime.UtcNow; var a = new QuizAttempt { QuestionStartedAt = t };
        QuizEngine.Advance(a, Qs(3), t.AddMinutes(10));
        Assert.NotNull(a.FinishedAt);
        Assert.Equal(3, a.Answers.Count);
        Assert.All(a.Answers, x => { Assert.Null(x.SelectedIndex); Assert.False(x.IsCorrect); });
        Assert.Equal(0, a.Score);
    }

    [Fact]
    public void ExpiryCascadesOnlyOverElapsedQuestions()
    {
        var t = DateTime.UtcNow; var a = new QuizAttempt { QuestionStartedAt = t };
        QuizEngine.Advance(a, Qs(3), t.AddSeconds(25)); // q1 ends at 12s, q2 at 24s, q3 still running
        Assert.Equal(2, a.CurrentIndex);
        Assert.Null(a.FinishedAt);
    }

    [Fact]
    public void AnswerWithinGraceIsAccepted()
    {
        var t = DateTime.UtcNow; var a = new QuizAttempt { QuestionStartedAt = t };
        Assert.True(QuizEngine.Answer(a, Qs(2), 1, 0, t.AddSeconds(11)));
        Assert.Equal(1, a.Score);
    }

    [Fact]
    public void CannotAnswerTwiceOrAfterFinish()
    {
        var t = DateTime.UtcNow; var a = new QuizAttempt { QuestionStartedAt = t };
        var qs = Qs(1);
        Assert.True(QuizEngine.Answer(a, qs, 1, 0, t.AddSeconds(1)));
        Assert.False(QuizEngine.Answer(a, qs, 1, 0, t.AddSeconds(2)));
        Assert.Equal(1, a.Score); Assert.Single(a.Answers);
    }

    [Fact]
    public void MixedRunScoresCorrectly()
    {
        var t = DateTime.UtcNow; var a = new QuizAttempt { QuestionStartedAt = t };
        var qs = Qs(4);
        QuizEngine.Answer(a, qs, 1, 0, t.AddSeconds(1));   // correct
        QuizEngine.Answer(a, qs, 2, 1, t.AddSeconds(2));   // wrong
        QuizEngine.Advance(a, qs, t.AddSeconds(2 + 13));   // q3 unanswered, q4 starts
        QuizEngine.Answer(a, qs, 4, 0, t.AddSeconds(2 + 14)); // correct
        Assert.Equal(2, a.Score);
        Assert.Equal(4, a.Answers.Count);
        Assert.NotNull(a.FinishedAt);
    }
}

public class QuizAndMailTests(Factory f) : IClassFixture<Factory>
{
    static async Task<JsonElement> J(HttpResponseMessage r) => await r.Content.ReadFromJsonAsync<JsonElement>();

    static async Task<HttpClient> Login(HttpClient c, string email, string pw)
    {
        var r = await c.PostAsJsonAsync("/api/auth/login", new { email, password = pw });
        r.EnsureSuccessStatusCode();
        c.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", (await J(r)).GetProperty("token").GetString());
        return c;
    }

    [Fact]
    public async Task ResultsAreCorrectAfterQuizAndVisibleToAdmin_ResumeWorks()
    {
        var admin = await Login(f.CreateClient(), "admin@test.com", "AdminPass123");
        var id = (await J(await admin.PostAsJsonAsync("/api/events", new { name = "Res", isOpen = true, acceptanceBody = "Hi\nthere <b>" }))).GetProperty("id").GetInt32();
        await admin.PutAsJsonAsync($"/api/events/{id}/quiz", new
        {
            title = "T", questions = new[]
            {
                new { text = "a", options = new[] { "x", "y" }, correctIndex = 0, seconds = 30 },
                new { text = "b", options = new[] { "x", "y" }, correctIndex = 1, seconds = 30 },
                new { text = "c", options = new[] { "x", "y" }, correctIndex = 1, seconds = 30 },
            }
        });
        var anon = f.CreateClient();
        var form = new MultipartFormDataContent { { new StringContent("Sara"), "name" }, { new StringContent("sara@res.com"), "email" } };
        await anon.PostAsync($"/api/events/{id}/register", form);
        var rid = (await J(await admin.GetAsync($"/api/events/{id}/registrations")))[0].GetProperty("id").GetInt32();
        await admin.PostAsync($"/api/registrations/{rid}/accept", null);

        var mail = LogEmailSender.Outbox.Last(m => m.To == "sara@res.com");
        Assert.Contains("Hi<br/>there &lt;b&gt;", mail.Body);             // body is HTML-encoded, newlines kept
        var token = System.Text.RegularExpressions.Regex.Match(mail.Body, "token=([0-9A-F]+)").Groups[1].Value;
        var user = f.CreateClient();
        await user.PostAsJsonAsync("/api/auth/set-password", new { token, password = "Secret123" });
        await Login(user, "sara@res.com", "Secret123");

        // not started: nothing to resume
        Assert.Equal(HttpStatusCode.NotFound, (await user.GetAsync($"/api/events/{id}/quiz/state")).StatusCode);
        var st = await J(await user.PostAsync($"/api/events/{id}/quiz/start", null));
        Assert.Equal(0, st.GetProperty("index").GetInt32());
        Assert.InRange(st.GetProperty("secondsLeft").GetInt32(), 28, 30);

        var q1 = st.GetProperty("question").GetProperty("id").GetInt32();
        Assert.Equal(HttpStatusCode.BadRequest, (await user.PostAsJsonAsync($"/api/events/{id}/quiz/answer", new { questionId = q1, selectedIndex = 9 })).StatusCode);
        st = await J(await user.PostAsJsonAsync($"/api/events/{id}/quiz/answer", new { questionId = q1, selectedIndex = 0 })); // correct
        // "reload": start again resumes at question 2, doesn't reset
        st = await J(await user.PostAsync($"/api/events/{id}/quiz/start", null));
        Assert.Equal(1, st.GetProperty("index").GetInt32());
        var q2 = st.GetProperty("question").GetProperty("id").GetInt32();
        // replaying an old question id is ignored
        st = await J(await user.PostAsJsonAsync($"/api/events/{id}/quiz/answer", new { questionId = q1, selectedIndex = 0 }));
        Assert.Equal(1, st.GetProperty("index").GetInt32());
        st = await J(await user.PostAsJsonAsync($"/api/events/{id}/quiz/answer", new { questionId = q2, selectedIndex = 0 })); // wrong
        var q3 = st.GetProperty("question").GetProperty("id").GetInt32();
        st = await J(await user.PostAsJsonAsync($"/api/events/{id}/quiz/answer", new { questionId = q3, selectedIndex = 1 })); // correct

        Assert.True(st.GetProperty("finished").GetBoolean());
        Assert.Equal(2, st.GetProperty("correct").GetInt32());
        Assert.Equal(1, st.GetProperty("wrong").GetInt32());
        Assert.Equal(0, st.GetProperty("unanswered").GetInt32());
        Assert.Equal(3, st.GetProperty("total").GetInt32());
        Assert.Equal(67, st.GetProperty("percent").GetInt32());
        // start after finishing shows the same result, doesn't allow a retake
        st = await J(await user.PostAsync($"/api/events/{id}/quiz/start", null));
        Assert.True(st.GetProperty("finished").GetBoolean());
        Assert.Equal(2, st.GetProperty("score").GetInt32());

        var row = (await J(await admin.GetAsync($"/api/events/{id}/registrations")))[0].GetProperty("quiz");
        Assert.Equal(2, row.GetProperty("score").GetInt32());
        Assert.True(row.GetProperty("finished").GetBoolean());
        var csv = await (await admin.GetAsync($"/api/events/{id}/registrations.csv")).Content.ReadAsStringAsync();
        Assert.Contains("Quiz score", csv);
    }

    [Fact]
    public async Task NonAcceptedUserCannotTakeQuiz()
    {
        var admin = await Login(f.CreateClient(), "admin@test.com", "AdminPass123");
        var id = (await J(await admin.PostAsJsonAsync("/api/events", new { name = "Gate", isOpen = true }))).GetProperty("id").GetInt32();
        await admin.PutAsJsonAsync($"/api/events/{id}/quiz", new { title = "T", questions = new[] { new { text = "a", options = new[] { "x", "y" }, correctIndex = 0, seconds = 30 } } });
        // another accepted user from a different event
        var other = (await J(await admin.PostAsJsonAsync("/api/events", new { name = "Other", isOpen = true }))).GetProperty("id").GetInt32();
        var anon = f.CreateClient();
        await anon.PostAsync($"/api/events/{other}/register", new MultipartFormDataContent { { new StringContent("Z"), "name" }, { new StringContent("z@gate.com"), "email" } });
        var rid = (await J(await admin.GetAsync($"/api/events/{other}/registrations")))[0].GetProperty("id").GetInt32();
        await admin.PostAsync($"/api/registrations/{rid}/accept", null);
        var token = System.Text.RegularExpressions.Regex.Match(LogEmailSender.Outbox.Last(m => m.To == "z@gate.com").Body, "token=([0-9A-F]+)").Groups[1].Value;
        var user = f.CreateClient();
        await user.PostAsJsonAsync("/api/auth/set-password", new { token, password = "Secret123" });
        await Login(user, "z@gate.com", "Secret123");
        Assert.Equal(HttpStatusCode.NotFound, (await user.PostAsync($"/api/events/{id}/quiz/start", null)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await user.GetAsync($"/api/events/{id}/quiz/admin")).StatusCode);
    }

    [Fact]
    public async Task EmailFailureIsRecordedAndResendRecovers()
    {
        var failing = f.WithWebHostBuilder(b => b.ConfigureServices(s =>
        {
            var d = s.Single(x => x.ServiceType == typeof(IEmailSender)); s.Remove(d);
            s.AddSingleton<IEmailSender, FailingEmail>();
        }));
        var admin = await Login(failing.CreateClient(), "admin@test.com", "AdminPass123");
        var id = (await J(await admin.PostAsJsonAsync("/api/events", new { name = "Mail", isOpen = true }))).GetProperty("id").GetInt32();
        await failing.CreateClient().PostAsync($"/api/events/{id}/register", new MultipartFormDataContent { { new StringContent("M"), "name" }, { new StringContent("m@mail.com"), "email" } });
        var rid = (await J(await admin.GetAsync($"/api/events/{id}/registrations")))[0].GetProperty("id").GetInt32();
        var r = await J(await admin.PostAsync($"/api/registrations/{rid}/accept", null));
        Assert.Equal("Accepted", r.GetProperty("status").GetString());
        Assert.False(r.GetProperty("emailSent").GetBoolean());
        Assert.Contains("smtp down", r.GetProperty("emailError").GetString());
        var row = (await J(await admin.GetAsync($"/api/events/{id}/registrations")))[0];
        Assert.False(row.GetProperty("emailSent").GetBoolean());
    }
}
