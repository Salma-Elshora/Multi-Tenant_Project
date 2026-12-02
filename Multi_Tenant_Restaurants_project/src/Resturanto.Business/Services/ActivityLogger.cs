using Microsoft.EntityFrameworkCore;
using Resturanto.Data;
using Resturanto.Data.Entities;

namespace Resturanto.Business.Services;

/// <summary>Writes the audit rows shown on the platform activity page.</summary>
public class ActivityLogger
{
    private readonly AppDbContext _db;

    public ActivityLogger(AppDbContext db)
    {
        _db = db;
    }

    /// <summary>
    /// Adds an audit row to the current unit of work without saving.
    /// Services call this before their own SaveChangesAsync so the audit row
    /// commits (or rolls back) together with the change it describes.
    /// </summary>
    public void Track(
        int? tenantId,
        Guid? userId,
        string action,
        string? entityType = null,
        string? entityId = null,
        string? description = null)
    {
        _db.ActivityLogs.Add(new ActivityLog
        {
            TenantId = tenantId,
            UserId = userId,
            Action = action,
            EntityType = entityType,
            EntityId = entityId,
            Description = description,
            CreatedAt = DateTime.UtcNow
        });
    }

    public async Task LogAsync(
        int? tenantId,
        Guid? userId,
        string action,
        string? entityType = null,
        string? entityId = null,
        string? description = null,
        CancellationToken ct = default)
    {
        Track(tenantId, userId, action, entityType, entityId, description);
        await _db.SaveChangesAsync(ct);
    }
}