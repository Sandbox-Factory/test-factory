namespace TestFactory.Api.Errors;

/// <summary>The requested resource does not exist. Mapped to <c>404 Not Found</c>.</summary>
public class NotFoundException(string message) : Exception(message);

/// <summary>
/// The request conflicts with the current state, such as a duplicate name or a category that is
/// still in use. Mapped to <c>409 Conflict</c>.
/// </summary>
public class ConflictException(string message) : Exception(message);

/// <summary>
/// A validation rule that can only be checked against stored data failed, such as
/// "category is archived". Mapped to <c>400 Bad Request</c> with an error for <see cref="Field"/>.
/// </summary>
/// <param name="field">The JSON name of the invalid field, for example <c>categoryId</c>.</param>
public class RequestValidationException(string field, string message) : Exception(message)
{
    public string Field { get; } = field;
}
