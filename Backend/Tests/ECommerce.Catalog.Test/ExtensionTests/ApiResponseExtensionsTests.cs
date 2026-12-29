namespace ECommerce.Catalog.Test.ExtensionTests;

public sealed class ApiResponseExtensionsTests
{
    #region Factory Method Tests

    [Fact]
    public void SuccessCreatesValidResponseWithData()
    {
        // Act
        ApiResponse<string> response = ApiResponse<string>.Success("Sample Data");

        // Assert
        Assert.NotNull(response);
        Assert.Equal("Sample Data", response.Data);
        Assert.Null(response.Error);
        Assert.Equal(ErrorCodes.None, response.Code);
    }

    [Fact]
    public void FailureCreatesGenericErrorResponse()
    {
        // Act
        ApiResponse<int> response = ApiResponse<int>.Failure("Something went wrong");

        // Assert
        Assert.NotNull(response);
        Assert.Equal(default, response.Data);
        Assert.Equal("Something went wrong", response.Error);
        Assert.Equal(ErrorCodes.Generic, response.Code);
    }

    [Fact]
    public void NotFoundCreatesNotFoundErrorResponse()
    {
        // Act
        ApiResponse<Guid> response = ApiResponse<Guid>.NotFound("Entity not found");

        // Assert
        Assert.Equal("Entity not found", response.Error);
        Assert.Equal(ErrorCodes.NotFound, response.Code);
    }

    [Fact]
    public void ConflictCreatesConflictErrorResponse()
    {
        // Act
        ApiResponse<bool> response = ApiResponse<bool>.Conflict("Slug already in use");

        // Assert
        Assert.Equal("Slug already in use", response.Error);
        Assert.Equal(ErrorCodes.Conflict, response.Code);
    }

    [Fact]
    public void VersionMismatchCreatesVersionMismatchErrorResponse()
    {
        // Act
        ApiResponse<bool> response = ApiResponse<bool>.VersionMismatch("Resource version conflict");

        // Assert
        Assert.Equal("Resource version conflict", response.Error);
        Assert.Equal(ErrorCodes.VersionMismatch, response.Code);
    }

    [Fact]
    public void BadRequestCreatesBadRequestErrorResponse()
    {
        // Act
        ApiResponse<bool> response = ApiResponse<bool>.BadRequest("Invalid parent");

        // Assert
        Assert.Equal("Invalid parent", response.Error);
        Assert.Equal(ErrorCodes.BadRequest, response.Code);
    }

    [Fact]
    public void FromResponseTransformsGenericTypePreservingErrorAndCode()
    {
        // Arrange
        ApiResponse<string> sourceResponse = ApiResponse<string>.NotFound("Category missing");

        // Act
        ApiResponse<int> targetResponse = ApiResponse<int>.FromResponse(sourceResponse);

        // Assert
        Assert.Equal(default, targetResponse.Data);
        Assert.Equal(sourceResponse.Error, targetResponse.Error);
        Assert.Equal(sourceResponse.Code, targetResponse.Code);
    }

    #endregion

    #region IResult Mapping Tests (ToErrorResult)

    [Fact]
    public void ToErrorResultMapsNotFoundToNotFoundResult()
    {
        // Arrange
        ApiResponse<string> response = ApiResponse<string>.NotFound("Product not found");

        // Act
        IResult result = response.ToErrorResult();

        // Assert
        NotFound<string?> typedResult = Assert.IsType<NotFound<string?>>(result);
        Assert.Equal(StatusCodes.Status404NotFound, typedResult.StatusCode);
        Assert.Equal("Product not found", typedResult.Value);
    }

    [Fact]
    public void ToErrorResultMapsBadRequestToBadRequestResult()
    {
        // Arrange
        ApiResponse<string> response = ApiResponse<string>.BadRequest("Invalid parent");

        // Act
        IResult result = response.ToErrorResult();

        // Assert
        BadRequest<string?> typedResult = Assert.IsType<BadRequest<string?>>(result);
        Assert.Equal(StatusCodes.Status400BadRequest, typedResult.StatusCode);
        Assert.Equal("Invalid parent", typedResult.Value);
    }

    [Fact]
    public void ToErrorResultMapsConflictToConflictResult()
    {
        // Arrange
        ApiResponse<string> response = ApiResponse<string>.Conflict("Slug already in use");

        // Act
        IResult result = response.ToErrorResult();

        // Assert
        Conflict<string?> typedResult = Assert.IsType<Conflict<string?>>(result);
        Assert.Equal(StatusCodes.Status409Conflict, typedResult.StatusCode);
        Assert.Equal("Slug already in use", typedResult.Value);
    }

    [Fact]
    public void ToErrorResultMapsVersionMismatchToPreconditionFailedResult()
    {
        // Arrange
        ApiResponse<string> response = ApiResponse<string>.VersionMismatch("Version mismatch");

        // Act
        IResult result = response.ToErrorResult();

        // Assert
        JsonHttpResult<string?> typedResult = Assert.IsType<JsonHttpResult<string?>>(result);
        Assert.Equal(StatusCodes.Status412PreconditionFailed, typedResult.StatusCode);
        Assert.Equal("Version mismatch", typedResult.Value);
    }

    [Fact]
    public void ToErrorResultMapsGenericErrorToInternalServerError()
    {
        // Arrange
        ApiResponse<string> response = ApiResponse<string>.Failure("Database timeout");

        // Act
        IResult result = response.ToErrorResult();

        // Assert
        InternalServerError<string?> typedResult = Assert.IsType<InternalServerError<string?>>(result);
        Assert.Equal(StatusCodes.Status500InternalServerError, typedResult.StatusCode);
        Assert.Equal("Database timeout", typedResult.Value);
    }

    #endregion
}