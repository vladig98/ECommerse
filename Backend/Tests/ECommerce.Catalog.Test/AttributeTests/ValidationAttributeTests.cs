using ECommerce.Catalog.Attributes;
using System.ComponentModel.DataAnnotations;

namespace ECommerce.Catalog.Test.AttributeTests;

// Tests what the attributes accept. BusinessRulesTests checks that the DTOs use them
public sealed class ValidationAttributeTests
{
    private static readonly Guid Id = Guid.NewGuid();

    // --- NoDuplicates ---

    public static TheoryData<Guid[], bool> IdLists => new()
    {
        { [], true },
        { [Id], true },
        { [Id, Guid.NewGuid()], true },
        { [Id, Id], false },
        { [Id, Guid.NewGuid(), Id], false },
        { [Guid.Empty, Guid.Empty], false }
    };

    [Theory]
    [MemberData(nameof(IdLists))]
    public void NoDuplicatesRejectsRepeatedIds(Guid[] ids, bool isValid)
    {
        Assert.Equal(isValid, new NoDuplicatesAttribute().IsValid(ids));
        Assert.Equal(isValid, new NoDuplicatesAttribute().IsValid(ids.ToList()));
    }

    // --- NotEmptyGuid ---

    [Fact]
    public void NotEmptyGuidRejectsOnlyEmptyId()
    {
        Assert.False(new NotEmptyGuidAttribute().IsValid(Guid.Empty));
        Assert.True(new NotEmptyGuidAttribute().IsValid(Id));
    }

    // --- WebUrl ---

    [Theory]
    [InlineData("https://example.com")]
    [InlineData("http://example.com/")]
    [InlineData("HTTPS://EXAMPLE.COM/A.JPG")]
    [InlineData("https://example.com:8080/a.jpg?size=large#top")]
    [InlineData("https://example.com?size=large")]
    [InlineData("https://127.0.0.1/a.jpg")]
    [InlineData("https://example.com/\u0441\u043d\u0438\u043c\u043a\u0430.jpg")] // Cyrillic letters
    public void WebUrlAcceptsFullUrls(string url) => Assert.True(new WebUrlAttribute().IsValid(url));

    [Theory]
    [InlineData("")]
    [InlineData("a.jpg")]
    [InlineData("/images/a.jpg")]
    [InlineData("//example.com/a.jpg")]
    [InlineData("example.com/a.jpg")]
    [InlineData("https:example.com")]
    [InlineData("https://")]
    [InlineData("https:///a.jpg")]
    [InlineData("https://:80/a.jpg")]
    [InlineData("https://not a url")]
    [InlineData("https://example.com/a b.jpg")]
    [InlineData(" https://example.com")]
    [InlineData("https://example.com\n")]
    [InlineData("ftp://example.com/a.jpg")]
    [InlineData("javascript:alert(1)")]
    [InlineData("javascript:alert(1)//https://example.com")]
    public void WebUrlRejectsEverythingElse(string url) => Assert.False(new WebUrlAttribute().IsValid(url));

    // --- All three ---

    // [Required] is what rejects a missing value, the same as for the built-in attributes
    [Theory]
    [InlineData(typeof(NoDuplicatesAttribute))]
    [InlineData(typeof(NotEmptyGuidAttribute))]
    [InlineData(typeof(WebUrlAttribute))]
    public void MissingValueIsAccepted(Type attribute) => Assert.True(Create(attribute).IsValid(null));

    [Theory]
    [InlineData(typeof(NoDuplicatesAttribute), "The Example field must not contain the same ID twice.")]
    [InlineData(typeof(NotEmptyGuidAttribute), "The Example field must not be an empty ID.")]
    [InlineData(typeof(WebUrlAttribute), "The Example field must be a full http or https URL.")]
    public void MessageNamesTheField(Type attribute, string message)
    {
        Assert.Equal(message, Create(attribute).FormatErrorMessage("Example"));
    }

    private static ValidationAttribute Create(Type attribute) => (ValidationAttribute)Activator.CreateInstance(attribute)!;
}