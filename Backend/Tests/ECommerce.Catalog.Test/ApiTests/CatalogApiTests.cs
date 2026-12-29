using System.Net;
using System.Net.Http;
using System.Text.Json.Nodes;

namespace ECommerce.Catalog.Test.ApiTests;

public sealed class CatalogApiTests : IClassFixture<CatalogApi>
{
    private static readonly string[] Resources = ["products", "categories", "attributes"];
    private static readonly string[] Operations = ["list", "get", "create", "update", "delete"];

    private readonly CatalogApi _api;

    public CatalogApiTests(CatalogApi api)
    {
        _api = api;
        _api.Reset();
    }

    public static MatrixTheoryData<string, string> Endpoints => new(Resources, Operations);

    public static MatrixTheoryData<string, string, ErrorCodes> EndpointErrors =>
        new(Resources, Operations, [ErrorCodes.Generic, ErrorCodes.BadRequest, ErrorCodes.NotFound, ErrorCodes.Conflict, ErrorCodes.VersionMismatch]);

    public static MatrixTheoryData<string, string> EndpointsWithBody => new(Resources, ["create", "update"]);

    // --- The service answers ---

    [Theory]
    [MemberData(nameof(Endpoints))]
    public async Task SuccessReturnsData(string resource, string operation)
    {
        using HttpResponseMessage response = await SendAsync(resource, operation);
        JsonNode body = JsonNode.Parse(await response.Content.ReadAsStringAsync(CancellationToken.None))!;

        Assert.Equal(operation == "create" ? HttpStatusCode.Created : HttpStatusCode.OK, response.StatusCode);
        Assert.Equal(CatalogApi.Id, (operation == "list" ? body["items"]![0]! : body)["id"]!.GetValue<Guid>());
        Assert.Equal(1, _api.ServiceCalls);
    }

    [Theory]
    [MemberData(nameof(EndpointErrors))]
    public async Task ServiceErrorReturnsItsStatusAndMessage(string resource, string operation, ErrorCodes code)
    {
        _api.Code = code;

        using HttpResponseMessage response = await SendAsync(resource, operation);

        Assert.Equal(code switch
        {
            ErrorCodes.BadRequest => HttpStatusCode.BadRequest,
            ErrorCodes.NotFound => HttpStatusCode.NotFound,
            ErrorCodes.Conflict => HttpStatusCode.Conflict,
            ErrorCodes.VersionMismatch => HttpStatusCode.PreconditionFailed,
            _ => HttpStatusCode.InternalServerError
        }, response.StatusCode);
        Assert.Equal($"\"{CatalogApi.ServiceError}\"", await response.Content.ReadAsStringAsync(CancellationToken.None));
    }

    // A client can follow the header to the new item
    [Theory]
    [InlineData("products")]
    [InlineData("categories")]
    [InlineData("attributes")]
    public async Task CreateReturnsLocationOfNewItem(string resource)
    {
        using HttpResponseMessage created = await SendAsync(resource, "create");
        using HttpResponseMessage found = await _api.Client.GetAsync(created.Headers.Location, CancellationToken.None);

        Assert.EndsWith($"/{resource}/{CatalogApi.Id}", created.Headers.Location?.ToString(), StringComparison.Ordinal);
        Assert.Equal(HttpStatusCode.OK, found.StatusCode);
    }

    [Theory]
    [InlineData("products")]
    [InlineData("categories")]
    [InlineData("attributes")]
    public async Task ListPassesPageToService(string resource)
    {
        _api.ExpectedPage = (3, 25);

        using HttpResponseMessage response = await SendAsync(HttpMethod.Get, $"{resource}?pageNumber=3&pageSize=25");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    // --- The request is wrong, so the service is never called ---

    [Theory]
    [InlineData("products", typeof(Product))]
    [InlineData("categories", typeof(Category))]
    [InlineData("attributes", typeof(VariantAttributeModel))]
    public async Task ListRejectsPageThatDoesNotExist(string resource, Type entity)
    {
        _api.ExpectedPage = (3, 25);
        _api.PageExists = false;

        string error = await AssertRejectedAsync(await SendAsync(HttpMethod.Get, $"{resource}?pageNumber=3&pageSize=25"));

        Assert.Contains("Page 3 does not exist.", error, StringComparison.Ordinal);
        Assert.Equal([entity], _api.CheckedEntities);
    }

    [Theory]
    [InlineData("pageNumber=0", "pageNumber")]
    [InlineData("pageNumber=-1", "pageNumber")]
    [InlineData("pageSize=0", "pageSize")]
    [InlineData("pageSize=-1", "pageSize")]
    [InlineData("pageSize=1001", "pageSize")]
    public async Task ListRejectsPageOutsideItsRange(string query, string field)
    {
        foreach (string resource in Resources)
        {
            string error = await AssertRejectedAsync(await SendAsync(HttpMethod.Get, $"{resource}?{query}"));

            Assert.Contains(field, error, StringComparison.OrdinalIgnoreCase);
        }

        // There is no point in asking the database about a page that can't exist
        Assert.Empty(_api.CheckedEntities);
    }

    [Fact]
    public async Task ListAcceptsBiggestPage()
    {
        _api.ExpectedPage = (1, 1000);

        foreach (string resource in Resources)
        {
            using HttpResponseMessage response = await SendAsync(HttpMethod.Get, $"{resource}?pageSize=1000");

            Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        }
    }

    [Theory]
    [InlineData("pageNumber=abc")]
    [InlineData("pageSize=abc")]
    [InlineData("pageNumber=1.5")]
    [InlineData("pageSize=99999999999")]
    public async Task ListRejectsPageThatIsNotWholeNumber(string query)
    {
        foreach (string resource in Resources)
        {
            await AssertRejectedAsync(await SendAsync(HttpMethod.Get, $"{resource}?{query}"));
        }
    }

    [Theory]
    [InlineData("get")]
    [InlineData("update")]
    [InlineData("delete")]
    public async Task InvalidIdIsRejected(string operation)
    {
        foreach (string resource in Resources)
        {
            await AssertRejectedAsync(await SendAsync(resource, operation, id: "not-an-id"));
        }
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("not-a-version")]
    public async Task MissingOrInvalidVersionIsRejected(string? version)
    {
        foreach (string resource in Resources)
        {
            await AssertRejectedAsync(await SendWithVersionAsync(resource, "update", version));
            await AssertRejectedAsync(await SendWithVersionAsync(resource, "delete", version));
        }
    }

    [Theory]
    [MemberData(nameof(EndpointsWithBody))]
    public async Task MissingOrBrokenBodyIsRejected(string resource, string operation)
    {
        await AssertRejectedAsync(await SendAsync(resource, operation, body: ""));
        await AssertRejectedAsync(await SendAsync(resource, operation, body: "{ not json"));
        await AssertRejectedAsync(await SendAsync(resource, operation, body: "{}"));
    }

    // BusinessRulesTests checks every rule. This checks that a request really goes through them, also inside lists
    [Theory]
    [InlineData("categories", "name", "\"\"")]
    [InlineData("categories", "slug", "\"Not A Slug\"")]
    [InlineData("attributes", "name", "\"\"")]
    [InlineData("attributes", "value", "\"\"")]
    [InlineData("products", "title", "\"\"")]
    [InlineData("products", "categoryId", "\"00000000-0000-0000-0000-000000000000\"")]
    [InlineData("products", "productMedia.url", "\"laptop.jpg\"")]
    [InlineData("products", "productMedia.displayOrder", "-1")]
    [InlineData("products", "productVariants.sku", "\"\"")]
    [InlineData("products", "productVariants.basePrice", "0")]
    [InlineData("products", "productVariants.media.url", "\"laptop.jpg\"")]
    public async Task BrokenRuleIsRejectedWithFieldName(string resource, string field, string value)
    {
        foreach (string operation in new[] { "create", "update" })
        {
            JsonNode body = JsonNode.Parse(GetBody(resource, operation))!;
            string[] path = field.Split('.');
            JsonNode parent = path[..^1].Aggregate(body, (node, list) => node[list]![0]!);
            parent[path[^1]] = JsonNode.Parse(value);

            string error = await AssertRejectedAsync(await SendAsync(resource, operation, body: body.ToJsonString()));

            Assert.Contains(path[^1], error, StringComparison.OrdinalIgnoreCase);
        }
    }

    // --- Helpers ---

    private async Task<string> AssertRejectedAsync(HttpResponseMessage response)
    {
        using (response)
        {
            Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
            Assert.Equal(0, _api.ServiceCalls);

            return await response.Content.ReadAsStringAsync(CancellationToken.None);
        }
    }

    private Task<HttpResponseMessage> SendAsync(string resource, string operation, string? id = null, string? body = null) =>
        SendWithVersionAsync(resource, operation, $"{CatalogApi.Version}", id, body);

    private Task<HttpResponseMessage> SendWithVersionAsync(
        string resource, string operation, string? version, string? id = null, string? body = null)
    {
        string item = $"{resource}/{id ?? CatalogApi.Id.ToString()}";

        return operation switch
        {
            "list" => SendAsync(HttpMethod.Get, resource),
            "get" => SendAsync(HttpMethod.Get, item),
            "create" => SendAsync(HttpMethod.Post, resource, null, body ?? GetBody(resource, operation)),
            "update" => SendAsync(HttpMethod.Put, item, version, body ?? GetBody(resource, operation)),
            "delete" => SendAsync(HttpMethod.Delete, item, version),
            _ => throw new ArgumentOutOfRangeException(nameof(operation))
        };
    }

    private async Task<HttpResponseMessage> SendAsync(HttpMethod method, string url, string? version = null, string? body = null)
    {
        using HttpRequestMessage request = new(method, url);

        if (version is not null)
        {
            request.Headers.TryAddWithoutValidation("If-Match", version);
        }

        if (body is not null)
        {
            request.Content = new StringContent(body, Encoding.UTF8, "application/json");
        }

        return await _api.Client.SendAsync(request, CancellationToken.None);
    }

    private static string GetBody(string resource, string operation)
    {
        const string url = "https://cdn.example.com/laptop.jpg";
        CreateProductMediaDto newPhoto = new(url, null, MediaType.Image, 0, false);
        UpdateProductMediaDto photo = new(Guid.NewGuid(), url, null, MediaType.Image, 0, false);

        object dto = (resource, operation) switch
        {
            ("products", "create") => new CreateProductDto(
                "Laptop", "laptop", null, null, true, Guid.NewGuid(), [newPhoto], [new("SKU-1", 10, null, [newPhoto], [])]),
            ("products", "update") => new UpdateProductDto(
                "Laptop", "laptop", null, null, true, Guid.NewGuid(), [photo], [new(Guid.NewGuid(), "SKU-1", 10, null, [photo], [])]),
            ("categories", "create") => new CreateCategoryDto("Laptops", "laptops"),
            ("categories", "update") => new UpdateCategoryDto("Laptops", "laptops", null),
            ("attributes", "create") => new CreateVariantAttributeDto("Color", "Red"),
            ("attributes", "update") => new UpdateVariantAttributeDto("Color", "Red"),
            _ => throw new ArgumentOutOfRangeException(nameof(resource))
        };

        return JsonSerializer.Serialize(dto, dto.GetType(), JsonSerializerOptions.Web);
    }
}