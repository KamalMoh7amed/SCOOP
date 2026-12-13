using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;

namespace Scope.Tests;

public static class Util
{
    public static async Task<HttpClient> Signup(Factory f, string email, string name = "Tester", string password = "Password123")
    {
        var c = f.CreateClient();
        var r = await c.PostAsJsonAsync("/api/auth/signup", new { name, email, password });
        r.EnsureSuccessStatusCode();
        var t = (await r.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("token").GetString();
        c.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", t);
        return c;
    }

    public static MultipartFormDataContent Empty() => new() { { new StringContent("x"), "x" } };

    public static async Task<int> NewQuiz(HttpClient admin, int eventId, bool open, string title = "Q", int n = 2)
    {
        var qs = Enumerable.Range(0, n).Select(i => new { text = "q" + i, options = new[] { "a", "b" }, correctIndex = i % 2, seconds = 30 }).ToArray();
        var r = await admin.PostAsJsonAsync($"/api/events/{eventId}/quizzes", new { title, questions = qs });
        r.EnsureSuccessStatusCode();
        var id = (await r.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("id").GetInt32();
        if (open) (await admin.PostAsJsonAsync($"/api/quizzes/{id}/open", new { open = true })).EnsureSuccessStatusCode();
        return id;
    }
}
