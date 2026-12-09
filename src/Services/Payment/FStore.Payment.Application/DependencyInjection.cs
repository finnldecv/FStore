using System.Reflection;
using FStore.Payment.Application.Gateways;
using MediatR;
using Microsoft.Extensions.DependencyInjection;

namespace FStore.Payment.Application;

public static class DependencyInjection
{
  public static IServiceCollection AddApplication(this IServiceCollection services)
  {
    services.AddMediatR(Assembly.GetExecutingAssembly());
    services.AddScoped<IPaymentGateway, MockPaymentGateway>();
    return services;
  }
}