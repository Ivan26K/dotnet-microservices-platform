namespace Catalog.Domain.Exceptions;

/// <summary>Порушення інваріанта сутності (ціна ≤ 0, нестача залишку) → 409.</summary>
public class DomainException(string message) : Exception(message);

/// <summary>Сутність не знайдено → 404.</summary>
public sealed class EntityNotFoundException(string entity, object key) : Exception($"{entity} '{key}' не знайдено");

/// <summary>Конфлікт з наявними даними (унікальність SKU) → 409.</summary>
public sealed class ConflictException(string message) : Exception(message);

/// <summary>Бізнес-валідація, що потребує даних з БД → 400.</summary>
public sealed class ValidationException(string message) : Exception(message);
