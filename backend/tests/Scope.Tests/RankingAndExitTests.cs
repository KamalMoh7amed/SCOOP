using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Scope.Domain.Entities;
using Scope.Domain.Services;

namespace Scope.Tests;

/// <summary>The scoring rule on its own: fast finishers rank above slow ones, one more correct answer always wins.</summary>
public class QuizScoringTests
{
    [Fact]
    public void Perfect_instant_run_is_exactly_100()
    {
        Assert.Equal(100, QuizScoring.Percent(10, 10, 0, 300));
    }

    [Fact]
    public void Same_answers_faster_finisher_scores_higher()
    {
        var fast = QuizScoring.Percent(9, 10, 120, 300);
        var slow = QuizScoring.Percent(9, 10, 150, 300);
        Assert.True(fast > slow, $"{fast} should beat {slow}");
        Assert.True(slow > 85, "speed only trims, it never dominates");
    }

    [Fact]
    public void One_more_correct_answer_beats_any_speed_bonus()
    {
        var slowPerfect = QuizScoring.Percent(10, 10, 300, 300);   // full marks, all the time used
        var instantNine = QuizScoring.Percent(9, 10, 0, 300);      // one short, instant
        Assert.True(slowPerfect > instantNine, $"{slowPerfect} should beat {instantNine}");
    }

    [Fact]
    public void Never_above_100_and_never_below_zero()
    {
        Assert.True(QuizScoring.Percent(10, 10, 0, 300) <= 100);
        Assert.True(QuizScoring.Percent(0, 10, 300, 300) >= 0);
        Assert.Equal(0, QuizScoring.Percent(0, 0, 10, 10));
    }

    [Fact]
    public void Duration_comes_from_the_stored_times()
    {
        var a = new QuizAttempt { StartedAt = new DateTime(2026, 1, 1, 10, 0, 0, DateTimeKind.Utc) };
        Assert.Null(QuizScoring.DurationSeconds(a));
        a.FinishedAt = a.StartedAt.AddSeconds(95);
        Assert.Equal(95, QuizScoring.DurationSeconds(a));
    }
}

/// <summary>Leaving mid-quiz is recorded with the time and excluded from the ranking.</summary>
public class RankingAndExitTests(Factory f) : IClassFixture<Factory>
{
    static async Task<JsonElement> J(HttpResponseMessage r) => await r.Content.ReadFromJsonAsync<JsonElement>();

    async Task<HttpClient> Admin()
    {
        var c = f.CreateClient();
        var r = await c.PostAsJsonAsync("/api/auth/login", new { email = "admin@test.com", password = "AdminPass123" });
        c.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", (await J(r)).GetProperty("token").GetString());
        return c;
    }

    async Task<int> Event(HttpClient admin, string name) =>
        (await J(await admin.PostAsJsonAsync("/api/events", new { name, isOpen = true }))).GetProperty("id").GetInt32();

    async Task<(HttpClient client, int registrationId)> AcceptedUser(HttpClient admin, int eventId, string email)
    {
        var user = await Util.Signup(f, email, email.Split('@')[0]);
        await user.PostAsync($"/api/events/{eventId}/register", Util.Empty());
        var rows = await J(await admin.GetAsync($"/api/events/{eventId}/registrations"));
        var id = rows.EnumerateArray().First(x => x.GetProperty("email").GetString() == email).GetProperty("id").GetInt32();
        await admin.PostAsync($"/api/registrations/{id}/accept", null);
        return (user, id);
    }

    [Fact]
    public async Task Leaving_mid_quiz_is_recorded_and_not_ranked()
    {
        var admin = await Admin();
        var ev = await Event(admin, "Exit test");
        var quiz = await Util.NewQuiz(admin, ev, open: true, n: 2);
        var (taker, _) = await AcceptedUser(admin, ev, "leaver@exit.com");
        var (_, _) = await AcceptedUser(admin, ev, "stay@exit.com");

        // one attendee starts and leaves without finishing
        var st = await J(await taker.PostAsync($"/api/quizzes/{quiz}/start", null));
        Assert.False(st.GetProperty("finished").GetBoolean());
        Assert.Equal(HttpStatusCode.OK, (await taker.PostAsync($"/api/quizzes/{quiz}/leave", null)).StatusCode);

        // state now reports the exit instead of a question, and stays that way
        st = await J(await taker.GetAsync($"/api/quizzes/{quiz}/state"));
        Assert.True(st.GetProperty("exited").GetBoolean());
        Assert.NotEqual(JsonValueKind.Null, st.GetProperty("leftAt").ValueKind);

        var results = await J(await admin.GetAsync($"/api/quizzes/{quiz}/results"));
        var row = results.GetProperty("rows").EnumerateArray().First(x => x.GetProperty("email").GetString() == "leaver@exit.com");
        Assert.Equal("Exited", row.GetProperty("state").GetString());
        Assert.Equal(JsonValueKind.Null, row.GetProperty("rank").ValueKind);
        Assert.Equal(JsonValueKind.Null, row.GetProperty("percent").ValueKind);
        Assert.NotEqual(JsonValueKind.Null, row.GetProperty("leftAt").ValueKind);

        // coming back resumes the same attempt (it is no longer marked as left)
        st = await J(await taker.PostAsync($"/api/quizzes/{quiz}/start", null));
        Assert.False(st.GetProperty("finished").GetBoolean());
        Assert.True(st.GetProperty("question").GetProperty("id").GetInt32() > 0);
    }

    [Fact]
    public async Task Closing_the_quiz_records_everyone_still_inside_as_left()
    {
        var admin = await Admin();
        var ev = await Event(admin, "Close test");
        var quiz = await Util.NewQuiz(admin, ev, open: true, n: 2);
        var (taker, _) = await AcceptedUser(admin, ev, "inside@close.com");

        await taker.PostAsync($"/api/quizzes/{quiz}/start", null);
        await admin.PostAsJsonAsync($"/api/quizzes/{quiz}/open", new { open = false });

        var results = await J(await admin.GetAsync($"/api/quizzes/{quiz}/results"));
        var row = results.GetProperty("rows")[0];
        Assert.Equal("Exited", row.GetProperty("state").GetString());
        Assert.NotEqual(JsonValueKind.Null, row.GetProperty("leftAt").ValueKind);
    }

    [Fact]
    public async Task Results_are_ranked_best_first_with_rank_numbers()
    {
        var admin = await Admin();
        var ev = await Event(admin, "Rank test");
        var quiz = await Util.NewQuiz(admin, ev, open: true, n: 2);
        var (a, _) = await AcceptedUser(admin, ev, "rank-a@x.com");
        var (b, _) = await AcceptedUser(admin, ev, "rank-b@x.com");

        async Task Take(HttpClient c, bool secondCorrect)
        {
            var st = await J(await c.PostAsync($"/api/quizzes/{quiz}/start", null));
            var q1 = st.GetProperty("question").GetProperty("id").GetInt32();
            st = await J(await c.PostAsJsonAsync($"/api/quizzes/{quiz}/answer", new { questionId = q1, selectedIndex = 0 }));
            var q2 = st.GetProperty("question").GetProperty("id").GetInt32();
            await c.PostAsJsonAsync($"/api/quizzes/{quiz}/answer", new { questionId = q2, selectedIndex = secondCorrect ? 1 : 0 });
        }

        await Take(a, true);
        await Take(b, false);

        var results = await J(await admin.GetAsync($"/api/quizzes/{quiz}/results"));
        var rows = results.GetProperty("rows").EnumerateArray().ToList();
        Assert.Equal(2, results.GetProperty("finishedCount").GetInt32());
        Assert.Equal(1, rows[0].GetProperty("rank").GetInt32());
        Assert.Equal(2, rows[1].GetProperty("rank").GetInt32());
        Assert.True(rows[0].GetProperty("percent").GetDouble() > rows[1].GetProperty("percent").GetDouble());

        var csv = await (await admin.GetAsync($"/api/quizzes/{quiz}/results.csv")).Content.ReadAsStringAsync();
        Assert.Contains("Rank", csv);
        Assert.Contains("Time (s)", csv);
    }
}
