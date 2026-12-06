using Microsoft.Extensions.DependencyInjection;
//using Jot.Mvvm.Implementations;
//using Jot.Mvvm.Interfaces;

namespace Jot.Mvvm.Support.Extensions
{
    public static class RegistrationExtensions
    {
        public static IServiceCollection RegisterMvvmDependencies(this IServiceCollection services)
        {
            //services.AddScoped<IPageViewModelFactory, PageViewModelFactory>();

            return services;
        }
    }
}