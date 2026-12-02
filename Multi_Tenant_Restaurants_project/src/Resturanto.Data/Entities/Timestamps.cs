namespace Resturanto.Data.Entities;

/// <summary>Entities that record when they were created. Filled automatically by AppDbContext.</summary>
public interface IHasCreatedAt
{
    DateTime CreatedAt { get; set; }
}

/// <summary>Entities that record the last change. Filled automatically by AppDbContext.</summary>
public interface IHasUpdatedAt
{
    DateTime? UpdatedAt { get; set; }
}