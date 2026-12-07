// Stand-ins for the EF Core exceptions, which this solution does not reference. The handler
// recognises DbUpdateConcurrencyException by its full type name, so the namespace must match.
namespace Microsoft.EntityFrameworkCore;

public class DbUpdateException(string message, Exception? innerException = null) : Exception(message, innerException);

public class DbUpdateConcurrencyException(string message) : DbUpdateException(message);
