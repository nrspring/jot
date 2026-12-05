using Microsoft.Extensions.DependencyInjection;
//using NRS.Mvvm.Implementations;
//using NRS.Mvvm.Interfaces;

namespace NRS.Mvvm.Support.Extensions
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