namespace ECommerce.Catalog.Extensions;

public static class DbUpdateExceptionExtensions
{
    extension(DbUpdateException exception)
    {
        private string? SqlState => (exception.InnerException as PostgresException)?.SqlState;

        /// <summary>
        /// Whether the database rejected the values that were saved.
        /// </summary>
        /// <remarks>
        /// EF also throws <see cref="DbUpdateException"/> for deadlocks and timeouts, which are not the fault of the request.
        /// </remarks>
        public bool IsConstraintViolation => exception.SqlState is
            PostgresErrorCodes.UniqueViolation or PostgresErrorCodes.ForeignKeyViolation or PostgresErrorCodes.CheckViolation;

        /// <summary>
        /// Whether a delete failed because something else still uses the entity.
        /// </summary>
        /// <remarks>
        /// PostgreSQL 18 answers with a restrict violation, and older versions with a foreign key violation.
        /// </remarks>
        public bool IsStillInUse => exception.SqlState is
            PostgresErrorCodes.RestrictViolation or PostgresErrorCodes.ForeignKeyViolation;

        /// <summary>
        /// Creates the response for a create or an update that is a constraint violation.
        /// </summary>
        /// <param name="duplicateError">The message when a unique value already exists.</param>
        /// <param name="missingError">The message when a related entity does not exist.</param>
        public ApiResponse<T> ToResponse<T>(string duplicateError, string missingError = "A related item does not exist.") =>
            exception.SqlState switch
            {
                PostgresErrorCodes.UniqueViolation => ApiResponse<T>.Conflict(duplicateError),
                PostgresErrorCodes.ForeignKeyViolation => ApiResponse<T>.BadRequest(missingError),
                PostgresErrorCodes.CheckViolation => ApiResponse<T>.BadRequest("A value is not allowed. Please check your data and try again."),
                _ => ApiResponse<T>.Failure("An unexpected error occurred while processing your request. Please try again later.")
            };
    }
}