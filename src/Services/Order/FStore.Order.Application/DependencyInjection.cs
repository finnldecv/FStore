using System.Reflection;
using FStore.Common.Behaviors;
using FluentValidation;
using MediatR;
using Microsoft.Extensions.DependencyInjection;

namespace FStore.Order.Application;

public static class DependencyInjection
{
  public static IServiceCollection AddApplication(this IServiceCollection services)
  {
    var assembly = Assembly.GetExecutingAssembly();

    services.AddMediatR(assembly);

    services.AddValidationBehavior();

    services.AddValidatorsFromAssembly(assembly);

    return services;
  }
}