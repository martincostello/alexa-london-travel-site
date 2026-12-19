// Copyright (c) Martin Costello, 2017. All rights reserved.
// Licensed under the Apache 2.0 license. See the LICENSE file in the project root for full license information.

using MartinCostello.LondonTravel.Site.Services.Data;
using Microsoft.AspNetCore.Hosting;
using Microsoft.Azure.Cosmos;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace MartinCostello.LondonTravel.Site.Integration;

/// <summary>
/// A class containing tests for the configuration of the <see cref="CosmosClient"/>.
/// </summary>
/// <param name="fixture">The fixture to use.</param>
/// <param name="outputHelper">The <see cref="ITestOutputHelper"/> to use.</param>
public class CosmosClientTests(TestServerFixture fixture, ITestOutputHelper outputHelper) : IntegrationTest(fixture, outputHelper)
{
    [Fact]
    public void Client_Is_Configured_Correctly()
    {
        // Arrange
        using var factory = Fixture.WithWebHostBuilder(
            (builder) => builder.ConfigureAppConfiguration(
                (configuration) => configuration.AddInMemoryCollection(
                    [KeyValuePair.Create<string, string?>("Site:Authentication:UserStore:CurrentLocation", string.Empty)])));

        // Act
        var actual = factory.Services.GetRequiredService<CosmosClient>();

        // Assert
        actual.ShouldNotBeNull();
        actual.ClientOptions.ApplicationName.ShouldEndWith("london-travel");
        actual.ClientOptions.RequestTimeout.ShouldBe(TimeSpan.FromSeconds(15));
        actual.ClientOptions.UseSystemTextJsonSerializerWithOptions.ShouldBeSameAs(DocumentJsonSerializerContext.SerializerOptions);
    }
}
