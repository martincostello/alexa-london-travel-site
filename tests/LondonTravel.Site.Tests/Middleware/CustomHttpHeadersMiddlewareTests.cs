// Copyright (c) Martin Costello, 2017. All rights reserved.
// Licensed under the Apache 2.0 license. See the LICENSE file in the project root for full license information.

using MartinCostello.LondonTravel.Site.Extensions;
using MartinCostello.LondonTravel.Site.Options;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.Features;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Options;
using NSubstitute;

namespace MartinCostello.LondonTravel.Site.Middleware;

public static class CustomHttpHeadersMiddlewareTests
{
    private const string BasePolicy =
        "default-src 'self' data:;" +
        "img-src 'self' data:;" +
        "font-src 'self';" +
        "connect-src 'self';" +
        "media-src 'none';" +
        "object-src 'none';" +
        "child-src 'self';" +
        "frame-ancestors 'none';" +
        "form-action 'self';" +
        "block-all-mixed-content;" +
        "base-uri 'self';" +
        "manifest-src 'self';" +
        "worker-src 'self';";

    private const string Nonce = "my-nonce";

    [Theory]
    [InlineData(false, false, "script-src 'self';style-src 'self';")]
    [InlineData(false, true, "script-src 'self';style-src 'self' 'unsafe-inline';")]
    [InlineData(true, false, "script-src 'self' 'nonce-my-nonce';style-src 'self' 'nonce-my-nonce';")]
    [InlineData(true, true, "script-src 'self' 'nonce-my-nonce';style-src 'self' 'unsafe-inline';")]
    public static async Task Invoke_Sets_Content_Security_Policy_In_Production(
        bool hasNonce,
        bool allowInlineStyles,
        string expected)
    {
        // Arrange
        var options = new SiteOptions();
        var target = CreateMiddleware(Environments.Production, options);

        // Act
        var actual = await InvokeAsync(target, hasNonce, allowInlineStyles);

        // Assert
        actual.ContentSecurityPolicy.ToString().ShouldBe(BasePolicy + expected + "upgrade-insecure-requests");
        actual.ContentSecurityPolicyReportOnly.ToString().ShouldBe(BasePolicy + expected);
    }

    [Theory]
    [InlineData(false, false, "script-src 'self' 'unsafe-inline';style-src 'self' 'unsafe-inline';")]
    [InlineData(false, true, "script-src 'self' 'unsafe-inline';style-src 'self' 'unsafe-inline';")]
    [InlineData(true, false, "script-src 'self' 'nonce-my-nonce';style-src 'self' 'nonce-my-nonce';")]
    [InlineData(true, true, "script-src 'self' 'nonce-my-nonce';style-src 'self' 'unsafe-inline';")]
    public static async Task Invoke_Sets_Content_Security_Policy_In_Development(
        bool hasNonce,
        bool allowInlineStyles,
        string expected)
    {
        // Arrange
        var options = new SiteOptions();
        var target = CreateMiddleware(Environments.Development, options);

        // Act
        var actual = await InvokeAsync(target, hasNonce, allowInlineStyles);

        // Assert
        actual.ContentSecurityPolicy.ToString().ShouldBe(BasePolicy + expected);
        actual.ContentSecurityPolicyReportOnly.ToString().ShouldBe(BasePolicy + expected);
    }

    [Fact]
    public static async Task Invoke_Sets_Content_Security_Policy_If_No_Options()
    {
        // Arrange
        var target = CreateMiddleware(Environments.Production, (SiteOptions)null!);

        // Act
        var actual = await InvokeAsync(target, hasNonce: true);

        // Assert
        actual.ContentSecurityPolicyReportOnly.ToString().ShouldBe(
            BasePolicy + "script-src 'self' 'nonce-my-nonce';style-src 'self' 'nonce-my-nonce';");
    }

    [Fact]
    public static async Task Invoke_Sets_Content_Security_Policy_With_Configured_Origins()
    {
        // Arrange
        var options = new SiteOptions()
        {
            ContentSecurityPolicyOrigins = new Dictionary<string, IList<string>>()
            {
                ["img-src"] = ["images.local", " ", "'self'"],
                ["script-src"] = ["scripts.local", "'self'"],
                ["style-src"] = ["styles.local", "'unsafe-inline'"],
            },
            ExternalLinks = new()
            {
                Cdn = new("https://cdn.local:8443/"),
                Reports = new() { ContentSecurityPolicy = new("https://reports.local/csp") },
            },
        };

        var target = CreateMiddleware(Environments.Production, options);

        // Act
        var actual = await InvokeAsync(target, hasNonce: true);

        // Assert
        actual.ContentSecurityPolicyReportOnly.ToString().ShouldBe(
            "default-src 'self' data:;" +
            "img-src 'self' data: cdn.local:8443 images.local;" +
            "font-src 'self';" +
            "connect-src 'self' cdn.local:8443;" +
            "media-src 'none';" +
            "object-src 'none';" +
            "child-src 'self';" +
            "frame-ancestors 'none';" +
            "form-action 'self';" +
            "block-all-mixed-content;" +
            "base-uri 'self';" +
            "manifest-src 'self';" +
            "worker-src 'self';" +
            "report-uri https://reports.local/csp;" +
            "script-src 'self' 'nonce-my-nonce' scripts.local;" +
            "style-src 'self' 'nonce-my-nonce' styles.local 'unsafe-inline';");
    }

    [Fact]
    public static async Task Invoke_Uses_Nonce_For_Any_Directive_Configured_To_Use_It()
    {
        // Arrange
        var options = new SiteOptions()
        {
            ContentSecurityPolicyOrigins = new Dictionary<string, IList<string>>()
            {
                ["worker-src"] = ["'nonce-{0}'"],
            },
        };

        var target = CreateMiddleware(Environments.Production, options);

        // Act
        var actual = await InvokeAsync(target, hasNonce: true);

        // Assert
        actual.ContentSecurityPolicyReportOnly.ToString().ShouldBe(
            BasePolicy.Replace("worker-src 'self';", "worker-src 'self' 'nonce-my-nonce';", StringComparison.Ordinal) +
            "script-src 'self' 'nonce-my-nonce';style-src 'self' 'nonce-my-nonce';");
    }

    [Fact]
    public static async Task Invoke_Uses_Latest_Options_For_Content_Security_Policy()
    {
        // Arrange
        var before = new SiteOptions();
        var after = new SiteOptions()
        {
            ContentSecurityPolicyOrigins = new Dictionary<string, IList<string>>()
            {
                ["script-src"] = ["scripts.local"],
            },
        };

        var monitor = Substitute.For<IOptionsMonitor<SiteOptions>>();
        monitor.CurrentValue.Returns(before);

        var target = CreateMiddleware(Environments.Production, monitor);

        // Act
        var first = await InvokeAsync(target);
        var second = await InvokeAsync(target);

        // Assert
        first.ContentSecurityPolicyReportOnly.ToString().ShouldBe(BasePolicy + "script-src 'self';style-src 'self';");
        second.ContentSecurityPolicyReportOnly.ToString().ShouldBe(BasePolicy + "script-src 'self';style-src 'self';");

        // Arrange - Simulate the configuration being reloaded
        monitor.CurrentValue.Returns(after);

        // Act
        var third = await InvokeAsync(target);

        // Assert
        third.ContentSecurityPolicyReportOnly.ToString().ShouldBe(BasePolicy + "script-src 'self' scripts.local;style-src 'self';");
    }

    private static CustomHttpHeadersMiddleware CreateMiddleware(string environmentName, SiteOptions options)
    {
        var monitor = Substitute.For<IOptionsMonitor<SiteOptions>>();
        monitor.CurrentValue.Returns(options);

        return CreateMiddleware(environmentName, monitor);
    }

    private static CustomHttpHeadersMiddleware CreateMiddleware(string environmentName, IOptionsMonitor<SiteOptions> options)
    {
        var environment = Substitute.For<IWebHostEnvironment>();
        environment.EnvironmentName.Returns(environmentName);

        var configuration = new ConfigurationBuilder().Build();

        return new((_) => Task.CompletedTask, environment, configuration, options);
    }

    private static async Task<IHeaderDictionary> InvokeAsync(
        CustomHttpHeadersMiddleware middleware,
        bool hasNonce = false,
        bool allowInlineStyles = false)
    {
        var response = new ResponseFeature();

        var features = new FeatureCollection();
        features.Set<IHttpRequestFeature>(new HttpRequestFeature());
        features.Set<IHttpResponseFeature>(response);

        var context = new DefaultHttpContext(features);

        if (hasNonce)
        {
            context.SetCspNonce(Nonce);
        }

        if (allowInlineStyles)
        {
            context.AllowInlineStyles();
        }

        await middleware.Invoke(context);
        await response.StartAsync();

        return context.Response.Headers;
    }

    private sealed class ResponseFeature : HttpResponseFeature
    {
        private readonly List<(Func<object, Task> Callback, object State)> _callbacks = [];

        public override void OnStarting(Func<object, Task> callback, object state)
            => _callbacks.Add((callback, state));

        public async Task StartAsync()
        {
            foreach ((var callback, object state) in _callbacks)
            {
                await callback(state);
            }
        }
    }
}
