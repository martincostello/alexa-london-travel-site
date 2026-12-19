// Copyright (c) Martin Costello, 2017. All rights reserved.
// Licensed under the Apache 2.0 license. See the LICENSE file in the project root for full license information.

using System.Diagnostics.CodeAnalysis;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.Json.Serialization.Metadata;
using MartinCostello.LondonTravel.Site.Identity;

namespace MartinCostello.LondonTravel.Site.Services.Data;

/// <summary>
/// A class representing the JSON serialization context for the documents stored in Azure Cosmos DB.
/// </summary>
[ExcludeFromCodeCoverage]
[JsonSerializable(typeof(LondonTravelUser))]
internal sealed partial class DocumentJsonSerializerContext : JsonSerializerContext
{
    /// <summary>
    /// The lazily-initialized <see cref="JsonSerializerOptions"/> to use to serialize documents.
    /// </summary>
    /// <remarks>
    /// The options are created lazily as the order in which the static members of the
    /// different parts of the class, including <see cref="Default"/>, are initialized is undefined.
    /// </remarks>
    private static readonly Lazy<JsonSerializerOptions> _serializerOptions = new(() => new()
    {
        TypeInfoResolver = JsonTypeInfoResolver.Combine(Default, new DefaultJsonTypeInfoResolver()),
    });

    /// <summary>
    /// Gets the <see cref="JsonSerializerOptions"/> to use to serialize documents.
    /// </summary>
    /// <remarks>
    /// The source-generated metadata is used for the document types, with reflection as
    /// the fallback for any other types that the Azure Cosmos DB SDK needs to serialize.
    /// </remarks>
    internal static JsonSerializerOptions SerializerOptions => _serializerOptions.Value;
}
