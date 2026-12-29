namespace ECommerce.Catalog.Extensions;

public static class ProductExtensions
{
    extension(Product product)
    {
        public void Update(UpdateProductDto updateProductDto)
        {
            product.Brand = updateProductDto.Brand;
            product.CategoryId = updateProductDto.CategoryId;
            product.Description = updateProductDto.Description;
            product.IsActive = updateProductDto.IsActive;
            product.Slug = updateProductDto.Slug;
            product.Title = updateProductDto.Title;

            UpdateProductMedia(product, updateProductDto);

            List<ProductMedia> previousVariantMedia = [.. product.Variants.SelectMany(x => x.Media)];
            UpdateProductVariant(product, updateProductDto);
            RemoveDetachedVariantMedia(product, previousVariantMedia);

            product.LinkVariantMedia();
        }

        // IDs that are sent twice, or that don't belong to this product or to the variant they are sent with
        public List<Guid> GetInvalidIds(UpdateProductDto updateProductDto)
        {
            List<Guid> invalidIds =
            [
                .. FindInvalidIds(
                    updateProductDto.ProductVariants.Select(x => x.Id),
                    product.Variants.Select(x => x.Id)),
                .. FindInvalidIds(
                    updateProductDto.ProductMedia.Select(x => x.Id),
                    product.Media.Where(x => x.ProductVariantId is null).Select(x => x.Id))
            ];

            foreach (UpdateProductVariantDto variantDto in updateProductDto.ProductVariants)
            {
                ProductVariant? variant = product.Variants.FirstOrDefault(x => x.Id == variantDto.Id);
                invalidIds.AddRange(FindInvalidIds(variantDto.Media.Select(x => x.Id), variant?.Media.Select(x => x.Id) ?? []));
            }

            return invalidIds;
        }

        // EF only fills in ProductVariantId for media added through a variant, so set ProductId here
        public void LinkVariantMedia()
        {
            foreach (ProductMedia media in product.Variants.SelectMany(x => x.Media))
            {
                media.ProductId = product.Id;
            }
        }

        public ProductDto ToDto()
        {
            return new ProductDto
            (
                Id: product.Id,
                CreatedAt: product.CreatedAt,
                UpdatedAt: product.UpdatedAt,
                Version: product.Version,
                Title: product.Title,
                Slug: product.Slug,
                Description: product.Description,
                Brand: product.Brand,
                IsActive: product.IsActive,
                Category: product.Category?.ToDto(),
                Media: product.Media?.Where(x => x.ProductVariantId is null).Select(x => x.ToDto()).ToList() ?? [],
                Variants: product.Variants?.Select(x => x.ToDto()).ToList() ?? [],
                LdSchema: product.ToSchemaDto()
            );
        }

        public ProductJsonLdDto ToSchemaDto()
        {
            return new ProductJsonLdDto
            (
                Name: product.Title,
                Description: product.Description,
                Brand: GetBrandSchema(product),
                Offers: product.Variants?.Select(x => x.ToSchemaDto()).ToList() ?? []
            );
        }

        public ProductCreated ToEventData()
        {
            return new ProductCreated
            (
                Id: product.Id,
                Title: product.Title,
                Slug: product.Slug,
                Description: product.Description,
                Brand: product.Brand,
                IsActive: product.IsActive,
                Category: product.Category.ToEventData(),
                Media: product.Media?.Where(x => x.ProductVariantId is null).Select(x => x.ToEventData()).ToList() ?? [],
                Variants: product.Variants?.Select(x => x.ToEventData()).ToList() ?? []
            );
        }

        public ProductUpdated ToEventDataUpdate()
        {
            return new ProductUpdated
            (
                Id: product.Id,
                Title: product.Title,
                Slug: product.Slug,
                Description: product.Description,
                Brand: product.Brand,
                IsActive: product.IsActive,
                Category: product.Category.ToEventData(),
                Media: product.Media?.Where(x => x.ProductVariantId is null).Select(x => x.ToEventData()).ToList() ?? [],
                Variants: product.Variants?.Select(x => x.ToEventData()).ToList() ?? []
            );
        }

        public ProductDeleted ToEventDataDelete()
        {
            return new ProductDeleted
            (
                Id: product.Id
            );
        }
    }

    private static List<Guid> FindInvalidIds(IEnumerable<Guid> sentIds, IEnumerable<Guid> existingIds)
    {
        HashSet<Guid> unusedIds = [.. existingIds];

        // An empty ID means a new item. Remove returns false for an ID that is unknown or already used
        return [.. sentIds.Where(x => x != Guid.Empty && !unusedIds.Remove(x))];
    }

    private static BrandJsonLdDto? GetBrandSchema(Product product)
    {
        if (string.IsNullOrWhiteSpace(product.Brand))
        {
            return null;
        }

        return new BrandJsonLdDto
        (
            Name: product.Brand
        );
    }

    private static void UpdateProductVariant(Product product, UpdateProductDto updateProductDto)
    {
        Dictionary<Guid, UpdateProductVariantDto> variantMap = [];
        List<ProductVariant> variantsToInsert = [];

        foreach (UpdateProductVariantDto updateVariantDto in updateProductDto.ProductVariants)
        {
            if (updateVariantDto.Id == Guid.Empty)
            {
                variantsToInsert.Add(updateVariantDto.ToModel());
                continue;
            }

            variantMap[updateVariantDto.Id] = updateVariantDto;
        }

        List<ProductVariant> variantsToRemove = [];
        foreach (ProductVariant variant in product.Variants)
        {
            if (!variantMap.TryGetValue(variant.Id, out UpdateProductVariantDto? variantDto))
            {
                variantsToRemove.Add(variant);
                continue;
            }

            variant.Update(variantDto);
        }

        foreach (ProductVariant toRemove in variantsToRemove)
        {
            product.Variants.Remove(toRemove);
        }

        foreach (ProductVariant toInsert in variantsToInsert)
        {
            product.Variants.Add(toInsert);
        }
    }

    // Media removed from a variant still belongs to the product and would become one of its own photos.
    // Removing it from the product as well makes EF delete it
    private static void RemoveDetachedVariantMedia(Product product, List<ProductMedia> previousVariantMedia)
    {
        foreach (ProductMedia media in previousVariantMedia.Except(product.Variants.SelectMany(x => x.Media)))
        {
            product.Media.Remove(media);
        }
    }

    private static void UpdateProductMedia(Product product, UpdateProductDto updateProductDto)
    {
        Dictionary<Guid, UpdateProductMediaDto> mediaMap = [];
        List<ProductMedia> mediaToInsert = [];

        foreach (UpdateProductMediaDto updateMediaDto in updateProductDto.ProductMedia)
        {
            if (updateMediaDto.Id == Guid.Empty)
            {
                mediaToInsert.Add(updateMediaDto.ToModel());
                continue;
            }

            mediaMap[updateMediaDto.Id] = updateMediaDto;
        }

        List<ProductMedia> mediaToRemove = [];

        // product.Media also contains the media of its variants, which are updated with the variant
        foreach (ProductMedia media in product.Media.Where(x => x.ProductVariantId is null))
        {
            if (!mediaMap.TryGetValue(media.Id, out UpdateProductMediaDto? mediaDto))
            {
                mediaToRemove.Add(media);
                continue;
            }

            media.Update(mediaDto);
        }

        foreach (ProductMedia toRemove in mediaToRemove)
        {
            product.Media.Remove(toRemove);
        }

        foreach (ProductMedia toInsert in mediaToInsert)
        {
            product.Media.Add(toInsert);
        }
    }
}
