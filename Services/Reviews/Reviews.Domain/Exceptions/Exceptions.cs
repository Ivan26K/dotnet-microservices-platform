namespace Reviews.Domain.Exceptions;

/// <summary>Порушення бізнес-правила домену → 409 (або 400 для некоректних значень VO).</summary>
public class DomainException(string message) : Exception(message);

public sealed class NotFoundException(string entity, object key) : Exception($"{entity} '{key}' не знайдено");

/// <summary>Конфлікт: дублікат відгуку або документ змінено паралельно (Version не збігся) → 409.</summary>
public sealed class ConflictException(string message) : Exception(message);
