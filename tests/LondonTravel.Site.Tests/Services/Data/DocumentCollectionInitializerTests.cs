// Copyright (c) Martin Costello, 2017. All rights reserved.
// Licensed under the Apache 2.0 license. See the LICENSE file in the project root for full license information.

using System.Net;
using MartinCostello.LondonTravel.Site.Options;
using Microsoft.Azure.Cosmos;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;

namespace MartinCostello.LondonTravel.Site.Services.Data;

public static class DocumentCollectionInitializerTests
{
    private const string CollectionName = "Users";

    [Fact]
    public static async Task EnsureCollectionExistsAsync_Only_Checks_Container_Exists_Once()
    {
        // Arrange
        var pending = new TaskCompletionSource<DatabaseResponse>();
        var database = CreateDatabase(HttpStatusCode.Created);
        var client = CreateClient((_) => pending.Task);

        var target = CreateInitializer();

        // Act
        var tasks = Enumerable.Range(0, 10)
            .Select((_) => target.EnsureCollectionExistsAsync(client, CollectionName, TestContext.Current.CancellationToken))
            .ToArray();

        pending.SetResult(CreateDatabaseResponse(database, HttpStatusCode.OK));

        bool[] actual = await Task.WhenAll(tasks);

        // Assert
        actual.ShouldAllBe((created) => created);

        // Act
        bool cached = await target.EnsureCollectionExistsAsync(client, CollectionName, TestContext.Current.CancellationToken);

        // Assert
        cached.ShouldBeTrue();

        await client.Received(1).CreateDatabaseIfNotExistsAsync(
            Arg.Any<string>(),
            Arg.Any<int?>(),
            Arg.Any<RequestOptions>(),
            Arg.Any<CancellationToken>());

        await database.Received(1).CreateContainerIfNotExistsAsync(
            Arg.Is<ContainerProperties>((p) => p.Id == CollectionName),
            Arg.Any<int?>(),
            Arg.Any<RequestOptions>(),
            Arg.Any<CancellationToken>());
    }

    [Fact]
    public static async Task EnsureCollectionExistsAsync_Returns_False_If_Container_Already_Exists()
    {
        // Arrange
        var database = CreateDatabase(HttpStatusCode.OK);
        var client = CreateClient((_) => Task.FromResult(CreateDatabaseResponse(database, HttpStatusCode.Created)));

        var target = CreateInitializer();

        // Act
        bool actual = await target.EnsureCollectionExistsAsync(client, CollectionName, TestContext.Current.CancellationToken);

        // Assert
        actual.ShouldBeFalse();
    }

    [Fact]
    public static async Task EnsureCollectionExistsAsync_Retries_If_Check_Fails_After_All_Callers_Cancel()
    {
        // Arrange
        var pending = new TaskCompletionSource<DatabaseResponse>();
        var database = CreateDatabase(HttpStatusCode.Created);

        var client = CreateClient(
            (_) => pending.Task,
            (_) => Task.FromResult(CreateDatabaseResponse(database, HttpStatusCode.OK)));

        var target = CreateInitializer();

        using var cts = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);

        // Act - The only caller stops waiting before the check completes
#pragma warning disable CA2025
        var cancelled = target.EnsureCollectionExistsAsync(client, CollectionName, cts.Token);
#pragma warning restore CA2025
        await cts.CancelAsync();

        // Assert
        await Should.ThrowAsync<OperationCanceledException>(() => cancelled);

        // Arrange - The check fails after there are no longer any callers waiting for it
        pending.SetException(new InvalidOperationException("Azure Cosmos DB is unavailable."));

        // Act
        bool actual = await target.EnsureCollectionExistsAsync(client, CollectionName, TestContext.Current.CancellationToken);

        // Assert
        actual.ShouldBeTrue();

        await client.Received(2).CreateDatabaseIfNotExistsAsync(
            Arg.Any<string>(),
            Arg.Any<int?>(),
            Arg.Any<RequestOptions>(),
            Arg.Any<CancellationToken>());
    }

    [Fact]
    public static async Task EnsureCollectionExistsAsync_Retries_If_Check_Fails()
    {
        // Arrange
        var database = CreateDatabase(HttpStatusCode.Created);

        var client = CreateClient(
            (_) => Task.FromException<DatabaseResponse>(new InvalidOperationException("Azure Cosmos DB is unavailable.")),
            (_) => Task.FromResult(CreateDatabaseResponse(database, HttpStatusCode.OK)));

        var target = CreateInitializer();

        // Act and Assert
        await Should.ThrowAsync<InvalidOperationException>(
            () => target.EnsureCollectionExistsAsync(client, CollectionName, TestContext.Current.CancellationToken));

        // Act
        bool actual = await target.EnsureCollectionExistsAsync(client, CollectionName, TestContext.Current.CancellationToken);

        // Assert
        actual.ShouldBeTrue();
    }

    private static DocumentCollectionInitializer CreateInitializer()
    {
        var options = new UserStoreOptions()
        {
            CollectionName = CollectionName,
            DatabaseName = "LondonTravel",
        };

        return new(options, NullLogger<DocumentCollectionInitializer>.Instance);
    }

    private static CosmosClient CreateClient(
        Func<NSubstitute.Core.CallInfo, Task<DatabaseResponse>> first,
        params Func<NSubstitute.Core.CallInfo, Task<DatabaseResponse>>[] subsequent)
    {
        var client = Substitute.For<CosmosClient>();

        client.CreateDatabaseIfNotExistsAsync(
                  Arg.Any<string>(),
                  Arg.Any<int?>(),
                  Arg.Any<RequestOptions>(),
                  Arg.Any<CancellationToken>())
              .Returns(first, subsequent);

        return client;
    }

    private static Database CreateDatabase(HttpStatusCode containerStatusCode)
    {
        var response = Substitute.For<ContainerResponse>();
        response.StatusCode.Returns(containerStatusCode);

        var database = Substitute.For<Database>();

        database.CreateContainerIfNotExistsAsync(
                    Arg.Any<ContainerProperties>(),
                    Arg.Any<int?>(),
                    Arg.Any<RequestOptions>(),
                    Arg.Any<CancellationToken>())
                .Returns(Task.FromResult(response));

        return database;
    }

    private static DatabaseResponse CreateDatabaseResponse(Database database, HttpStatusCode statusCode)
    {
        var response = Substitute.For<DatabaseResponse>();

        response.Database.Returns(database);
        response.StatusCode.Returns(statusCode);

        return response;
    }
}
