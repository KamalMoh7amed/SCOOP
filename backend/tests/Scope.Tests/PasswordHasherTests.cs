using Microsoft.AspNetCore.Hosting;
using System.Security.Cryptography;
using Scope.Application.Common.Security;

namespace Scope.Tests;

public class PasswordHasherTests
{
    [Fact]
    public void Hash_RoundTrips_AndUsesVersionedFormat()
    {
        var hash = PasswordHasher.Hash("Correct-horse-1");
        Assert.StartsWith("v2.600000.", hash);
        Assert.True(PasswordHasher.Verify("Correct-horse-1", hash, out var rehash));
        Assert.False(rehash);
        Assert.False(PasswordHasher.Verify("wrong-password-1", hash));
    }

    [Fact]
    public void LegacyHash_StillVerifies_AndIsFlaggedForUpgrade()
    {
        var salt = RandomNumberGenerator.GetBytes(16);
        var h = Rfc2898DeriveBytes.Pbkdf2("Legacy-pass-1", salt, 100_000, HashAlgorithmName.SHA256, 32);
        var legacy = $"{Convert.ToBase64String(salt)}.{Convert.ToBase64String(h)}";
        Assert.True(PasswordHasher.Verify("Legacy-pass-1", legacy, out var rehash));
        Assert.True(rehash);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("garbage")]
    [InlineData("v2.1.AAAA.BBBB")]
    [InlineData("v2.600000.!!!.!!!")]
    public void MalformedHashes_AreRejectedWithoutThrowing(string? stored) =>
        Assert.False(PasswordHasher.Verify("whatever-1", stored));
}

public class OperationalEndpointTests(Factory f) : IClassFixture<Factory>
{
    [Fact]
    public async Task Health_ReturnsOk_WithoutAuth()
    {
        var r = await f.CreateClient().GetAsync("/health");
        Assert.Equal(System.Net.HttpStatusCode.OK, r.StatusCode);
    }

    [Fact]
    public void App_RefusesToStart_WithoutJwtKey()
    {
        var factory = new Microsoft.AspNetCore.Mvc.Testing.WebApplicationFactory<Program>().WithWebHostBuilder(b =>
        {
            b.UseSetting("Jwt:Key", "short");
            b.UseEnvironment("Testing");
        });
        Assert.Throws<InvalidOperationException>(() => factory.CreateClient());
    }
}
