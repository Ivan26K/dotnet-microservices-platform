namespace Orders.Domain.Exceptions;

public abstract class DomainException(string message, Exception? inner = null) : Exception(message, inner);

public sealed class NotFoundException(string message, Exception? inner = null) : DomainException(message, inner);

public sealed class BusinessConflictException(string message, Exception? inner = null) : DomainException(message, inner);

public sealed class ValidationException(string message) : DomainException(message);
