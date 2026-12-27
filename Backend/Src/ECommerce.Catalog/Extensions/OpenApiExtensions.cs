namespace ECommerce.Catalog.Extensions;

public static class OpenApiExtensions
{
    extension(RouteHandlerBuilder builder)
    {
        /// <summary>
        /// Documents a response that has a JSON body.
        /// </summary>
        /// <remarks>
        /// Used instead of Produces and ProducesProblem because they do not accept a description:
        /// their string parameter is the content type.
        /// </remarks>
        public RouteHandlerBuilder Returns<T>(int statusCode, string description) =>
            builder.WithMetadata(new ProducesResponseTypeAttribute(typeof(T), statusCode, "application/json")
            {
                Description = description
            });

        /// <summary>
        /// Documents a response that has no body.
        /// </summary>
        public RouteHandlerBuilder Returns(int statusCode, string description) =>
            builder.WithMetadata(new ProducesResponseTypeAttribute(statusCode)
            {
                Description = description
            });
    }
}
