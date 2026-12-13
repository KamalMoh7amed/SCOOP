using Microsoft.Extensions.DependencyInjection;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.RegularExpressions;
using Scope.Infrastructure.Email;

namespace Scope.Tests;

public class AnonymousFlowTests(Factory f) : IClassFixture<Factory>
{
    static async Task<JsonElement> J(HttpResponseMessage r) => await r.Content.ReadFromJsonAsync<JsonElement>();
    static MultipartFormDataContent Form(string name, string email) => new() { { new StringContent(name), "name" }, { new StringContent(email), "email" } };

    async Task<HttpClient> Admin()
    {
        var c = f.CreateClient();
        var r = await c.PostAsJsonAsync("/api/auth/login", new { email = "admin@test.com", password = "AdminPass123" });
        c.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", (await J(r)).GetProperty("token").GetString());
        return c;
    }

    async Task<int> NewEvent(HttpClient admin, string name) =>
        (await J(await admin.PostAsJsonAsync("/api/events", new { name, description = "d", logoUrl = (string?)null, isOpen = true, fields = Array.Empty<object>(), packages = Array.Empty<object>() }))).GetProperty("id").GetInt32();

    static string TokenFrom(string email)
    {
        var body = LogEmailSender.Outbox.Last(m => m.To == email).Body;
        return Regex.Match(body, "set-password\\?token=([^\"]+)").Groups[1].Value;
    }

    [Fact]
    public async Task Register_WithoutAccount_Accept_SetPassword_AutoLogin_ReuseAccount()
    {
        var admin = await Admin();
        var ev1 = await NewEvent(admin, "E1");
        var anon = f.CreateClient();
        Assert.Equal(HttpStatusCode.BadRequest, (await anon.PostAsync($"/api/events/{ev1}/register", Form("", "bad"))).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await anon.PostAsync($"/api/events/{ev1}/register", Form("Nour", "nour@x.com"))).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await anon.PostAsync($"/api/events/{ev1}/register", Form("Nour", "nour@x.com"))).StatusCode);

        var regs = await J(await admin.GetAsync($"/api/events/{ev1}/registrations"));
        var id = regs[0].GetProperty("id").GetInt32();
        Assert.Equal(HttpStatusCode.OK, (await admin.PostAsync($"/api/registrations/{id}/accept", null)).StatusCode);
        var token = TokenFrom("nour@x.com");
        Assert.NotEmpty(token);

        // link shows the locked email; wrong token is refused
        var info = await J(await anon.GetAsync($"/api/auth/setup-info?token={token}"));
        Assert.Equal("nour@x.com", info.GetProperty("email").GetString());
        Assert.Equal(HttpStatusCode.BadRequest, (await anon.GetAsync("/api/auth/setup-info?token=nope")).StatusCode);

        // password only -> logged in immediately; token is single use
        var login = await J(await anon.PostAsJsonAsync("/api/auth/set-password", new { token, password = "Secret123" }));
        var user = f.CreateClient();
        user.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", login.GetProperty("token").GetString());
        Assert.Equal("nour@x.com", login.GetProperty("email").GetString());
        Assert.Equal(HttpStatusCode.BadRequest, (await anon.PostAsJsonAsync("/api/auth/set-password", new { token, password = "Other1234" })).StatusCode);
        var mine = await J(await user.GetAsync("/api/me/events"));
        Assert.Equal("Accepted", mine[0].GetProperty("status").GetString());

        // second event, same email: same account, no new setup link
        var ev2 = await NewEvent(admin, "E2");
        Assert.Equal(HttpStatusCode.OK, (await anon.PostAsync($"/api/events/{ev2}/register", Form("Nour", "NOUR@x.com"))).StatusCode);
        var id2 = (await J(await admin.GetAsync($"/api/events/{ev2}/registrations")))[0].GetProperty("id").GetInt32();
        await admin.PostAsync($"/api/registrations/{id2}/accept", null);
        Assert.DoesNotContain("set-password", LogEmailSender.Outbox.Last(m => m.To == "nour@x.com").Body);
        mine = await J(await user.GetAsync("/api/me/events"));
        Assert.Equal(2, mine.GetArrayLength());
    }

    [Fact]
    public async Task ResendLink_IssuesNewToken_AndInvalidatesOld()
    {
        var admin = await Admin();
        var ev = await NewEvent(admin, "E3");
        var anon = f.CreateClient();
        await anon.PostAsync($"/api/events/{ev}/register", Form("Sara", "sara@x.com"));
        var id = (await J(await admin.GetAsync($"/api/events/{ev}/registrations")))[0].GetProperty("id").GetInt32();
        await admin.PostAsync($"/api/registrations/{id}/accept", null);
        var old = TokenFrom("sara@x.com");
        // unknown email gets the same answer and no mail
        Assert.Equal(HttpStatusCode.OK, (await anon.PostAsJsonAsync("/api/auth/resend-link", new { email = "ghost@x.com" })).StatusCode);
        Assert.DoesNotContain(LogEmailSender.Outbox, m => m.To == "ghost@x.com");
        Assert.Equal(HttpStatusCode.OK, (await anon.PostAsJsonAsync("/api/auth/resend-link", new { email = "sara@x.com" })).StatusCode);
        var fresh = TokenFrom("sara@x.com");
        Assert.NotEqual(old, fresh);
        Assert.Equal(HttpStatusCode.BadRequest, (await anon.GetAsync($"/api/auth/setup-info?token={old}")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await anon.GetAsync($"/api/auth/setup-info?token={fresh}")).StatusCode);
    }

    [Fact]
    public async Task Reminder_SentOnceDayBefore_OnlyToAccepted()
    {
        var admin = await Admin();
        var ev = await NewEvent(admin, "E4");
        var anon = f.CreateClient();
        await anon.PostAsync($"/api/events/{ev}/register", Form("Omar", "omar@x.com"));
        await anon.PostAsync($"/api/events/{ev}/register", Form("Pend", "pend@x.com"));
        var regs = await J(await admin.GetAsync($"/api/events/{ev}/registrations"));
        var omar = regs.EnumerateArray().First(x => x.GetProperty("email").GetString() == "omar@x.com").GetProperty("id").GetInt32();
        await admin.PostAsync($"/api/registrations/{omar}/accept", null);
        // event starts in 10 hours
        var upd = await admin.PutAsJsonAsync($"/api/events/{ev}", new { name = "E4", description = "d", isOpen = true, startsAt = DateTime.UtcNow.AddHours(10), place = "Hall B" });
        upd.EnsureSuccessStatusCode();
        using var scope = f.Services.CreateScope();
        var svc = scope.ServiceProvider.GetRequiredService<Scope.Application.Services.RegistrationService>();
        Assert.True(await svc.SendDueReminders() >= 1);
        Assert.Contains(LogEmailSender.Outbox, m => m.To == "omar@x.com" && m.Body.Contains("Hall B"));
        Assert.DoesNotContain(LogEmailSender.Outbox, m => m.To == "pend@x.com" && m.Subject.Contains("E4"));
        var before = LogEmailSender.Outbox.Count(m => m.To == "omar@x.com");
        await svc.SendDueReminders();
        Assert.Equal(before, LogEmailSender.Outbox.Count(m => m.To == "omar@x.com"));
    }
}
