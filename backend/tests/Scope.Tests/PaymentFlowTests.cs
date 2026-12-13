using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;

namespace Scope.Tests;

/// <summary>Payment intent: the registrant only says how they plan to pay; the team records the outcome. No money moves through the site.</summary>
public class PaymentFlowTests(Factory f) : IClassFixture<Factory>
{
    static async Task<JsonElement> J(HttpResponseMessage r) => await r.Content.ReadFromJsonAsync<JsonElement>();

    static MultipartFormDataContent Registration(string name, string email, int packageId, string? method)
    {
        var form = new MultipartFormDataContent
        {
            { new StringContent(name), "name" }, { new StringContent(email), "email" }, { new StringContent(packageId.ToString()), "packageId" },
        };
        if (method is not null) form.Add(new StringContent(method), "paymentMethod");
        return form;
    }

    async Task<HttpClient> Admin()
    {
        var c = f.CreateClient();
        var r = await c.PostAsJsonAsync("/api/auth/login", new { email = "admin@test.com", password = "AdminPass123" });
        c.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", (await J(r)).GetProperty("token").GetString());
        return c;
    }

    async Task<int> PaidEvent(HttpClient admin, string name, bool paymentEnabled = true, object[]? methods = null)
    {
        var r = await admin.PostAsJsonAsync("/api/events", new
        {
            name, isOpen = true, paymentEnabled,
            paymentMethods = methods ?? new object[] { new { key = "a", label = "InstaPay", enabled = true }, new { key = "b", label = "Vodafone Cash", enabled = true }, new { key = "c", label = "Cash at the event", enabled = false } },
            packages = new[] { new { name = "Package A", description = "all access", price = 50m } },
        });
        r.EnsureSuccessStatusCode();
        return (await J(r)).GetProperty("id").GetInt32();
    }

    async Task<int> PackageId(HttpClient admin, int eventId) =>
        (await J(await admin.GetAsync($"/api/events/{eventId}"))).GetProperty("packages")[0].GetProperty("id").GetInt32();

    [Fact]
    public async Task Registrant_declares_a_method_and_admin_records_the_outcome()
    {
        var admin = await Admin();
        var ev = await PaidEvent(admin, "Intent");
        var pkg = await PackageId(admin, ev);
        var res = await J(await f.CreateClient().PostAsync($"/api/events/{ev}/register", Registration("Mona", "mona@pay.com", pkg, "Vodafone Cash")));
        Assert.Equal("Unpaid", res.GetProperty("paymentStatus").GetString());
        Assert.Equal(50, res.GetProperty("paymentAmount").GetDecimal());

        var regs = await J(await admin.GetAsync($"/api/events/{ev}/registrations"));
        var id = regs[0].GetProperty("id").GetInt32();
        Assert.Equal("Vodafone Cash", regs[0].GetProperty("paymentMethod").GetString());

        foreach (var state in new[] { "CashAtDoor", "Confirmed", "Unpaid" })
        {
            var ok = await admin.PostAsJsonAsync($"/api/registrations/{id}/payment/state", new { state, note = "called" });
            Assert.Equal(HttpStatusCode.OK, ok.StatusCode);
            Assert.Equal(state, (await J(await admin.GetAsync($"/api/events/{ev}/registrations")))[0].GetProperty("paymentStatus").GetString());
        }
        var bad = await admin.PostAsJsonAsync($"/api/registrations/{id}/payment/state", new { state = "Nope" });
        Assert.Equal(HttpStatusCode.BadRequest, bad.StatusCode);
    }

    [Fact]
    public async Task Only_methods_enabled_for_the_event_are_offered_and_accepted()
    {
        var admin = await Admin();
        var ev = await PaidEvent(admin, "Methods");
        var pkg = await PackageId(admin, ev);
        var pub = await J(await f.CreateClient().GetAsync($"/api/events/{ev}"));
        var offered = pub.GetProperty("paymentMethods").EnumerateArray().Select(x => x.GetString()).ToList();
        Assert.Equal(new[] { "InstaPay", "Vodafone Cash" }, offered);
        Assert.False(pub.TryGetProperty("instaPayHandle", out _));
        Assert.Equal(HttpStatusCode.BadRequest, (await f.CreateClient().PostAsync($"/api/events/{ev}/register", Registration("A", "a@m.com", pkg, "Cash at the event"))).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await f.CreateClient().PostAsync($"/api/events/{ev}/register", Registration("B", "b@m.com", pkg, null))).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await f.CreateClient().PostAsync($"/api/events/{ev}/register", Registration("C", "c@m.com", pkg, "InstaPay"))).StatusCode);
    }

    [Fact]
    public async Task Turning_payment_on_needs_at_least_one_method_and_renaming_works()
    {
        var admin = await Admin();
        var none = await admin.PostAsJsonAsync("/api/events", new { name = "X", isOpen = true, paymentEnabled = true, paymentMethods = new object[] { new { key = "a", label = "InstaPay", enabled = false } } });
        Assert.Equal(HttpStatusCode.BadRequest, none.StatusCode);
        var ev = await PaidEvent(admin, "Renamed", methods: new object[] { new { key = "z", label = "تحويل بنكي", enabled = true } });
        var back = await J(await admin.GetAsync($"/api/events/{ev}/admin"));
        Assert.Equal("تحويل بنكي", back.GetProperty("paymentMethods")[0].GetProperty("label").GetString());
    }

    [Fact]
    public async Task Free_events_and_payment_off_need_no_method()
    {
        var admin = await Admin();
        var ev = await PaidEvent(admin, "Off", paymentEnabled: false);
        var pkg = await PackageId(admin, ev);
        var res = await J(await f.CreateClient().PostAsync($"/api/events/{ev}/register", Registration("D", "d@m.com", pkg, null)));
        Assert.Equal("NotRequired", res.GetProperty("paymentStatus").GetString());
    }
}
