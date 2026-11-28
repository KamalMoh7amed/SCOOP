using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.AspNetCore.Hosting;
using Scope.Infrastructure.Email;

namespace Scope.Tests;

public class Factory : WebApplicationFactory<Program>
{
    readonly string _db = Path.Combine(Path.GetTempPath(), $"scope-test-{Guid.NewGuid():N}.db");
    protected override void ConfigureWebHost(Microsoft.AspNetCore.Hosting.IWebHostBuilder b)
    {
        b.UseSetting("ConnectionStrings:Default", $"Data Source={_db}");
        b.UseSetting("Jwt:Key", "integration-tests-signing-key-0123456789abcdef");
        b.UseEnvironment("Testing"); b.UseSetting("Admin:Email", "admin@test.com");
        b.UseSetting("Admin:Password", "AdminPass123");
    }
}

public class ApiFlowTests(Factory f) : IClassFixture<Factory>
{
    static async Task<JsonElement> J(HttpResponseMessage r) => await r.Content.ReadFromJsonAsync<JsonElement>();

    async Task<HttpClient> AdminClient()
    {
        var c = f.CreateClient();
        var r = await c.PostAsJsonAsync("/api/auth/login", new { email = "admin@test.com", password = "AdminPass123" });
        r.EnsureSuccessStatusCode();
        c.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", (await J(r)).GetProperty("token").GetString());
        return c;
    }

    static MultipartFormDataContent Form(string name, string email, int? pkg = null)
    {
        var m = new MultipartFormDataContent { { new StringContent(name), "name" }, { new StringContent(email), "email" } };
        if (pkg is not null) m.Add(new StringContent(pkg.ToString()!), "packageId");
        return m;
    }

    [Fact]
    public async Task AdminEndpointsRequireAuth()
    {
        var c = f.CreateClient();
        Assert.Equal(HttpStatusCode.Unauthorized, (await c.GetAsync("/api/events/admin")).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await c.PostAsync("/api/registrations/1/accept", null)).StatusCode);
    }

    [Fact]
    public async Task FullFlow_Register_Accept_SetPassword_Quiz()
    {
        var admin = await AdminClient();
        var ev = await J(await admin.PostAsJsonAsync("/api/events", new
        {
            name = "SCOPE", description = "d", logoUrl = (string?)null, isOpen = true,
            acceptanceSubject = "Welcome", acceptanceBody = "You're in",
            fields = new[] { new { key = "uni", label = "University", type = "text", options = (string?)null, required = true, order = 1 } },
            packages = new[] { new { name = "Basic", description = (string?)null, price = 100m } },
        }));
        var eventId = ev.GetProperty("id").GetInt32();
        var pub = await J(await f.CreateClient().GetAsync($"/api/events/{eventId}"));
        var pkgId = pub.GetProperty("packages")[0].GetProperty("id").GetInt32();

        // missing required field
        var anon = f.CreateClient();
        Assert.Equal(HttpStatusCode.BadRequest, (await anon.PostAsync($"/api/events/{eventId}/register", Form("A", "a@x.com", pkgId))).StatusCode);
        var good = Form("Ali", "ali@x.com", pkgId); good.Add(new StringContent("Zagazig"), "uni");
        Assert.Equal(HttpStatusCode.OK, (await anon.PostAsync($"/api/events/{eventId}/register", good)).StatusCode);
        var dup = Form("Ali", "ali@x.com", pkgId); dup.Add(new StringContent("Zagazig"), "uni");
        Assert.Equal(HttpStatusCode.Conflict, (await anon.PostAsync($"/api/events/{eventId}/register", dup)).StatusCode);

        var regs = await J(await admin.GetAsync($"/api/events/{eventId}/registrations"));
        var regId = regs[0].GetProperty("id").GetInt32();
        Assert.Equal(HttpStatusCode.OK, (await admin.PostAsync($"/api/registrations/{regId}/accept", null)).StatusCode);

        var mail = LogEmailSender.Outbox.Last(m => m.To == "ali@x.com");
        var token = System.Text.RegularExpressions.Regex.Match(mail.Body, "token=([0-9A-F]+)").Groups[1].Value;
        Assert.NotEmpty(token);

        var sp = await anon.PostAsJsonAsync("/api/auth/set-password", new { token, password = "Password123" });
        Assert.Equal(HttpStatusCode.OK, sp.StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await anon.PostAsJsonAsync("/api/auth/set-password", new { token, password = "Password123" })).StatusCode);

        // quiz
        var qz = await admin.PutAsJsonAsync($"/api/events/{eventId}/quiz", new
        {
            title = "Q", questions = new[]
            {
                new { text = "1+1?", options = new[] { "1", "2" }, correctIndex = 1, seconds = 30 },
                new { text = "2+2?", options = new[] { "4", "5" }, correctIndex = 0, seconds = 30 },
            }
        });
        Assert.Equal(HttpStatusCode.OK, qz.StatusCode);

        var user = f.CreateClient();
        var login = await J(await user.PostAsJsonAsync("/api/auth/login", new { email = "ali@x.com", password = "Password123" }));
        user.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", login.GetProperty("token").GetString());
        var st = await J(await user.PostAsync($"/api/events/{eventId}/quiz/start", null));
        Assert.False(st.GetProperty("finished").GetBoolean());
        Assert.False(st.GetProperty("question").TryGetProperty("correctIndex", out _)); // answer never leaked
        await user.PostAsync($"/api/events/{eventId}/quiz/exit", null);
        await user.PostAsync($"/api/events/{eventId}/quiz/exit", null);
        var q1 = st.GetProperty("question").GetProperty("id").GetInt32();
        st = await J(await user.PostAsJsonAsync($"/api/events/{eventId}/quiz/answer", new { questionId = q1, selectedIndex = 1 }));
        var q2 = st.GetProperty("question").GetProperty("id").GetInt32();
        st = await J(await user.PostAsJsonAsync($"/api/events/{eventId}/quiz/answer", new { questionId = q2, selectedIndex = 1 }));
        Assert.True(st.GetProperty("finished").GetBoolean());
        Assert.Equal(1, st.GetProperty("score").GetInt32());

        regs = await J(await admin.GetAsync($"/api/events/{eventId}/registrations"));
        Assert.Equal(2, regs[0].GetProperty("quiz").GetProperty("exitCount").GetInt32());
        // quiz can't be edited after attempts
        Assert.Equal(HttpStatusCode.Conflict, (await admin.PutAsJsonAsync($"/api/events/{eventId}/quiz", new { title = "Q", questions = Array.Empty<object>() })).StatusCode);
    }

    [Fact]
    public async Task AcceptByRule_FirstN()
    {
        var admin = await AdminClient();
        var ev = await J(await admin.PostAsJsonAsync("/api/events", new { name = "E2", isOpen = true, fields = Array.Empty<object>(), packages = Array.Empty<object>() }));
        var id = ev.GetProperty("id").GetInt32();
        var anon = f.CreateClient();
        for (var i = 0; i < 3; i++) await anon.PostAsync($"/api/events/{id}/register", Form($"U{i}", $"u{i}@r.com"));
        var r = await J(await admin.PostAsJsonAsync($"/api/events/{id}/accept-by-rule", new { mode = "first_n", n = 2 }));
        Assert.Equal(2, r.GetProperty("accepted").GetInt32());
        var pending = await J(await admin.GetAsync($"/api/events/{id}/registrations?status=Pending"));
        Assert.Equal(1, pending.GetArrayLength());
    }
}
