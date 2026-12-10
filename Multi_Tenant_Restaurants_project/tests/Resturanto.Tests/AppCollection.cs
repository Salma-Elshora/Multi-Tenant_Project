namespace Resturanto.Tests;

/// <summary>
/// One shared application instance for every integration test.
/// SQL Server schema creation runs once, and tests inside the collection run sequentially.
/// </summary>
[CollectionDefinition(Name)]
public class AppCollection : IClassFixture<ResturantoFactory>
{
    public const string Name = "Resturanto app";
}
