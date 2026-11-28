using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.AspNetCore.Hosting;

namespace Scope.Tests;

public class SecurityTests(Factory f) : IClassFixture<Factory>
{
    static async Task<JsonElement> J(HttpResponseMessage r) => await r.Content.ReadFromJsonAsync<JsonElement>();

    async Task<HttpClient> Admin()
    {
        var c = f.CreateClient();
        var r = await c.PostAsJsonAsync("/api/auth/login", new { email = "admin@test.com", password = "AdminPass123" });
        c.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", (await J(r)).GetProperty("token").GetString());
        return c;
    }

    async Task<int> NewEvent(HttpClient admin, object extra)
    {
        var r = await admin.PostAsJsonAsync("/api/events", extra);
        r.EnsureSuccessStatusCode();
        return (await J(r)).GetProperty("id").GetInt32();
    }

    [Fact]
    public async Task ResponsesCarrySecurityHeaders()
    {
        var r = await f.CreateClient().GetAsync("/api/events");
        Assert.Equal("nosniff", r.Headers.GetValues("X-Content-Type-Options").Single());
        Assert.Equal("DENY", r.Headers.GetValues("X-Frame-Options").Single());
    }

    [Fact]
    public async Task WeakPasswordRejected()
    {
        var r = await f.CreateClient().PostAsJsonAsync("/api/auth/set-password", new { token = "x", password = "short" });
        Assert.Equal(HttpStatusCode.BadRequest, r.StatusCode);
        r = await f.CreateClient().PostAsJsonAsync("/api/auth/set-password", new { token = "x", password = "onlyletters" });
        Assert.Equal(HttpStatusCode.BadRequest, r.StatusCode);
    }

    [Fact]
    public async Task ForgotPasswordDoesNotRevealAccounts()
    {
        var c = f.CreateClient();
        var a = await c.PostAsJsonAsync("/api/auth/forgot", new { email = "nobody@x.com" });
        Assert.Equal(HttpStatusCode.OK, a.StatusCode);
    }

    [Fact]
    public async Task FakeFileContentRejectedAndFilesArePrivate()
    {
        var admin = await Admin();
        var id = await NewEvent(admin, new { name = "U", isOpen = true, fields = new[] { new { key = "idf", label = "ID", type = "file", options = (string?)null, required = true, order = 0 } } });
        var anon = f.CreateClient();
        var bad = new MultipartFormDataContent { { new StringContent("A"), "name" }, { new StringContent("a@u.com"), "email" } };
        bad.Add(new ByteArrayContent(System.Text.Encoding.UTF8.GetBytes("<script>alert(1)</script>")), "idf", "x.png");
        Assert.Equal(HttpStatusCode.BadRequest, (await anon.PostAsync($"/api/events/{id}/register", bad)).StatusCode);

        var png = Convert.FromBase64String("iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAYAAAAfFcSJAAAADUlEQVR42mNk+M9QDwADhgGAWjR9awAAAABJRU5ErkJggg==");
        var good = new MultipartFormDataContent { { new StringContent("A"), "name" }, { new StringContent("a@u.com"), "email" } };
        good.Add(new ByteArrayContent(png), "idf", "x.png");
        Assert.Equal(HttpStatusCode.OK, (await anon.PostAsync($"/api/events/{id}/register", good)).StatusCode);
        var regs = await J(await admin.GetAsync($"/api/events/{id}/registrations"));
        var rid = regs[0].GetProperty("id").GetInt32();
        Assert.Equal(HttpStatusCode.Unauthorized, (await anon.GetAsync($"/api/registrations/{rid}/files/idf")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await admin.GetAsync($"/api/registrations/{rid}/files/idf")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await admin.GetAsync($"/api/registrations/{rid}/files/..%2Fappsettings")).StatusCode);
    }

    [Fact]
    public async Task CapacityAndDeadlineEnforced()
    {
        var admin = await Admin();
        var full = await NewEvent(admin, new { name = "Cap", isOpen = true, capacity = 1 });
        var anon = f.CreateClient();
        MultipartFormDataContent F(string e) => new() { { new StringContent("A"), "name" }, { new StringContent(e), "email" } };
        Assert.Equal(HttpStatusCode.OK, (await anon.PostAsync($"/api/events/{full}/register", F("c1@x.com"))).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await anon.PostAsync($"/api/events/{full}/register", F("c2@x.com"))).StatusCode);
        var past = await NewEvent(admin, new { name = "Old", isOpen = true, registrationDeadline = DateTime.UtcNow.AddDays(-1) });
        Assert.Equal(HttpStatusCode.BadRequest, (await anon.PostAsync($"/api/events/{past}/register", F("c3@x.com"))).StatusCode);
    }

    [Fact]
    public async Task CsvNeutralisesFormulas()
    {
        var admin = await Admin();
        var id = await NewEvent(admin, new { name = "Csv", isOpen = true });
        var m = new MultipartFormDataContent { { new StringContent("=HYPERLINK(\"x\")"), "name" }, { new StringContent("c@x.com"), "email" } };
        await f.CreateClient().PostAsync($"/api/events/{id}/register", m);
        var csv = await (await admin.GetAsync($"/api/events/{id}/registrations.csv")).Content.ReadAsStringAsync();
        Assert.Contains("\"'=HYPERLINK", csv);
    }

    [Fact]
    public async Task InvalidFieldDefinitionsRejected()
    {
        var admin = await Admin();
        var r = await admin.PostAsJsonAsync("/api/events", new { name = "Bad", isOpen = true, logoUrl = "javascript:alert(1)" });
        Assert.Equal(HttpStatusCode.BadRequest, r.StatusCode);
        r = await admin.PostAsJsonAsync("/api/events", new { name = "Bad", isOpen = true, fields = new[] { new { key = "email", label = "E", type = "text", options = (string?)null, required = true, order = 0 } } });
        Assert.Equal(HttpStatusCode.BadRequest, r.StatusCode);
    }

    [Fact]
    public async Task AdminEventEndpoint_ReturnsAcceptanceText_AndIsAdminOnly()
    {
        var admin = await Admin();
        var id = await NewEvent(admin, new
        {
            name = "Editable", description = "d", logoUrl = (string?)null, isOpen = true,
            acceptanceSubject = "Custom subject", acceptanceBody = "Custom body",
            fields = Array.Empty<object>(), packages = Array.Empty<object>(),
        });
        var full = await J(await admin.GetAsync($"/api/events/{id}/admin"));
        Assert.Equal("Custom subject", full.GetProperty("acceptanceSubject").GetString());
        Assert.Equal("Custom body", full.GetProperty("acceptanceBody").GetString());
        Assert.Equal(HttpStatusCode.Unauthorized, (await f.CreateClient().GetAsync($"/api/events/{id}/admin")).StatusCode);
        var publicView = await J(await f.CreateClient().GetAsync($"/api/events/{id}"));
        Assert.False(publicView.TryGetProperty("acceptanceBody", out _));
    }
}

public class LockoutTests(Factory f) : IClassFixture<Factory>
{
    [Fact]
    public async Task AccountLocksAfterRepeatedFailures()
    {
        var c = f.CreateClient();
        for (var i = 0; i < 8; i++) await c.PostAsJsonAsync("/api/auth/login", new { email = "admin@test.com", password = "wrong" + i });
        // locked: even the right password is refused
        var r = await c.PostAsJsonAsync("/api/auth/login", new { email = "admin@test.com", password = "AdminPass123" });
        Assert.Equal((HttpStatusCode)429, r.StatusCode);
    }
}
