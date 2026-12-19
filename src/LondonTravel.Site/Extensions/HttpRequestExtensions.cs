// Copyright (c) Martin Costello, 2017. All rights reserved.
// Licensed under the Apache 2.0 license. See the LICENSE file in the project root for full license information.

using System.Collections.Concurrent;
using MartinCostello.LondonTravel.Site.Options;

namespace MartinCostello.LondonTravel.Site.Extensions;

/// <summary>
/// A class containing extension methods for the <see cref="HttpRequest"/> class. This class cannot be inherited.
/// </summary>
public static class HttpRequestExtensions
{
    /// <summary>
    /// A cache of the CDN URLs for content paths and the CDN they were built for. This field is read-only.
    /// </summary>
    private static readonly ConcurrentDictionary<string, (Uri Cdn, string Url)> _cdnContent = new(StringComparer.Ordinal);

    /// <summary>
    /// Returns the canonical URI for the specified HTTP request with the optional path.
    /// </summary>
    /// <param name="request">The HTTP request to get the canonical URI from.</param>
    /// <param name="path">The optional path to get the canonical URI for.</param>
    /// <returns>
    /// The canonical URI to use for the specified HTTP request.
    /// </returns>
    public static string Canonical(this HttpRequest request, string? path = null)
    {
        var host = request.Host;

        var builder = new UriBuilder()
        {
            Host = host.Host,
        };

        if (host.Port is { } port)
        {
            builder.Port = port;
        }

        builder.Path = path ?? request.Path;
        builder.Query = string.Empty;
        builder.Scheme = Uri.UriSchemeHttps;

        string canonicalUri = builder.Uri.AbsoluteUri.ToLowerOrdinal();

        if (!canonicalUri.EndsWith('/', StringComparison.Ordinal))
        {
            canonicalUri += "/";
        }

        return canonicalUri;
    }

    /// <summary>
    /// Converts a virtual (relative) path to an CDN absolute URI, if configured.
    /// </summary>
    /// <param name="value">The <see cref="HttpRequest"/>.</param>
    /// <param name="contentPath">The virtual path of the content.</param>
    /// <param name="options">The current site configuration.</param>
    /// <returns>The CDN absolute URI, if configured; otherwise the application absolute URI.</returns>
    public static string CdnContent(this HttpRequest value, string contentPath, SiteOptions options)
    {
        var cdn = options?.ExternalLinks?.Cdn;

        if (cdn == null)
        {
            return string.Empty;
        }

        if (string.IsNullOrEmpty(contentPath) || contentPath[0] == '~')
        {
            return BuildCdnContent(value, cdn, contentPath);
        }

        if (_cdnContent.TryGetValue(contentPath, out var cached) && ReferenceEquals(cached.Cdn, cdn))
        {
            return cached.Url;
        }

        string url = BuildCdnContent(value, cdn, contentPath);

        _cdnContent[contentPath] = (cdn, url);

        return url;
    }

    /// <summary>
    /// Converts a virtual (relative) path to a relative URI.
    /// </summary>
    /// <param name="request">The <see cref="HttpRequest"/>.</param>
    /// <param name="contentPath">The virtual path of the content.</param>
    /// <param name="appendVersion">Whether to append a version to the URL.</param>
    /// <returns>The relatve URI to the content.</returns>
    public static string? Content(this HttpRequest request, string? contentPath, bool appendVersion = true)
    {
        string? result = string.Empty;

        if (!string.IsNullOrEmpty(contentPath))
        {
            if (contentPath[0] == '~')
            {
                var segment = new PathString(contentPath[1..]);
                var applicationPath = request.PathBase;

                var path = applicationPath.Add(segment);
                result = path.Value;
            }
            else
            {
                result = contentPath;
            }
        }

        if (appendVersion)
        {
            result += $"?v={GitMetadata.Commit}";
        }

        return result;
    }

    /// <summary>
    /// Builds the CDN URL for the specified resource.
    /// </summary>
    /// <param name="request">The current HTTP request.</param>
    /// <param name="cdn">The base URI of the CDN.</param>
    /// <param name="contentPath">The path of the content to get the CDN URL for.</param>
    /// <returns>
    /// The CDN URL for the specified resource.
    /// </returns>
    private static string BuildCdnContent(HttpRequest request, Uri cdn, string contentPath)
        => $"{cdn}london-travel_{request.Content(contentPath)?.TrimStart('/')}";
}
