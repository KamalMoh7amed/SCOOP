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
        var att = await Util.Signup(f, "a@u.com");
        var bad = new MultipartFormDataContent { { new StringContent("A"), "name" }, { new StringContent("a@u.com"), "email" } };
        bad.Add(new ByteArrayContent(System.Text.Encoding.UTF8.GetBytes("<script>alert(1)</script>")), "idf", "x.png");
        Assert.Equal(HttpStatusCode.BadRequest, (await att.PostAsync($"/api/events/{id}/register", bad)).StatusCode);

        var png = Convert.FromBase64String("iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAYAAAAfFcSJAAAADUlEQVR42mNk+M9QDwADhgGAWjR9awAAAABJRU5ErkJggg==");
        var good = new MultipartFormDataContent { { new StringContent("A"), "name" }, { new StringContent("a@u.com"), "email" } };
        good.Add(new ByteArrayContent(png), "idf", "x.png");
        Assert.Equal(HttpStatusCode.OK, (await att.PostAsync($"/api/events/{id}/register", good)).StatusCode);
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
        var c1 = await Util.Signup(f, "c1@x.com"); var c2 = await Util.Signup(f, "c2@x.com"); var c3 = await Util.Signup(f, "c3@x.com");
        Assert.Equal(HttpStatusCode.OK, (await c1.PostAsync($"/api/events/{full}/register", Util.Empty())).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await c2.PostAsync($"/api/events/{full}/register", Util.Empty())).StatusCode);
        var past = await NewEvent(admin, new { name = "Old", isOpen = true, registrationDeadline = DateTime.UtcNow.AddDays(-1) });
        Assert.Equal(HttpStatusCode.BadRequest, (await c3.PostAsync($"/api/events/{past}/register", Util.Empty())).StatusCode);
    }

    [Fact]
    public async Task CsvNeutralisesFormulas()
    {
        var admin = await Admin();
        var id = await NewEvent(admin, new { name = "Csv", isOpen = true });
        var cu = await Util.Signup(f, "c@x.com", "=HYPERLINK(\"x\")");
        await cu.PostAsync($"/api/events/{id}/register", Util.Empty());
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
