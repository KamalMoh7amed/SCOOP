using System.Net;
using System.Net.Http.Json;
using System.Text.Json;

namespace Scope.Tests;

public class QuizImageAndTimeoutTests(Factory f) : IClassFixture<Factory>
{
    static async Task<JsonElement> J(HttpResponseMessage r) => await r.Content.ReadFromJsonAsync<JsonElement>();

    async Task<System.Net.Http.Headers.AuthenticationHeaderValue> AdminToken()
    {
        var c = f.CreateClient();
        var r = await c.PostAsJsonAsync("/api/auth/login", new { email = "admin@test.com", password = "AdminPass123" });
        return new("Bearer", (await J(r)).GetProperty("token").GetString());
    }

    [Fact]
    public async Task NullAnswer_CountsWrong_AndAdvances()
    {
        var admin = f.CreateClient(); admin.DefaultRequestHeaders.Authorization = await AdminToken();
        var ev = await J(await admin.PostAsJsonAsync("/api/events", new { name = "T", description = "d", logoUrl = (string?)null, isOpen = true, fields = Array.Empty<object>(), packages = Array.Empty<object>() }));
        var eventId = ev.GetProperty("id").GetInt32();
        var quizId = await Util.NewQuiz(admin, eventId, open: true);
        var user = await Util.Signup(f, "timeout@x.com", "Tim");
        (await user.PostAsync($"/api/events/{eventId}/register", new MultipartFormDataContent { { new StringContent("Tim"), "name" }, { new StringContent("timeout@x.com"), "email" } })).EnsureSuccessStatusCode();
        var regs = await J(await admin.GetAsync($"/api/events/{eventId}/registrations"));
        (await admin.PostAsync($"/api/registrations/{regs[0].GetProperty("id").GetInt32()}/accept", null)).EnsureSuccessStatusCode();

        var st = await J(await user.PostAsync($"/api/quizzes/{quizId}/start", null));
        var q1 = st.GetProperty("question").GetProperty("id").GetInt32();
        // unanswered timeout: null selectedIndex is accepted, counted wrong, moves to next question
        st = await J(await user.PostAsJsonAsync($"/api/quizzes/{quizId}/answer", new { questionId = q1, selectedIndex = (int?)null }));
        Assert.False(st.GetProperty("finished").GetBoolean());
        Assert.Equal(1, st.GetProperty("index").GetInt32());
        var res = await J(await admin.GetAsync($"/api/quizzes/{quizId}/results"));
        Assert.Equal(0, res.GetProperty("rows")[0].GetProperty("score").GetInt32());
    }

    [Fact]
    public async Task QuestionImage_Upload_ShowsToTaker_AndValidates()
    {
        var admin = f.CreateClient(); admin.DefaultRequestHeaders.Authorization = await AdminToken();
        var ev = await J(await admin.PostAsJsonAsync("/api/events", new { name = "I", description = "d", logoUrl = (string?)null, isOpen = true, fields = Array.Empty<object>(), packages = Array.Empty<object>() }));
        var eventId = ev.GetProperty("id").GetInt32();
        var quizId = await Util.NewQuiz(admin, eventId, open: false);
        var quiz = (await J(await admin.GetAsync($"/api/events/{eventId}/quizzes")))[0];
        var questionId = quiz.GetProperty("questions")[0].GetProperty("id").GetInt32();
        Assert.Equal(JsonValueKind.Null, quiz.GetProperty("questions")[0].GetProperty("imageUrl").ValueKind);

        // fake extension rejected
        var bad = new MultipartFormDataContent { { new ByteArrayContent(new byte[10]), "file", "x.gif" } };
        Assert.Equal(HttpStatusCode.BadRequest, (await admin.PostAsync($"/api/questions/{questionId}/image", bad)).StatusCode);

        // png accepted and returned on the admin DTO
        var png = new byte[] { 0x89, 0x50, 0x4E, 0x47, 1, 2, 3, 4 };
        var ok = new MultipartFormDataContent { { new ByteArrayContent(png), "file", "pic.png" } };
        var up = await J(await admin.PostAsync($"/api/questions/{questionId}/image", ok));
        var url = up.GetProperty("imageUrl").GetString()!;
        Assert.StartsWith("/uploads/q/", url);
        quiz = (await J(await admin.GetAsync($"/api/events/{eventId}/quizzes")))[0];
        Assert.Equal(url, quiz.GetProperty("questions")[0].GetProperty("imageUrl").GetString());
        // file is served publicly with caching
        var pub = await f.CreateClient().GetAsync(url);
        Assert.Equal(HttpStatusCode.OK, pub.StatusCode);
        Assert.Contains("max-age", pub.Headers.GetValues("Cache-Control").First());

        // imageUrl round-trips through quiz update; external URLs are stripped
        var qs = new[] { new { text = "q1", options = new[] { "a", "b" }, correctIndex = 0, seconds = 30, imageUrl = url },
                         new { text = "q2", options = new[] { "a", "b" }, correctIndex = 1, seconds = 30, imageUrl = "javascript:evil" } };
        (await admin.PutAsJsonAsync($"/api/quizzes/{quizId}", new { title = "Q", questions = qs })).EnsureSuccessStatusCode();
        quiz = (await J(await admin.GetAsync($"/api/events/{eventId}/quizzes")))[0];
        Assert.Equal(url, quiz.GetProperty("questions")[0].GetProperty("imageUrl").GetString());
        Assert.Equal(JsonValueKind.Null, quiz.GetProperty("questions")[1].GetProperty("imageUrl").ValueKind);

        // taker sees the image on the current question
        await admin.PostAsJsonAsync($"/api/quizzes/{quizId}/open", new { open = true });
        var user = await Util.Signup(f, "img@x.com", "Img");
        (await user.PostAsync($"/api/events/{eventId}/register", new MultipartFormDataContent { { new StringContent("Img"), "name" }, { new StringContent("img@x.com"), "email" } })).EnsureSuccessStatusCode();
        var regs = await J(await admin.GetAsync($"/api/events/{eventId}/registrations"));
        (await admin.PostAsync($"/api/registrations/{regs[0].GetProperty("id").GetInt32()}/accept", null)).EnsureSuccessStatusCode();
        var st = await J(await user.PostAsync($"/api/quizzes/{quizId}/start", null));
        Assert.Equal(url, st.GetProperty("question").GetProperty("imageUrl").GetString());

    }
}
