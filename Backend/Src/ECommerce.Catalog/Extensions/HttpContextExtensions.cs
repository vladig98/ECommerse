namespace ECommerce.Catalog.Extensions;

public static class HttpContextExtensions
{
    extension(HttpContext context)
    {
        public string GetUsername()
        {
            string? username = context.User.Identity?.Name;
            return string.IsNullOrWhiteSpace(username) ? "Anonymous" : username;
        }
    }
}
