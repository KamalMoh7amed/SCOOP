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
        var user = await Util.Signup(f, "ali@x.com", "Ali");
        Assert.Equal(HttpStatusCode.Conflict, (await f.CreateClient().PostAsJsonAsync("/api/auth/signup", new { name = "Ali", email = "ali@x.com", password = "Password123" })).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await user.PostAsync($"/api/events/{eventId}/register", Form("A", "a@x.com", pkgId))).StatusCode);
        var good = Form("Ali", "ali@x.com", pkgId); good.Add(new StringContent("Zagazig"), "uni");
        Assert.Equal(HttpStatusCode.OK, (await user.PostAsync($"/api/events/{eventId}/register", good)).StatusCode);
        var dup = Form("Ali", "ali@x.com", pkgId); dup.Add(new StringContent("Zagazig"), "uni");
        Assert.Equal(HttpStatusCode.Conflict, (await user.PostAsync($"/api/events/{eventId}/register", dup)).StatusCode);
        // edit instead of submitting twice
        var edit = Form("Ali", "ali@x.com", pkgId); edit.Add(new StringContent("Cairo"), "uni");
        Assert.Equal(HttpStatusCode.OK, (await user.PutAsync($"/api/events/{eventId}/register", edit)).StatusCode);
        var mine = await J(await user.GetAsync($"/api/events/{eventId}/my-registration"));
        Assert.Equal("Cairo", mine.GetProperty("data").GetProperty("uni").GetString());

        var regs = await J(await admin.GetAsync($"/api/events/{eventId}/registrations"));
        var regId = regs[0].GetProperty("id").GetInt32();
        Assert.Equal("Ali", regs[0].GetProperty("name").GetString());
        Assert.Equal(HttpStatusCode.OK, (await admin.PostAsync($"/api/registrations/{regId}/wait", null)).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await admin.PostAsync($"/api/registrations/{regId}/accept", null)).StatusCode);
        var mail = LogEmailSender.Outbox.Last(m => m.To == "ali@x.com");
        Assert.Contains("/account", mail.Body);

        // admin sends date/place; shows in the attendee account and in the email with a ticket QR
        Assert.Equal(HttpStatusCode.OK, (await admin.PostAsJsonAsync($"/api/registrations/{regId}/info", new { date = "5 Jan 10:00", place = "Hall A", message = "Bring ID" })).StatusCode);
        mail = LogEmailSender.Outbox.Last(m => m.To == "ali@x.com");
        Assert.Contains("Hall A", mail.Body);
        var me = await J(await user.GetAsync("/api/me/events"));
        Assert.Equal("Accepted", me[0].GetProperty("status").GetString());
        Assert.Equal("Hall A", me[0].GetProperty("infoPlace").GetString());
        var code = me[0].GetProperty("ticketCode").GetString();
        var png = await f.CreateClient().GetAsync($"/api/tickets/{code}.png");
        Assert.Equal("image/png", png.Content.Headers.ContentType!.MediaType);

        // quiz: hidden while closed, open on demand, results per quiz
        var quizId = await Util.NewQuiz(admin, eventId, open: false);
        Assert.Equal(HttpStatusCode.NotFound, (await user.PostAsync($"/api/quizzes/{quizId}/start", null)).StatusCode);
        me = await J(await user.GetAsync("/api/me/events"));
        Assert.Equal(0, me[0].GetProperty("quizzes").GetArrayLength());
        await admin.PostAsJsonAsync($"/api/quizzes/{quizId}/open", new { open = true });
        me = await J(await user.GetAsync("/api/me/events"));
        Assert.Equal(1, me[0].GetProperty("quizzes").GetArrayLength());

        var st = await J(await user.PostAsync($"/api/quizzes/{quizId}/start", null));
        Assert.False(st.GetProperty("finished").GetBoolean());
        Assert.False(st.GetProperty("question").TryGetProperty("correctIndex", out _)); // answer never leaked
        await user.PostAsync($"/api/quizzes/{quizId}/exit", null);
        await user.PostAsync($"/api/quizzes/{quizId}/exit", null);
        var q1 = st.GetProperty("question").GetProperty("id").GetInt32();
        st = await J(await user.PostAsJsonAsync($"/api/quizzes/{quizId}/answer", new { questionId = q1, selectedIndex = 0 }));
        var q2 = st.GetProperty("question").GetProperty("id").GetInt32();
        st = await J(await user.PostAsJsonAsync($"/api/quizzes/{quizId}/answer", new { questionId = q2, selectedIndex = 0 }));
        Assert.True(st.GetProperty("finished").GetBoolean());
        Assert.Equal(1, st.GetProperty("score").GetInt32());

        var res = await J(await admin.GetAsync($"/api/quizzes/{quizId}/results"));
        Assert.Equal("Finished", res.GetProperty("rows")[0].GetProperty("state").GetString());
        Assert.Equal(1, res.GetProperty("rows")[0].GetProperty("score").GetInt32());
        var csv = await (await admin.GetAsync($"/api/quizzes/{quizId}/results.csv")).Content.ReadAsStringAsync();
        Assert.Contains("Ali", csv);
        // closing hides it again; a quiz with attempts can't be edited
        await admin.PostAsJsonAsync($"/api/quizzes/{quizId}/open", new { open = false });
        Assert.Equal(HttpStatusCode.Conflict, (await admin.PutAsJsonAsync($"/api/quizzes/{quizId}", new { title = "Q", questions = Array.Empty<object>() })).StatusCode);
        // a second quiz (another section) is independent
        var second = await Util.NewQuiz(admin, eventId, open: true, title: "Section 2");
        var res2 = await J(await admin.GetAsync($"/api/quizzes/{second}/results"));
        Assert.Equal("NotTaken", res2.GetProperty("rows")[0].GetProperty("state").GetString());
    }

    [Fact]
    public async Task SendInfoAll_EmailsEveryAcceptedAttendee()
    {
        var admin = await AdminClient();
        var ev = await J(await admin.PostAsJsonAsync("/api/events", new { name = "E3", isOpen = true, fields = Array.Empty<object>(), packages = Array.Empty<object>() }));
        var id = ev.GetProperty("id").GetInt32();
        for (var i = 0; i < 3; i++) await (await Util.Signup(f, $"s{i}@r.com")).PostAsync($"/api/events/{id}/register", Form($"S{i}", $"s{i}@r.com"));
        // accept only two; the third must not get the info email
        var acc = await J(await admin.PostAsJsonAsync($"/api/events/{id}/accept-by-rule", new { mode = "first_n", n = 2 }));
        Assert.Equal(2, acc.GetProperty("accepted").GetInt32());
        LogEmailSender.Outbox.Clear();
        var bad = await admin.PostAsJsonAsync($"/api/events/{id}/send-info-all", new { date = "", place = "", message = "" });
        Assert.Equal(HttpStatusCode.BadRequest, bad.StatusCode);
        var r = await J(await admin.PostAsJsonAsync($"/api/events/{id}/send-info-all", new { date = "6 Feb 10:00", place = "Main Hall", message = "Bring ID" }));
        Assert.Equal(2, r.GetProperty("total").GetInt32());
        Assert.Equal(2, r.GetProperty("sent").GetInt32());
        Assert.Equal(0, r.GetProperty("failed").GetInt32());
        Assert.Equal(2, LogEmailSender.Outbox.Count(m => m.Body.Contains("Main Hall")));
        Assert.DoesNotContain(LogEmailSender.Outbox, m => m.To == "s2@r.com");
    }

    [Fact]
    public async Task AcceptByRule_FirstN()
    {
        var admin = await AdminClient();
        var ev = await J(await admin.PostAsJsonAsync("/api/events", new { name = "E2", isOpen = true, fields = Array.Empty<object>(), packages = Array.Empty<object>() }));
        var id = ev.GetProperty("id").GetInt32();
        for (var i = 0; i < 3; i++) await (await Util.Signup(f, $"u{i}@r.com")).PostAsync($"/api/events/{id}/register", Form($"U{i}", $"u{i}@r.com"));
        var r = await J(await admin.PostAsJsonAsync($"/api/events/{id}/accept-by-rule", new { mode = "first_n", n = 2 }));
        Assert.Equal(2, r.GetProperty("accepted").GetInt32());
        var pending = await J(await admin.GetAsync($"/api/events/{id}/registrations?status=Pending"));
        Assert.Equal(1, pending.GetArrayLength());
    }
}
