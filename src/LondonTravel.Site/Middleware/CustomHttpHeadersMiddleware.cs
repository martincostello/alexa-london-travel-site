// Copyright (c) Martin Costello, 2017. All rights reserved.
// Licensed under the Apache 2.0 license. See the LICENSE file in the project root for full license information.

using MartinCostello.LondonTravel.Site.Extensions;
using MartinCostello.LondonTravel.Site.Options;
using Microsoft.Extensions.Options;
using Microsoft.Net.Http.Headers;

namespace MartinCostello.LondonTravel.Site.Middleware;

/// <summary>
/// A class representing middleware for adding custom HTTP response headers. This class cannot be inherited.
/// </summary>
/// <remarks>
/// Initializes a new instance of the <see cref="CustomHttpHeadersMiddleware"/> class.
/// </remarks>
/// <param name="next">The delegate for the next part of the pipeline.</param>
/// <param name="environment">The current hosting environment.</param>
/// <param name="config">The current configuration.</param>
/// <param name="options">The current site configuration options.</param>
public sealed class CustomHttpHeadersMiddleware(
    RequestDelegate next,
    IWebHostEnvironment environment,
    IConfiguration config,
    IOptionsMonitor<SiteOptions> options)
{
    /// <summary>
    /// The name of the current machine. This field is read-only.
    /// </summary>
    private static readonly string _machineName = Environment.MachineName;

    /// <summary>
    /// The options snapshot to use. This field is read-only.
    /// </summary>
    private readonly IOptionsMonitor<SiteOptions> _options = options;

    /// <summary>
    /// The current <c>Expect-CT</c> HTTP response header value. This field is read-only.
    /// </summary>
    private readonly string _expectCTValue = BuildExpectCT(options.CurrentValue);

    /// <summary>
    /// The name of the current hosting environment. This field is read-only.
    /// </summary>
    private readonly string _environmentName = config.AzureEnvironment();

    /// <summary>
    /// Whether the current hosting environment is production. This field is read-only.
    /// </summary>
    private readonly bool _isProduction = environment.IsProduction();

    /// <summary>
    /// The pre-computed content security policy that does not contain any request-specific content.
    /// </summary>
    private volatile ContentSecurityPolicyTemplate? _contentSecurityPolicy;

    /// <summary>
    /// The cached delegate to use to apply the HTTP response headers.
    /// </summary>
    private Func<object, Task>? _onStarting;

    /// <summary>
    /// Invokes the middleware asynchronously.
    /// </summary>
    /// <param name="context">The current HTTP context.</param>
    /// <returns>
    /// A <see cref="Task"/> representing the actions performed by the middleware.
    /// </returns>
    public Task Invoke(HttpContext context)
    {
        context.Response.OnStarting(_onStarting ??= ApplyHeaders, context);
        return next(context);
    }

    /// <summary>
    /// Builds the value to use for the <c>Expect-CT</c> HTTP response header.
    /// </summary>
    /// <param name="options">The current site configuration options.</param>
    /// <returns>
    /// A <see cref="string"/> containing the <c>Expect-CT</c> value to use.
    /// </returns>
    private static string BuildExpectCT(SiteOptions options)
    {
        if (options == null)
        {
            return string.Empty;
        }

        var builder = new StringBuilder();

        bool enforce = options.CertificateTransparency?.Enforce is true;

        if (enforce)
        {
            builder.Append("enforce; ");
        }

        builder.AppendFormat(
            CultureInfo.InvariantCulture,
            "max-age={0};",
            (int)(options.CertificateTransparency?.MaxAge.TotalSeconds ?? default));

        if (enforce && options.ExternalLinks?.Reports?.ExpectCTEnforce is { } enforceUri)
        {
            builder.Append(" report-uri ");
            builder.Append(enforceUri);
        }
        else if (options.ExternalLinks?.Reports?.ExpectCTReportOnly is { } reportUri)
        {
            builder.Append(" report-uri ");
            builder.Append(reportUri);
        }

        return builder.ToString();
    }

    /// <summary>
    /// Gets the CDN origin to use for the Content Security Policy.
    /// </summary>
    /// <param name="options">The current site options.</param>
    /// <returns>
    /// The origin to use for the CDN, if any.
    /// </returns>
    private static string GetCdnOriginForContentSecurityPolicy(SiteOptions options)
    {
        return GetOriginForContentSecurityPolicy(options?.ExternalLinks?.Cdn);
    }

    /// <summary>
    /// Gets the origin to use for the Content Security Policy from the specified URI.
    /// </summary>
    /// <param name="baseUri">The base URI to get the origin for.</param>
    /// <returns>
    /// The origin to use for the URI, if any.
    /// </returns>
    private static string GetOriginForContentSecurityPolicy(Uri? baseUri)
    {
        if (baseUri == null)
        {
            return string.Empty;
        }

        var builder = new StringBuilder(baseUri.Host);

        if (!baseUri.IsDefaultPort)
        {
            builder.Append(':');
            builder.Append(baseUri.Port);
        }

        return builder.ToString();
    }

    /// <summary>
    /// Builds the static Content Security Policy to use for the website.
    /// </summary>
    /// <param name="options">The current site options.</param>
    /// <returns>
    /// A <see cref="string"/> containing the static Content Security Policy to use.
    /// </returns>
    private static string BuildStaticContentSecurityPolicy(SiteOptions options)
    {
        string? cdn = GetCdnOriginForContentSecurityPolicy(options);

        var policies = new Dictionary<string, IList<string>>()
        {
            ["default-src"] = [Csp.Self, Csp.Data],
            ["img-src"] = [Csp.Self, Csp.Data, cdn],
            ["font-src"] = [Csp.Self],
            ["connect-src"] = [Csp.Self, cdn],
            ["media-src"] = [Csp.None],
            ["object-src"] = [Csp.None],
            ["child-src"] = [Csp.Self],
            ["frame-ancestors"] = [Csp.None],
            ["form-action"] = [Csp.Self],
            ["block-all-mixed-content"] = [],
            ["base-uri"] = [Csp.Self],
            ["manifest-src"] = [Csp.Self],
            ["worker-src"] = [Csp.Self],
        };

        var builder = new StringBuilder();

        foreach (var pair in policies)
        {
            AppendDirective(builder, pair.Key, pair.Value, options);
        }

        if (options?.ExternalLinks?.Reports?.ContentSecurityPolicy is { } reportUri)
        {
            builder.Append(CultureInfo.InvariantCulture, $"report-uri {reportUri};");
        }

        return builder.ToString();
    }

    /// <summary>
    /// Appends a Content Security Policy directive to the specified <see cref="StringBuilder"/>.
    /// </summary>
    /// <param name="builder">The <see cref="StringBuilder"/> to append the directive to.</param>
    /// <param name="name">The name of the directive.</param>
    /// <param name="origins">The built-in origins for the directive.</param>
    /// <param name="options">The current site options.</param>
    private static void AppendDirective(StringBuilder builder, string name, IEnumerable<string> origins, SiteOptions options)
    {
        builder.Append(name);

        if (options?.ContentSecurityPolicyOrigins != null &&
            options.ContentSecurityPolicyOrigins.TryGetValue(name, out var configOrigins))
        {
            origins = origins.Concat(configOrigins);
        }

        foreach (string origin in origins.Where((p) => !string.IsNullOrWhiteSpace(p)).Distinct())
        {
            builder.Append(' ');
            builder.Append(origin);
        }

        builder.Append(';');
    }

    /// <summary>
    /// Applies the custom HTTP response headers to the response for the specified HTTP context.
    /// </summary>
    /// <param name="state">The current <see cref="HttpContext"/>.</param>
    /// <returns>
    /// A <see cref="Task"/> representing the operation to apply the headers.
    /// </returns>
    private Task ApplyHeaders(object state)
    {
        var context = (HttpContext)state;
        var headers = context.Response.Headers;

        headers.Remove(HeaderNames.Server);
        headers.Remove(HeaderNames.XPoweredBy);

        headers["Cross-Origin-Embedder-Policy"] = "unsafe-none";
        headers["Cross-Origin-Opener-Policy"] = "same-origin";
        headers["Cross-Origin-Resource-Policy"] = "same-origin";
        headers["Permissions-Policy"] = "accelerometer=(), camera=(), geolocation=(), gyroscope=(), magnetometer=(), microphone=(), payment=(), usb=()";
        headers["Referrer-Policy"] = "no-referrer-when-downgrade";
        headers.XContentTypeOptions = "nosniff";
        headers["X-Download-Options"] = "noopen";
        headers.XXSSProtection = "1; mode=block";

        // Middleware (e.g. Identity) may have already set X-Frame-Options
        headers.XFrameOptions = "DENY";

        string? nonce = context.GetCspNonce();

        if (nonce != null)
        {
            headers["x-csp-nonce"] = nonce;
        }

        bool allowInlineStyles = context.InlineStylesAllowed();

        string cspReport = BuildContentSecurityPolicy(nonce, allowInlineStyles);
        string csp = cspReport;

        if (_isProduction)
        {
            csp = string.Concat(cspReport, "upgrade-insecure-requests");
        }

        headers.ContentSecurityPolicy = csp;
        headers.ContentSecurityPolicyReportOnly = cspReport;

        if (context.Request.IsHttps)
        {
            headers["Expect-CT"] = _expectCTValue;
        }

        headers["NEL"] = /*lang=json,strict*/@"{""report_to"":""default"",""max_age"":31536000,""include_subdomains"":false}";

#if DEBUG
        headers["X-Debug"] = "true";
#endif

        if (_environmentName != null)
        {
            headers["X-Environment"] = _environmentName;
        }

        headers["X-Instance"] = _machineName;
        headers["X-Request-Id"] = context.TraceIdentifier;
        headers["X-Revision"] = GitMetadata.Commit;
        headers.XUACompatible = "IE=edge";

        if (!headers.ContainsKey(HeaderNames.Pragma))
        {
            headers.Pragma = "no-cache";
        }

        return Task.CompletedTask;
    }

    /// <summary>
    /// Builds the Content Security Policy to use for the website.
    /// </summary>
    /// <param name="nonce">The nonce value to use, if any.</param>
    /// <param name="allowInlineStyles">Whether to allow the use of inline styles.</param>
    /// <returns>
    /// A <see cref="string"/> containing the Content Security Policy to use.
    /// </returns>
    private string BuildContentSecurityPolicy(string? nonce, bool allowInlineStyles)
    {
        var options = _options.CurrentValue;
        var template = _contentSecurityPolicy;

        if (template is null || !ReferenceEquals(template.Options, options))
        {
            _contentSecurityPolicy = template = new(options, _isProduction);
        }

        return template.Build(nonce, allowInlineStyles);
    }

    /// <summary>
    /// A class containing Content Security Policy constants.
    /// </summary>
    private static class Csp
    {
        /// <summary>
        /// The origin for a data URI.
        /// </summary>
        internal const string Data = "data:";

        /// <summary>
        /// The directive to allow no origins.
        /// </summary>
        internal const string None = "'none'";

        /// <summary>
        /// The origin for the site itself.
        /// </summary>
        internal const string Self = "'self'";

        /// <summary>
        /// The directive to allow inline content.
        /// </summary>
        internal const string UnsafeInline = "'unsafe-inline'";
    }

    /// <summary>
    /// A class representing a Content Security Policy where everything except any
    /// nonce has been computed in advance, so that the only work required for each
    /// HTTP request is at most a single string concatenation. This class cannot be inherited.
    /// </summary>
    private sealed class ContentSecurityPolicyTemplate
    {
        /// <summary>
        /// The placeholder used to find where the nonce is inserted into the policy.
        /// </summary>
        private const string NoncePlaceholder = "'nonce-{0}'";

        private readonly string _withoutNonce;
        private readonly string _withoutNonceInlineStyles;
        private readonly string[] _withNonce;
        private readonly string[] _withNonceInlineStyles;

        internal ContentSecurityPolicyTemplate(SiteOptions options, bool isProduction)
        {
            Options = options;

            string basePolicy = BuildStaticContentSecurityPolicy(options);

            _withoutNonce = Build(basePolicy, options, isProduction, hasNonce: false, allowInlineStyles: false);
            _withoutNonceInlineStyles = Build(basePolicy, options, isProduction, hasNonce: false, allowInlineStyles: true);
            _withNonce = Build(basePolicy, options, isProduction, hasNonce: true, allowInlineStyles: false).Split(NoncePlaceholder);
            _withNonceInlineStyles = Build(basePolicy, options, isProduction, hasNonce: true, allowInlineStyles: true).Split(NoncePlaceholder);
        }

        /// <summary>
        /// Gets the options the template was created from.
        /// </summary>
        internal SiteOptions Options { get; }

        /// <summary>
        /// Builds the Content Security Policy for the specified nonce, if any.
        /// </summary>
        /// <param name="nonce">The nonce value to use, if any.</param>
        /// <param name="allowInlineStyles">Whether to allow the use of inline styles.</param>
        /// <returns>
        /// A <see cref="string"/> containing the Content Security Policy to use.
        /// </returns>
        internal string Build(string? nonce, bool allowInlineStyles)
        {
            if (nonce is null)
            {
                return allowInlineStyles ? _withoutNonceInlineStyles : _withoutNonce;
            }

            string[] parts = allowInlineStyles ? _withNonceInlineStyles : _withNonce;

            // The nonce is used for scripts, and for styles unless inline styles are allowed
            return parts.Length switch
            {
                2 => string.Concat(parts[0], "'nonce-", nonce, "'", parts[1]),
                3 => string.Concat(parts[0], "'nonce-", nonce, "'", parts[1], "'nonce-", nonce, "'", parts[2]),
                _ => string.Join($"'nonce-{nonce}'", parts),
            };
        }

        private static string Build(
            string basePolicy,
            SiteOptions options,
            bool isProduction,
            bool hasNonce,
            bool allowInlineStyles)
        {
            List<string> scriptDirectives = [Csp.Self];
            List<string> styleDirectives = [Csp.Self];

            if (allowInlineStyles)
            {
                styleDirectives.Add(Csp.UnsafeInline);
            }

            if (hasNonce)
            {
                scriptDirectives.Add(NoncePlaceholder);

                // Unsafe inline does not work if a nonce is present
                if (!allowInlineStyles)
                {
                    styleDirectives.Add(NoncePlaceholder);
                }
            }
            else if (!isProduction)
            {
                // Fix developer exception pages
                scriptDirectives.Add(Csp.UnsafeInline);

                // Prevent duplicate directives
                if (!styleDirectives.Contains(Csp.UnsafeInline))
                {
                    styleDirectives.Add(Csp.UnsafeInline);
                }
            }

            var builder = new StringBuilder(basePolicy);

            AppendDirective(builder, "script-src", scriptDirectives, options);
            AppendDirective(builder, "style-src", styleDirectives, options);

            return builder.ToString();
        }
    }
}
