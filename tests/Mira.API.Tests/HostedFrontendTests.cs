using System.Net;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.Configuration;
using Xunit;

namespace Mira.API.Tests;

public sealed class HostedFrontendTests
{
    [Theory]
    [InlineData("/")]
    [InlineData("/assets/asset-1")]
    [InlineData("/contracts/new")]
    public async Task BrowserRoutesServeAngularWithoutRequiringAnApiLogin(string path)
    {
        using var factory = new FrontendFactory();
        using var client = factory.CreateClient(new WebApplicationFactoryClientOptions
        {
            BaseAddress = new Uri("https://localhost"), AllowAutoRedirect = false
        });
        var response = await client.GetAsync(path);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Contains("MIRA frontend test", await response.Content.ReadAsStringAsync());
    }

    [Theory]
    [InlineData("/api/does-not-exist")]
    [InlineData("/appsettings.json")]
    [InlineData("/missing.js")]
    public async Task UnknownApiAndFileRoutesNeverServeTheAngularFallback(string path)
    {
        using var factory = new FrontendFactory();
        using var client = factory.CreateClient(new WebApplicationFactoryClientOptions
        {
            BaseAddress = new Uri("https://localhost"), AllowAutoRedirect = false
        });
        var response = await client.GetAsync(path);
        Assert.True(response.StatusCode is HttpStatusCode.NotFound or HttpStatusCode.Unauthorized);
        Assert.DoesNotContain("MIRA frontend test", await response.Content.ReadAsStringAsync());
    }

    [Fact]
    public async Task HealthDoesNotRequireAuthenticationOrADatabaseConnection()
    {
        using var factory = new FrontendFactory();
        using var client = factory.CreateClient(new WebApplicationFactoryClientOptions
        {
            BaseAddress = new Uri("https://localhost"), AllowAutoRedirect = false
        });
        var response = await client.GetAsync("/health");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Contains("ok", await response.Content.ReadAsStringAsync());
        Assert.Equal(HttpStatusCode.Unauthorized, (await client.GetAsync("/api/assets")).StatusCode);
    }

    private sealed class FrontendFactory : WebApplicationFactory<Program>
    {
        private readonly string _webRoot = Path.Combine(Path.GetTempPath(), $"mira-frontend-tests-{Guid.NewGuid():N}");
        public FrontendFactory()
        {
            Directory.CreateDirectory(_webRoot);
            File.WriteAllText(Path.Combine(_webRoot, "index.html"), "<!doctype html><title>MIRA frontend test</title>");
        }
        protected override void ConfigureWebHost(IWebHostBuilder builder)
        {
            builder.UseEnvironment("Development");
            builder.UseWebRoot(_webRoot);
            builder.ConfigureAppConfiguration((_, configuration) => configuration.AddInMemoryCollection(
                new Dictionary<string, string?>
                {
                    ["ConnectionStrings:MiraDatabase"] = "Server=unused;Database=unused",
                    ["FrontendOrigin"] = "https://localhost"
                }));
        }
        protected override void Dispose(bool disposing)
        {
            base.Dispose(disposing);
            if (disposing && Directory.Exists(_webRoot))
            {
                File.Delete(Path.Combine(_webRoot, "index.html"));
                Directory.Delete(_webRoot);
            }
        }
    }
}
