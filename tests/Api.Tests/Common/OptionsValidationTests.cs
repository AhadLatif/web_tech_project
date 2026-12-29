using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Options;
using Xunit;

namespace Api.Tests.Common;

public sealed class OptionsValidationTests
{
    [Fact]
    public void Startup_InvalidFrontendOrigin_ThrowsOptionsValidationException()
    {
        using var factory = CreateFactory(new Dictionary<string, string?>
        {
            ["Frontend:Origin"] = "not-a-valid-url"
        });

        Assert.Throws<OptionsValidationException>(() => factory.CreateClient());
    }

    [Fact]
    public void Startup_InvalidEmailPort_ThrowsOptionsValidationException()
    {
        using var factory = CreateFactory(new Dictionary<string, string?>
        {
            ["Email:SmtpPort"] = "70000"
        });

        Assert.Throws<OptionsValidationException>(() => factory.CreateClient());
    }

    [Fact]
    public void Startup_PartialGoogleAuthConfig_ThrowsOptionsValidationException()
    {
        using var factory = CreateFactory(new Dictionary<string, string?>
        {
            ["GoogleAuth:ClientId"] = "only-client-id-set",
            ["GoogleAuth:ClientSecret"] = ""
        });

        Assert.Throws<OptionsValidationException>(() => factory.CreateClient());
    }

    private static WebApplicationFactory<Program> CreateFactory(IDictionary<string, string?> overrides) =>
        new WebApplicationFactory<Program>().WithWebHostBuilder(builder =>
        {
            builder.UseEnvironment("Development");
            builder.ConfigureAppConfiguration((_, config) =>
            {
                var values = new Dictionary<string, string?>(overrides)
                {
                    ["SeedDevData"] = "false"
                };
                config.AddInMemoryCollection(values);
            });
        });
}

