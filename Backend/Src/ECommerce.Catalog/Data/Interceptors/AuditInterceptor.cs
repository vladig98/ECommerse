namespace ECommerce.Catalog.Data.Interceptors;

public class AuditInterceptor(
    TimeProvider timeProvider, 
    IGuidGenerator guidGenerator) : SaveChangesInterceptor
{
    public override ValueTask<InterceptionResult<int>> SavingChangesAsync(
        DbContextEventData eventData,
        InterceptionResult<int> result,
        CancellationToken cancellationToken = default)
    {
        DbContext? context = eventData.Context;
        if (context is null)
        {
            return base.SavingChangesAsync(eventData, result, cancellationToken);
        }

        foreach (EntityEntry<BaseModel> entry in context.ChangeTracker.Entries<BaseModel>())
        {
            DateTime updatedAt = timeProvider.GetUtcNow().UtcDateTime;
            Guid id = guidGenerator.NewV7();
            Guid version = guidGenerator.NewV4();

            if (entry.State == EntityState.Added)
            {
                entry.Entity.Id = id;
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

        return base.SavingChangesAsync(eventData, result, cancellationToken);
    }
}