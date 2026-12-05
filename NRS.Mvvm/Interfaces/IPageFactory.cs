using Avalonia.Controls;
using NRS.Mvvm.Models;
using NRS.Mvvm.ViewModels;
using System.Collections.Generic;
using System.Threading.Tasks;

namespace NRS.Mvvm.Interfaces
{
    public interface IPageFactory
    {
        Task<PageFactoryItem> GetPage(ISendMessage mainWindow, string pageName, bool useNew = false);
        List<PageFactoryCatalogItem> GetPageCatalog(ISendMessage mainWindow);
        Task PopulatePageViewModelFactories(ISendMessage mainWindow);
    }
}