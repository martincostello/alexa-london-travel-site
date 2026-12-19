// Copyright (c) Martin Costello, 2017. All rights reserved.
// Licensed under the Apache 2.0 license. See the LICENSE file in the project root for full license information.

using System.Text.Json;
using MartinCostello.LondonTravel.Site.Identity;

namespace MartinCostello.LondonTravel.Site.Services.Data;

public static class DocumentJsonSerializerContextTests
{
    [Fact]
    public static void SerializerOptions_Uses_Source_Generation_For_Users()
    {
        // Act
        var actual = DocumentJsonSerializerContext.SerializerOptions.GetTypeInfo<LondonTravelUser>();

        // Assert
        actual.ShouldNotBeNull();
        actual.OriginatingResolver.ShouldBeSameAs(DocumentJsonSerializerContext.Default);
    }

    [Fact]
    public static void SerializerOptions_Can_Serialize_Other_Types()
    {
        // Act
        string actual = JsonSerializer.Serialize(new[] { 1, 2, 3 }, DocumentJsonSerializerContext.SerializerOptions);

        // Assert
        actual.ShouldBe("[1,2,3]");
    }

    [Fact]
    public static void SerializerOptions_Serializes_Users_Same_As_Default_Options()
    {
        // Arrange
        var user = new LondonTravelUser()
        {
            AlexaToken = "alexa-token",
            CreatedAt = new DateTime(2017, 02, 04, 12, 34, 56, DateTimeKind.Utc),
            Email = "john.smith@londontravel.local",
            EmailConfirmed = true,
            EmailNormalized = "JOHN.SMITH@LONDONTRAVEL.LOCAL",
            ETag = "\"the-etag\"",
            FavoriteLines = ["district", "northern"],
            GivenName = "John",
            Id = "my-id",
            Logins = [new() { LoginProvider = "google", ProviderDisplayName = "Google", ProviderKey = "google-key" }],
            RoleClaims = [new() { ClaimType = "role", Id = "role-id", Issuer = "issuer", Value = "ADMINISTRATOR", ValueType = "string" }],
            SecurityStamp = "security-stamp",
            Surname = "Smith",
            Timestamp = 1486211696,
            UserName = "john.smith",
            UserNameNormalized = "JOHN.SMITH",
        };

        string expected = JsonSerializer.Serialize(user, JsonSerializerOptions.Default);

        // Act
        string json = JsonSerializer.Serialize(user, DocumentJsonSerializerContext.SerializerOptions);
        var actual = JsonSerializer.Deserialize<LondonTravelUser>(json, DocumentJsonSerializerContext.SerializerOptions);

        // Assert
        json.ShouldBe(expected);

        actual.ShouldNotBeNull();
        JsonSerializer.Serialize(actual, JsonSerializerOptions.Default).ShouldBe(expected);
    }
}
