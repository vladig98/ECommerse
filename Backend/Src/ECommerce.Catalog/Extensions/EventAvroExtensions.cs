namespace ECommerce.Catalog.Extensions;

/// <summary>
/// Maps the product events to the types that are sent to Kafka.
/// </summary>
public static class EventAvroExtensions
{
    extension(ProductCreated productCreated)
    {
        public ProductCreatedAvro ToAvro()
        {
            return new ProductCreatedAvro
            {
                Id = productCreated.Id,
                Title = productCreated.Title,
                Slug = productCreated.Slug,
                Description = productCreated.Description,
                Brand = productCreated.Brand,
                IsActive = productCreated.IsActive,
                Category = productCreated.Category?.ToAvro(),
                Media = [.. productCreated.Media.Select(x => x.ToAvro())],
                Variants = [.. productCreated.Variants.Select(x => x.ToAvro())]
            };
        }
    }

    extension(ProductUpdated productUpdated)
    {
        public ProductUpdatedAvro ToAvro()
        {
            return new ProductUpdatedAvro
            {
                Id = productUpdated.Id,
                Title = productUpdated.Title,
                Slug = productUpdated.Slug,
                Description = productUpdated.Description,
                Brand = productUpdated.Brand,
                IsActive = productUpdated.IsActive,
                Category = productUpdated.Category?.ToAvro(),
                Media = [.. productUpdated.Media.Select(x => x.ToAvro())],
                Variants = [.. productUpdated.Variants.Select(x => x.ToAvro())]
            };
        }
    }

    extension(ProductDeleted productDeleted)
    {
        public ProductDeletedAvro ToAvro()
        {
            return new ProductDeletedAvro
            {
                Id = productDeleted.Id
            };
        }
    }

    extension(ProductPriceChanged productPriceChanged)
    {
        public ProductPriceChangedAvro ToAvro()
        {
            return new ProductPriceChangedAvro
            {
                ProductId = productPriceChanged.ProductId,
                VariantId = productPriceChanged.VariantId,
                Sku = productPriceChanged.Sku,
                NewPrice = productPriceChanged.NewPrice.ToAvro()
            };
        }
    }

    extension(CategoryEventDto category)
    {
        public CategoryEventDtoAvro ToAvro()
        {
            return new CategoryEventDtoAvro
            {
                Id = category.Id,
                Name = category.Name,
                Slug = category.Slug
            };
        }
    }

    extension(ProductMediaEventDto media)
    {
        public ProductMediaEventDtoAvro ToAvro()
        {
            return new ProductMediaEventDtoAvro
            {
                Id = media.Id,
                Url = media.Url,
                AltText = media.AltText,
                Type = (int)media.Type,
                DisplayOrder = media.DisplayOrder,
                IsPrimary = media.IsPrimary
            };
        }
    }

    extension(ProductVariantEventDto variant)
    {
        public ProductVariantEventDtoAvro ToAvro()
        {
            return new ProductVariantEventDtoAvro
            {
                Id = variant.Id,
                Sku = variant.Sku,
                BasePrice = variant.BasePrice.ToAvro(),
                Gtin = variant.Gtin,
                Media = [.. variant.Media.Select(x => x.ToAvro())],
                Attributes = [.. variant.Attributes.Select(x => x.ToAvro())]
            };
        }
    }

    extension(VariantAttributeEventDto attribute)
    {
        public VariantAttributeEventDtoAvro ToAvro()
        {
            return new VariantAttributeEventDtoAvro
            {
                Id = attribute.Id,
                Name = attribute.Name,
                Value = attribute.Value
            };
        }
    }

    extension(decimal price)
    {
        /// <summary>
        /// Avro only accepts a decimal with exactly the scale of the schema, so 10 has to be sent as 10.00.
        /// </summary>
        private AvroDecimal ToAvro()
        {
            // Avro stores the number without the decimal point, for example 399 with scale 2 for 3.99
            decimal unscaled = Math.Round(price * (decimal)Math.Pow(10, Constants.DecimalScale));

            return new AvroDecimal(new BigInteger(unscaled), Constants.DecimalScale);
        }
    }
}