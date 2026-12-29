namespace ECommerce.Catalog.Data.Interceptors;

public class AuditInterceptor(
    TimeProvider timeProvider,
    IGuidGenerator guidGenerator) : SaveChangesInterceptor
{
    public override InterceptionResult<int> SavingChanges(
        DbContextEventData eventData,
        InterceptionResult<int> result)
    {
        SetAuditProperties(eventData.Context);

        return base.SavingChanges(eventData, result);
    }

    public override ValueTask<InterceptionResult<int>> SavingChangesAsync(
        DbContextEventData eventData,
        InterceptionResult<int> result,
        CancellationToken cancellationToken = default)
    {
        SetAuditProperties(eventData.Context);

        return base.SavingChangesAsync(eventData, result, cancellationToken);
    }

    private void SetAuditProperties(DbContext? context)
    {
        if (context is null)
        {
            return;
        }

        foreach (EntityEntry<BaseModel> entry in context.ChangeTracker.Entries<BaseModel>())
        {
            DateTime updatedAt = timeProvider.GetUtcNow().UtcDateTime;
            Guid version = guidGenerator.NewV4();

            if (entry.State == EntityState.Added)
            {
                entry.Entity.CreatedAt = updatedAt;
                entry.Entity.UpdatedAt = updatedAt;
                entry.Entity.Version = version;
            }
            else if (entry.State == EntityState.Modified)
            {
                entry.Entity.UpdatedAt = updatedAt;
                entry.Entity.Version = version;
            }
        }
    }
}