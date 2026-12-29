using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.Extensions.Hosting;
using System.Net.Http;

namespace ECommerce.Catalog.Test.ApiTests;

// Runs the real endpoints, routing and validation on a local port. Only the cached services are mocked.
// The mocks expect exactly the values below, so an endpoint that passes on anything else gets no answer
public sealed class CatalogApi : IAsyncLifetime
{
    public const string ServiceError = "Message from the service";

    private readonly Mock<IProductService> _products = new();
    private readonly Mock<ICategoryService> _categories = new();
    private readonly Mock<IVariantAttributeService> _attributes = new();

    private readonly Mock<IPageChecker> _pageChecker = new();

    private WebApplication _app = null!;

    public static Guid Id { get; } = Guid.NewGuid();
    public static Guid Version { get; } = Guid.NewGuid();

    public HttpClient Client { get; } = new();

    // What every service answers with. None means success
    public ErrorCodes Code { get; set; }

    public (int PageNumber, int PageSize) ExpectedPage { get; set; }

    public bool PageExists { get; set; }

    public List<Type> CheckedEntities => [.. _pageChecker.Invocations.Select(x => x.Method.GetGenericArguments().Single())];

    public int ServiceCalls => _products.Invocations.Count + _categories.Invocations.Count + _attributes.Invocations.Count;

    public async ValueTask InitializeAsync()
    {
        SetupServices();

        WebApplicationBuilder builder = WebApplication.CreateEmptyBuilder(new WebApplicationOptions());
        builder.WebHost.UseKestrelCore().UseUrls("http://127.0.0.1:0");
        builder.Services.AddRouting();
        builder.RegisterApplicationServices();
        builder.Services.AddSingleton(_pageChecker.Object);
        builder.Services.AddKeyedSingleton(KeyedServices.CachedProductService, _products.Object);
        builder.Services.AddKeyedSingleton(KeyedServices.CachedCategoryService, _categories.Object);
        builder.Services.AddKeyedSingleton(KeyedServices.CachedAttributeService, _attributes.Object);

        // These need Kafka and a database
        foreach (ServiceDescriptor service in builder.Services.Where(x => x.ServiceType == typeof(IHostedService) &&
            x.ImplementationType?.Assembly == typeof(OutboxPublisherService).Assembly).ToList())
        {
            builder.Services.Remove(service);
        }

        _app = builder.Build();
        _app.MapCatalogEndpoints();
        await _app.StartAsync();

        Client.BaseAddress = new Uri($"{_app.Urls.Single()}/api/v1/catalog/");
    }

    public async ValueTask DisposeAsync()
    {
        Client.Dispose();
        await _app.DisposeAsync();
    }

    public void Reset()
    {
        Code = ErrorCodes.None;
        ExpectedPage = (1, 100);
        PageExists = true;
        _pageChecker.Invocations.Clear();
        _products.Invocations.Clear();
        _categories.Invocations.Clear();
        _attributes.Invocations.Clear();
    }

    private void SetupServices()
    {
        SetupPageChecker<Product>();
        SetupPageChecker<Category>();
        SetupPageChecker<VariantAttributeModel>();

        ProductDto product = new Product { Id = Id, Title = "Laptop", Slug = "laptop" }.ToDto();
        _products.Setup(x => x.GetAllAsync(It.IsAny<string>(), It.Is<int>(p => p == ExpectedPage.PageNumber), It.Is<int>(s => s == ExpectedPage.PageSize), It.IsAny<CancellationToken>())).ReturnsAsync(() => RespondPage(product));
        _products.Setup(x => x.GetAsync(It.IsAny<string>(), Id, It.IsAny<CancellationToken>())).ReturnsAsync(() => Respond(product));
        _products.Setup(x => x.CreateAsync(It.IsAny<string>(), It.IsAny<CreateProductDto>(), It.IsAny<CancellationToken>())).ReturnsAsync(() => Respond(product));
        _products.Setup(x => x.UpdateAsync(It.IsAny<string>(), Id, Version, It.IsAny<UpdateProductDto>(), It.IsAny<CancellationToken>())).ReturnsAsync(() => Respond(product));
        _products.Setup(x => x.DeleteAsync(It.IsAny<string>(), Id, Version, It.IsAny<CancellationToken>())).ReturnsAsync(() => Respond(product));

        CategoryDto category = new Category { Id = Id, Name = "Laptops", Slug = "laptops" }.ToDto()!;
        _categories.Setup(x => x.GetAllAsync(It.IsAny<string>(), It.Is<int>(p => p == ExpectedPage.PageNumber), It.Is<int>(s => s == ExpectedPage.PageSize), It.IsAny<CancellationToken>())).ReturnsAsync(() => RespondPage(category));
        _categories.Setup(x => x.GetAsync(It.IsAny<string>(), Id, It.IsAny<CancellationToken>())).ReturnsAsync(() => Respond(category));
        _categories.Setup(x => x.CreateAsync(It.IsAny<string>(), It.IsAny<CreateCategoryDto>(), It.IsAny<CancellationToken>())).ReturnsAsync(() => Respond(category));
        _categories.Setup(x => x.UpdateAsync(It.IsAny<string>(), Id, Version, It.IsAny<UpdateCategoryDto>(), It.IsAny<CancellationToken>())).ReturnsAsync(() => Respond(category));
        _categories.Setup(x => x.DeleteAsync(It.IsAny<string>(), Id, Version, It.IsAny<CancellationToken>())).ReturnsAsync(() => Respond(category));

        VariantAttributeDto attribute = new VariantAttributeModel { Id = Id, Name = "Color", Value = "Red" }.ToDto();
        _attributes.Setup(x => x.GetAllAsync(It.IsAny<string>(), It.Is<int>(p => p == ExpectedPage.PageNumber), It.Is<int>(s => s == ExpectedPage.PageSize), It.IsAny<CancellationToken>())).ReturnsAsync(() => RespondPage(attribute));
        _attributes.Setup(x => x.GetAsync(It.IsAny<string>(), Id, It.IsAny<CancellationToken>())).ReturnsAsync(() => Respond(attribute));
        _attributes.Setup(x => x.CreateAsync(It.IsAny<string>(), It.IsAny<CreateVariantAttributeDto>(), It.IsAny<CancellationToken>())).ReturnsAsync(() => Respond(attribute));
        _attributes.Setup(x => x.UpdateAsync(It.IsAny<string>(), Id, Version, It.IsAny<UpdateVariantAttributeDto>(), It.IsAny<CancellationToken>())).ReturnsAsync(() => Respond(attribute));
        _attributes.Setup(x => x.DeleteAsync(It.IsAny<string>(), Id, Version, It.IsAny<CancellationToken>())).ReturnsAsync(() => Respond(attribute));
    }

    private void SetupPageChecker<T>() where T : BaseModel =>
        _pageChecker.Setup(x => x.ExistsAsync<T>(
            It.Is<int>(p => p == ExpectedPage.PageNumber), It.Is<int>(s => s == ExpectedPage.PageSize), It.IsAny<CancellationToken>()))
            .ReturnsAsync(() => PageExists);

    private ApiResponse<T> Respond<T>(T data) =>
        Code == ErrorCodes.None ? ApiResponse<T>.Success(data) : new ApiResponse<T>(ServiceError, Code: Code);

    private ApiResponse<PagedResult<T>> RespondPage<T>(T item) =>
        Respond(new PagedResult<T>([item], 1, ExpectedPage.PageNumber, ExpectedPage.PageSize, 1));
}