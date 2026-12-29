namespace ECommerce.Catalog.Data.Interceptors;

public class OutboxInterceptor(
    TimeProvider timeProvider,
    IGuidGenerator guidGenerator) : SaveChangesInterceptor
{
    // Only changes to data that is part of the product events matter. StockStatus, for example, is not
    private static readonly string[] VariantProperties =
        [nameof(ProductVariant.ProductId), nameof(ProductVariant.Sku), nameof(ProductVariant.BasePrice), nameof(ProductVariant.Gtin)];

    private static readonly string[] MediaProperties =
        [nameof(ProductMedia.ProductId), nameof(ProductMedia.ProductVariantId), nameof(ProductMedia.Url), nameof(ProductMedia.AltText),
         nameof(ProductMedia.Type), nameof(ProductMedia.DisplayOrder), nameof(ProductMedia.IsPrimary)];

    private static readonly string[] CategoryProperties = [nameof(Category.Name), nameof(Category.Slug)];

    private static readonly string[] AttributeProperties = [nameof(VariantAttributeModel.Name), nameof(VariantAttributeModel.Value)];

    public override InterceptionResult<int> SavingChanges(
        DbContextEventData eventData,
        InterceptionResult<int> result)
    {
        DbContext? context = eventData.Context;
        if (context is null)
        {
            return base.SavingChanges(eventData, result);
        }

        List<EntityEntry> changes = GetChanges(context);

        (HashSet<Guid> productIds, IQueryable<Guid>? relatedProductIds) = GetChangedProductIds(context, changes);
        if (relatedProductIds is not null)
        {
            productIds.UnionWith(relatedProductIds.ToList());
        }

        List<Guid> incompleteIds = GetIncompleteProductIds(context, productIds);
        if (incompleteIds.Count > 0)
        {
            context.Set<Product>().GetAllRelatedEntities().AsSplitQuery().Where(x => incompleteIds.Contains(x.Id)).Load();
        }

        List<Guid> categoryIds = GetMissingCategoryIds(context, productIds);
        if (categoryIds.Count > 0)
        {
            context.Set<Category>().Where(x => categoryIds.Contains(x.Id)).Load();
        }

        List<Guid> attributeIds = GetMissingAttributeIds(context, productIds);
        if (attributeIds.Count > 0)
        {
            context.Set<VariantAttributeModel>().Where(x => attributeIds.Contains(x.Id)).Load();
        }

        AddOutboxMessages(context, changes, productIds);

        return base.SavingChanges(eventData, result);
    }

    public override async ValueTask<InterceptionResult<int>> SavingChangesAsync(
        DbContextEventData eventData,
        InterceptionResult<int> result,
        CancellationToken cancellationToken = default)
    {
        DbContext? context = eventData.Context;
        if (context is null)
        {
            return await base.SavingChangesAsync(eventData, result, cancellationToken);
        }

        List<EntityEntry> changes = GetChanges(context);

        (HashSet<Guid> productIds, IQueryable<Guid>? relatedProductIds) = GetChangedProductIds(context, changes);
        if (relatedProductIds is not null)
        {
            productIds.UnionWith(await relatedProductIds.ToListAsync(cancellationToken));
        }

        List<Guid> incompleteIds = GetIncompleteProductIds(context, productIds);
        if (incompleteIds.Count > 0)
        {
            await context.Set<Product>().GetAllRelatedEntities().AsSplitQuery().Where(x => incompleteIds.Contains(x.Id)).LoadAsync(cancellationToken);
        }

        List<Guid> categoryIds = GetMissingCategoryIds(context, productIds);
        if (categoryIds.Count > 0)
        {
            await context.Set<Category>().Where(x => categoryIds.Contains(x.Id)).LoadAsync(cancellationToken);
        }

        List<Guid> attributeIds = GetMissingAttributeIds(context, productIds);
        if (attributeIds.Count > 0)
        {
            await context.Set<VariantAttributeModel>().Where(x => attributeIds.Contains(x.Id)).LoadAsync(cancellationToken);
        }

        AddOutboxMessages(context, changes, productIds);

        return await base.SavingChangesAsync(eventData, result, cancellationToken);
    }

    private static List<EntityEntry> GetChanges(DbContext context)
    {
        return [.. context.ChangeTracker.Entries()
            .Where(x => x.State is EntityState.Added or EntityState.Modified or EntityState.Deleted)];
    }

    // Traces every change back to the products whose event data it affects.
    // The query finds the products that are not known yet, and is null when there is nothing to look up
    private static (HashSet<Guid> ProductIds, IQueryable<Guid>? RelatedProductIds) GetChangedProductIds(
        DbContext context, List<EntityEntry> changes)
    {
        // Reading Local scans every tracked entity for changes, so read it once instead of inside the loop
        LocalView<ProductVariant> trackedVariants = context.Set<ProductVariant>().Local;

        HashSet<Guid> productIds = [];
        List<Guid> variantIds = [];
        List<Guid> attributeIds = [];
        List<Guid> categoryIds = [];

        foreach (EntityEntry entry in changes)
        {
            switch (entry.Entity)
            {
                case Product product:
                    productIds.Add(product.Id);
                    break;
                case ProductVariant when HasChanged(entry, VariantProperties):
                    AddProductIds(productIds, entry, nameof(ProductVariant.ProductId));
                    break;
                case ProductMedia when HasChanged(entry, MediaProperties):
                    AddProductIds(productIds, entry, nameof(ProductMedia.ProductId));
                    break;
                case ProductVariantAttributeModel link when trackedVariants.FindEntry(link.VariantId) is { } variant:
                    productIds.Add(variant.Entity.ProductId);
                    break;
                case ProductVariantAttributeModel link:
                    variantIds.Add(link.VariantId);
                    break;

                // New ones are not used by a stored product yet, and the database refuses to delete ones that are in use
                case VariantAttributeModel attribute when entry.State == EntityState.Modified && HasChanged(entry, AttributeProperties):
                    attributeIds.Add(attribute.Id);
                    break;
                case Category category when entry.State == EntityState.Modified && HasChanged(entry, CategoryProperties):
                    categoryIds.Add(category.Id);
                    break;
            }
        }

        if (variantIds.Count == 0 && attributeIds.Count == 0 && categoryIds.Count == 0)
        {
            return (productIds, null);
        }

        IQueryable<Guid> relatedProductIds = context.Set<Product>()
            .Where(x => categoryIds.Contains(x.CategoryId) ||
                x.Variants.Any(v => variantIds.Contains(v.Id) ||
                    v.VariantAttributes.Any(a => attributeIds.Contains(a.AttributeId))))
            .Select(x => x.Id);

        return (productIds, relatedProductIds);
    }

    // The events contain the whole product, but the caller may have loaded only the part it changed.
    // Load these with tracking: EF then keeps the unsaved values of entities that are already loaded
    private static List<Guid> GetIncompleteProductIds(DbContext context, HashSet<Guid> productIds)
    {
        LocalView<Product> trackedProducts = context.Set<Product>().Local;

        return [.. productIds.Where(x => !IsComplete(context, trackedProducts.FindEntry(x)))];
    }

    // New links are often made by setting only the ID, which leaves the category itself empty
    private static List<Guid> GetMissingCategoryIds(DbContext context, HashSet<Guid> productIds)
    {
        return [.. GetTrackedProducts(context, productIds)
            .Where(x => x.Category is null)
            .Select(x => x.CategoryId)
            .Distinct()];
    }

    // The same goes for attributes
    private static List<Guid> GetMissingAttributeIds(DbContext context, HashSet<Guid> productIds)
    {
        return [.. GetTrackedProducts(context, productIds)
            .SelectMany(x => x.Variants)
            .SelectMany(x => x.VariantAttributes)
            .Where(x => x.Attribute is null)
            .Select(x => x.AttributeId)
            .Distinct()];
    }

    // Skips deleted products, because their event contains only the ID
    private static IEnumerable<Product> GetTrackedProducts(DbContext context, HashSet<Guid> productIds)
    {
        LocalView<Product> trackedProducts = context.Set<Product>().Local;

        return productIds
            .Select(x => trackedProducts.FindEntry(x))
            .OfType<EntityEntry<Product>>()
            .Where(x => x.State != EntityState.Deleted)
            .Select(x => x.Entity);
    }

    private static bool IsComplete(DbContext context, EntityEntry<Product>? product)
    {
        if (product is null)
        {
            return false;
        }

        // A new product has nothing in the database yet, and the event of a deleted one contains only its ID
        if (product.State is EntityState.Added or EntityState.Deleted)
        {
            return true;
        }

        return product.Collection(x => x.Media).IsLoaded &&
            product.Collection(x => x.Variants).IsLoaded &&
            product.Entity.Variants.Select(x => context.Entry(x)).All(x => x.State == EntityState.Added ||
                (x.Collection(v => v.Media).IsLoaded && x.Collection(v => v.VariantAttributes).IsLoaded));
    }

    // Updates also set the properties that keep their value, so compare the values themselves
    private static bool HasChanged(EntityEntry entry, string[] properties)
    {
        return entry.State != EntityState.Modified ||
            properties.Select(x => entry.Property(x)).Any(x => !Equals(x.OriginalValue, x.CurrentValue));
    }

    private static bool HasNewPrice(EntityEntry entry)
    {
        return entry is { Entity: ProductVariant, State: EntityState.Modified } &&
            HasChanged(entry, [nameof(ProductVariant.BasePrice)]);
    }

    // Moving something to another product changes both products
    private static void AddProductIds(HashSet<Guid> productIds, EntityEntry entry, string propertyName)
    {
        productIds.Add(entry.OriginalValues.GetValue<Guid>(propertyName));
        productIds.Add(entry.CurrentValues.GetValue<Guid>(propertyName));
    }

    private void AddOutboxMessages(DbContext context, List<EntityEntry> changes, HashSet<Guid> productIds)
    {
        LocalView<Product> trackedProducts = context.Set<Product>().Local;
        List<EventMessage> outboxMessages = [];

        foreach (Guid productId in productIds)
        {
            EntityEntry<Product>? product = trackedProducts.FindEntry(productId);
            if (product is not null)
            {
                outboxMessages.Add(CreateProductMessage(product, changes));
            }
        }

        foreach (ProductVariant variant in changes.Where(HasNewPrice).Select(x => x.Entity).Cast<ProductVariant>())
        {
            outboxMessages.Add(CreateEventMessage(variant.ProductId, nameof(ProductPriceChanged), variant.ToPriceChangeEventData()));
        }

        context.Set<EventMessage>().AddRange(outboxMessages);
    }

    private EventMessage CreateProductMessage(EntityEntry<Product> entry, List<EntityEntry> changes)
    {
        Product product = entry.Entity;

        return entry.State switch
        {
            EntityState.Added => CreateEventMessage(product.Id, nameof(ProductCreated), product.ToEventData()),
            EntityState.Deleted => CreateEventMessage(product.Id, nameof(ProductDeleted), product.ToEventDataDelete()),
            _ => CreateEventMessage(product.Id, nameof(ProductUpdated), WithoutDeleted(product.ToEventDataUpdate(), changes))
        };
    }

    // Deleted entities can stay in the collections of the product until the save completes
    private static ProductUpdated WithoutDeleted(ProductUpdated product, List<EntityEntry> changes)
    {
        List<object> deleted = [.. changes.Where(x => x.State == EntityState.Deleted).Select(x => x.Entity)];
        if (deleted.Count == 0)
        {
            return product;
        }

        HashSet<Guid> ids = [.. deleted.OfType<BaseModel>().Select(x => x.Id)];
        HashSet<(Guid VariantId, Guid AttributeId)> links =
            [.. deleted.OfType<ProductVariantAttributeModel>().Select(x => (x.VariantId, x.AttributeId))];

        return product with
        {
            Media = [.. product.Media.Where(x => !ids.Contains(x.Id))],
            Variants = [.. product.Variants.Where(x => !ids.Contains(x.Id)).Select(x => x with
            {
                Media = [.. x.Media.Where(m => !ids.Contains(m.Id))],
                Attributes = [.. x.Attributes.Where(a => !links.Contains((x.Id, a.Id)))]
            })]
        };
    }

    private EventMessage CreateEventMessage<T>(Guid aggregateId, string eventType, T payload)
    {
        DateTime now = timeProvider.GetUtcNow().UtcDateTime;

        return new EventMessage
        {
            Id = guidGenerator.NewV7(),
            Key = aggregateId.ToString(),
            EventType = eventType,
            Value = JsonSerializer.Serialize(payload),
            CreatedAt = now,
            UpdatedAt = now,
            Version = guidGenerator.NewV4()
        };
    }
}