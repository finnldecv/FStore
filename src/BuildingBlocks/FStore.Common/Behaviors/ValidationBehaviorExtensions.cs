using FStore.Common.Behaviors;
using MediatR;
using Microsoft.Extensions.DependencyInjection;

namespace FStore.Common.Behaviors;

public static class ValidationBehaviorExtensions
{
  /// <summary>Registers the shared FluentValidation pipeline behavior for every MediatR request.</summary>
  public static IServiceCollection AddValidationBehavior(this IServiceCollection services)
      => services.AddTransient(typeof(IPipelineBehavior<,>), typeof(ValidationBehavior<,>));
}
