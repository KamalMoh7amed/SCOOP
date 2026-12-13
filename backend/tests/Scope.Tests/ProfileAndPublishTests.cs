using System.Net;
using System.Net.Http.Json;
using System.Text.Json;

namespace Scope.Tests;

public class ProfileAndPublishTests(Factory f) : IClassFixture<Factory>
{
    static async Task<JsonElement> J(HttpResponseMessage r) => await r.Content.ReadFromJsonAsync<JsonElement>();

    [Fact]
    public async Task Profile_Get_Update_Validate_ChangePassword()
    {
        var user = await Util.Signup(f, "prof@x.com", "Prof User");
        var p = await J(await user.GetAsync("/api/me"));
        Assert.Equal("Prof User", p.GetProperty("name").GetString());
        Assert.Equal("prof@x.com", p.GetProperty("email").GetString());

        Assert.Equal(HttpStatusCode.BadRequest, (await user.PutAsJsonAsync("/api/me", new { name = "", email = "bad" })).StatusCode);

        var other = await Util.Signup(f, "other@x.com", "Other");
        Assert.Equal(HttpStatusCode.Conflict, (await user.PutAsJsonAsync("/api/me", new { name = "Prof", email = "other@x.com" })).StatusCode);

        var upd = await J(await user.PutAsJsonAsync("/api/me", new { name = "Kamal", email = "prof2@x.com" }));
        Assert.Equal("Kamal", upd.GetProperty("name").GetString());
        p = await J(await user.GetAsync("/api/me"));
        Assert.Equal("prof2@x.com", p.GetProperty("email").GetString());

        Assert.Equal(HttpStatusCode.BadRequest, (await user.PostAsJsonAsync("/api/me/password", new { currentPassword = "wrong", newPassword = "NewPass456" })).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await user.PostAsJsonAsync("/api/me/password", new { currentPassword = "Password123", newPassword = "weak" })).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await user.PostAsJsonAsync("/api/me/password", new { currentPassword = "Password123", newPassword = "NewPass456" })).StatusCode);
        var c = f.CreateClient();
        Assert.Equal(HttpStatusCode.Unauthorized, (await c.PostAsJsonAsync("/api/auth/login", new { email = "prof2@x.com", password = "Password123" })).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await c.PostAsJsonAsync("/api/auth/login", new { email = "prof2@x.com", password = "NewPass456" })).StatusCode);
    }

    [Fact]
    public async Task QuizScore_HiddenUntilPublished()
    {
        var c = f.CreateClient();
        var r = await c.PostAsJsonAsync("/api/auth/login", new { email = "admin@test.com", password = "AdminPass123" });
        var admin = f.CreateClient();
        admin.DefaultRequestHeaders.Authorization = new("Bearer", (await J(r)).GetProperty("token").GetString());
        var ev = await J(await admin.PostAsJsonAsync("/api/events", new
        {
            name = "Pub", description = "d", logoUrl = (string?)null, isOpen = true,
            fields = Array.Empty<object>(), packages = Array.Empty<object>(),
        }));
        var eventId = ev.GetProperty("id").GetInt32();
        var quizId = await Util.NewQuiz(admin, eventId, open: true);

        var user = await Util.Signup(f, "taker@x.com", "Taker");
        Assert.Equal(HttpStatusCode.OK, (await user.PostAsync($"/api/events/{eventId}/register",
            new MultipartFormDataContent { { new StringContent("Taker"), "name" }, { new StringContent("taker@x.com"), "email" } })).StatusCode);
        var regs = await J(await admin.GetAsync($"/api/events/{eventId}/registrations"));
        Assert.Equal(HttpStatusCode.OK, (await admin.PostAsync($"/api/registrations/{regs[0].GetProperty("id").GetInt32()}/accept", null)).StatusCode);
        var st = await J(await user.PostAsync($"/api/quizzes/{quizId}/start", null));
        var q1 = st.GetProperty("question").GetProperty("id").GetInt32();
        st = await J(await user.PostAsJsonAsync($"/api/quizzes/{quizId}/answer", new { questionId = q1, selectedIndex = 0 }));
        var q2 = st.GetProperty("question").GetProperty("id").GetInt32();
        st = await J(await user.PostAsJsonAsync($"/api/quizzes/{quizId}/answer", new { questionId = q2, selectedIndex = 0 }));
        Assert.True(st.GetProperty("finished").GetBoolean());

        // before publish: quiz visible (attempt exists) but no score
        var me = await J(await user.GetAsync("/api/me/events"));
        var quiz = me[0].GetProperty("quizzes")[0];
        Assert.Equal("Finished", quiz.GetProperty("state").GetString());
        Assert.Equal(JsonValueKind.Null, quiz.GetProperty("percent").ValueKind);

        // admin publishes -> score visible
        Assert.Equal(HttpStatusCode.OK, (await admin.PostAsJsonAsync($"/api/quizzes/{quizId}/publish", new { publish = true })).StatusCode);
        me = await J(await user.GetAsync("/api/me/events"));
        quiz = me[0].GetProperty("quizzes")[0];
        // 1 of 2 correct = 50% before the speed bonus; finishing fast lifts it, never above 100.
        Assert.InRange(quiz.GetProperty("percent").GetDouble(), 50.1, 100);
        Assert.Equal(1, quiz.GetProperty("score").GetInt32());

        // unpublish hides it again
        Assert.Equal(HttpStatusCode.OK, (await admin.PostAsJsonAsync($"/api/quizzes/{quizId}/publish", new { publish = false })).StatusCode);
        me = await J(await user.GetAsync("/api/me/events"));
        Assert.Equal(JsonValueKind.Null, me[0].GetProperty("quizzes")[0].GetProperty("percent").ValueKind);

        // non-admin cannot publish
        Assert.Equal(HttpStatusCode.Forbidden, (await user.PostAsJsonAsync($"/api/quizzes/{quizId}/publish", new { publish = true })).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await admin.PostAsJsonAsync("/api/quizzes/9999/publish", new { publish = true })).StatusCode);
    }
}
