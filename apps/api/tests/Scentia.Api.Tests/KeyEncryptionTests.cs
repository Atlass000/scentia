using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;
using Scentia.Api.Tests.Support;

namespace Scentia.Api.Tests;

public sealed class EncryptedKeysApiFixture : ApiFixture
{
    private static readonly string CertPath = Path.Combine(Path.GetTempPath(), $"dp-{Guid.NewGuid():N}.pfx");

    public EncryptedKeysApiFixture()
    {
        // The key ring is set up while the app is being built, before test-time configuration is visible, so the
        // certificate is handed over through environment variables (harmless for other fixtures: it only encrypts).
        using var rsa = RSA.Create(2048);
        var request = new CertificateRequest("CN=scentia-test-keys", rsa, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1);
        using var certificate = request.CreateSelfSigned(DateTimeOffset.UtcNow.AddDays(-1), DateTimeOffset.UtcNow.AddYears(1));
        File.WriteAllBytes(CertPath, certificate.Export(X509ContentType.Pkcs12, "test-pass"));
        Environment.SetEnvironmentVariable("DataProtection__CertificatePath", CertPath);
        Environment.SetEnvironmentVariable("DataProtection__CertificatePassword", "test-pass");
    }
}

public sealed class KeyEncryptionTests(EncryptedKeysApiFixture api) : IClassFixture<EncryptedKeysApiFixture>
{
    [Fact]
    public async Task Stored_data_protection_keys_are_encrypted_and_still_work()
    {
        var client = TestUsers.NewClient(api);
        // Registering mails a signed confirmation link, which makes the app create its first key.
        var response = await client.PostAsJsonAsync("/api/v1/auth/register",
            new { email = $"k{Guid.NewGuid():N}@example.com", displayName = "Ada", dateOfBirth = "1990-01-01", ageConfirmed = true, termsAccepted = true });
        Assert.True(response.IsSuccessStatusCode);

        var connection = api.Factory.Services.GetRequiredService<IConfiguration>().GetConnectionString("Default");
        await using var db = new NpgsqlConnection(connection);
        await db.OpenAsync();
        await using var command = new NpgsqlCommand("SELECT \"Xml\" FROM identity.\"DataProtectionKeys\"", db);
        var xml = new List<string>();
        await using (var reader = await command.ExecuteReaderAsync())
        {
            while (await reader.ReadAsync())
            {
                xml.Add(reader.GetString(0));
            }
        }

        Assert.NotEmpty(xml);
        Assert.All(xml, x =>
        {
            Assert.Contains("EncryptedData", x);
            Assert.DoesNotContain("masterKey", x);
        });
    }
}
