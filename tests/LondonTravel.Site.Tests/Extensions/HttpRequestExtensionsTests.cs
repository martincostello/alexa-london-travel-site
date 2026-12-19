// Copyright (c) Martin Costello, 2017. All rights reserved.
// Licensed under the Apache 2.0 license. See the LICENSE file in the project root for full license information.

using MartinCostello.LondonTravel.Site.Options;
using Microsoft.AspNetCore.Http;

namespace MartinCostello.LondonTravel.Site.Extensions;

public static class HttpRequestExtensionsTests
{
    [Theory]
    [InlineData("londontravel.local", null, "https://londontravel.local/")]
    [InlineData("londontravel.local", "/", "https://londontravel.local/")]
    [InlineData("londontravel.local", "/Help", "https://londontravel.local/help/")]
    [InlineData("londontravel.local:8443", "/help/", "https://londontravel.local:8443/help/")]
    [InlineData("LondonTravel.Local:443", "/account/register", "https://londontravel.local/account/register/")]
    public static void Canonical_Returns_Correct_Uri(string host, string? path, string expected)
    {
        // Arrange
        var request = CreateRequest();
        request.Host = new(host);
        request.Path = "/";
        request.QueryString = new("?foo=bar");

        // Act
        string actual = request.Canonical(path);

        // Assert
        actual.ShouldBe(expected);
    }

    [Fact]
    public static void Canonical_Uses_Request_Path_If_No_Path_Specified()
    {
        // Arrange
        var request = CreateRequest();
        request.Host = new("londontravel.local");
        request.Path = "/terms-of-service";

        // Act
        string actual = request.Canonical();

        // Assert
        actual.ShouldBe("https://londontravel.local/terms-of-service/");
    }

    [Fact]
    public static void CdnContent_Returns_Empty_String_If_No_Cdn()
    {
        // Arrange
        var request = CreateRequest();

        // Act and Assert
        request.CdnContent("no-cdn.png", null!).ShouldBe(string.Empty);
        request.CdnContent("no-cdn.png", new SiteOptions()).ShouldBe(string.Empty);
        request.CdnContent("no-cdn.png", new SiteOptions() { ExternalLinks = new() }).ShouldBe(string.Empty);
    }

    [Fact]
    public static void CdnContent_Returns_Correct_Url()
    {
        // Arrange
        var options = CreateOptions("https://cdn.londontravel.local/");
        var request = CreateRequest();

        // Act
        string actual = request.CdnContent("correct-url.png", options);

        // Assert
        actual.ShouldBe($"https://cdn.londontravel.local/london-travel_correct-url.png?v={GitMetadata.Commit}");
    }

    [Fact]
    public static void CdnContent_Caches_Url_For_Cdn()
    {
        // Arrange
        var options = CreateOptions("https://cdn.londontravel.local/");
        var request = CreateRequest();

        // Act
        string first = request.CdnContent("cached.png", options);
        string second = request.CdnContent("cached.png", options);

        // Assert
        second.ShouldBeSameAs(first);

        // Arrange - Simulate the configuration being reloaded with a different CDN
        options = CreateOptions("https://other-cdn.londontravel.local/");

        // Act
        string third = request.CdnContent("cached.png", options);
        string fourth = request.CdnContent("cached.png", options);

        // Assert
        third.ShouldBe($"https://other-cdn.londontravel.local/london-travel_cached.png?v={GitMetadata.Commit}");
        fourth.ShouldBeSameAs(third);
    }

    [Theory]
    [InlineData("", "", "https://cdn.londontravel.local/london-travel_")]
    [InlineData("", "~/relative.png", "https://cdn.londontravel.local/london-travel_relative.png")]
    [InlineData("/base", "~/relative.png", "https://cdn.londontravel.local/london-travel_base/relative.png")]
    [InlineData("/other", "~/relative.png", "https://cdn.londontravel.local/london-travel_other/relative.png")]
    public static void CdnContent_Returns_Correct_Url_For_Paths_That_Depend_On_The_Request(
        string pathBase,
        string contentPath,
        string expected)
    {
        // Arrange
        var options = CreateOptions("https://cdn.londontravel.local/");

        var request = CreateRequest();
        request.PathBase = pathBase;

        // Act
        string actual = request.CdnContent(contentPath, options);

        // Assert
        actual.ShouldBe($"{expected}?v={GitMetadata.Commit}");
    }

    private static SiteOptions CreateOptions(string cdn)
        => new() { ExternalLinks = new() { Cdn = new(cdn) } };

    private static HttpRequest CreateRequest()
        => new DefaultHttpContext().Request;
}
