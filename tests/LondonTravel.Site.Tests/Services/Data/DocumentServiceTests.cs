// Copyright (c) Martin Costello, 2017. All rights reserved.
// Licensed under the Apache 2.0 license. See the LICENSE file in the project root for full license information.

using System.Net;
using MartinCostello.LondonTravel.Site.Identity;
using MartinCostello.LondonTravel.Site.Options;
using Microsoft.Azure.Cosmos;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;
using NSubstitute.ExceptionExtensions;

namespace MartinCostello.LondonTravel.Site.Services.Data;

public static class DocumentServiceTests
{
    private const string CollectionName = "Users";
    private const string DatabaseName = "LondonTravel";

    [Fact]
    public static async Task CreateAsync_Creates_Document_Without_Returning_Content()
    {
        // Arrange
        var container = Substitute.For<Container>();

        container.CreateItemAsync(
                     Arg.Any<LondonTravelUser>(),
                     Arg.Any<PartitionKey?>(),
                     Arg.Any<ItemRequestOptions>(),
                     Arg.Any<CancellationToken>())
                 .Returns(Task.FromResult(Substitute.For<ItemResponse<LondonTravelUser>>()));

        var target = CreateService(container);
        var user = new LondonTravelUser();

        // Act
        string actual = await target.CreateAsync(user);

        // Assert
        actual.ShouldNotBeNullOrWhiteSpace();
        Guid.TryParse(actual, out _).ShouldBeTrue();
        user.Id.ShouldBe(actual);

        await container.Received(1).CreateItemAsync(
            user,
            Arg.Any<PartitionKey?>(),
            Arg.Is<ItemRequestOptions>((p) => p.EnableContentResponseOnWrite == false),
            Arg.Any<CancellationToken>());
    }

    [Fact]
    public static async Task DeleteAsync_Returns_True_If_Document_Deleted()
    {
        // Arrange
        var response = Substitute.For<ItemResponse<LondonTravelUser>>();
        response.StatusCode.Returns(HttpStatusCode.NoContent);

        var container = Substitute.For<Container>();

        container.DeleteItemAsync<LondonTravelUser>(
                     "my-id",
                     PartitionKey.None,
                     Arg.Any<ItemRequestOptions>(),
                     Arg.Any<CancellationToken>())
                 .Returns(Task.FromResult(response));

        var target = CreateService(container);

        // Act
        bool actual = await target.DeleteAsync("my-id");

        // Assert
        actual.ShouldBeTrue();
    }

    [Fact]
    public static async Task DeleteAsync_Returns_False_If_Document_Not_Found()
    {
        // Arrange
        var container = Substitute.For<Container>();

        container.DeleteItemAsync<LondonTravelUser>(
                     "my-id",
                     PartitionKey.None,
                     Arg.Any<ItemRequestOptions>(),
                     Arg.Any<CancellationToken>())
                 .ThrowsAsync(CreateException(HttpStatusCode.NotFound));

        var target = CreateService(container);

        // Act
        bool actual = await target.DeleteAsync("my-id");

        // Assert
        actual.ShouldBeFalse();
    }

    [Fact]
    public static async Task GetAsync_Returns_Document_If_Found()
    {
        // Arrange
        var expected = new LondonTravelUser() { Id = "my-id" };

        var response = Substitute.For<ItemResponse<LondonTravelUser>>();
        response.Resource.Returns(expected);

        var container = Substitute.For<Container>();

        container.ReadItemAsync<LondonTravelUser>(
                     "my-id",
                     PartitionKey.None,
                     Arg.Any<ItemRequestOptions>(),
                     Arg.Any<CancellationToken>())
                 .Returns(Task.FromResult(response));

        var target = CreateService(container);

        // Act
        var actual = await target.GetAsync("my-id");

        // Assert
        actual.ShouldBeSameAs(expected);
    }

    [Fact]
    public static async Task GetAsync_Returns_Null_If_Document_Not_Found()
    {
        // Arrange
        var container = Substitute.For<Container>();

        container.ReadItemAsync<LondonTravelUser>(
                     "my-id",
                     PartitionKey.None,
                     Arg.Any<ItemRequestOptions>(),
                     Arg.Any<CancellationToken>())
                 .ThrowsAsync(CreateException(HttpStatusCode.NotFound));

        var target = CreateService(container);

        // Act
        var actual = await target.GetAsync("my-id");

        // Assert
        actual.ShouldBeNull();
    }

    [Fact]
    public static async Task GetDocumentCountAsync_Returns_Count()
    {
        // Arrange
        using var iterator = Substitute.For<FeedIterator<int>>();

        iterator.HasMoreResults.Returns(true);
        iterator.ReadNextAsync(Arg.Any<CancellationToken>())
                .Returns((_) => Task.FromResult(CreateFeedResponse([42])));

        var container = Substitute.For<Container>();

        container.GetItemQueryIterator<int>(
                     "SELECT VALUE COUNT(1) FROM c",
                     Arg.Any<string>(),
                     Arg.Is<QueryRequestOptions>((p) => p.PartitionKey == PartitionKey.None))
                 .Returns(iterator);

        var target = CreateService(container);

        // Act
        long actual = await target.GetDocumentCountAsync();

        // Assert
        actual.ShouldBe(42);
    }

    [Fact]
    public static async Task GetDocumentCountAsync_Returns_Zero_If_No_Results()
    {
        // Arrange
        using var iterator = Substitute.For<FeedIterator<int>>();
        iterator.HasMoreResults.Returns(false);

        var container = Substitute.For<Container>();

        container.GetItemQueryIterator<int>(
                     Arg.Any<string>(),
                     Arg.Any<string>(),
                     Arg.Any<QueryRequestOptions>())
                 .Returns(iterator);

        var target = CreateService(container);

        // Act
        long actual = await target.GetDocumentCountAsync();

        // Assert
        actual.ShouldBe(0);
    }

    [Fact]
    public static async Task ReplaceAsync_Replaces_Document_And_Updates_ETag()
    {
        // Arrange
        var response = Substitute.For<ItemResponse<LondonTravelUser>>();
        response.ETag.Returns("new-etag");

        var container = Substitute.For<Container>();

        container.ReplaceItemAsync(
                     Arg.Any<LondonTravelUser>(),
                     Arg.Any<string>(),
                     Arg.Any<PartitionKey?>(),
                     Arg.Any<ItemRequestOptions>(),
                     Arg.Any<CancellationToken>())
                 .Returns(Task.FromResult(response));

        var target = CreateService(container);
        var user = new LondonTravelUser() { Id = "my-id", ETag = "old-etag" };

        // Act
        var actual = await target.ReplaceAsync(user, "old-etag");

        // Assert
        actual.ShouldNotBeNull();
        actual.ShouldBeSameAs(user);
        actual.ETag.ShouldBe("new-etag");

        await container.Received(1).ReplaceItemAsync(
            user,
            "my-id",
            Arg.Any<PartitionKey?>(),
            Arg.Is<ItemRequestOptions>((p) => p.EnableContentResponseOnWrite == false && p.IfMatchEtag == "old-etag"),
            Arg.Any<CancellationToken>());
    }

    [Fact]
    public static async Task ReplaceAsync_Returns_Null_If_ETag_Does_Not_Match()
    {
        // Arrange
        var container = Substitute.For<Container>();

        container.ReplaceItemAsync(
                     Arg.Any<LondonTravelUser>(),
                     Arg.Any<string>(),
                     Arg.Any<PartitionKey?>(),
                     Arg.Any<ItemRequestOptions>(),
                     Arg.Any<CancellationToken>())
                 .ThrowsAsync(CreateException(HttpStatusCode.PreconditionFailed));

        var target = CreateService(container);
        var user = new LondonTravelUser() { Id = "my-id", ETag = "old-etag" };

        // Act
        var actual = await target.ReplaceAsync(user, "old-etag");

        // Assert
        actual.ShouldBeNull();
        user.ETag.ShouldBe("old-etag");
    }

    private static CosmosException CreateException(HttpStatusCode statusCode)
        => new("Error", statusCode, 0, "activity-id", 1);

    private static FeedResponse<T> CreateFeedResponse<T>(IList<T> items)
    {
        var response = Substitute.For<FeedResponse<T>>();

        response.Resource.Returns(items);
        response.GetEnumerator().Returns((_) => items.GetEnumerator());

        return response;
    }

    private static DocumentService CreateService(Container container)
    {
        var options = new UserStoreOptions()
        {
            CollectionName = CollectionName,
            DatabaseName = DatabaseName,
        };

        var client = Substitute.For<CosmosClient>();
        client.GetContainer(DatabaseName, CollectionName).Returns(container);

        var initializer = Substitute.For<IDocumentCollectionInitializer>();

        return new(client, initializer, options, NullLogger<DocumentService>.Instance);
    }
}
