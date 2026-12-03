using MediatR;

namespace Reviews.Application.Common.Interfaces;

/// <summary>Команда без результату (запис).</summary>
public interface ICommand : IRequest { }
/// <summary>Команда з результатом (запис).</summary>
public interface ICommand<TResponse> : IRequest<TResponse> { }
/// <summary>Запит (лише читання).</summary>
public interface IQuery<TResponse> : IRequest<TResponse> { }
